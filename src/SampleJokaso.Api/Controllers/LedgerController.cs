using SampleJokaso.Api.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SampleJokaso.Infrastructure.Data;
using SampleJokaso.Infrastructure.Services;
using SampleJokaso.Core.Entities;
using System;
using System.Linq;
using System.Threading.Tasks;
using System.Collections.Generic;
using System.Security.Claims;
using System.IO;
using System.IO.Compression;
using System.Text.RegularExpressions;

namespace SampleJokaso.Api.Controllers
{
    public class LedgerIndexViewModel
    {
        public int TargetYear { get; set; }
        public string SelectedArea { get; set; } = "すべて";
        /// <summary>契約区分の絞り込み（all / village / villa）</summary>
        public string SelectedContract { get; set; } = "all";
        /// <summary>担当者の絞り込み（空＝すべて／「me」＝自分／担当者名）</summary>
        public string SelectedInspector { get; set; } = "";
        /// <summary>ログイン中の人の表示名（「自分」の絞り込みに使う）</summary>
        public string MyName { get; set; } = "";
        public string SelectedContractLabel => SelectedContract switch { "village" => "村案件", "villa" => "別荘案件", _ => "すべて" };
        public List<string> AreaList { get; set; } = new();
        /// <summary>契約が終わった現場（最後の年度が、表示年度より前）も表示するか</summary>
        public bool ShowEnded { get; set; }
        /// <summary>表示年度で、契約が終わっていて、一覧から外れている現場の数</summary>
        public int EndedCount { get; set; }
        public string DefaultInspector { get; set; } = "山田";
        public List<string> InspectorList { get; set; } = new() { "山田", "鈴木", "高橋", "田中", "伊藤" };
        /// <summary>登録済みの型式マスター（画面上の型式プルダウン用）</summary>
        public List<JokasoModelMaster> ModelList { get; set; } = new();
        public int TotalCount { get; set; }
        public int DoneCount { get; set; }
        public int ProgressPercentage => TotalCount == 0 ? 0 : (int)Math.Round((double)DoneCount / TotalCount * 100);
        public List<LedgerItemViewModel> Items { get; set; } = new();
    }

    public class MonthStatusViewModel
    {
        public int Month { get; set; }
        public bool IsDone { get; set; }
        public int? RecordId { get; set; }
        public string InspectionDateText { get; set; } = "";
        /// <summary>点検日。入力済みの月は、点検日が当日の間だけ再編集できる（以降は確定）</summary>
        public DateTime? InspectionDate { get; set; }
        public string StatusMark { get; set; } = "";
    }

    public class LedgerItemViewModel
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
        public Dictionary<int, MonthStatusViewModel> MonthStatuses { get; set; } = new();

        /// <summary>現場で確認した清掃シールの日付</summary>
        public DateTime? CleaningSealDate { get; set; }
        public string? CleaningMemo { get; set; }
        /// <summary>最新点検で「清掃：要」が記録された点検日（清掃指示日）。該当なしは null</summary>
        public DateTime? CleaningInstructedDate { get; set; }
        /// <summary>清掃指示の回数（1＝初回、2以上＝再指示）と、最初の指示日。</summary>
        public int CleaningCount { get; set; }
        public DateTime? CleaningFirstDate { get; set; }
        /// <summary>最新点検の装置故障・異常バッジ</summary>
        public List<LedgerAlertBadge> DeviceAlerts { get; set; } = new();
        public LedgerAlertBadge? CleaningBadge => LedgerController.GetCleaningBadge(CleaningInstructedDate, CleaningSealDate, CleaningCount, CleaningFirstDate);
    }

    /// <summary>管理簿の行内に表示するステータスバッジ（Level: danger / warn / ok）</summary>
    public record LedgerAlertBadge(string Text, string Level, string Title);

    public class LedgerSummaryViewModel
    {
        public int TargetYear { get; set; }
        public int TargetMonth { get; set; }
        /// <summary>1. 清掃依頼・汚泥くみ取りが必要な現場（総合判定「汚泥引き抜き必要」がON）</summary>
        public List<SummaryItemViewModel> CleanItems { get; set; } = new();
        /// <summary>2. ブロワ修理・交換・補修が必要な現場（総合判定「ブロワ不良」がON）。登録型式と所見記載の型番を並べて確認できる</summary>
        public List<BlowerFaultItemViewModel> BlowerFaultItems { get; set; } = new();
        /// <summary>3. その他装置修繕・異常対応が必要な現場（総合判定「要修繕・異常有り」がON。ポンプ不良・電源OFF・構造物破損等）</summary>
        public List<SummaryItemViewModel> OtherRepairItems { get; set; } = new();
        /// <summary>今回（その月度）の点検の件数：点検した現場の数・対象の現場の数・人槽区分ごと</summary>
        public int InspectedCount { get; set; }
        public int TargetCount { get; set; }
        public List<TierCountViewModel> TierCounts { get; set; } = new();
    }

    public class TierCountViewModel
    {
        public string Tier { get; set; } = "";
        public int Inspected { get; set; }
        public int Total { get; set; }
    }

    public class SummaryItemViewModel
    {
        public int Id { get; set; }
        /// <summary>人が使う番号（村 1〜213／別荘 10001〜）。一覧・報告書には、内部のIdではなく、こちらを出す</summary>
        public int ManagementNo { get; set; }
        public string Area { get; set; } = "";
        public string Address { get; set; } = "";
        public string ClientName { get; set; } = "";
        public int? Capacity { get; set; }
        public string Maker { get; set; } = "";
        public string Remarks { get; set; } = "";
    }

    public class BlowerFaultItemViewModel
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
        /// <summary>ブロワー故障の案件の、いまの状況（診断待ち・部品待ち…）。案件がなければ空</summary>
        public string CaseStage { get; set; } = "";
    }

    public class LedgerController : Controller
    {
        private readonly JokasoDbContext _context;
        private readonly InspectionReportPdfService _pdfService;
        private readonly JokasoAssignmentService _assignmentService;
        private readonly JokasoCustomerService _customerService;

        public LedgerController(JokasoDbContext context, InspectionReportPdfService pdfService, JokasoAssignmentService assignmentService, JokasoCustomerService customerService)
        {
            _context = context;
            _pdfService = pdfService;
            _assignmentService = assignmentService;
            _customerService = customerService;
        }

        public async Task<IActionResult> Index(int? year, string? area, string? contract, bool showEnded = false, string? inspector = null)
        {
            // 1〜5月は前年度扱いにする年度判定
            var targetYear = year ?? (DateTime.Now.Month < 6 ? DateTime.Now.Year - 1 : DateTime.Now.Year);
            var selectedArea = area ?? "すべて";
            var selectedContract = contract is "village" or "villa" ? contract : "all";

            var allMasters = await _context.JokasoMasters
                .Include(m => m.JokasoModelMaster)
                .OrderBy(m => m.Id)
                .ToListAsync();
            // 契約が終わった現場（最後の年度が、表示年度より前）は、一覧・進捗から外す（点検記録は、残る）
            bool InContract(JokasoMaster m) => m.LastContractYear == null || m.LastContractYear >= targetYear;
            var endedCount = allMasters.Count(m => !InContract(m));
            var inScope = showEnded ? allMasters : allMasters.Where(InContract).ToList();
            var areaList = new List<string> { "すべて" };
            areaList.AddRange(inScope.Select(m => m.Area ?? "未設定").Distinct());

            var queryMasters = inScope.AsEnumerable();
            if (selectedArea != "すべて")
            {
                queryMasters = queryMasters.Where(m => m.Area == selectedArea);
            }
            if (selectedContract != "all")
            {
                var contractType = selectedContract == "villa" ? ContractType.VillaProject : ContractType.VillageProject;
                queryMasters = queryMasters.Where(m => m.ContractType == contractType);
            }
            // 担当者の絞り込み：自分の担当だけ／ほかの人の担当だけ（管理簿の「担当」列で分ける）
            var myName = User.FindFirstValue(ClaimTypes.Name) ?? "";
            var selectedInspector = (inspector ?? "").Trim();
            if (selectedInspector == "me") queryMasters = queryMasters.Where(m => m.AssignedInspector == myName);
            else if (selectedInspector.Length > 0) queryMasters = queryMasters.Where(m => m.AssignedInspector == selectedInspector);
            var filteredMasters = queryMasters.ToList();

            var records = await _context.InspectionRecords
                .Where(r => r.TargetYear == targetYear || (r.TargetYear == 0 && r.InspectionDate.Year == targetYear))
                .ToListAsync();

            // 6月始まり順（6, 9, 12, 3）
            var targetMonths = new[] { 6, 9, 12, 3 };

            // 清掃要・装置故障の判定用：現場ごとの最新点検（表示年度に関係なく全期間で最新のもの）
            var filteredIds = filteredMasters.Select(m => m.Id).ToList();
            var latestByJokaso = (await _context.InspectionRecords.AsNoTracking()
                    .Where(r => filteredIds.Contains(r.JokasoMasterId))
                    .Select(r => new InspectionRecord
                    {
                        Id = r.Id,
                        JokasoMasterId = r.JokasoMasterId,
                        InspectionDate = r.InspectionDate,
                        An1_Cleaning = r.An1_Cleaning,
                        An2_Cleaning = r.An2_Cleaning,
                        Blower_Element = r.Blower_Element,
                        Blower_Parts = r.Blower_Parts,
                        Blower_Oil = r.Blower_Oil,
                        Pump_RawStatus = r.Pump_RawStatus,
                        Pump_OutStatus = r.Pump_OutStatus,
                        OverallStatus = r.OverallStatus,
                        Remarks = r.Remarks
                    })
                    .ToListAsync())
                .GroupBy(r => r.JokasoMasterId)
                .ToDictionary(g => g.Key, g => g.OrderByDescending(r => r.InspectionDate).ThenByDescending(r => r.Id).First());

            // 登録済み型式マスター（「＋ 新規型式を追加」で増える）。論理削除済み・旧版の履歴行は除外
            var modelList = await _context.JokasoModelMasters
                .Where(m => !m.IsDeleted && m.SupersededById == null)
                .OrderBy(m => m.Maker).ThenBy(m => m.ModelName)
                .ToListAsync();

            var inspectorNames = await _context.AppUsers.AsNoTracking()
                .Where(u => u.IsActive).OrderBy(u => u.Id).Select(u => u.DisplayName).Distinct().ToListAsync();
            var viewModel = new LedgerIndexViewModel
            {
                InspectorList = inspectorNames.Count > 0 ? inspectorNames : new List<string> { "山田" },
                TargetYear = targetYear,
                ShowEnded = showEnded,
                EndedCount = endedCount,
                SelectedArea = selectedArea,
                SelectedContract = selectedContract,
                SelectedInspector = selectedInspector,
                MyName = myName,
                AreaList = areaList,
                ModelList = modelList,
                TotalCount = filteredMasters.Count * 4,
                DoneCount = records.Count(r => filteredMasters.Any(m => m.Id == r.JokasoMasterId)),
                Items = filteredMasters.Select(m =>
                {
                    var item = ToLedgerItem(m);
                    latestByJokaso.TryGetValue(m.Id, out var latest);
                    item.CleaningInstructedDate = latest != null && IsCleaningRequired(latest) ? latest.InspectionDate.Date : null;
                    item.CleaningCount = item.CleaningInstructedDate.HasValue ? latest!.CleaningCount : 0;
                    item.CleaningFirstDate = item.CleaningInstructedDate.HasValue ? latest!.CleaningFirstDate : null;
                    item.DeviceAlerts = GetDeviceAlerts(latest);

                    foreach (var mth in targetMonths)
                    {
                        var rec = records.FirstOrDefault(r => r.JokasoMasterId == m.Id && (r.TargetMonth > 0 ? r.TargetMonth == mth : r.InspectionDate.Month == mth));
                        item.MonthStatuses[mth] = new MonthStatusViewModel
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

            // 元請けへの「ブロワー修理のお知らせ」（ダッシュボードの下に、2〜3行分のスクロール枠で出す）
            if (User.IsInRole("Viewer"))   // 元請けのアカウントだけ（下請けには、出さない）
                ViewBag.Notices = BlowerNoticeHelper.Build(await _context.BlowerCases.AsNoTracking().Include(c => c.JokasoMaster).ToListAsync());
            return View(viewModel);
        }

        private static LedgerItemViewModel ToLedgerItem(JokasoMaster m) => new()
        {
            Id = m.Id,
            ManagementNo = m.ManagementNo,
            ContractType = m.ContractType,
            Area = m.Area ?? "未設定",
            Address = m.Address ?? "",
            ClientName = m.ClientName,
            // 人槽は顧客データの値、メーカーは型式が割り当て済みなら型式のメーカーを表示する
            Capacity = m.Capacity > 0 ? m.Capacity : null,
            Maker = m.JokasoModelMaster?.Maker ?? m.Maker,
            AssignedInspector = string.IsNullOrWhiteSpace(m.AssignedInspector) ? "山田" : m.AssignedInspector,
            JokasoModelMasterId = m.JokasoModelMasterId,
            LastContractYear = m.LastContractYear,
            CleaningSealDate = m.CleaningSealDate,
            CleaningMemo = m.CleaningMemo
        };

        /// <summary>
        /// 担当・型式の割り当て（行の即時保存／選択行への一括適用 共通）。
        /// 更新処理は JokasoAssignmentService に集約（Excel インポートからも再利用）。
        /// </summary>
        [HttpPost("/Ledger/Assign")]
        public async Task<IActionResult> Assign([FromBody] JokasoAssignRequest req)
        {
            if (req == null) return BadRequest("リクエストが不正です。");

            var result = await _assignmentService.AssignAsync(req.Ids, new JokasoAssignment
            {
                Inspector = req.Inspector,
                JokasoModelMasterId = req.JokasoModelMasterId,
                ClearModel = req.ClearModel
            });

            if (!result.Success) return BadRequest(string.Join("\n", result.Errors));

            return Ok(new
            {
                changedCount = result.ChangedCount,
                notFoundIds = result.NotFoundIds,
                items = result.Masters.Select(m =>
                {
                    var item = ToLedgerItem(m);
                    return new
                    {
                        id = item.Id,
                        clientName = item.ClientName,
                        inspector = item.AssignedInspector,
                        jokasoModelMasterId = item.JokasoModelMasterId,
                        modelDisplayName = m.JokasoModelMaster?.ShortName,
                        maker = item.Maker,
                        capacity = item.Capacity
                    };
                })
            });
        }

        /// <summary>
        /// 顧客の基本情報（編集モーダルの初期表示用）
        /// </summary>
        [HttpGet("/Ledger/Customer/{id}")]
        public async Task<IActionResult> Customer(int id)
        {
            var m = await _context.JokasoMasters.Include(j => j.JokasoModelMaster).AsNoTracking().FirstOrDefaultAsync(j => j.Id == id);
            if (m == null) return NotFound("顧客が見つかりません（削除された可能性があります）。");

            return Ok(new
            {
                id = m.Id,
                managementNo = m.ManagementNo,
                area = m.Area,
                address = m.Address,
                clientName = m.ClientName,
                contractType = (int)m.ContractType,
                maker = m.JokasoModelMaster?.Maker ?? m.Maker,
                capacity = m.Capacity > 0 ? m.Capacity : (int?)null,
                processingVolume = m.ProcessingVolume is decimal v ? JokasoModelMaster.FormatProcessingVolume(v) : null,
                inspector = string.IsNullOrWhiteSpace(m.AssignedInspector) ? JokasoCustomerService.DefaultInspector : m.AssignedInspector,
                jokasoModelMasterId = m.JokasoModelMasterId,
                cleaningSealDate = m.CleaningSealDate?.ToString("yyyy-MM-dd"),
                cleaningMemo = m.CleaningMemo,
                lastContractYear = m.LastContractYear,
                recordCount = await _context.InspectionRecords.CountAsync(r => r.JokasoMasterId == id)
            });
        }

        /// <summary>
        /// 清掃シールの日付・清掃メモの保存（管理簿の行内入力）。点検記録・報告書は変更しない。
        /// 保存後の清掃状況バッジ（清掃シールが指示日以降なら清掃済）を返す。
        /// </summary>
        [HttpPost("/Ledger/UpdateCleaning")]
        public async Task<IActionResult> UpdateCleaning([FromBody] CleaningUpdateRequest? req)
        {
            if (req == null) return BadRequest("日付の形式が正しくありません。");

            var result = await _customerService.UpdateCleaningAsync(req.Id, req.CleaningSealDate, req.CleaningMemo);
            if (!result.Success) return BadRequest(string.Join("\n", result.Errors));

            var m = result.Master!;
            var latest = await _context.InspectionRecords.AsNoTracking()
                .Where(r => r.JokasoMasterId == m.Id)
                .OrderByDescending(r => r.InspectionDate).ThenByDescending(r => r.Id)
                .FirstOrDefaultAsync();
            DateTime? instructed = latest != null && IsCleaningRequired(latest) ? latest.InspectionDate.Date : null;

            return Ok(new
            {
                id = m.Id,
                clientName = m.ClientName,
                cleaningSealDate = m.CleaningSealDate?.ToString("yyyy-MM-dd"),
                cleaningMemo = m.CleaningMemo,
                cleaningBadge = GetCleaningBadge(instructed, m.CleaningSealDate, instructed.HasValue ? latest!.CleaningCount : 0, instructed.HasValue ? latest!.CleaningFirstDate : null)
            });
        }

        /// <summary>
        /// 顧客の新規追加・基本情報の編集（Id 指定時は編集）。入力エラー時は 400 で理由を改行区切りで返す。
        /// 作成済みの点検記録は変更しない（型式を変更した場合も、過去の記録は変更前の型式で固定される）。
        /// </summary>
        [HttpPost("/Ledger/SaveCustomer")]
        public async Task<IActionResult> SaveCustomer([FromBody] JokasoCustomerInput? input)
        {
            if (input == null) return BadRequest("入力内容を読み取れませんでした。数値項目（管理ナンバー・人槽）に数字以外が入っていないかご確認ください。");

            // 変更履歴用：保存の前の値
            var prev = input.Id.HasValue
                ? await _context.JokasoMasters.AsNoTracking().Where(j => j.Id == input.Id.Value)
                    .Select(j => new { j.ManagementNo, j.ClientName, j.Area, j.Address, j.Capacity, j.Maker, j.LastContractYear }).FirstOrDefaultAsync()
                : null;

            JokasoCustomerResult result;
            try
            {
                result = await _customerService.SaveAsync(input);
            }
            catch (DbUpdateException ex)
            {
                return BadRequest($"保存エラー詳細: {ex.InnerException?.Message ?? ex.Message}");
            }
            if (!result.Success) return BadRequest(string.Join("\n", result.Errors));

            var m = result.Master!;
            {
                var who = User.FindFirstValue(ClaimTypes.Name);
                var target = $"{m.Address} {m.ClientName}";
                if (result.IsNew)
                {
                    SampleJokaso.Infrastructure.Services.AuditHelper.Add(_context, who, "顧客の追加", target, $"管理No.{m.ManagementNo}・{m.Area}");
                }
                else if (prev != null)
                {
                    if (prev.LastContractYear != m.LastContractYear)
                    {
                        if (m.LastContractYear.HasValue)
                            SampleJokaso.Infrastructure.Services.AuditHelper.Add(_context, who, "契約終了", target, $"令和{m.LastContractYear.Value - 2018}年度で終了（次の年度から、一覧に出ません）");
                        else
                            SampleJokaso.Infrastructure.Services.AuditHelper.Add(_context, who, "契約の継続（終了の取り消し）", target, $"以前の設定：令和{prev.LastContractYear!.Value - 2018}年度で終了");
                    }
                    var changes = new List<string>();
                    if (prev.ManagementNo != m.ManagementNo) changes.Add($"管理No. {prev.ManagementNo}→{m.ManagementNo}");
                    if (prev.ClientName != m.ClientName) changes.Add($"名前 {prev.ClientName}→{m.ClientName}");
                    if (prev.Area != m.Area) changes.Add($"地区 {prev.Area}→{m.Area}");
                    if (prev.Address != m.Address) changes.Add($"番地 {prev.Address}→{m.Address}");
                    if (prev.Capacity != m.Capacity) changes.Add($"人槽 {prev.Capacity}→{m.Capacity}");
                    if (prev.Maker != m.Maker) changes.Add($"メーカー {prev.Maker}→{m.Maker}");
                    if (changes.Count > 0)
                        SampleJokaso.Infrastructure.Services.AuditHelper.Add(_context, who, "顧客の編集", target, string.Join("\n", changes));
                }
                await _context.SaveChangesAsync();
            }
            return Ok(new
            {
                id = m.Id,
                isNew = result.IsNew,
                clientName = m.ClientName,
                modelAutoAssigned = result.ModelAutoAssigned,
                modelDisplayName = m.JokasoModelMaster?.ShortName,
                jokasoName = JokasoModelMaster.BuildJokasoName(m.JokasoModelMaster?.Maker ?? m.Maker, m.JokasoModelMaster?.ModelName ?? m.ModelName, m.Capacity, m.EffectiveProcessingVolume)
            });
        }

        /// <summary>要対応現場サマリーの中身（画面と、月度まるごとDLのPDFで、同じものを使う）</summary>
        public static async Task<LedgerSummaryViewModel> BuildSummaryModelAsync(JokasoDbContext db, int targetYear, int targetMonth)
        {
            var masters = (await db.JokasoMasters.ToListAsync())
                .Where(m => m.LastContractYear == null || m.LastContractYear >= targetYear).ToList();
            var records = await db.InspectionRecords
                .Where(r => r.TargetYear == targetYear && r.TargetMonth == targetMonth)
                .ToListAsync();

            var recordDict = records
                .GroupBy(r => r.JokasoMasterId)
                .ToDictionary(g => g.Key, g => g.OrderByDescending(r => r.InspectionDate).First());

            // ブロワー故障の案件（現場ごとに、対応中を優先して、新しいものを1件）。サマリーの「いまの状況」欄に使う
            var caseStages = (await db.BlowerCases.AsNoTracking().Include(c => c.JokasoMaster).Where(c => !c.IsCancelled).ToListAsync())
                .GroupBy(c => c.JokasoMasterId)
                .ToDictionary(g => g.Key, g => g.OrderByDescending(c => c.IsOpen).ThenByDescending(c => c.ReportedDate).ThenByDescending(c => c.Id).First().Stage);

            var viewModel = new LedgerSummaryViewModel
            {
                TargetYear = targetYear,
                TargetMonth = targetMonth
            };

            // 今回の点検の件数（人槽区分ごと）
            viewModel.TargetCount = masters.Count;
            viewModel.InspectedCount = masters.Count(m => recordDict.ContainsKey(m.Id));
            foreach (var g in masters.GroupBy(m => BillingSummaryService.TierOf(m.Capacity)).OrderBy(g => Array.IndexOf(BillingSummaryService.Tiers, g.Key)))
                viewModel.TierCounts.Add(new TierCountViewModel { Tier = g.Key, Inspected = g.Count(m => recordDict.ContainsKey(m.Id)), Total = g.Count() });

            foreach (var master in masters)
            {
                if (recordDict.TryGetValue(master.Id, out var rec))
                {
                    var item = new SummaryItemViewModel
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
                    if (rec.OverallStatus?.Contains("汚泥引き抜き") == true || rec.Remarks?.Contains("汚泥引き抜き") == true) viewModel.CleanItems.Add(item);

                    // 3. その他装置修繕・異常対応：総合判定「要修繕・異常有り」がON（ポンプ不良・電源OFF・構造物破損等はこのフラグに集約される）
                    if (rec.OverallStatus?.Contains("要修繕・異常有り") == true || rec.OverallStatus?.Contains("異常有り") == true || rec.Remarks?.Contains("要修繕") == true) viewModel.OtherRepairItems.Add(item);

                    // 2. ブロワ修理・交換・補修：総合判定「ブロワ不良」がON（装置点検側の「不良」記録も双方向連動で拾う）
                    bool isBlowerFault = rec.OverallStatus?.Contains("ブロワ不良") == true || GetDeviceAlerts(rec).Any(b => b.Text.Contains("ブロワー不良"));
                    if (isBlowerFault)
                    {
                        var remarksText = rec.Remarks ?? "";
                        var partMatch = BlowerModelInRemarksRegex.Match(remarksText);
                        viewModel.BlowerFaultItems.Add(new BlowerFaultItemViewModel
                        {
                            Id = master.Id,
                        ManagementNo = master.ManagementNo,
                            Area = master.Area ?? "未設定",
                            Address = master.Address ?? "",
                            ClientName = master.ClientName,
                            Capacity = master.Capacity,
                            BlowerMakerModel = master.CurrentBlowerModel ?? "",
                            BlowerPartNumber = partMatch.Success ? partMatch.Groups[1].Value.Trim() : "",
                            Remarks = remarksText,
                            CaseStage = caseStages.TryGetValue(master.Id, out var stage) ? stage : ""
                        });
                    }
                }
            }

            return viewModel;
        }

        [HttpGet]
        public async Task<IActionResult> Summary(int? year, int? month)
        {
            var targetYear = year ?? (DateTime.Now.Month < 6 ? DateTime.Now.Year - 1 : DateTime.Now.Year);
            // 点検は、6・9・12・3月度。月を指定しないときは、直近の点検月度（今が10月なら、9月度）を出す
            var nowM = DateTime.Now.Month;
            var targetMonth = month ?? (nowM >= 6 && nowM <= 8 ? 6 : nowM >= 9 && nowM <= 11 ? 9 : nowM == 12 || nowM <= 2 ? 12 : 3);

            var viewModel = await BuildSummaryModelAsync(_context, targetYear, targetMonth);
            return View(viewModel);
        }

        /// <summary>
        /// 点検報告書PDFの一括ZIPダウンロード（年間 または 指定月）
        /// </summary>
        /// <summary>
        /// 担当の突き合わせ表（PDF）：担当者ごとに、受け持ちの家を、管理ナンバーの順に並べる。現場で、紙のリストと見比べて、「確認」の欄に印を付ける用。
        /// inspector：空＝全員（担当者ごとに、ページを分ける）／"me"＝自分／それ以外＝その担当者。
        /// </summary>
        [HttpGet("/Ledger/CheckList")]
        public async Task<IActionResult> CheckList(int? year, string? inspector)
        {
            var targetYear = year ?? (DateTime.Now.Month < 6 ? DateTime.Now.Year - 1 : DateTime.Now.Year);
            var masters = await _context.JokasoMasters.AsNoTracking().Include(m => m.JokasoModelMaster).ToListAsync();
            // 契約が終わった現場（最後の年度が、表示年度より前）は、出さない（管理簿と同じ）
            var inScope = masters.Where(m => m.LastContractYear == null || m.LastContractYear >= targetYear);
            var sel = (inspector ?? "").Trim();
            if (sel == "me") sel = User.FindFirstValue(ClaimTypes.Name) ?? "";
            if (sel.Length > 0) inScope = inScope.Where(m => m.AssignedInspector == sel);
            var rows = inScope.Select(m => new LedgerListExportService.CheckRow(
                m.AssignedInspector ?? "",
                m.ManagementNo,
                m.ContractType == ContractType.VillaProject ? "別荘" : "村",
                m.Area ?? "", m.Address ?? "", m.ClientName ?? "",
                m.Capacity > 0 ? m.Capacity.ToString() : "",
                m.Maker ?? "",
                m.JokasoModelMaster?.DisplayName ?? "")).ToList();
            // 担当者の並び順は、管理簿の担当者の選択肢と同じ（アカウントの登録順）
            var order = await _context.AppUsers.AsNoTracking()
                .Where(u => u.IsActive).OrderBy(u => u.Id).Select(u => u.DisplayName).Distinct().ToListAsync();
            return File(LedgerListExportService.BuildCheckPdf(targetYear, rows, order), "application/pdf");
        }

        /// <summary>管理簿の一覧（紙のリスト用紙の電子版）を、Excel または PDF でダウンロードする。</summary>
        [HttpGet("/Ledger/ExportList")]
        public async Task<IActionResult> ExportList(int? year, string? format, bool print = false)
        {
            var targetYear = year ?? (DateTime.Now.Month < 6 ? DateTime.Now.Year - 1 : DateTime.Now.Year);
            // 画面の絞り込み（地区・契約区分）に関係なく、その年度の全件を出す
            var data = await new SampleJokaso.Infrastructure.Services.Maui.LedgerQueryService(_context).GetIndexAsync(targetYear, null, null);
            var rows = LedgerListExportService.BuildRows(data);
            var name = $"R{targetYear - 2018}_管理表_{DateTime.Now:yyyyMMdd}";
            if (string.Equals(format, "pdf", StringComparison.OrdinalIgnoreCase))
            {
                // 印刷用：ブロワー修理にかかわるところ（装置状態の列・△の印）を外した一覧。画面で開く（印刷は、開いた画面から）
                if (print) return File(LedgerListExportService.BuildPdf(targetYear, rows, includeDevice: false), "application/pdf");
                return File(LedgerListExportService.BuildPdf(targetYear, rows), "application/pdf", name + ".pdf");
            }
            return File(LedgerListExportService.BuildExcel(targetYear, rows),
                "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", name + ".xlsx");
        }

        /// <summary>月度のまるごとダウンロード（元請け向け）。バックアップのまるごとと同じ形で、その月度の分（点検リスト・ブロワー不良・清掃一覧・報告書・ブロワー写真）</summary>
        [HttpGet("/Ledger/MonthBundle")]
        public async Task<IActionResult> MonthBundle(int? year, int? month)
        {
            var nowM = DateTime.Now.Month;
            var targetYear = year ?? (nowM < 6 ? DateTime.Now.Year - 1 : DateTime.Now.Year);
            var m = month ?? (nowM >= 6 && nowM <= 8 ? 6 : nowM >= 9 && nowM <= 11 ? 9 : nowM == 12 || nowM <= 2 ? 12 : 3);
            var bundle = HttpContext.RequestServices.GetRequiredService<BackupBundleService>();
            var (bytes, name) = await bundle.BuildMonthAsync(targetYear, m);
            return File(bytes, "application/zip", name);
        }

        [HttpGet("/Ledger/DownloadZip")]
        public async Task<IActionResult> DownloadZip(int? year, int? month)
        {
            var targetYear = year ?? (DateTime.Now.Month < 6 ? DateTime.Now.Year - 1 : DateTime.Now.Year);

            // 月指定がある場合はその月のみ、ない場合は年間(全月)を対象にするクエリ
            var query = _context.InspectionRecords
                .Where(r => r.TargetYear == targetYear || (r.TargetYear == 0 && r.InspectionDate.Year == targetYear));

            if (month.HasValue)
            {
                query = query.Where(r => r.TargetMonth > 0 ? r.TargetMonth == month.Value : r.InspectionDate.Month == month.Value);
            }

            // 記録作成時点の型式（版）を読み込み、過去の報告書は作成時の内容で出力する
            var records = await query.Include(r => r.JokasoModelMaster).ToListAsync();

            if (!records.Any())
            {
                var msg = month.HasValue ? $"{month.Value}月度の点検完了データが存在しません。" : $"{targetYear}年度の点検完了データが存在しません。";
                return BadRequest(msg);
            }

            // 最新の点検レコードのみを抽出
            var latestRecords = records
                .GroupBy(r => new { r.JokasoMasterId, TargetMonth = r.TargetMonth > 0 ? r.TargetMonth : r.InspectionDate.Month })
                .Select(g => g.OrderByDescending(r => r.InspectionDate).ThenByDescending(r => r.Id).First())
                .ToList();

            using var memoryStream = new MemoryStream();
            using (var archive = new ZipArchive(memoryStream, ZipArchiveMode.Create, true))
            {
                foreach (var record in latestRecords)
                {
                    var master = await _context.JokasoMasters
                        .Include(j => j.JokasoModelMaster)
                        .FirstOrDefaultAsync(j => j.Id == record.JokasoMasterId);
                    if (master == null) continue;

                    var pdfBytes = _pdfService.GenerateReportPdf(record, master);
                    int recMonth = record.TargetMonth > 0 ? record.TargetMonth : record.InspectionDate.Month;
                    var entryName = $"{record.JokasoMasterId:D3}_{master.ClientName}_{recMonth}月度_{record.InspectionDate:yyyyMMdd}.pdf";

                    var zipEntry = archive.CreateEntry(entryName, CompressionLevel.Fastest);
                    using var entryStream = zipEntry.Open();
                    await entryStream.WriteAsync(pdfBytes, 0, pdfBytes.Length);
                }
            }

            memoryStream.Position = 0;
            string zipFileName = month.HasValue 
                ? $"維持管理報告書_R{targetYear - 2018}_{month.Value}月度一括.zip" 
                : $"維持管理報告書_R{targetYear - 2018}_年間一括.zip";

            return File(memoryStream.ToArray(), "application/zip", zipFileName);
        }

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
        public static LedgerAlertBadge? GetCleaningBadge(DateTime? instructedDate, DateTime? sealDate, int count = 0, DateTime? firstDate = null)
        {
            if (!instructedDate.HasValue) return null;
            if (sealDate.HasValue && sealDate.Value.Date >= instructedDate.Value.Date)
                return new LedgerAlertBadge("✅ 清掃済", "ok", $"{instructedDate:yyyy/M/d} の清掃指示後、清掃シール {sealDate:yyyy/M/d} を確認済み");
            // 再指示（2回目以降）は、回数を添える。報告書には書かず、管理簿だけで見せる
            var times = count >= 2 ? $"・{count}回目" : "";
            var first = count >= 2 && firstDate.HasValue ? $"（初回の指示：{firstDate:yyyy/M/d}）" : "";
            return new LedgerAlertBadge($"⚠️ 要清掃 ({instructedDate:M/d}指示{times})", "warn", $"{instructedDate:yyyy/M/d} の点検で「清掃：要」と記録されています{first}");
        }

        /// <summary>
        /// 装置故障・異常バッジ（ブロワー・原水ポンプ・放流ポンプの「不良」、総合判定の「異常有り」）
        /// </summary>
        public static List<LedgerAlertBadge> GetDeviceAlerts(InspectionRecord? rec)
        {
            var list = new List<LedgerAlertBadge>();
            if (rec == null) return list;

            string remarks = rec.Remarks ?? "";
            string title = $"{rec.InspectionDate:yyyy/M/d} の点検" + (remarks.Length > 0 ? $"：{remarks}" : "");

            if (rec.Blower_Element == "不良" || rec.Blower_Parts == "不良" || rec.Blower_Oil == "不良" || BlowerFaultRegex.IsMatch(remarks))
                list.Add(new LedgerAlertBadge("🚨 ブロワー不良", "danger", title));
            if (rec.Pump_RawStatus == "不良" || RawPumpFaultRegex.IsMatch(remarks))
                list.Add(new LedgerAlertBadge("🚨 原水ポンプ不良", "danger", title));
            if (rec.Pump_OutStatus == "不良" || OutPumpFaultRegex.IsMatch(remarks))
                list.Add(new LedgerAlertBadge("🚨 放流ポンプ不良", "danger", title));

            // 個別の装置が特定できない「異常有り」は汎用バッジ
            if (list.Count == 0 && rec.OverallStatus?.Contains("異常有り") == true)
                list.Add(new LedgerAlertBadge("⚠️ 装置異常", "warn", title));

            return list;
        }

        // マーク自動判定（汚泥引き抜き ＝ 〇 / ブロワー要対応 ＝ △）
        private static string GetStatusMark(InspectionRecord? rec)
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

    public class CleaningUpdateRequest
    {
        public int Id { get; set; }
        /// <summary>清掃シールの日付（null で未確認に戻す）</summary>
        public DateTime? CleaningSealDate { get; set; }
        public string? CleaningMemo { get; set; }
    }

    public class JokasoAssignRequest
    {
        public List<int> Ids { get; set; } = new();
        /// <summary>担当者名（null・空は変更しない）</summary>
        public string? Inspector { get; set; }
        /// <summary>型式Id（null は変更しない）</summary>
        public int? JokasoModelMasterId { get; set; }
        /// <summary>true で型式を未設定に戻す</summary>
        public bool ClearModel { get; set; }
    }
}