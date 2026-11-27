using SampleJokaso.Core.Entities;
using SampleJokaso.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace SampleJokaso.Infrastructure.Services
{
    /// <summary>
    /// 点検を保存してよいかの確かめ（サーバーだけで使う。端末のミラーDBの保存では使わない）。
    /// Web（InspectionController）・アプリの同期（SyncController）の、どちらの保存も、ここを通す。
    ///   ・点検日：明日以降は断る（確定の判断と、前回の点検の判定が、狂うため）。
    ///   ・同時保存：入力画面を開いたあとに、ほかの人が保存していたら、止める（黙って上書きしない）。同じ画面からの押し直しは、止めない。
    ///   ・確定：点検日の翌日からは、管理者以外は直せない（画面のボタンを隠すだけでなく、サーバーでも断る）。
    ///     アプリが圏外で保存して、翌日に届いた点検は、端末で保存した日時（SavedAt）で判断する。
    /// </summary>
    public static class InspectionSaveGuard
    {
        public enum Kind { Ok, Conflict, Locked, BadDate }

        public record Result(Kind Kind, string? Message, InspectionRecord? Existing);

        /// <param name="editedAt">この保存を押した日時。Web はサーバーの今。アプリは端末で押した日時（先の時刻は、サーバーの今に直してから渡す）</param>
        public static async Task<Result> CheckAsync(JokasoDbContext ctx, InspectionInputViewModel model, bool isAdmin, DateTime editedAt, DateTime now)
        {
            var date = model.InspectionDate == default ? now : model.InspectionDate;
            if (date.Date > now.Date)
                return new(Kind.BadDate, $"点検日（{date:yyyy/M/d}）が、明日以降になっています。点検日を確かめてください。", null);
            if (date.Year < 2000)
                return new(Kind.BadDate, $"点検日（{date:yyyy/M/d}）が、正しくありません。点検日を確かめてください。", null);

            var (targetYear, targetMonth) = InspectionUpsertService.ResolveTarget(model);
            var existing = await InspectionUpsertService.QueryRecords(ctx, model.JokasoMasterId, targetYear, targetMonth)
                .AsNoTracking()
                .OrderByDescending(r => r.InspectionDate)
                .ThenByDescending(r => r.Id)
                .FirstOrDefaultAsync();
            if (existing == null) return new(Kind.Ok, null, null);

            // 開いたときの回数（古いアプリ・古い画面は送らない＝見張らない）と違い、ほかの画面からの保存なら、止める
            bool samePage = !string.IsNullOrEmpty(model.SaveToken) && model.SaveToken == existing.LastSaveToken;
            if (model.SaveVersion.HasValue && model.SaveVersion.Value != existing.SaveVersion && !samePage)
            {
                var who = string.IsNullOrWhiteSpace(existing.LastSavedBy) ? "ほかの人" : $"{existing.LastSavedBy}さん";
                return new(Kind.Conflict,
                    $"この点検は、入力画面を開いたあとに、{who}が保存しています。上書きしないように、保存を止めました。\n画面を閉じて、開き直し、内容を確かめてから、入れ直してください。", existing);
            }

            if (!isAdmin && existing.InspectionDate.Date < editedAt.Date)
                return new(Kind.Locked,
                    $"この点検（点検日 {existing.InspectionDate:yyyy/M/d}）は、点検日の翌日から確定しています。直すときは、管理者に頼んでください。", existing);

            return new(Kind.Ok, null, existing);
        }
    }
}
