using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using SampleJokaso.Core.Entities;
using SampleJokaso.Infrastructure.Data;

namespace SampleJokaso.Infrastructure.Services.Maui
{
    /// <summary>
    /// 型式マスター（JokasoModelMaster）の新規登録用の入力値。
    /// MAUI 版「型式マスター新規登録」画面 (Components/Pages/JokasoModelCreate.razor) から渡される。
    /// フィールド構成は SampleJokaso.Api.Controllers.JokasoModelController.JokasoModelSaveRequest（新規追加分）と同一。
    /// </summary>
    public class JokasoModelSaveInput
    {
        public string? Maker { get; set; }
        /// <summary>型式名（人槽を含めない。例: MCH）。人槽・処理能力は顧客データ側で管理する</summary>
        public string? ModelName { get; set; }

        public string? TreatmentType { get; set; }

        /// <summary>TreatmentType = "その他" のときのみ使用。ベース項目パターン（"接触ばっ気" or "担体流動"）</summary>
        public string? OtherBasePattern { get; set; }

        /// <summary>TreatmentType = "その他" のときのみ使用。槽1〜4の自由入力名（未入力可＝既定名を使用）</summary>
        public string? Chamber1Name { get; set; }
        public string? Chamber2Name { get; set; }
        public string? Chamber3Name { get; set; }
        public string? Chamber4Name { get; set; }

        /// <summary>槽5・槽6（追加槽）の名称。処理方式に関係なく使用（未入力可＝既定名「第5槽」等）</summary>
        public string? Chamber5Name { get; set; }
        public string? Chamber6Name { get; set; }

        /// <summary>1〜6行目を報告書で使用するか</summary>
        public bool Chamber1Enabled { get; set; }
        public bool Chamber2Enabled { get; set; }
        public bool Chamber3Enabled { get; set; }
        public bool Chamber4Enabled { get; set; }
        public bool Chamber5Enabled { get; set; }
        public bool Chamber6Enabled { get; set; }

        /// <summary>処理能力欄の BOD 値（mg/ℓ。自由記述、空欄なら 20）</summary>
        public string? BodValue { get; set; }

        /// <summary>〔装置の点検〕の「循環移送量」行を使用するか</summary>
        public bool RecircEnabled { get; set; }
        public bool RawPumpEnabled { get; set; } = true;
        public bool OutPumpEnabled { get; set; } = true;

        /// <summary>槽3〜6の〔各槽の点検〕の「項目の種類」（ChamberKinds。空・「自動」は、名前とベースで決める）</summary>
        public string? Chamber3Kind { get; set; }
        public string? Chamber4Kind { get; set; }
        public string? Chamber5Kind { get; set; }
        public string? Chamber6Kind { get; set; }
    }

    /// <summary>保存結果。Ok=false のとき Error に検証エラー・重複エラーのメッセージ（改行区切りの場合あり）が入る。</summary>
    public class JokasoModelSaveResult
    {
        public bool Ok { get; init; }
        public string? Error { get; init; }
        public JokasoModelMaster? Created { get; init; }

        public static JokasoModelSaveResult Fail(IEnumerable<string> errors) =>
            new() { Ok = false, Error = string.Join("\n", errors) };

        public static JokasoModelSaveResult Fail(string error) =>
            new() { Ok = false, Error = error };

        public static JokasoModelSaveResult Success(JokasoModelMaster created) =>
            new() { Ok = true, Created = created };
    }

    /// <summary>
    /// 浄化槽 型式マスター（JokasoModelMaster）の MAUI オフライン版サービス。
    /// SampleJokaso.Api.Controllers.JokasoModelController.Save（新規追加分）の検証・重複チェック・保存ロジックを
    /// ASP.NET Core MVC に依存しない形で移植したもの。Api 側のコントローラーは一切変更しない。
    /// </summary>
    public class JokasoModelService
    {
        /// <summary>処理方式の選択肢（PDF の槽区分と対応）。JokasoModelController.TreatmentTypeOptions と同じ値。</summary>
        public static readonly string[] TreatmentTypeOptions = { "接触ばっ気", "担体流動", "その他" };

        /// <summary>処理方式「その他」選択時に選べるベース項目パターン</summary>
        public static readonly string[] OtherBasePatternOptions = { JokasoModelMaster.PatternContact, JokasoModelMaster.PatternCarrier };

        private readonly JokasoDbContext _context;

        public JokasoModelService(JokasoDbContext context)
        {
            _context = context;
        }

        /// <summary>有効な最新版の型式（論理削除済み・旧版の履歴行を除く）</summary>
        private IQueryable<JokasoModelMaster> ActiveModels =>
            _context.JokasoModelMasters.Where(m => !m.IsDeleted && m.SupersededById == null);

        /// <summary>
        /// プルダウン等で使う、登録済みの有効な型式一覧（メーカー→型式名の順）。
        /// </summary>
        public async Task<List<JokasoModelMaster>> GetActiveModelsAsync()
        {
            return await ActiveModels
                .OrderBy(m => m.Maker).ThenBy(m => m.ModelName)
                .ToListAsync();
        }

        /// <summary>
        /// メーカー候補（型式マスター＋設置浄化槽マスターの Maker を統合）。入力補助用。
        /// </summary>
        public async Task<List<string>> GetMakerCandidatesAsync()
        {
            var makersFromModels = await ActiveModels.Select(m => m.Maker).Distinct().ToListAsync();
            var makersFromJokaso = await _context.JokasoMasters.Select(j => j.Maker).Distinct().ToListAsync();

            return makersFromModels.Concat(makersFromJokaso)
                .Where(m => !string.IsNullOrWhiteSpace(m))
                .Select(m => m.Trim())
                .Distinct()
                .OrderBy(m => m)
                .ToList();
        }

        /// <summary>
        /// 完全新規の型式マスターを登録する（編集・履歴退避は行わない。管理者専用画面からのみ呼び出すこと）。
        /// 検証・重複チェックのロジックは JokasoModelController.Save の新規追加分と同一。
        /// </summary>
        public async Task<JokasoModelSaveResult> CreateAsync(JokasoModelSaveInput req)
        {
            var maker = (req.Maker ?? "").Trim();
            var modelName = (req.ModelName ?? "").Trim();
            var treatment = (req.TreatmentType ?? "").Trim();
            var isOther = treatment == "その他";

            // 「その他」のときのみ有効な項目。他の処理方式では常に null にして保存する
            string? otherBasePattern = null;
            string? chamber1 = null, chamber2 = null, chamber3 = null, chamber4 = null;
            if (isOther)
            {
                otherBasePattern = (req.OtherBasePattern ?? "").Trim();
                chamber1 = string.IsNullOrWhiteSpace(req.Chamber1Name) ? null : req.Chamber1Name!.Trim();
                chamber2 = string.IsNullOrWhiteSpace(req.Chamber2Name) ? null : req.Chamber2Name!.Trim();
                chamber3 = string.IsNullOrWhiteSpace(req.Chamber3Name) ? null : req.Chamber3Name!.Trim();
                chamber4 = string.IsNullOrWhiteSpace(req.Chamber4Name) ? null : req.Chamber4Name!.Trim();
            }
            string? chamber5 = string.IsNullOrWhiteSpace(req.Chamber5Name) ? null : req.Chamber5Name!.Trim();
            string? chamber6 = string.IsNullOrWhiteSpace(req.Chamber6Name) ? null : req.Chamber6Name!.Trim();
            bool[] enabled = { req.Chamber1Enabled, req.Chamber2Enabled, req.Chamber3Enabled, req.Chamber4Enabled, req.Chamber5Enabled, req.Chamber6Enabled };
            string? bodValue = JokasoModelMaster.NormalizeBodValue(req.BodValue);

            // --- 入力検証 ---
            var errors = new List<string>();
            if (string.IsNullOrEmpty(maker)) errors.Add("メーカー名を入力してください。");
            if (string.IsNullOrEmpty(modelName)) errors.Add("型式名を入力してください。");
            if (!TreatmentTypeOptions.Contains(treatment)) errors.Add("処理方式を選択してください。");
            if (maker.Length > 50) errors.Add("メーカー名は 50 文字以内で入力してください。");
            if (modelName.Length > 50) errors.Add("型式名は 50 文字以内で入力してください。");
            if (isOther && !OtherBasePatternOptions.Contains(otherBasePattern))
                errors.Add("処理方式「その他」を選択した場合は、ベースとなる点検項目パターン（接触ばっ気ベース／担体流動ベース）を選択してください。");
            foreach (var (label, value) in new[] { ("槽1", chamber1), ("槽2", chamber2), ("槽3", chamber3), ("槽4", chamber4), ("槽5", chamber5), ("槽6", chamber6) })
            {
                if (value != null && value.Length > 30) errors.Add($"{label}の名称は 30 文字以内で入力してください。");
            }
            if (bodValue != null && bodValue.Length > JokasoModelMaster.BodValueMaxLength)
                errors.Add($"BOD は {JokasoModelMaster.BodValueMaxLength} 文字以内で入力してください。");
            if (!enabled.Any(e => e)) errors.Add("〔水質状況〕〔各槽の点検〕で使用する行を 1 つ以上選択してください。");
            var rawKinds = new[] { req.Chamber3Kind, req.Chamber4Kind, req.Chamber5Kind, req.Chamber6Kind };
            for (int i = 0; i < 4; i++)
            {
                var rk = (rawKinds[i] ?? "").Trim();
                if (rk.Length > 0 && rk != "自動" && ChamberKinds.Normalize(i + 3, rk) == null)
                    errors.Add($"槽{i + 3}の「項目の種類」は、{string.Join("・", ChamberKinds.AllowedFor(i + 3))}のどれか（または、自動）にしてください。");
            }
            if (errors.Count > 0) return JokasoModelSaveResult.Fail(errors);

            // --- 重複チェック（メーカー・型式名の組み合わせ。有効な最新版のみ対象） ---
            bool exists = await ActiveModels.AnyAsync(m => m.Maker == maker && m.ModelName == modelName);
            if (exists)
            {
                return JokasoModelSaveResult.Fail(
                    $"「{maker} {modelName}」は既に登録されています（人槽は顧客ごとに設定するため、型式は人槽別に登録する必要はありません）。");
            }

            var entity = new JokasoModelMaster
            {
                Maker = maker,
                ModelName = modelName,
                TreatmentType = treatment,
                OtherBasePattern = otherBasePattern,
                Chamber1Name = chamber1,
                Chamber2Name = chamber2,
                Chamber3Name = chamber3,
                Chamber4Name = chamber4,
                Chamber5Name = chamber5,
                Chamber6Name = chamber6,
                BodValue = bodValue,
                RecircEnabled = req.RecircEnabled,
                RawPumpEnabled = req.RawPumpEnabled,
                OutPumpEnabled = req.OutPumpEnabled,
                Chamber3Kind = ChamberKinds.Normalize(3, req.Chamber3Kind),
                Chamber4Kind = ChamberKinds.Normalize(4, req.Chamber4Kind),
                Chamber5Kind = ChamberKinds.Normalize(5, req.Chamber5Kind),
                Chamber6Kind = ChamberKinds.Normalize(6, req.Chamber6Kind),
                CreatedAt = DateTime.Now
            };
            entity.Chamber1Enabled = enabled[0];
            entity.Chamber2Enabled = enabled[1];
            entity.Chamber3Enabled = enabled[2];
            entity.Chamber4Enabled = enabled[3];
            entity.Chamber5Enabled = enabled[4];
            entity.Chamber6Enabled = enabled[5];

            try
            {
                _context.JokasoModelMasters.Add(entity);
                await _context.SaveChangesAsync();
            }
            catch (DbUpdateException ex)
            {
                return JokasoModelSaveResult.Fail($"保存エラー詳細: {ex.InnerException?.Message ?? ex.Message}");
            }

            return JokasoModelSaveResult.Success(entity);
        }
    }
}
