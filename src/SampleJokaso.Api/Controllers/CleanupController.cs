using System.Security.Claims;
using SampleJokaso.Api.Services;
using SampleJokaso.Infrastructure.Data;
using SampleJokaso.Infrastructure.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace SampleJokaso.Api.Controllers
{
    /// <summary>
    /// テストデータの消去（管理者のみ）。本番のデータを入れる前に、1回だけ使う想定。
    /// 消す前に、自動でバックアップを取り（取れなければ、消さない）、「消去」と入力したときだけ、実行する。型式マスターは、消さない。
    /// </summary>
    [Authorize(Roles = "Administrator")]
    public class CleanupController : Controller
    {
        private readonly JokasoDbContext _db;
        private readonly BackupService _backup;
        private readonly BlowerPhotoStore _photos;
        private readonly RequestPhotoStore _requestPhotos;

        public CleanupController(JokasoDbContext db, BackupService backup, BlowerPhotoStore photos, RequestPhotoStore requestPhotos)
        {
            _db = db;
            _backup = backup;
            _photos = photos;
            _requestPhotos = requestPhotos;
        }

        private string? CurrentUserName => User.FindFirstValue(ClaimTypes.Name);
        private int CurrentUserId => int.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var id) ? id : 0;

        [HttpGet("/Cleanup")]
        public async Task<IActionResult> Index()
        {
            ViewBag.Customers = await _db.JokasoMasters.CountAsync();
            ViewBag.Records = await _db.InspectionRecords.CountAsync();
            ViewBag.Requests = await _db.ClientRequests.CountAsync();
            ViewBag.Cases = await _db.BlowerCases.CountAsync();
            ViewBag.Photos = await _db.BlowerCasePhotos.CountAsync();
            ViewBag.Audits = await _db.AuditLogs.CountAsync();
            ViewBag.OtherUsers = await _db.AppUsers.CountAsync(u => u.Id != CurrentUserId);
            ViewBag.Models = await _db.JokasoModelMasters.CountAsync();
            return View();
        }

        [HttpPost("/Cleanup/Run")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Run(bool customers, bool blower, bool audit, bool accounts, string? confirm)
        {
            if ((confirm ?? "").Trim() != "消去")
            {
                TempData["Error"] = "確認の欄に「消去」と入力してください（何も消していません）。";
                return RedirectToAction(nameof(Index));
            }
            // 案件は、お客さんにひもづくので、お客さんを消すときは、案件も、一緒に消す
            if (customers) blower = true;
            if (!customers && !blower && !audit && !accounts)
            {
                TempData["Error"] = "消すものを、1つ以上、選んでください（何も消していません）。";
                return RedirectToAction(nameof(Index));
            }

            // 先にバックアップ。取れなければ、消さない
            string backupName;
            try
            {
                backupName = (await _backup.RunAsync("_消去前")).Name;
            }
            catch (Exception ex)
            {
                TempData["Error"] = "消す前のバックアップに失敗したため、何も消していません：" + ex.Message;
                return RedirectToAction(nameof(Index));
            }

            var done = new List<string>();
            await using (var tx = await _db.Database.BeginTransactionAsync())
            {
                if (blower)
                {
                    // 写真のファイルも消す（データベースのバックアップには、写真のファイルは入らない）
                    var photos = await _db.BlowerCasePhotos.AsNoTracking().ToListAsync();
                    foreach (var p in photos)
                    {
                        try { _photos.Delete(p); } catch { /* ファイルが、すでに無くても、続ける */ }
                    }
                    var nPhoto = await _db.BlowerCasePhotos.ExecuteDeleteAsync();
                    var nCase = await _db.BlowerCases.ExecuteDeleteAsync();
                    done.Add($"ブロワー修理の案件 {nCase}件・写真 {nPhoto}枚");
                }
                if (customers)
                {
                    // 元請けからの依頼（と、その写真）も、お客さんといっしょに消す
                    foreach (var p in await _db.ClientRequestPhotos.AsNoTracking().ToListAsync())
                    {
                        try { _requestPhotos.Delete(p); } catch { /* ファイルが、すでに無くても、続ける */ }
                    }
                    await _db.ClientRequestPhotos.ExecuteDeleteAsync();
                    var nReq = await _db.ClientRequests.ExecuteDeleteAsync();
                    if (nReq > 0) done.Add($"元請けからの依頼 {nReq}件");
                    await _db.BlowerMaintenances.ExecuteDeleteAsync();
                    var nRec = await _db.InspectionRecords.ExecuteDeleteAsync();
                    var nCus = await _db.JokasoMasters.ExecuteDeleteAsync();
                    done.Add($"お客さん {nCus}軒・点検記録 {nRec}件");
                }
                if (accounts)
                {
                    var me = CurrentUserId;
                    var nUser = await _db.AppUsers.Where(u => u.Id != me).ExecuteDeleteAsync();
                    done.Add($"アカウント {nUser}件（自分以外）");
                }
                if (audit)
                {
                    var nAudit = await _db.AuditLogs.ExecuteDeleteAsync();
                    done.Add($"変更履歴 {nAudit}件");
                }
                // 消去したことを、記録に残す（変更履歴を消したときは、この1行だけが、残る）
                AuditHelper.Add(_db, CurrentUserName, "テストデータの消去", "管理者", string.Join("、", done) + $"／直前のバックアップ：{backupName}");
                await _db.SaveChangesAsync();
                await tx.CommitAsync();
            }

            TempData["Message"] = "消去しました：" + string.Join("、", done) + $"。直前のバックアップ：{backupName}";
            return RedirectToAction(nameof(Index));
        }
    }
}
