using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using SampleJokaso.Core.Entities;
using SampleJokaso.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace SampleJokaso.Infrastructure.Services
{
    /// <summary>
    /// 顧客（設置浄化槽）の基本情報の入力値。管理簿画面の「新規顧客追加」「編集」モーダルから送信される。
    /// </summary>
    public class JokasoCustomerInput
    {
        /// <summary>編集時のみ指定。null なら新規追加</summary>
        public int? Id { get; set; }
        public int? ManagementNo { get; set; }
        public string? Area { get; set; }
        public string? Address { get; set; }
        public string? ClientName { get; set; }
        /// <summary>契約区分（1: 村 / 2: 別荘）。未指定は村</summary>
        public ContractType? ContractType { get; set; }
        public string? Maker { get; set; }
        public int? Capacity { get; set; }
        /// <summary>処理能力（m³/日）の個別設定。文字列で受けて全角数字・単位付きも許容する。空欄 = 標準値（人槽 × 0.2）</summary>
        public string? ProcessingVolume { get; set; }
        public string? Inspector { get; set; }
        /// <summary>型式Id。null は未設定（新規追加時はメーカーから自動割り当てを試みる）</summary>
        public int? JokasoModelMasterId { get; set; }
        /// <summary>清掃シールの日付（現場で確認した日付）。null は未確認</summary>
        public DateTime? CleaningSealDate { get; set; }
        /// <summary>清掃メモ（任意）</summary>
        public string? CleaningMemo { get; set; }
        /// <summary>true のときだけ、契約の最後の年度（LastContractYear）を更新する（Excel取込など、指定しない経路では、変えない）</summary>
        public bool SetContractEnd { get; set; }
        /// <summary>契約の最後の年度（6月始まりの年度）。null は継続中</summary>
        public int? LastContractYear { get; set; }
    }

    public class JokasoCustomerResult
    {
        public bool Success => Errors.Count == 0;
        public List<string> Errors { get; } = new();
        public JokasoMaster? Master { get; set; }
        public bool IsNew { get; set; }
        /// <summary>メーカーから型式を自動割り当てした場合 true</summary>
        public bool ModelAutoAssigned { get; set; }
    }

    /// <summary>
    /// 顧客（設置浄化槽 JokasoMaster）の基本情報の登録・更新と入力チェック。
    /// 画面の新規追加・編集と Excel 一括インポートで共通の入力ルールを使う。
    ///
    /// 過去データの保護：
    ///   型式の変更は JokasoAssignmentService 経由で行い、作成済みの点検記録（InspectionRecord）は変更前の型式で固定する。
    ///   点検記録そのものはここでは一切更新しない。
    /// </summary>
    public class JokasoCustomerService
    {
        public const int ClientNameMaxLength = 100;
        public const int AreaMaxLength = 50;
        public const int AddressMaxLength = 200;
        public const int MakerMaxLength = 50;
        public const int ManagementNoMax = 999999;
        public const int CapacityMax = 999;
        public const string DefaultInspector = "山田";
        public const int CleaningMemoMaxLength = 200;

        private readonly JokasoDbContext _context;
        private readonly JokasoAssignmentService _assignmentService;

        public JokasoCustomerService(JokasoDbContext context, JokasoAssignmentService assignmentService)
        {
            _context = context;
            _assignmentService = assignmentService;
        }

        /// <summary>
        /// 顧客を新規登録または更新して保存する。入力エラー時は保存せず Errors に理由を入れて返す。
        /// </summary>
        public async Task<JokasoCustomerResult> SaveAsync(JokasoCustomerInput input)
        {
            var result = new JokasoCustomerResult();
            if (input == null) { result.Errors.Add("入力内容が不正です。"); return result; }

            JokasoMaster? master = null;
            if (input.Id.HasValue)
            {
                master = await _context.JokasoMasters
                    .Include(j => j.JokasoModelMaster)
                    .FirstOrDefaultAsync(j => j.Id == input.Id.Value);
                if (master == null) { result.Errors.Add("編集対象の顧客が見つかりません（削除された可能性があります）。"); return result; }
            }
            result.IsNew = master == null;

            var clientName = NormalizeText(input.ClientName);
            var area = NormalizeText(input.Area);
            var address = NormalizeText(input.Address);
            var maker = NormalizeText(input.Maker);
            var inspector = NormalizeText(input.Inspector);
            int managementNo = input.ManagementNo ?? 0;

            // 既存の未採番（管理ナンバー 0）の顧客は、未採番のままでも他項目を修正できるようにする
            bool allowUnnumbered = master != null && master.ManagementNo == 0;
            if (managementNo <= 0 && !allowUnnumbered) result.Errors.Add("管理ナンバーを 1 以上の数字で入力してください。");
            if (managementNo < 0 || managementNo > ManagementNoMax) result.Errors.Add($"管理ナンバーは 1〜{ManagementNoMax} の範囲で入力してください。");
            ValidateCommon(result.Errors, clientName, area, address, maker, input.Capacity);
            if (input.ContractType.HasValue && !Enum.IsDefined(typeof(ContractType), input.ContractType.Value))
                result.Errors.Add("契約区分は「村」または「別荘」を選択してください。");
            if (inspector.Length > JokasoAssignmentService.InspectorMaxLength)
                result.Errors.Add($"担当者名は{JokasoAssignmentService.InspectorMaxLength}文字以内で入力してください。");
            var cleaningMemo = NormalizeText(input.CleaningMemo);
            ValidateCleaning(result.Errors, input.CleaningSealDate, cleaningMemo);
            if (!TryParseProcessingVolume(input.ProcessingVolume, out var processingVolume))
                result.Errors.Add("処理能力は 0.1〜999 の数値（m³/日）で入力してください（例: 1.0）。空欄の場合は 人槽×0.2 を使用します。");

            if (managementNo > 0)
            {
                var duplicate = await FindByManagementNoAsync(managementNo, excludeId: master?.Id);
                if (duplicate != null)
                    result.Errors.Add($"管理ナンバー {managementNo} は既に「{duplicate.ClientName} 様（{duplicate.Area}）」で使用されています。");
            }

            // 型式：指定があれば有効な最新版かを確認し、メーカーと矛盾しないことをチェック（人槽は型式に依存しない）
            JokasoModelMaster? model = null;
            if (input.JokasoModelMasterId.HasValue)
            {
                model = await _context.JokasoModelMasters.FirstOrDefaultAsync(m => m.Id == input.JokasoModelMasterId.Value);
                if (model == null || !model.IsActive)
                {
                    result.Errors.Add("指定された型式が見つかりません（削除済み・旧版の可能性があります）。型式を選び直してください。");
                    model = null;
                }
                else
                {
                    if (maker.Length > 0 && !JokasoAssignmentService.SameMaker(maker, model.Maker))
                        result.Errors.Add($"メーカ「{maker}」が型式「{model.ShortName}」のメーカーと一致しません。");
                }
            }
            else if (result.IsNew && maker.Length > 0)
            {
                // 新規追加で型式未選択の場合のみ、メーカーから既存の型式マスターを自動割り当て（候補が 1 件に決まる場合のみ）
                model = await _assignmentService.FindActiveModelAsync(maker, null);
                result.ModelAutoAssigned = model != null;
            }

            if (!result.Success) return result;

            master ??= new JokasoMaster { AssignedInspector = DefaultInspector };
            master.ManagementNo = managementNo;
            master.ClientName = clientName;
            master.Area = area;
            master.Address = address;
            master.ContractType = input.ContractType ?? ContractType.VillageProject;
            // 型式が決まっている場合はメーカーを型式に揃える（表示・報告書との整合）。人槽・処理能力は顧客データとして入力値を保存する
            master.Maker = model?.Maker ?? maker;
            master.Capacity = input.Capacity ?? 0;
            master.ProcessingVolume = processingVolume;
            master.CleaningSealDate = input.CleaningSealDate?.Date;
            master.CleaningMemo = cleaningMemo.Length > 0 ? cleaningMemo : null;
            if (input.SetContractEnd) master.LastContractYear = input.LastContractYear;

            await using var tx = _context.Database.CurrentTransaction == null
                ? await _context.Database.BeginTransactionAsync()
                : null;

            if (result.IsNew) _context.JokasoMasters.Add(master);

            var assign = await _assignmentService.ApplyAsync(master, new JokasoAssignment
            {
                Inspector = inspector.Length > 0 ? inspector : null,
                JokasoModelMasterId = model?.Id,
                ClearModel = model == null
            });
            result.Errors.AddRange(assign.Errors);
            if (!result.Success) return result;

            await _context.SaveChangesAsync();
            if (tx != null) await tx.CommitAsync();

            result.Master = master;
            return result;
        }

        /// <summary>
        /// 清掃シールの日付・清掃メモのみを更新する（管理簿の行内入力用）。点検記録は変更しない。
        /// </summary>
        public async Task<JokasoCustomerResult> UpdateCleaningAsync(int id, DateTime? cleaningSealDate, string? cleaningMemo)
        {
            var result = new JokasoCustomerResult();
            var master = await _context.JokasoMasters.FirstOrDefaultAsync(j => j.Id == id);
            if (master == null) { result.Errors.Add("顧客が見つかりません（削除された可能性があります）。"); return result; }

            var memo = NormalizeText(cleaningMemo);
            ValidateCleaning(result.Errors, cleaningSealDate, memo);
            if (!result.Success) return result;

            master.CleaningSealDate = cleaningSealDate?.Date;
            master.CleaningMemo = memo.Length > 0 ? memo : null;
            await _context.SaveChangesAsync();

            result.Master = master;
            return result;
        }

        /// <summary>清掃シール日付（2000年〜翌年末）・清掃メモ（文字数）のチェック</summary>
        public static void ValidateCleaning(List<string> errors, DateTime? cleaningSealDate, string cleaningMemo)
        {
            if (cleaningSealDate.HasValue && (cleaningSealDate.Value.Year < 2000 || cleaningSealDate.Value.Year > DateTime.Now.Year + 1))
                errors.Add("清掃シールの日付が正しくありません（2000年以降の日付を入力してください）。");
            if (cleaningMemo.Length > CleaningMemoMaxLength)
                errors.Add($"清掃メモは{CleaningMemoMaxLength}文字以内で入力してください。");
        }

        /// <summary>管理ナンバーで顧客を検索する（未採番の 0 は対象外）</summary>
        public Task<JokasoMaster?> FindByManagementNoAsync(int managementNo, int? excludeId = null)
        {
            if (managementNo <= 0) return Task.FromResult<JokasoMaster?>(null);
            var query = _context.JokasoMasters.AsNoTracking().Where(j => j.ManagementNo == managementNo);
            if (excludeId.HasValue) query = query.Where(j => j.Id != excludeId.Value);
            return query.OrderBy(j => j.Id).FirstOrDefaultAsync();
        }

        /// <summary>画面・Excel 共通の項目チェック（名前必須・文字数・人槽の範囲）</summary>
        public static void ValidateCommon(List<string> errors, string clientName, string area, string address, string maker, int? capacity)
        {
            if (clientName.Length == 0) errors.Add("名前を入力してください。");
            if (clientName.Length > ClientNameMaxLength) errors.Add($"名前は{ClientNameMaxLength}文字以内で入力してください。");
            if (area.Length > AreaMaxLength) errors.Add($"地区名は{AreaMaxLength}文字以内で入力してください。");
            if (address.Length > AddressMaxLength) errors.Add($"番地は{AddressMaxLength}文字以内で入力してください。");
            if (maker.Length > MakerMaxLength) errors.Add($"メーカは{MakerMaxLength}文字以内で入力してください。");
            if (capacity.HasValue && (capacity.Value < 1 || capacity.Value > CapacityMax))
                errors.Add($"人槽は 1〜{CapacityMax} の数字で入力してください。");
        }

        /// <summary>
        /// 処理能力の入力値を解釈する。空欄 → null（成功）。全角数字・「m³/日」等の単位付きも許容し、小数3桁に丸める。
        /// </summary>
        public static bool TryParseProcessingVolume(string? raw, out decimal? value)
        {
            value = null;
            var s = (raw ?? "").Normalize(System.Text.NormalizationForm.FormKC).Trim();
            if (s.Length == 0) return true;
            s = new string(s.TakeWhile(c => char.IsDigit(c) || c == '.').ToArray());
            if (!decimal.TryParse(s, System.Globalization.NumberStyles.AllowDecimalPoint, System.Globalization.CultureInfo.InvariantCulture, out var v)) return false;
            if (v < 0.1m || v > 999m) return false;
            value = Math.Round(v, 3);
            return true;
        }

        /// <summary>前後の空白（全角含む）を除去し、連続する空白を 1 つにまとめる。半角カタカナは、全角にする（ﾌｼﾞｸﾘｰﾝ → フジクリーン）</summary>
        public static string NormalizeText(string? input)
        {
            if (string.IsNullOrWhiteSpace(input)) return "";
            var s = ToFullWidthKatakana(input);
            return Regex.Replace(s.Replace('　', ' '), @"\s+", " ").Trim();
        }

        /// <summary>半角カタカナ（濁点・半濁点つきも）を、全角にする。英数字・記号・全角の文字は、そのまま（㈱ や ① も、変えない）</summary>
        public static string ToFullWidthKatakana(string? input) =>
            Regex.Replace(input ?? "", "[\uFF61-\uFF9F]+", m => m.Value.Normalize(System.Text.NormalizationForm.FormKC));

        /// <summary>全角数字を半角に変換する</summary>
        public static string ToHalfWidthDigits(string input) =>
            Regex.Replace(input ?? "", @"[０-９]", m => ((char)(m.Value[0] - '０' + '0')).ToString());
    }
}
