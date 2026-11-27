using SampleJokaso.Core.Entities;

namespace SampleJokaso.Api.Services
{
    /// <summary>元請けへの「ブロワー修理のお知らせ」。管理簿の、ダッシュボードの下に出す</summary>
    public record BlowerNotice(BlowerCase Case, string Text, bool IsNew);

    public static class BlowerNoticeHelper
    {
        private static string When(DateTime d) => d.Date == DateTime.Today ? "今日" : $"{d.Month}/{d.Day}";

        /// <summary>
        /// 対応中の案件と、最近（30日）完了した案件を、新しい順に。最近（3日）動いたものは、NEW!。
        /// 文：「今日ブロワ不良がありました。修理で直る見込みです。必要であれば役場に連絡願います。」（別荘案件は、「金額◯円。許可をお願いします。」）
        /// </summary>
        public static List<BlowerNotice> Build(IEnumerable<BlowerCase> cases, int take = 40)
        {
            return cases
                .Where(c => !c.IsCancelled && (c.Stage != "完了" || (c.BilledDate.HasValue && c.BilledDate.Value >= DateTime.Today.AddDays(-30))))
                .OrderByDescending(c => c.UpdatedAt).Take(take)
                .Select(c => new BlowerNotice(c, Text(c), c.UpdatedAt >= DateTime.Now.AddDays(-3)))
                .ToList();
        }

        public static string Text(BlowerCase c)
        {
            var res = c.Resolution == BlowerCase.Replace ? "新品への交換が必要です。" : c.Resolution == BlowerCase.Repair ? "修理で直る見込みです。" : "診断中です。";
            var head = $"{When(c.ReportedDate)}ブロワ不良がありました。{res}";
            string tail = c.Resolution == null ? ""
                : c.RequiresApproval ? (c.AmountYen.HasValue ? $"金額 {c.AmountYen.Value:N0}円。" : "") + (c.ApprovedDate != null ? "許可をいただきました。" : "許可をお願いします。")
                : "必要であれば役場に連絡願います。";
            var prog = c.InstalledDate.HasValue ? $"{When(c.InstalledDate.Value)}取り付けました。" : c.RepairedDate.HasValue ? $"{When(c.RepairedDate.Value)}修理しました。" : "";
            return head + tail + (prog.Length > 0 ? "　" + prog : "");
        }
    }
}
