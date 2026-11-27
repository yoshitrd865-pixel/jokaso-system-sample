using System.Text.RegularExpressions;
using SampleJokaso.Core.Entities;
using SampleJokaso.Infrastructure.Data;
using SampleJokaso.Infrastructure.Services.Maui;
using Microsoft.EntityFrameworkCore;

namespace SampleJokaso.Infrastructure.Services
{
    /// <summary>
    /// 清掃指示の「回収」。前回の点検が清掃指示のとき、次の点検で、その結果を記録する。
    /// ・清掃済（シール確認）：清掃シールの日付を入力。管理簿の清掃シール日付にも反映する。
    /// ・清掃済（シールなし・槽の状態から判断）：シールの貼り忘れ等。
    /// ・未清掃・追いついていない・疑わしい（再指示）：清掃「要」を入れ直す。指示の回数が増え、報告書の所見に前回の指示日を書く。
    /// Web版（InspectionController）・アプリ（InspectionUpsertService）の保存処理から、同じ処理を呼ぶ。
    /// </summary>
    public static class CleaningFollowUpHelper
    {
        public const string SealConfirmed = "SealConfirmed";
        public const string JudgedDone = "JudgedDone";
        public const string Reissue = "Reissue";

        // 報告書の所見欄に自動で入れる文（再指示のとき）。保存し直しても重複しないよう、入れ直す前に取り除く
        private static readonly Regex AutoRemark = new(@"汚泥の引抜清掃が必要です。（前回要清掃[^）]*）[ \t]*\r?\n?");

        /// <summary>指定の点検日より前の、直近の点検が「清掃指示」のとき、その記録を返す（まだ回収されていない指示）。なければ null。</summary>
        public static async Task<InspectionRecord?> FindOpenInstructionAsync(JokasoDbContext ctx, int jokasoId, DateTime date, int? excludeRecordId)
        {
            var prev = await ctx.InspectionRecords.AsNoTracking()
                .Where(r => r.JokasoMasterId == jokasoId && r.InspectionDate < date && (excludeRecordId == null || r.Id != excludeRecordId))
                .OrderByDescending(r => r.InspectionDate).ThenByDescending(r => r.Id)
                .FirstOrDefaultAsync();
            return prev != null && LedgerQueryService.IsCleaningRequired(prev) ? prev : null;
        }

        /// <summary>入力画面に出す、前回の指示の情報（ViewModel の表示用の項目）を埋める。</summary>
        public static async Task FillViewModelAsync(JokasoDbContext ctx, InspectionInputViewModel vm, InspectionRecord? existing, DateTime date)
        {
            var prev = await FindOpenInstructionAsync(ctx, vm.JokasoMasterId, date, existing?.Id > 0 ? existing.Id : null);
            vm.PrevCleaningDate = prev?.InspectionDate.Date;
            vm.PrevCleaningCount = prev == null ? 0 : Math.Max(prev.CleaningCount, 1);
            if (existing != null)
            {
                vm.CleaningFollowUp = existing.CleaningFollowUp;
                vm.CleaningSealSeen = existing.CleaningSealSeen?.ToString("yyyy-MM-dd");
            }
        }

        /// <summary>保存前に呼ぶ。点検記録に、回収の結果・指示の回数・所見の自動文を反映し、清掃シールの日付を管理簿へ反映する（同じ DbContext の SaveChanges で保存される）。</summary>
        public static async Task ApplyAsync(JokasoDbContext ctx, InspectionRecord rec, InspectionInputViewModel model)
        {
            var prev = await FindOpenInstructionAsync(ctx, rec.JokasoMasterId, rec.InspectionDate, rec.Id > 0 ? rec.Id : null);

            var followUp = prev != null && (model.CleaningFollowUp is SealConfirmed or JudgedDone or Reissue) ? model.CleaningFollowUp : null;
            var previousSeen = rec.CleaningSealSeen;   // この点検で、前に保存したシールの日付（直したかどうかの判断に使う）
            rec.CleaningFollowUp = followUp;
            DateTime? sealSeen = followUp == SealConfirmed && DateTime.TryParse(model.CleaningSealSeen, out var sd) ? sd.Date : null;
            rec.CleaningSealSeen = sealSeen;

            // 再指示：清掃「要」を入れ直す（総合判定の「汚泥引き抜き」も合わせる）
            if (followUp == Reissue)
            {
                rec.An1_Cleaning = "要";
                rec.An2_Cleaning = "要";
                var parts = (rec.OverallStatus ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList();
                if (!parts.Contains("汚泥引き抜き")) parts.Add("汚泥引き抜き");
                rec.OverallStatus = string.Join(",", parts);
            }

            // 所見欄の自動文は、いったん取り除いて、必要なときだけ入れ直す
            rec.Remarks = AutoRemark.Replace(rec.Remarks ?? "", "").TrimEnd();
            bool instructing = LedgerQueryService.IsCleaningRequired(rec);

            if (!instructing)
            {
                rec.CleaningCount = 0;
                rec.CleaningFirstDate = null;
                rec.CleaningPrevDate = null;
            }
            else if (prev != null && followUp != SealConfirmed && followUp != JudgedDone)
            {
                // 前回の指示が続いている（再指示）
                rec.CleaningCount = Math.Max(prev.CleaningCount, 1) + 1;
                rec.CleaningFirstDate = prev.CleaningFirstDate ?? prev.InspectionDate.Date;
                rec.CleaningPrevDate = prev.InspectionDate.Date;
                var d = prev.InspectionDate;
                var text = $"汚泥の引抜清掃が必要です。（前回要清掃 {d.Month}月{d.Day}日）";
                rec.Remarks = string.IsNullOrEmpty(rec.Remarks) ? text : rec.Remarks + "\n" + text;
            }
            else
            {
                // 新しい指示（初回）。清掃済みと確認したあとに、あらためて必要になった場合も、ここ
                rec.CleaningCount = 1;
                rec.CleaningFirstDate = rec.InspectionDate.Date;
                rec.CleaningPrevDate = null;
            }

            // 清掃シールを確認した日付を、管理簿（現場の清掃シール日付）へ反映する。
            // 過去の点検を直したときに、新しい日付を、古い日付で上書きしない。
            // 反映するのは、管理簿の日付より新しいとき、または、管理簿の日付が、この点検で前に入れた日付のまま（その日付の直し）のとき
            if (sealSeen.HasValue)
            {
                var master = await ctx.JokasoMasters.FirstOrDefaultAsync(j => j.Id == rec.JokasoMasterId);
                if (master != null && (master.CleaningSealDate == null || sealSeen.Value > master.CleaningSealDate.Value.Date
                        || (previousSeen.HasValue && master.CleaningSealDate.Value.Date == previousSeen.Value.Date)))
                    master.CleaningSealDate = sealSeen.Value;
            }
        }
    }
}
