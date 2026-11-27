using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using SampleJokaso.Core.Entities;
using SampleJokaso.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace SampleJokaso.Infrastructure.Services
{
    /// <summary>
    /// 設置浄化槽への「担当」「型式」の割り当て指示。
    /// null の項目は変更しない。型式を未設定に戻す場合は ClearModel = true を指定する。
    /// </summary>
    public class JokasoAssignment
    {
        public string? Inspector { get; set; }
        public int? JokasoModelMasterId { get; set; }
        public bool ClearModel { get; set; }

        public bool HasInspector => !string.IsNullOrWhiteSpace(Inspector);
        public bool HasModelChange => ClearModel || JokasoModelMasterId.HasValue;
        public bool IsEmpty => !HasInspector && !HasModelChange;
    }

    public class JokasoAssignmentResult
    {
        public bool Success => Errors.Count == 0;
        public List<string> Errors { get; } = new();
        /// <summary>実際に値が変わった件数</summary>
        public int ChangedCount { get; set; }
        /// <summary>更新後の設置浄化槽（画面反映用）</summary>
        public List<JokasoMaster> Masters { get; } = new();
        public List<int> NotFoundIds { get; } = new();
    }

    /// <summary>
    /// 設置浄化槽（JokasoMaster）の「担当」「型式Id」更新の共通処理。
    /// 管理簿画面の個別・一括変更、および Excel 顧客リストのインポートから共通で利用する。
    ///
    /// 過去データの保護：
    ///   点検記録（InspectionRecord）は作成時に型式Idを記録するため、ここで型式を変更しても作成済みの記録には影響しない。
    ///   型式未記録（null）の既存記録は、変更前の型式で固定してから切り替える。
    /// </summary>
    public class JokasoAssignmentService
    {
        public const int InspectorMaxLength = 50;

        private readonly JokasoDbContext _context;

        public JokasoAssignmentService(JokasoDbContext context)
        {
            _context = context;
        }

        /// <summary>
        /// 指定した設置浄化槽Id群へ担当・型式を適用して保存する（画面の個別・一括変更用）。
        /// </summary>
        public async Task<JokasoAssignmentResult> AssignAsync(IEnumerable<int> jokasoIds, JokasoAssignment assignment)
        {
            var result = new JokasoAssignmentResult();
            var ids = (jokasoIds ?? Enumerable.Empty<int>()).Distinct().ToList();

            if (ids.Count == 0) result.Errors.Add("対象の顧客が選択されていません。");
            if (assignment == null || assignment.IsEmpty) result.Errors.Add("適用する担当または型式を指定してください。");
            if (!result.Success) return result;

            var model = await ResolveModelAsync(assignment!, result);
            if (!result.Success) return result;

            var masters = await _context.JokasoMasters
                .Include(j => j.JokasoModelMaster)
                .Where(j => ids.Contains(j.Id))
                .ToListAsync();
            result.NotFoundIds.AddRange(ids.Except(masters.Select(m => m.Id)));

            // 過去記録の型式固定（ExecuteUpdate）と設置浄化槽の更新を一括でコミットする
            await using var tx = _context.Database.CurrentTransaction == null
                ? await _context.Database.BeginTransactionAsync()
                : null;

            foreach (var master in masters)
            {
                if (await ApplyCoreAsync(master, assignment!, model)) result.ChangedCount++;
            }

            await _context.SaveChangesAsync();
            if (tx != null) await tx.CommitAsync();
            result.Masters.AddRange(masters.OrderBy(m => ids.IndexOf(m.Id)));
            return result;
        }

        /// <summary>
        /// 読み込み済みの設置浄化槽エンティティへ担当・型式を適用する（保存は呼び出し側で行う）。
        /// Excel インポートの一括登録・更新から、行ごとに呼び出して最後にまとめて SaveChanges する想定。
        /// 新規（未保存）のエンティティにも適用できる。
        /// </summary>
        public async Task<JokasoAssignmentResult> ApplyAsync(JokasoMaster master, JokasoAssignment assignment)
        {
            var result = new JokasoAssignmentResult();
            if (master == null) { result.Errors.Add("設置浄化槽が指定されていません。"); return result; }
            if (assignment == null || assignment.IsEmpty) return result;

            var model = await ResolveModelAsync(assignment, result);
            if (!result.Success) return result;

            if (await ApplyCoreAsync(master, assignment, model)) result.ChangedCount = 1;
            result.Masters.Add(master);
            return result;
        }

        /// <summary>
        /// メーカー・型式名から有効な（最新版・未削除の）型式マスターを検索する。
        /// Excel の「メーカ（／型式）」列や顧客登録画面から型式Idを引き当てる用途。見つからなければ null。
        /// 型式マスターは人槽を持たないため、人槽は検索条件に含めない（人槽は顧客データ側で保持する）。
        /// 型式名は人槽入りの旧表記（例: 人槽 5 の「MCH-5型」）でも、人槽部分を除いて照合する。
        /// 型式名を省略した場合は、メーカーで 1 件に特定できるときのみ返す（候補が複数なら誤割り当てを避けて null）。
        /// </summary>
        public async Task<JokasoModelMaster?> FindActiveModelAsync(string maker, string? modelName, int? capacity = null)
        {
            maker = (maker ?? "").Trim();
            modelName = (modelName ?? "").Trim();
            if (maker.Length == 0) return null;

            var active = _context.JokasoModelMasters.Where(m => !m.IsDeleted && m.SupersededById == null);
            var names = MakerNamesOf(maker).ToList();           // 山正 ＝ ハイスター のような別名も、同じメーカーとして探す
            var query = active.Where(m => names.Contains(m.Maker));

            // メーカー名が、型式マスターと完全には一致しないとき（例：Excelは「ネオ」、型式マスターは「西原ネオ」）は、
            // ゆるく照合する。候補のメーカーが、ちょうど1つに決まるときだけ、そのメーカーとして扱う
            if (!await query.AnyAsync())
            {
                var makers = await active.Select(m => m.Maker).Distinct().ToListAsync();
                var hit = makers.Where(x => LooseMakerMatch(x, maker)).ToList();
                if (hit.Count != 1) return null;
                var canonical = hit[0];
                query = active.Where(m => m.Maker == canonical);
            }

            if (modelName.Length > 0)
            {
                var exact = await query.Where(m => m.ModelName == modelName).OrderBy(m => m.Id).FirstOrDefaultAsync();
                if (exact != null || !capacity.HasValue) return exact;
                var baseName = JokasoModelMaster.StripCapacitySuffix(modelName, capacity);
                return baseName == modelName ? null
                    : await query.Where(m => m.ModelName == baseName).OrderBy(m => m.Id).FirstOrDefaultAsync();
            }

            var candidates = await query.OrderBy(m => m.Id).Take(2).ToListAsync();
            return candidates.Count == 1 ? candidates[0] : null;
        }

        /// <summary>
        /// 同じメーカーの、別の呼び名の組。Excelや現場の記録の呼び名と、型式マスターの呼び名が、違っても、同じメーカーとして扱う。
        /// 追加するときは、組を足す（例：new[] { "ハイスター", "山正" }）。
        /// </summary>
        public static readonly string[][] MakerAliasGroups =
        {
            new[] { "ハイスタープラント", "ハイスター", "山正" },
        };

        /// <summary>同じメーカーの呼び名の一覧（自分自身を含む）。別名の組に無ければ、自分だけ</summary>
        public static IReadOnlyList<string> MakerNamesOf(string? maker)
        {
            var m = (maker ?? "").Trim();
            foreach (var g in MakerAliasGroups)
                if (g.Any(x => string.Equals(x, m, StringComparison.OrdinalIgnoreCase))) return g;
            return new[] { m };
        }

        /// <summary>2つのメーカー名が、同じメーカーか（完全一致、または、別名の組）</summary>
        public static bool SameMaker(string? a, string? b) =>
            string.Equals((a ?? "").Trim(), (b ?? "").Trim(), StringComparison.OrdinalIgnoreCase)
            || MakerNamesOf(a).Any(x => string.Equals(x, (b ?? "").Trim(), StringComparison.OrdinalIgnoreCase));

        /// <summary>
        /// 型式が見つからなかった（決まらなかった）理由を、画面に出す文章にする。
        /// 「型式マスターに、そのメーカーの型式が、まだない」「型式が複数あって、決められない」「型式名が、見つからない」を、区別する。
        /// </summary>
        public async Task<string> ExplainNoModelAsync(string maker, string? modelName)
        {
            maker = (maker ?? "").Trim();
            modelName = (modelName ?? "").Trim();
            var active = _context.JokasoModelMasters.Where(m => !m.IsDeleted && m.SupersededById == null);
            var names = MakerNamesOf(maker).ToList();
            var models = await active.Where(m => names.Contains(m.Maker)).OrderBy(m => m.Id).Select(m => new { m.Maker, m.ModelName }).ToListAsync();
            if (models.Count == 0)
            {
                var makers = await active.Select(m => m.Maker).Distinct().ToListAsync();
                var hit = makers.Where(x => LooseMakerMatch(x, maker)).ToList();
                if (hit.Count == 1) models = await active.Where(m => m.Maker == hit[0]).OrderBy(m => m.Id).Select(m => new { m.Maker, m.ModelName }).ToListAsync();
                else if (hit.Count > 1) return $"メーカー「{maker}」に近いメーカーが複数あり（{string.Join("・", hit)}）、決められません。";
            }
            if (models.Count == 0)
                return $"型式マスターに、メーカー「{maker}」の型式が、まだありません。先に、型式マスターを作ってください。";
            var list = string.Join("、", models.Take(6).Select(m => m.ModelName)) + (models.Count > 6 ? " ほか" : "");
            if (modelName.Length == 0)
                return $"メーカー「{maker}」の型式が{models.Count}つあり（{list}）、どれか決められないため、型式は未設定になります。Excelに「型式」の列を足すか、取り込み後に、管理簿のプルダウンで選んでください。";
            return $"メーカー「{maker}」に、型式「{modelName}」が見つかりません（登録済み：{list}）。型式は未設定になります。";
        }

        /// <summary>メーカー名のゆるい一致：会社の形（株式会社など）・空白・大文字小文字を無視して、どちらかが、もう一方を含む（2文字以上）</summary>
        public static bool LooseMakerMatch(string? a, string? b)
        {
            static string K(string? s)
            {
                s = (s ?? "").Normalize(System.Text.NormalizationForm.FormKC).ToLowerInvariant().Replace(" ", "").Replace("　", "");
                foreach (var w in new[] { "株式会社", "(株)", "有限会社", "(有)" }) s = s.Replace(w, "");
                return s;
            }
            var x = K(a);
            var y = K(b);
            if (x.Length < 2 || y.Length < 2) return false;
            return x == y || x.Contains(y) || y.Contains(x);
        }

        private async Task<JokasoModelMaster?> ResolveModelAsync(JokasoAssignment assignment, JokasoAssignmentResult result)
        {
            if (assignment.HasInspector)
            {
                assignment.Inspector = assignment.Inspector!.Trim();
                if (assignment.Inspector.Length > InspectorMaxLength)
                    result.Errors.Add($"担当者名は{InspectorMaxLength}文字以内で指定してください。");
            }

            if (assignment.ClearModel || !assignment.JokasoModelMasterId.HasValue) return null;

            var model = await _context.JokasoModelMasters.FirstOrDefaultAsync(m => m.Id == assignment.JokasoModelMasterId.Value);
            if (model == null || !model.IsActive)
                result.Errors.Add("指定された型式が見つかりません（削除済み・旧版の可能性があります）。");
            return model;
        }

        private async Task<bool> ApplyCoreAsync(JokasoMaster master, JokasoAssignment assignment, JokasoModelMaster? model)
        {
            bool changed = false;

            if (assignment.HasInspector && master.AssignedInspector != assignment.Inspector)
            {
                master.AssignedInspector = assignment.Inspector!;
                changed = true;
            }

            if (assignment.HasModelChange)
            {
                int? newModelId = assignment.ClearModel ? null : model?.Id;
                if (master.JokasoModelMasterId != newModelId)
                {
                    await FreezeExistingRecordsAsync(master);
                    master.JokasoModelMasterId = newModelId;
                    master.JokasoModelMaster = assignment.ClearModel ? null : model;
                    changed = true;
                }
            }

            return changed;
        }

        /// <summary>
        /// 型式未記録の既存点検記録を、変更前の型式で固定する（過去の報告書の内容を変えないため）。
        /// </summary>
        private async Task FreezeExistingRecordsAsync(JokasoMaster master)
        {
            if (master.Id == 0 || master.JokasoModelMasterId == null) return;
            int oldModelId = master.JokasoModelMasterId.Value;

            await _context.InspectionRecords
                .Where(r => r.JokasoMasterId == master.Id && r.JokasoModelMasterId == null)
                .ExecuteUpdateAsync(u => u.SetProperty(r => r.JokasoModelMasterId, oldModelId));
        }
    }
}
