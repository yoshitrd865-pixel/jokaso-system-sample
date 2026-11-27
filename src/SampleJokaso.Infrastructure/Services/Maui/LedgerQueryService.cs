using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using SampleJokaso.Core.Entities;
using SampleJokaso.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace SampleJokaso.Infrastructure.Services.Maui
{
    // ===================== DTOs =====================
    // これらは SampleJokaso.Api.Controllers.LedgerController の ViewModel を MAUI 用に POCO 化したもの。
    // Api 側の ViewModel はそのまま流用できない（Maui は Api プロジェクトを参照できない）ため、
    // ここに同等の形で複製している。業務ロジック（マーク判定・バッジ判定等）は LedgerController と同一基準を維持する。

    /// <summary>管理簿の行内に表示するステータスバッジ（Level: danger / warn / ok）</summary>
    public record LedgerAlertBadgeDto(string Text, string Level, string Title);

    public class MonthStatusDto
    {
        public int Month { get; set; }
        public bool IsDone { get; set; }
        public int? RecordId { get; set; }
        public string InspectionDateText { get; set; } = "";
        /// <summary>点検日。入力済みの月は、点検日が当日の間だけ再編集できる（以降は確定）</summary>
        public DateTime? InspectionDate { get; set; }
        public string StatusMark { get; set; } = "";
    }

    public class LedgerRowDto
    {
        public int Id { get; set; }
        /// <summary>管理ナンバー（0 は未採番）</summary>
        public int ManagementNo { get; set; }
        public ContractType ContractType { get; set; } = ContractType.VillageProject;
        public string Area { get; set; } = "";
        public string Address { get; set; } = "";
        public string ClientName { get; set; } = "";
        public int? Capacity { get; set; }
        public string Maker { get; set; } = "";
        public string AssignedInspector { get; set; } = "山田";
        /// <summary>契約の最後の年度（null は継続中）</summary>
        public int? LastContractYear { get; set; }
        /// <summary>割り当て済みの型式マスターId（未設定は null）</summary>
        public int? JokasoModelMasterId { get; set; }
        public Dictionary<int, MonthStatusDto> MonthStatuses { get; set; } = new();

        /// <summary>現場で確認した清掃シールの日付</summary>
        public DateTime? CleaningSealDate { get; set; }
        public string? CleaningMemo { get; set; }
        /// <summary>最新点検で「清掃：要」が記録された点検日（清掃指示日）。該当なしは null</summary>
        public DateTime? CleaningInstructedDate { get; set; }
        /// <summary>清掃指示の回数（1＝初回、2以上＝再指示）と、最初の指示日。</summary>
        public int CleaningCount { get; set; }
        public DateTime? CleaningFirstDate { get; set; }
        /// <summary>最新点検の装置故障・異常バッジ</summary>
        public List<LedgerAlertBadgeDto> DeviceAlerts { get; set; } = new();
        /// <summary>最新の点検の「所見・特記事項メモ」（印刷用の一覧の「備考」に使う）</summary>
        public string? LatestRemarks { get; set; }
        public LedgerAlertBadgeDto? CleaningBadge => LedgerQueryService.GetCleaningBadge(CleaningInstructedDate, CleaningSealDate, CleaningCount, CleaningFirstDate);
    }

    public class LedgerIndexResult
    {
        public int TargetYear { get; set; }
        public string SelectedArea { get; set; } = "すべて";
        public string SelectedContract { get; set; } = "all";
        public string SelectedContractLabel => SelectedContract switch { "village" => "村案件", "villa" => "別荘案件", _ => "すべて" };
        public List<string> AreaList { get; set; } = new();
        public List<JokasoModelMaster> ModelList { get; set; } = new();
        public int TotalCount { get; set; }
        public int DoneCount { get; set; }
        public int ProgressPercentage => TotalCount == 0 ? 0 : (int)Math.Round((double)DoneCount / TotalCount * 100);
        public List<LedgerRowDto> Items { get; set; } = new();
    }

    public class SummaryItemDto
    {
        public int Id { get; set; }
        public int ManagementNo { get; set; }
        public string Area { get; set; } = "";
        public string Address { get; set; } = "";
        public string ClientName { get; set; } = "";
        public int? Capacity { get; set; }
        public string Maker { get; set; } = "";
        public string Remarks { get; set; } = "";
    }

    public class BlowerFaultItemDto
    {
        public int Id { get; set; }
        public int ManagementNo { get; set; }
        public string Area { get; set; } = "";
        public string Address { get; set; } = "";
        public string ClientName { get; set; } = "";
        public int? Capacity { get; set; }
        /// <summary>顧客マスターに登録されたブロワメーカー/型式（JokasoMaster.CurrentBlowerModel）。未登録は空</summary>
        public string BlowerMakerModel { get; set; } = "";
        /// <summary>所見欄の「【ブロワ不良】型番：」以降に記載された型番情報。未記載は空</summary>
        public string BlowerPartNumber { get; set; } = "";
        public string Remarks { get; set; } = "";
    }

    public class LedgerSummaryResult
    {
        public int TargetYear { get; set; }
        public int TargetMonth { get; set; }
        /// <summary>1. 清掃依頼・汚泥くみ取りが必要な現場（総合判定「汚泥引き抜き必要」がON）</summary>
        public List<SummaryItemDto> CleanItems { get; set; } = new();
        /// <summary>2. ブロワ修理・交換・補修が必要な現場（総合判定「ブロワ不良」がON）</summary>
        public List<BlowerFaultItemDto> BlowerFaultItems { get; set; } = new();
        /// <summary>3. その他装置修繕・異常対応が必要な現場（総合判定「要修繕・異常有り」がON）</summary>
        public List<SummaryItemDto> OtherRepairItems { get; set; } = new();
    }

    /// <summary>
    /// 管理簿（Ledger）画面の照会・集計ロジック。SampleJokaso.Api.Controllers.LedgerController の
    /// Index / Summary / GetStatusMark / GetDeviceAlerts / GetCleaningBadge を MAUI（ASP.NET Core MVC に依存しない
    /// 純粋な C# クラスライブラリ）向けに移植したもの。判定基準は Api 側と同一に保つこと。
    /// </summary>
    public class LedgerQueryService
    {
        private readonly JokasoDbContext _context;

        public LedgerQueryService(JokasoDbContext context)
        {
            _context = context;
        }

        /// <summary>6月始まり年度への補正（1〜5月は前年度扱い）</summary>
        public static int ToFiscalYear(DateTime date) => date.Month < 6 ? date.Year - 1 : date.Year;

        // 6月始まり順（6, 9, 12, 3）
        public static readonly int[] TargetMonths = { 6, 9, 12, 3 };

        /// <summary>
        /// 管理簿一覧（年度・地区・契約区分の絞り込み込み）。LedgerController.Index と同一ロジック。
        /// </summary>
        public async Task<LedgerIndexResult> GetIndexAsync(int? year, string? area, string? contract)
        {
            var targetYear = year ?? ToFiscalYear(DateTime.Now);
            var selectedArea = area ?? "すべて";
            var selectedContract = contract is "village" or "villa" ? contract : "all";

            var allMasters = await _context.JokasoMasters.AsNoTracking()
                .Include(m => m.JokasoModelMaster)
                .OrderBy(m => m.Id)
                .ToListAsync();
            // 契約が終わった現場（最後の年度が、表示年度より前）は、一覧・進捗・出力から外す（点検記録は、残る）
            allMasters = allMasters.Where(m => m.LastContractYear == null || m.LastContractYear >= targetYear).ToList();
            var areaList = new List<string> { "すべて" };
            areaList.AddRange(allMasters.Select(m => m.Area ?? "未設定").Distinct());

            var queryMasters = allMasters.AsEnumerable();
            if (selectedArea != "すべて")
            {
                queryMasters = queryMasters.Where(m => m.Area == selectedArea);
            }
            if (selectedContract != "all")
            {
                var contractType = selectedContract == "villa" ? ContractType.VillaProject : ContractType.VillageProject;
                queryMasters = queryMasters.Where(m => m.ContractType == contractType);
            }
            var filteredMasters = queryMasters.ToList();

            var records = await _context.InspectionRecords.AsNoTracking()
                .Where(r => r.TargetYear == targetYear || (r.TargetYear == 0 && r.InspectionDate.Year == targetYear))
                .ToListAsync();

            // 清掃要・装置故障の判定用：現場ごとの最新点検（表示年度に関係なく全期間で最新のもの）
            var filteredIds = filteredMasters.Select(m => m.Id).ToList();
            var latestByJokaso = (await _context.InspectionRecords.AsNoTracking()
                    .Where(r => filteredIds.Contains(r.JokasoMasterId))
                    .ToListAsync())
                .GroupBy(r => r.JokasoMasterId)
                .ToDictionary(g => g.Key, g => g.OrderByDescending(r => r.InspectionDate).ThenByDescending(r => r.Id).First());

            // 登録済み型式マスター。論理削除済み・旧版の履歴行は除外
            var modelList = await _context.JokasoModelMasters.AsNoTracking()
                .Where(m => !m.IsDeleted && m.SupersededById == null)
                .OrderBy(m => m.Maker).ThenBy(m => m.ModelName)
                .ToListAsync();

            var result = new LedgerIndexResult
            {
                TargetYear = targetYear,
                SelectedArea = selectedArea,
                SelectedContract = selectedContract,
                AreaList = areaList,
                ModelList = modelList,
                TotalCount = filteredMasters.Count * 4,
                DoneCount = records.Count(r => filteredMasters.Any(m => m.Id == r.JokasoMasterId)),
                Items = filteredMasters.Select(m =>
                {
                    var item = ToLedgerRow(m);
                    latestByJokaso.TryGetValue(m.Id, out var latest);
                    item.CleaningInstructedDate = latest != null && IsCleaningRequired(latest) ? latest.InspectionDate.Date : null;
                    item.CleaningCount = item.CleaningInstructedDate.HasValue ? latest!.CleaningCount : 0;
                    item.CleaningFirstDate = item.CleaningInstructedDate.HasValue ? latest!.CleaningFirstDate : null;
                    item.DeviceAlerts = GetDeviceAlerts(latest);
                    item.LatestRemarks = latest?.Remarks;

                    foreach (var mth in TargetMonths)
                    {
                        var rec = records.FirstOrDefault(r => r.JokasoMasterId == m.Id && (r.TargetMonth > 0 ? r.TargetMonth == mth : r.InspectionDate.Month == mth));
                        item.MonthStatuses[mth] = new MonthStatusDto
                        {
                            Month = mth,
                            IsDone = rec != null,
                            RecordId = rec?.Id,
                            InspectionDateText = rec != null ? rec.InspectionDate.ToString("M/d") : "",
                            InspectionDate = rec?.InspectionDate,
                            StatusMark = GetStatusMark(rec)
                        };
                    }

                    return item;
                }).ToList()
            };

            return result;
        }

        private static LedgerRowDto ToLedgerRow(JokasoMaster m) => new()
        {
            Id = m.Id,
            ManagementNo = m.ManagementNo,
            ContractType = m.ContractType,
            Area = m.Area ?? "未設定",
            Address = m.Address ?? "",
            ClientName = m.ClientName,
            Capacity = m.Capacity > 0 ? m.Capacity : null,
            Maker = m.JokasoModelMaster?.Maker ?? m.Maker,
            AssignedInspector = string.IsNullOrWhiteSpace(m.AssignedInspector) ? "山田" : m.AssignedInspector,
            JokasoModelMasterId = m.JokasoModelMasterId,
            LastContractYear = m.LastContractYear,
            CleaningSealDate = m.CleaningSealDate,
            CleaningMemo = m.CleaningMemo
        };

        /// <summary>
        /// 要対応現場サマリー（3セクション構成）。LedgerController.Summary と同一ロジック。
        /// </summary>
        public async Task<LedgerSummaryResult> GetSummaryAsync(int? year, int? month)
        {
            var targetYear = year ?? ToFiscalYear(DateTime.Now);
            var targetMonth = month ?? DateTime.Now.Month;

            var masters = (await _context.JokasoMasters.AsNoTracking().ToListAsync())
                .Where(m => m.LastContractYear == null || m.LastContractYear >= targetYear).ToList();
            var records = await _context.InspectionRecords.AsNoTracking()
                .Where(r => r.TargetYear == targetYear && r.TargetMonth == targetMonth)
                .ToListAsync();

            var recordDict = records
                .GroupBy(r => r.JokasoMasterId)
                .ToDictionary(g => g.Key, g => g.OrderByDescending(r => r.InspectionDate).First());

            var result = new LedgerSummaryResult
            {
                TargetYear = targetYear,
                TargetMonth = targetMonth
            };

            foreach (var master in masters)
            {
                if (!recordDict.TryGetValue(master.Id, out var rec)) continue;

                var item = new SummaryItemDto
                {
                    Id = master.Id,
                    ManagementNo = master.ManagementNo,
                    Area = master.Area ?? "未設定",
                    Address = master.Address ?? "",
                    ClientName = master.ClientName,
                    Capacity = master.Capacity,
                    Maker = master.Maker,
                    Remarks = rec.Remarks ?? ""
                };

                // 1. 清掃依頼・汚泥くみ取り：総合判定「汚泥引き抜き必要」がON
                if (rec.OverallStatus?.Contains("汚泥引き抜き") == true || rec.Remarks?.Contains("汚泥引き抜き") == true) result.CleanItems.Add(item);

                // 3. その他装置修繕・異常対応：総合判定「要修繕・異常有り」がON
                if (rec.OverallStatus?.Contains("要修繕・異常有り") == true || rec.OverallStatus?.Contains("異常有り") == true || rec.Remarks?.Contains("要修繕") == true) result.OtherRepairItems.Add(item);

                // 2. ブロワ修理・交換・補修：総合判定「ブロワ不良」がON（装置点検側の「不良」記録も双方向連動で拾う）
                bool isBlowerFault = rec.OverallStatus?.Contains("ブロワ不良") == true || GetDeviceAlerts(rec).Any(b => b.Text.Contains("ブロワー不良"));
                if (isBlowerFault)
                {
                    var remarksText = rec.Remarks ?? "";
                    var partMatch = BlowerModelInRemarksRegex.Match(remarksText);
                    result.BlowerFaultItems.Add(new BlowerFaultItemDto
                    {
                        Id = master.Id,
                    ManagementNo = master.ManagementNo,
                        Area = master.Area ?? "未設定",
                        Address = master.Address ?? "",
                        ClientName = master.ClientName,
                        Capacity = master.Capacity,
                        BlowerMakerModel = master.CurrentBlowerModel ?? "",
                        BlowerPartNumber = partMatch.Success ? partMatch.Groups[1].Value.Trim() : "",
                        Remarks = remarksText
                    });
                }
            }

            return result;
        }

        /// <summary>
        /// 一括ZIP/PDF出力の対象となる「各現場×月度で最新の点検レコード」一覧（年間 または 指定月）。
        /// LedgerController.DownloadZip の抽出ロジックと同一基準。呼び出し側（MAUI）で PDF 生成・ZIP 化を行う。
        /// </summary>
        public async Task<List<InspectionRecord>> GetLatestRecordsForZipAsync(int year, int? month)
        {
            var query = _context.InspectionRecords.AsNoTracking()
                .Where(r => r.TargetYear == year || (r.TargetYear == 0 && r.InspectionDate.Year == year));

            if (month.HasValue)
            {
                query = query.Where(r => r.TargetMonth > 0 ? r.TargetMonth == month.Value : r.InspectionDate.Month == month.Value);
            }

            var records = await query.Include(r => r.JokasoModelMaster).ToListAsync();

            return records
                .GroupBy(r => new { r.JokasoMasterId, TargetMonth = r.TargetMonth > 0 ? r.TargetMonth : r.InspectionDate.Month })
                .Select(g => g.OrderByDescending(r => r.InspectionDate).ThenByDescending(r => r.Id).First())
                .ToList();
        }

        /// <summary>指定した設置浄化槽マスターを型式込みで取得する（PDF生成用）</summary>
        public Task<JokasoMaster?> GetMasterWithModelAsync(int jokasoId) =>
            _context.JokasoMasters.AsNoTracking().Include(j => j.JokasoModelMaster).FirstOrDefaultAsync(j => j.Id == jokasoId);

        // 所見に書かれた故障（例:「ブロワー停止」「放流ポンプ故障のため交換」）
        private static readonly Regex BlowerFaultRegex = new(@"(ブロワ|ブロア)[^。\n]{0,12}(不良|故障|停止|異音)(?!なし|無し|は無|はな)");
        private static readonly Regex RawPumpFaultRegex = new(@"原水ポンプ[^。\n]{0,12}(不良|故障|停止)(?!なし|無し|は無|はな)");
        private static readonly Regex OutPumpFaultRegex = new(@"放流ポンプ[^。\n]{0,12}(不良|故障|停止)(?!なし|無し|は無|はな)");
        private static readonly Regex CleaningRemarkRegex = new(@"清掃が必要|要清掃|清掃\s*[：:]\s*要");
        // 所見欄の「【ブロワ不良】型番：」以降、改行または次の【】ラベルまでを型番情報として抽出する
        private static readonly Regex BlowerModelInRemarksRegex = new(@"【ブロワ不良】型番[：:]\s*([^\n【]*)");

        /// <summary>
        /// 清掃が必要と記録されているか（第1室・第2室の「清掃：要」、または所見の「清掃が必要です」等）
        /// </summary>
        public static bool IsCleaningRequired(InspectionRecord rec) =>
            rec.An1_Cleaning == "要" || rec.An2_Cleaning == "要"
            || (rec.Remarks != null && CleaningRemarkRegex.IsMatch(rec.Remarks));

        /// <summary>
        /// 清掃状況バッジ。清掃指示後に清掃シール（指示日以降の日付）を確認済みなら「清掃済」、未確認なら「要清掃（指示日）」。
        /// </summary>
        public static LedgerAlertBadgeDto? GetCleaningBadge(DateTime? instructedDate, DateTime? sealDate, int count = 0, DateTime? firstDate = null)
        {
            if (!instructedDate.HasValue) return null;
            if (sealDate.HasValue && sealDate.Value.Date >= instructedDate.Value.Date)
                return new LedgerAlertBadgeDto("✅ 清掃済", "ok", $"{instructedDate:yyyy/M/d} の清掃指示後、清掃シール {sealDate:yyyy/M/d} を確認済み");
            // 再指示（2回目以降）は、回数を添える。報告書には書かず、管理簿だけで見せる
            var times = count >= 2 ? $"・{count}回目" : "";
            var first = count >= 2 && firstDate.HasValue ? $"（初回の指示：{firstDate:yyyy/M/d}）" : "";
            return new LedgerAlertBadgeDto($"⚠️ 要清掃 ({instructedDate:M/d}指示{times})", "warn", $"{instructedDate:yyyy/M/d} の点検で「清掃：要」と記録されています{first}");
        }

        /// <summary>
        /// 装置故障・異常バッジ（ブロワー・原水ポンプ・放流ポンプの「不良」、総合判定の「異常有り」）
        /// </summary>
        public static List<LedgerAlertBadgeDto> GetDeviceAlerts(InspectionRecord? rec)
        {
            var list = new List<LedgerAlertBadgeDto>();
            if (rec == null) return list;

            string remarks = rec.Remarks ?? "";
            string title = $"{rec.InspectionDate:yyyy/M/d} の点検" + (remarks.Length > 0 ? $"：{remarks}" : "");

            if (rec.Blower_Element == "不良" || rec.Blower_Parts == "不良" || rec.Blower_Oil == "不良" || BlowerFaultRegex.IsMatch(remarks))
                list.Add(new LedgerAlertBadgeDto("🚨 ブロワー不良", "danger", title));
            if (rec.Pump_RawStatus == "不良" || RawPumpFaultRegex.IsMatch(remarks))
                list.Add(new LedgerAlertBadgeDto("🚨 原水ポンプ不良", "danger", title));
            if (rec.Pump_OutStatus == "不良" || OutPumpFaultRegex.IsMatch(remarks))
                list.Add(new LedgerAlertBadgeDto("🚨 放流ポンプ不良", "danger", title));

            // 個別の装置が特定できない「異常有り」は汎用バッジ
            if (list.Count == 0 && rec.OverallStatus?.Contains("異常有り") == true)
                list.Add(new LedgerAlertBadgeDto("⚠️ 装置異常", "warn", title));

            return list;
        }

        // マーク自動判定（汚泥引き抜き ＝ 〇 / ブロワー要対応 ＝ △）
        public static string GetStatusMark(InspectionRecord? rec)
        {
            if (rec == null) return "";

            bool isSludge = rec.OverallStatus?.Contains("汚泥引き抜き") == true || rec.Remarks?.Contains("汚泥引き抜き") == true;

            bool isBlower = rec.Blower_Element is "清掃" or "交換"
                         || rec.Blower_Parts is "不良" or "交換"
                         || rec.Blower_Oil == "補給";

            if (isSludge && isBlower) return " 〇△";
            if (isSludge) return " 〇";
            if (isBlower) return " △";
            if (rec.Remarks?.Contains("電OFF") == true || rec.Remarks?.Contains("電源OFF") == true) return " 電OFF";

            return "";
        }
    }
}
