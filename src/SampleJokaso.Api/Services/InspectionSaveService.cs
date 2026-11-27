using System.Collections.Concurrent;
using System.Security.Claims;
using SampleJokaso.Core.Entities;
using SampleJokaso.Infrastructure.Data;
using SampleJokaso.Infrastructure.Services;
using Microsoft.EntityFrameworkCore;

namespace SampleJokaso.Api.Services
{
    /// <summary>
    /// 点検の保存の入口（サーバー）。Web（InspectionController）とアプリの同期（SyncController）は、どちらも、ここを通す。
    /// 決まりを1か所にまとめて、Web とアプリで、ずれないようにする。
    ///   1. 同じ浄化槽の保存は、1件ずつ順番に受ける（二度押し・同時の送信で、同じ月の点検が2件できないように）
    ///   2. 点検日・同時保存・確定を確かめる（InspectionSaveGuard）
    ///   3. 管理者が、点検日をすぎてから直したら、変更履歴に残す
    ///   4. 保存（InspectionUpsertService）と、ブロワー故障の案件の自動作成
    /// </summary>
    public class InspectionSaveService
    {
        private static readonly ConcurrentDictionary<int, SemaphoreSlim> Locks = new();

        private readonly InspectionUpsertService _upsert;

        public InspectionSaveService(InspectionUpsertService upsert) => _upsert = upsert;

        /// <summary>保存の結果。Status：200＝保存した／409＝ほかの人が先に保存した／422＝点検日・確定のため断った</summary>
        public record Outcome(int Status, string? Message);

        public async Task<Outcome> SaveAsync(JokasoDbContext ctx, InspectionInputViewModel model, ClaimsPrincipal user, bool fromApp)
        {
            var gate = Locks.GetOrAdd(model.JokasoMasterId, _ => new SemaphoreSlim(1, 1));
            await gate.WaitAsync();
            try
            {
                var now = DateTime.Now;
                bool isAdmin = user.IsInRole("Administrator");
                var editedAt = now;
                if (fromApp)
                {
                    // 端末で押した日時（新しいアプリは SavedAt、古いアプリは RecordedAt）。先の時刻は、端末の時計のずれとして、サーバーの今にする
                    var t = model.SavedAt ?? model.RecordedAt;
                    if (t.HasValue && t.Value <= now.AddMinutes(10)) editedAt = t.Value;
                }
                else
                {
                    // Web の画面は、これらを送らない。送られても使わない（保存した時刻は、サーバーの今にする）
                    model.SavedAt = null; model.RecordedAt = null; model.StartedAt = null; model.SelectedJokasoModelMasterId = null;
                }

                var check = await InspectionSaveGuard.CheckAsync(ctx, model, isAdmin, editedAt, now);
                if (check.Kind == InspectionSaveGuard.Kind.Conflict) return new(409, check.Message);
                if (check.Kind != InspectionSaveGuard.Kind.Ok) return new(422, check.Message);

                var me = user.FindFirstValue(ClaimTypes.Name);
                var (targetYear, targetMonth) = InspectionUpsertService.ResolveTarget(model);
                if (check.Existing != null && isAdmin && check.Existing.InspectionDate.Date < now.Date)
                {
                    var place = await ctx.JokasoMasters.AsNoTracking().Where(j => j.Id == model.JokasoMasterId).Select(j => j.Address + " " + j.ClientName).FirstOrDefaultAsync();
                    AuditHelper.Add(ctx, me, "点検の修正（管理者）", $"{place}／令和{targetYear - 2018}年度 {targetMonth}月度",
                        $"点検日 {check.Existing.InspectionDate:yyyy/M/d} の点検を、あとから修正しました{(fromApp ? "（アプリ）" : "")}");
                }

                await _upsert.UpsertAsync(ctx, model, me);

                // 総合判定「ブロワ不良」なら、ブロワー故障の案件を自動で作る（対応中の案件がすでにあれば作らない）
                await BlowerCaseHelper.EnsureForRecordAsync(ctx, model.JokasoMasterId, targetYear, targetMonth);
                return new(200, null);
            }
            finally
            {
                gate.Release();
            }
        }
    }
}
