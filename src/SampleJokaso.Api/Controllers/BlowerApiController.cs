using System.Security.Claims;
using SampleJokaso.Core.Entities;
using SampleJokaso.Infrastructure.Data;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace SampleJokaso.Api.Controllers
{
    /// <summary>
    /// アプリ（MAUI）用：修理が終わって、取付待ちのブロワー案件の一覧。アプリで、取付の写真を送るために使う。
    /// 写真そのものの送受信は、Web版の受け口（/Blower/Photos/...）を、そのまま使う（ログインの印は、アプリのトークン）。
    /// </summary>
    [ApiController]
    [Route("api/blower")]
    public class BlowerApiController : ControllerBase
    {
        public record InstallCaseDto(int Id, int JokasoId, int ManagementNo, string Area, string Address, string ClientName,
            string BlowerModel, string Resolution, string AssignedInspector, int InstallPhotoCount);

        private readonly JokasoDbContext _db;

        public BlowerApiController(JokasoDbContext db)
        {
            _db = db;
        }

        /// <param name="everyone">true なら、全員の分。false（既定）は、ログイン中の人の担当の現場だけ</param>
        [HttpGet("install-cases")]
        public async Task<IActionResult> InstallCases(bool everyone = false)
        {
            if (User.IsInRole("Viewer")) return Forbid();   // 元請けは、アプリを使わない
            var me = User.FindFirstValue(ClaimTypes.Name) ?? "";

            // 取付待ち＝修理が終わっていて、まだ取り付けていない（取消・請求済みは除く）
            var cases = await _db.BlowerCases.AsNoTracking().Include(c => c.JokasoMaster)
                .Where(c => !c.IsCancelled && c.BilledDate == null && c.RepairedDate != null && c.InstalledDate == null)
                .ToListAsync();
            if (!everyone) cases = cases.Where(c => c.JokasoMaster != null && c.JokasoMaster.AssignedInspector == me).ToList();

            var ids = cases.Select(c => c.Id).ToList();
            var counts = (await _db.BlowerCasePhotos.AsNoTracking()
                .Where(p => ids.Contains(p.BlowerCaseId) && p.Group == BlowerCasePhoto.InstallGroup)
                .GroupBy(p => p.BlowerCaseId).Select(g => new { g.Key, N = g.Count() }).ToListAsync())
                .ToDictionary(x => x.Key, x => x.N);

            return Ok(cases
                .OrderBy(c => c.ReportedDate).ThenBy(c => c.Id)
                .Select(c => new InstallCaseDto(
                    c.Id, c.JokasoMasterId, c.JokasoMaster?.ManagementNo ?? 0, c.JokasoMaster?.Area ?? "", c.JokasoMaster?.Address ?? "", c.JokasoMaster?.ClientName ?? "",
                    c.BlowerModel ?? "", c.Resolution ?? "", c.JokasoMaster?.AssignedInspector ?? "",
                    counts.TryGetValue(c.Id, out var n) ? n : 0)));
        }
    }
}
