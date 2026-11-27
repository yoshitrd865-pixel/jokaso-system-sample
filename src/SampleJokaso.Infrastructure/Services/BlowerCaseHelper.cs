using System.Text.RegularExpressions;
using SampleJokaso.Core.Entities;
using SampleJokaso.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace SampleJokaso.Infrastructure.Services
{
    /// <summary>
    /// 点検で総合判定「ブロワ不良」が付いたら、ブロワー故障の案件を自動で作る（サーバー側の保存処理から呼ぶ）。
    /// その現場に、対応中の案件がすでにあれば、重ねて作らない（直るまで、毎回の点検で「不良」が付くため）。
    /// </summary>
    public static class BlowerCaseHelper
    {
        // 所見欄の「【ブロワ不良】型番：」以降、改行または次の【】ラベルまでを型番として拾う
        private static readonly Regex ModelInRemarks = new(@"【ブロワ不良】型番[：:]\s*([^\n【]*)");

        public static async Task EnsureForRecordAsync(JokasoDbContext ctx, int jokasoId, int targetYear, int targetMonth)
        {
            var record = await InspectionUpsertService.QueryRecords(ctx, jokasoId, targetYear, targetMonth)
                .AsNoTracking()
                .OrderByDescending(r => r.InspectionDate).ThenByDescending(r => r.Id)
                .FirstOrDefaultAsync();
            // 総合判定「ブロワ不良」、または、補修部品が「不良」（画面の連動がずれていても、取りこぼさないため）
            if (record == null || (record.OverallStatus?.Contains("ブロワ不良") != true && record.Blower_Parts != "不良")) return;

            bool hasOpen = await ctx.BlowerCases.AnyAsync(c => c.JokasoMasterId == jokasoId && !c.IsCancelled && c.InstalledDate == null);
            if (hasOpen) return;

            var master = await ctx.JokasoMasters.AsNoTracking().FirstOrDefaultAsync(j => j.Id == jokasoId);
            var model = ModelInRemarks.Match(record.Remarks ?? "").Groups[1].Value.Trim();
            if (string.IsNullOrEmpty(model)) model = master?.CurrentBlowerModel ?? "";

            ctx.BlowerCases.Add(new BlowerCase
            {
                JokasoMasterId = jokasoId,
                InspectionRecordId = record.Id,
                ReportedDate = record.InspectionDate.Date,
                BlowerModel = model,
            });
            await ctx.SaveChangesAsync();
        }
    }
}
