using SampleJokaso.Core.Entities;
using SampleJokaso.Infrastructure.Data;

namespace SampleJokaso.Infrastructure.Services
{
    /// <summary>
    /// 変更履歴（AuditLog）への記録。呼び出し側の SaveChanges でいっしょに保存される。
    /// 消す・直す・戻すなど、あとから「誰が、いつ、何を」確かめたい操作で使う。
    /// </summary>
    public static class AuditHelper
    {
        public static void Add(JokasoDbContext ctx, string? user, string action, string target, string? detail = null)
        {
            ctx.AuditLogs.Add(new AuditLog
            {
                At = DateTime.Now,
                UserName = string.IsNullOrWhiteSpace(user) ? "システム" : user.Trim(),
                Action = action,
                Target = target,
                Detail = string.IsNullOrWhiteSpace(detail) ? null : detail,
            });
        }
    }
}
