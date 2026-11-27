using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SampleJokaso.Infrastructure.Data;
using SampleJokaso.Core.Entities;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace SampleJokaso.Api.Controllers
{
    /// <summary>
    /// 型式追加・編集モーダルの表示用 ViewModel
    /// </summary>
    public class JokasoModelCreateViewModel
    {
        public List<string> MakerCandidates { get; set; } = new();
        public List<string> TreatmentTypeOptions { get; set; } = new();
        public List<string> OtherBasePatternOptions { get; set; } = new();

        /// <summary>編集対象の型式（null なら新規追加）</summary>
        public JokasoModelMaster? EditTarget { get; set; }

        /// <summary>「この型式をもとに新規作成」のもとになる型式（設定を引き継ぐ。保存は新規。型式名だけ空欄）</summary>
        public JokasoModelMaster? CopyFrom { get; set; }

        /// <summary>編集対象の型式で作成済みの点検記録（報告書）件数。編集しても旧版の内容で保持される。</summary>
        public int UsedRecordCount { get; set; }

        /// <summary>編集対象の型式を参照している設置浄化槽の件数。編集後は新しい内容が適用される。</summary>
        public int UsedJokasoCount { get; set; }
    }

    /// <summary>
    /// 型式追加・編集フォームの入力値（POST /JokasoModel/Save）
    /// </summary>
    public class JokasoModelSaveRequest
    {
        /// <summary>編集時のみ指定。null なら新規追加</summary>
        public int? Id { get; set; }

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

        /// <summary>1〜6行目を報告書で使用するか（チェックボックス。未チェックは送信されず false）</summary>
        public bool Chamber1Enabled { get; set; }
        public bool Chamber2Enabled { get; set; }
        public bool Chamber3Enabled { get; set; }
        public bool Chamber4Enabled { get; set; }
        public bool Chamber5Enabled { get; set; }
        public bool Chamber6Enabled { get; set; }

        /// <summary>処理能力欄の BOD 値（mg/ℓ。自由記述、空欄なら 20）</summary>
        public string? BodValue { get; set; }

        /// <summary>〔装置の点検〕の「循環移送量」行を使用するか（チェックボックス。未チェックは送信されず false）</summary>
        public bool RecircEnabled { get; set; }

        /// <summary>〔装置の点検〕の「原水ポンプ」行を使用するか（チェックボックス。未チェックは送信されず false）</summary>
        public bool RawPumpEnabled { get; set; }

        /// <summary>〔装置の点検〕の「放流ポンプ」行を使用するか（チェックボックス。未チェックは送信されず false）</summary>
        public bool OutPumpEnabled { get; set; }

        /// <summary>槽3〜6の〔各槽の点検〕の「項目の種類」（ChamberKinds。空・「自動」は、名前とベースで決める）</summary>
        public string? Chamber3Kind { get; set; }
        public string? Chamber4Kind { get; set; }
        public string? Chamber5Kind { get; set; }
        public string? Chamber6Kind { get; set; }
    }

    /// <summary>
    /// 浄化槽 型式マスター（JokasoModelMaster）の画面登録用コントローラー。
    /// 型式マスターは「メーカー名・型式名・処理方式・槽構成」のみを管理し、人槽・処理能力は顧客データ（JokasoMaster）で管理する。
    /// 呼び出し元: Views/Ledger/Index.cshtml の「＋ 新規型式を追加」「編集」「削除」ボタン
    ///
    /// 【過去データの保護】
    /// - 削除は論理削除（IsDeleted）のみ。設置浄化槽で使用中の型式は削除不可。
    /// - 報告書作成済みの型式を編集する場合は、編集前の内容を履歴行（SupersededById = 元Id）へ退避し、
    ///   過去の点検記録の参照を履歴行へ移してから元の行を書き換える。
    ///   → 設置浄化槽（元Idを参照）には新しい内容が適用され、過去の報告書は編集前の内容のまま表示される。
    /// </summary>
    public class JokasoModelController : Controller
    {
        /// <summary>処理方式の選択肢（PDF の槽区分と対応）</summary>
        public static readonly string[] TreatmentTypeOptions = { "接触ばっ気", "担体流動", "その他" };

        /// <summary>処理方式「その他」選択時に選べるベース項目パターン</summary>
        public static readonly string[] OtherBasePatternOptions = { JokasoModelMaster.PatternContact, JokasoModelMaster.PatternCarrier };

        private readonly JokasoDbContext _context;

        public JokasoModelController(JokasoDbContext context)
        {
            _context = context;
        }

        /// <summary>有効な最新版の型式（論理削除済み・旧版の履歴行を除く）</summary>
        private IQueryable<JokasoModelMaster> ActiveModels =>
            _context.JokasoModelMasters.Where(m => !m.IsDeleted && m.SupersededById == null);

        /// <summary>
        /// 登録済み型式の一覧（プルダウン再描画用）
        /// </summary>
        [HttpGet("/JokasoModel/List")]
        public async Task<IActionResult> List()
        {
            var items = await ActiveModels
                .OrderBy(m => m.Maker).ThenBy(m => m.ModelName)
                .ToListAsync();
            return Ok(items.Select(ToDto).ToList());
        }

        /// <summary>
        /// メーカーを選んだときの「参照」用。そのメーカーの、いちばん新しい型式の、槽・処理方式などの設定と、
        /// 槽の名前の候補（そのメーカーで使っている名前を先に、ほかのメーカーの名前も）を返す。
        /// メーカーごとに、同じ槽でも、呼び名が違う（沈殿分離槽／夾雑物除去槽…）ため、毎回、入力しなくて済むようにする。
        /// </summary>
        [HttpGet("/JokasoModel/MakerProfile")]
        public async Task<IActionResult> MakerProfile(string? maker)
        {
            maker = (maker ?? "").Trim();
            var all = await ActiveModels.AsNoTracking().ToListAsync();
            static IEnumerable<string?> NamesOf(JokasoModelMaster m) =>
                new[] { m.Chamber1Name, m.Chamber2Name, m.Chamber3Name, m.Chamber4Name, m.Chamber5Name, m.Chamber6Name };
            var mine = maker.Length == 0 ? new List<JokasoModelMaster>() : all.Where(m => m.Maker == maker)
                .OrderByDescending(m => m.UpdatedAt ?? m.CreatedAt).ThenByDescending(m => m.Id).ToList();
            var names = mine.SelectMany(NamesOf)
                .Concat(all.Where(m => m.Maker != maker).SelectMany(NamesOf))
                .Where(n => !string.IsNullOrWhiteSpace(n)).Select(n => n!.Trim()).Distinct().ToList();
            var src = mine.FirstOrDefault();
            return Ok(new
            {
                found = src != null,
                source = src?.ShortName,
                treatmentType = src?.TreatmentType,
                otherBasePattern = src?.OtherBasePattern,
                chamberNames = src == null ? null : NamesOf(src).Select(n => n ?? "").ToArray(),
                chamberEnabled = src?.ChamberEnabledFlags,
                bodValue = src?.EffectiveBodValue,
                recircEnabled = src?.RecircEnabled,
                rawPumpEnabled = src?.RawPumpEnabled,
                outPumpEnabled = src?.OutPumpEnabled,
                chamberKinds = src == null ? null : new[] { src.Chamber3Kind, src.Chamber4Kind, src.Chamber5Kind, src.Chamber6Kind },
                names
            });
        }

        /// <summary>
        /// 型式追加・編集モーダルの HTML（PartialView）を返す。id 指定時は編集モード。
        /// </summary>
        [HttpGet("/JokasoModel/GetCreateModal")]
        public async Task<IActionResult> GetCreateModal(int? id, bool copy = false)
        {
            JokasoModelMaster? editTarget = null;
            JokasoModelMaster? copyFrom = null;
            if (id.HasValue)
            {
                var found = await ActiveModels.AsNoTracking().FirstOrDefaultAsync(m => m.Id == id.Value);
                if (found == null) return NotFound("指定された型式が見つかりません（削除済みの可能性があります）。");
                if (copy) copyFrom = found; else editTarget = found;
            }

            // メーカー候補：型式マスター ＋ 既存の設置浄化槽マスターに登録されているメーカー名を統合
            var makersFromModels = await ActiveModels
                .Select(m => m.Maker).Distinct().ToListAsync();
            var makersFromJokaso = await _context.JokasoMasters
                .Select(j => j.Maker).Distinct().ToListAsync();

            var vm = new JokasoModelCreateViewModel
            {
                MakerCandidates = makersFromModels.Concat(makersFromJokaso)
                    .Where(m => !string.IsNullOrWhiteSpace(m))
                    .Select(m => m.Trim())
                    .Distinct()
                    .OrderBy(m => m)
                    .ToList(),
                TreatmentTypeOptions = TreatmentTypeOptions.ToList(),
                OtherBasePatternOptions = OtherBasePatternOptions.ToList(),
                EditTarget = editTarget,
                CopyFrom = copyFrom
            };

            if (editTarget != null)
            {
                vm.UsedRecordCount = await _context.InspectionRecords.CountAsync(r => r.JokasoModelMasterId == editTarget.Id);
                vm.UsedJokasoCount = await _context.JokasoMasters.CountAsync(j => j.JokasoModelMasterId == editTarget.Id);
            }

            return PartialView("CreateModal", vm);
        }

        /// <summary>
        /// 型式マスターの保存（非同期）。req.Id 指定時は編集、未指定時は新規追加。
        /// 成功時は 200 + 保存後モデルの JSON、失敗時は 400 + エラーメッセージ。
        /// </summary>
        [HttpPost("/JokasoModel/Save")]
        public async Task<IActionResult> Save([FromForm] JokasoModelSaveRequest req)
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
            string? kind3 = ChamberKinds.Normalize(3, req.Chamber3Kind), kind4 = ChamberKinds.Normalize(4, req.Chamber4Kind),
                    kind5 = ChamberKinds.Normalize(5, req.Chamber5Kind), kind6 = ChamberKinds.Normalize(6, req.Chamber6Kind);
            if (errors.Count > 0) return BadRequest(string.Join("\n", errors));

            int selfId = req.Id ?? 0;

            // --- 重複チェック（メーカー・型式名の組み合わせ。有効な最新版のみ対象、編集時は自分自身を除く） ---
            bool exists = await ActiveModels.AnyAsync(m =>
                m.Id != selfId && m.Maker == maker && m.ModelName == modelName);
            if (exists)
            {
                return BadRequest($"「{maker} {modelName}」は既に登録されています（人槽は顧客ごとに設定するため、型式は人槽別に登録する必要はありません）。");
            }

            if (req.Id.HasValue)
            {
                var target = await ActiveModels.FirstOrDefaultAsync(m => m.Id == req.Id.Value);
                if (target == null) return BadRequest("編集対象の型式が見つかりません（削除済みの可能性があります）。");

                var input = new JokasoModelMaster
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
                    Chamber3Kind = kind3, Chamber4Kind = kind4, Chamber5Kind = kind5, Chamber6Kind = kind6
                };
                ApplyChamberEnabled(input, enabled);
                return await UpdateAsync(target, input);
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
                Chamber3Kind = kind3, Chamber4Kind = kind4, Chamber5Kind = kind5, Chamber6Kind = kind6,
                CreatedAt = DateTime.Now
            };
            ApplyChamberEnabled(entity, enabled);

            try
            {
                _context.JokasoModelMasters.Add(entity);
                await _context.SaveChangesAsync();
            }
            catch (DbUpdateException ex)
            {
                return BadRequest($"保存エラー詳細: {ex.InnerException?.Message ?? ex.Message}");
            }

            return Ok(ToDto(entity));
        }

        /// <summary>
        /// 型式の編集。報告書作成済みの場合は編集前の内容を履歴行へ退避し、
        /// 過去の点検記録を履歴行に付け替えてから元の行を上書きする（トランザクション内で一括実行）。
        /// </summary>
        private async Task<IActionResult> UpdateAsync(JokasoModelMaster entity, JokasoModelMaster input)
        {
            await using var tx = await _context.Database.BeginTransactionAsync();
            try
            {
                bool hasRecords = await _context.InspectionRecords.AnyAsync(r => r.JokasoModelMasterId == entity.Id);
                if (hasRecords)
                {
                    // 編集前の内容を履歴行として保存（SupersededById が入るためプルダウン・重複チェックの対象外）
                    var history = new JokasoModelMaster
                    {
                        Maker = entity.Maker,
                        ModelName = entity.ModelName,
                        TreatmentType = entity.TreatmentType,
                        OtherBasePattern = entity.OtherBasePattern,
                        Chamber1Name = entity.Chamber1Name,
                        Chamber2Name = entity.Chamber2Name,
                        Chamber3Name = entity.Chamber3Name,
                        Chamber4Name = entity.Chamber4Name,
                        Chamber5Name = entity.Chamber5Name,
                        Chamber6Name = entity.Chamber6Name,
                        BodValue = entity.BodValue,
                        RecircEnabled = entity.RecircEnabled,
                        RawPumpEnabled = entity.RawPumpEnabled,
                        OutPumpEnabled = entity.OutPumpEnabled,
                        Chamber3Kind = entity.Chamber3Kind, Chamber4Kind = entity.Chamber4Kind,
                        Chamber5Kind = entity.Chamber5Kind, Chamber6Kind = entity.Chamber6Kind,
                        CreatedAt = entity.CreatedAt,
                        UpdatedAt = entity.UpdatedAt,
                        SupersededById = entity.Id
                    };
                    ApplyChamberEnabled(history, entity.ChamberEnabledFlags);
                    _context.JokasoModelMasters.Add(history);
                    await _context.SaveChangesAsync();

                    // 作成済みの点検記録（過去の報告書）は編集前の版を参照し続ける
                    await _context.InspectionRecords
                        .Where(r => r.JokasoModelMasterId == entity.Id)
                        .ExecuteUpdateAsync(u => u.SetProperty(r => r.JokasoModelMasterId, history.Id));
                }

                // 元の行（設置浄化槽が参照）を新しい内容で更新 → 以降に新規保存される点検記録に適用
                entity.Maker = input.Maker;
                entity.ModelName = input.ModelName;
                entity.TreatmentType = input.TreatmentType;
                entity.OtherBasePattern = input.OtherBasePattern;
                entity.Chamber1Name = input.Chamber1Name;
                entity.Chamber2Name = input.Chamber2Name;
                entity.Chamber3Name = input.Chamber3Name;
                entity.Chamber4Name = input.Chamber4Name;
                entity.Chamber5Name = input.Chamber5Name;
                entity.Chamber6Name = input.Chamber6Name;
                entity.BodValue = input.BodValue;
                entity.RecircEnabled = input.RecircEnabled;
                entity.RawPumpEnabled = input.RawPumpEnabled;
                entity.OutPumpEnabled = input.OutPumpEnabled;
                entity.Chamber3Kind = input.Chamber3Kind;
                entity.Chamber4Kind = input.Chamber4Kind;
                entity.Chamber5Kind = input.Chamber5Kind;
                entity.Chamber6Kind = input.Chamber6Kind;
                ApplyChamberEnabled(entity, input.ChamberEnabledFlags);
                entity.UpdatedAt = DateTime.Now;
                await _context.SaveChangesAsync();

                await tx.CommitAsync();
            }
            catch (DbUpdateException ex)
            {
                await tx.RollbackAsync();
                return BadRequest($"保存エラー詳細: {ex.InnerException?.Message ?? ex.Message}");
            }

            return Ok(ToDto(entity));
        }

        /// <summary>
        /// 型式の使用状況（削除ボタン押下時の事前チェック用）
        /// </summary>
        [HttpGet("/JokasoModel/Usage/{id}")]
        public async Task<IActionResult> Usage(int id)
        {
            var entity = await ActiveModels.FirstOrDefaultAsync(m => m.Id == id);
            if (entity == null) return NotFound("指定された型式が見つかりません（削除済みの可能性があります）。");

            int jokasoCount = await _context.JokasoMasters.CountAsync(j => j.JokasoModelMasterId == id);
            return Ok(new { id, jokasoCount, displayName = ToDisplayName(entity) });
        }

        /// <summary>
        /// 型式の論理削除。設置浄化槽で使用中（1件以上）の場合は削除不可（400）。
        /// </summary>
        [HttpPost("/JokasoModel/Delete/{id}")]
        public async Task<IActionResult> Delete(int id)
        {
            var entity = await ActiveModels.FirstOrDefaultAsync(m => m.Id == id);
            if (entity == null) return NotFound("指定された型式が見つかりません（削除済みの可能性があります）。");

            int jokasoCount = await _context.JokasoMasters.CountAsync(j => j.JokasoModelMasterId == id);
            if (jokasoCount > 0)
            {
                return BadRequest($"{jokasoCount}件の設置浄化槽で使用されているため削除できません。");
            }

            entity.IsDeleted = true;
            entity.DeletedAt = DateTime.Now;
            SampleJokaso.Infrastructure.Services.AuditHelper.Add(_context, User.Identity?.Name, "型式の削除", $"{entity.Maker} {entity.ModelName}");
            await _context.SaveChangesAsync();

            return Ok(new { id });
        }

        private static string ToDisplayName(JokasoModelMaster m) => m.DisplayName;

        /// <summary>1〜6行目の有効状態（添字 0 = 1行目）を型式へ反映する</summary>
        private static void ApplyChamberEnabled(JokasoModelMaster m, bool[] enabled)
        {
            m.Chamber1Enabled = enabled[0];
            m.Chamber2Enabled = enabled[1];
            m.Chamber3Enabled = enabled[2];
            m.Chamber4Enabled = enabled[3];
            m.Chamber5Enabled = enabled[4];
            m.Chamber6Enabled = enabled[5];
        }

        /// <summary>
        /// JSON 返却用の DTO（camelCase にシリアライズされる）
        /// </summary>
        private static object ToDto(JokasoModelMaster m)
        {
            var chambers = m.EffectiveChamberNames;
            return new
            {
                id = m.Id,
                maker = m.Maker,
                modelName = m.ModelName,
                treatmentType = m.TreatmentType,
                otherBasePattern = m.OtherBasePattern,
                chamber1Name = m.Chamber1Name,
                chamber2Name = m.Chamber2Name,
                chamber3Name = m.Chamber3Name,
                chamber4Name = m.Chamber4Name,
                chamber5Name = m.Chamber5Name,
                chamber6Name = m.Chamber6Name,
                effectiveBasePattern = m.EffectiveBasePattern,
                effectiveChamber1 = chambers.Chamber1,
                effectiveChamber2 = chambers.Chamber2,
                effectiveChamber3 = chambers.Chamber3,
                effectiveChamber4 = chambers.Chamber4,
                effectiveChamber5 = m.EffectiveChamber5Name,
                effectiveChamber6 = m.EffectiveChamber6Name,
                chamberEnabled = m.ChamberEnabledFlags,
                enabledChamberCount = m.EnabledChamberCount,
                bodValue = m.BodValue,
                effectiveBodValue = m.EffectiveBodValue,
                recircEnabled = m.RecircEnabled,
                rawPumpEnabled = m.RawPumpEnabled,
                outPumpEnabled = m.OutPumpEnabled,
                chamberKinds = new[] { m.Chamber3Kind, m.Chamber4Kind, m.Chamber5Kind, m.Chamber6Kind },
                createdAt = m.CreatedAt,
                updatedAt = m.UpdatedAt,
                shortName = m.ShortName,
                displayName = ToDisplayName(m)
            };
        }
    }
}
