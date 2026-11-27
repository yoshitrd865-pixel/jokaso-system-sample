using SampleJokaso.Core.Entities;
using SampleJokaso.Infrastructure.Data;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace SampleJokaso.Api.Controllers
{
    /// <summary>
    /// 日報（Web版）。その日の点検を、地区ごとの件数と、合計で見る。
    /// 作業員は、<b>自分の分の、地区別の件数と合計だけ</b>（時刻・お客さんの名前は出さない）。
    /// 時刻（開始・完了）と、点検の一覧は、<b>管理者・事務員だけ</b>が見られる（サーバー側で、出し分ける）。
    /// </summary>
    [Route("DailyReport")]
    public class DailyReportController : Controller
    {
        private readonly JokasoDbContext _db;

        public DailyReportController(JokasoDbContext db)
        {
            _db = db;
        }

        public sealed record AreaRow(string Area, int Count, string Span);
        public sealed record InspectorRow(string Name, int Count, string Span);
        public sealed record DetailRow(string Start, string End, string Inspector, string Area, string Address, string Client, string Status);

        public sealed class DailyReportViewModel
        {
            public DateTime Date { get; set; }
            public bool IsAdmin { get; set; }
            /// <summary>見ている担当者。管理者が「全員」を選んだときは、空</summary>
            public string Inspector { get; set; } = "";
            public List<string> InspectorNames { get; set; } = new();
            public int Total { get; set; }
            public string? Span { get; set; }                 // 管理者だけ
            public List<AreaRow> Areas { get; set; } = new();
            public List<InspectorRow> Inspectors { get; set; } = new();   // 管理者が「全員」を選んだときだけ
            public List<DetailRow> Details { get; set; } = new();         // 管理者だけ
            /// <summary>回ったお客様の名前（時間順。時刻は出さない）。作業員向け</summary>
            public List<string> Visits { get; set; } = new();
        }

        [HttpGet("")]
        public async Task<IActionResult> Index(string? date, string? inspector)
        {
            bool isAdmin = User.IsInRole("Administrator") || User.IsInRole("Office");   // 管理者・事務員だけが、時刻と一覧を見られる
            var day = DateTime.TryParse(date, out var d) ? d.Date : DateTime.Today;

            // 作業員は、ログインした本人の分だけ（パラメーターで、他の人の分は見られない）
            string who = isAdmin ? (inspector ?? "").Trim() : (User.Identity?.Name ?? "");

            var names = await _db.AppUsers.AsNoTracking()
                .Where(u => u.IsActive && u.Role != AppUserRole.Viewer)
                .OrderBy(u => u.Id).Select(u => u.DisplayName).Distinct().ToListAsync();

            var next = day.AddDays(1);
            var query = _db.InspectionRecords.AsNoTracking()
                .Include(r => r.JokasoMaster)
                .Where(r => r.InspectionDate >= day && r.InspectionDate < next);
            if (who.Length > 0) query = query.Where(r => r.InspectorName == who);
            var rows = await query.ToListAsync();

            var vm = new DailyReportViewModel
            {
                Date = day,
                IsAdmin = isAdmin,
                Inspector = who,
                InspectorNames = names,
                Total = rows.Count,
            };

            static string T(DateTime? t) => t.HasValue ? t.Value.ToString("HH:mm") : "－";
            static string SpanOf(IEnumerable<DateTime?> times)
            {
                var list = times.Where(t => t.HasValue).Select(t => t!.Value.ToString("HH:mm")).OrderBy(t => t).ToList();
                if (list.Count == 0) return "－";
                return list.First() == list.Last() ? list.First() : $"{list.First()} 〜 {list.Last()}";
            }

            vm.Areas = rows
                .GroupBy(r => string.IsNullOrWhiteSpace(r.JokasoMaster?.Area) ? "（地区未設定）" : r.JokasoMaster!.Area)
                .Select(g => new AreaRow(g.Key, g.Count(), isAdmin ? SpanOf(g.SelectMany(r => new[] { r.StartedAt, r.RecordedAt })) : ""))
                .OrderBy(a => a.Area)
                .ToList();

            // 回ったお客様の名前だけ、時間順に（時刻は出さない）
            vm.Visits = rows
                .OrderBy(r => r.RecordedAt ?? r.StartedAt ?? r.InspectionDate)
                .Select(r => r.JokasoMaster?.ClientName ?? "")
                .Where(n => n.Length > 0)
                .ToList();

            if (isAdmin)
            {
                vm.Span = SpanOf(rows.SelectMany(r => new[] { r.StartedAt, r.RecordedAt }));
                if (who.Length == 0)
                {
                    vm.Inspectors = rows
                        .GroupBy(r => string.IsNullOrWhiteSpace(r.InspectorName) ? "（担当者なし）" : r.InspectorName)
                        .Select(g => new InspectorRow(g.Key, g.Count(), SpanOf(g.SelectMany(r => new[] { r.StartedAt, r.RecordedAt }))))
                        .OrderBy(i => i.Name)
                        .ToList();
                }
                vm.Details = rows
                    .OrderBy(r => r.RecordedAt ?? r.StartedAt ?? r.InspectionDate)
                    .Select(r => new DetailRow(T(r.StartedAt), T(r.RecordedAt), r.InspectorName, r.JokasoMaster?.Area ?? "",
                        r.JokasoMaster?.Address ?? "", r.JokasoMaster?.ClientName ?? "",
                        string.Join("・", (r.OverallStatus ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))))
                    .ToList();
            }

            return View(vm);
        }
    }
}
