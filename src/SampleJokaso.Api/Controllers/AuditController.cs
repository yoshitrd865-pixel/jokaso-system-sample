using SampleJokaso.Infrastructure.Data;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace SampleJokaso.Api.Controllers
{
    /// <summary>変更履歴（誰が、いつ、何をしたか）を見る画面（管理者のみ）。</summary>
    [Authorize(Roles = "Administrator,Office")]
    public class AuditController : Controller
    {
        private readonly JokasoDbContext _db;

        public AuditController(JokasoDbContext db)
        {
            _db = db;
        }

        /// <param name="q">操作・対象・人・内容に含まれる文字で絞り込む</param>
        /// <param name="days">何日前までを見るか（0 なら、すべて）</param>
        public async Task<IActionResult> Index(string? q, int days = 90)
        {
            var query = _db.AuditLogs.AsNoTracking().AsQueryable();
            if (days > 0)
            {
                var since = DateTime.Now.AddDays(-days);
                query = query.Where(a => a.At >= since);
            }
            if (!string.IsNullOrWhiteSpace(q))
            {
                var t = q.Trim();
                query = query.Where(a => a.Action.Contains(t) || a.Target.Contains(t) || a.UserName.Contains(t) || (a.Detail != null && a.Detail.Contains(t)));
            }
            ViewBag.Q = q;
            ViewBag.Days = days;
            ViewBag.Total = await query.CountAsync();
            var list = await query.OrderByDescending(a => a.At).ThenByDescending(a => a.Id).Take(500).ToListAsync();
            return View(list);
        }
    }
}
