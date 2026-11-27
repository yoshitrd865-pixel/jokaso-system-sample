using System.Security.Claims;
using SampleJokaso.Api.Services;
using SampleJokaso.Infrastructure.Data;
using SampleJokaso.Infrastructure.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace SampleJokaso.Api.Controllers
{
    /// <summary>バックアップの状況・手動のバックアップ・「年度まるごと」のダウンロード（管理者のみ）。</summary>
    [Authorize(Roles = "Administrator,Office")]
    public class BackupController : Controller
    {
        private readonly BackupService _backup;
        private readonly BackupBundleService _bundle;
        private readonly OffsiteBackupService _offsite;
        private readonly JokasoDbContext _db;

        public BackupController(BackupService backup, BackupBundleService bundle, OffsiteBackupService offsite, JokasoDbContext db)
        {
            _backup = backup;
            _bundle = bundle;
            _offsite = offsite;
            _db = db;
        }

        public IActionResult Index()
        {
            ViewBag.Backups = _backup.List();
            ViewBag.Usage = _backup.GetUsage();
            ViewBag.LastError = _backup.LastError;
            ViewBag.OffsiteConfigured = _offsite.IsConfigured;
            ViewBag.OffsiteBucket = _offsite.BucketName;
            ViewBag.Offsite = _offsite.GetStatus();
            ViewBag.LastDownloadUtc = _backup.LastEverythingDownloadUtc();
            ViewBag.FiscalYear = DateTime.UtcNow.AddHours(9).Month < 6 ? DateTime.UtcNow.AddHours(9).Year - 1 : DateTime.UtcNow.AddHours(9).Year;
            return View();
        }

        [HttpPost]
        public async Task<IActionResult> Run()
        {
            try
            {
                var b = await _backup.RunAsync();
                TempData["Message"] = $"バックアップを作りました（{b.CreatedJst:M/d H:mm}、{b.Bytes / 1024.0 / 1024.0:0.0}MB）。";
                if (_offsite.IsConfigured)
                {
                    var o = await _offsite.RunAsync();
                    if (o.LastError != null) TempData["Error"] = "外部（R2）への保存に失敗しました: " + o.LastError;
                }
            }
            catch (Exception ex)
            {
                TempData["Error"] = "バックアップに失敗しました: " + ex.Message;
            }
            return RedirectToAction(nameof(Index));
        }

        /// <summary>
        /// バックアップに戻す（復元）。管理者のみ。
        /// 1) 復元の前に、「復元前」のバックアップを自動で取る（押し間違えても、元に戻せる）
        /// 2) バックアップの内容を、いまのデータベースへ書き戻す
        /// 3) ログインのアカウントと、変更履歴は、いまのものを残す（復元で、ログインできなくならないように）
        /// </summary>
        [HttpPost]
        [Authorize(Roles = "Administrator")]   // 復元は、管理者だけ（事務員は、できない）
        public async Task<IActionResult> Restore(string name, string confirm)
        {
            if (confirm != "復元") { TempData["Error"] = "確認の文字（復元）が、入力されなかったため、復元しませんでした。"; return RedirectToAction(nameof(Index)); }
            string path;
            try { path = _backup.PathOf(name); } catch { return BadRequest(); }
            if (!System.IO.File.Exists(path)) { TempData["Error"] = "そのバックアップは、見つかりません。"; return RedirectToAction(nameof(Index)); }

var who = User.FindFirstValue(ClaimTypes.Name);
            BackupService.BackupFile? before = null;
            var restored = false;
            try
            {
                // 1) 復元の前の状態を、バックアップしておく（これが取れなければ、復元しない）
                before = await _backup.RunAsync("_復元前");

                // 2) いまのアカウントと変更履歴を、手元に控える
                var users = await _db.AppUsers.AsNoTracking().ToListAsync();
                var logs = await _db.AuditLogs.AsNoTracking().ToListAsync();

                // 3) 書き戻す。バックアップが、古い版のデータベースなら、いまの版まで、更新する
                _backup.RestoreDatabaseFrom(path);
                restored = true;
                _db.ChangeTracker.Clear();
                await _db.Database.MigrateAsync();

                // 4) アカウントと変更履歴は、いまのものに戻す（Id も、そのまま）。1つのまとまりで行い、失敗したら巻き戻す
                await using (var tx = await _db.Database.BeginTransactionAsync())
                {
                    _db.AppUsers.RemoveRange(await _db.AppUsers.ToListAsync());
                    _db.AuditLogs.RemoveRange(await _db.AuditLogs.ToListAsync());
                    await _db.SaveChangesAsync();
                    _db.ChangeTracker.Clear();

                    _db.AppUsers.AddRange(users);
                    _db.AuditLogs.AddRange(logs);
                    await _db.SaveChangesAsync();
                    _db.ChangeTracker.Clear();

                    var picked = _backup.List().FirstOrDefault(b => b.Name == name);
                    AuditHelper.Add(_db, who, "バックアップの復元", picked != null ? $"{picked.CreatedJst:yyyy/M/d H:mm} のバックアップ" : name,
                        $"復元の前の状態は、バックアップ（{before.Name}）に残してあります");
                    await _db.SaveChangesAsync();
                    await tx.CommitAsync();
                }

                var when = _backup.List().FirstOrDefault(b => b.Name == name)?.CreatedJst.ToString("M月d日 H:mm") ?? name;
                TempData["Message"] = $"{when} のバックアップに戻しました。復元の前の状態は、「復元前」のバックアップに残してあります。";
            }
            catch (Exception ex)
            {
                // 書き戻したあとで失敗したときは、復元の前に取っておいたバックアップへ、自動で戻す
                var note = "";
                if (restored && before != null)
                {
                    try
                    {
                        _backup.RestoreDatabaseFrom(_backup.PathOf(before.Name));
                        _db.ChangeTracker.Clear();
                        note = "（途中で失敗したため、復元の前の状態に、自動で戻しました）";
                    }
                    catch (Exception ex2)
                    {
                        note = "（自動で戻すのにも失敗しました。バックアップ " + before.Name + " から、戻してください: " + ex2.Message + "）";
                    }
                }
                TempData["Error"] = "復元に失敗しました: " + ex.Message + note;
            }
            return RedirectToAction(nameof(Index));
        }

        /// <summary>サーバーの外（R2）へ、いますぐ送る</summary>
        [HttpPost]
        public async Task<IActionResult> Offsite()
        {
            if (!_offsite.IsConfigured) { TempData["Error"] = "外部保存の設定がありません。"; return RedirectToAction(nameof(Index)); }
            var o = await _offsite.RunAsync();
            if (o.LastError == null) TempData["Message"] = $"外部（R2）に保存しました（写真 {o.PhotosUploaded}枚を、新しく送信）。";
            else TempData["Error"] = "外部（R2）への保存に失敗しました: " + o.LastError;
            return RedirectToAction(nameof(Index));
        }

        /// <summary>サーバーに残してあるバックアップ（データベース）を、ダウンロードする</summary>
        [HttpGet("/Backup/Download")]
        [Authorize(Roles = "Administrator")]   // データベースそのもの（アカウントも入っている）は、管理者だけ
        public IActionResult Download(string name)
        {
            string path;
            try { path = _backup.PathOf(name); } catch { return BadRequest(); }
            if (!System.IO.File.Exists(path)) return NotFound();
            return PhysicalFile(path, "application/octet-stream", name);
        }

        /// <summary>年度まるごと（管理表・報告書・故障リスト・写真帳・復旧用データベース）を、1つのZIPでダウンロードする</summary>
        [HttpPost("/Backup/Everything")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Everything(int year, string? password, string? password2)
        {
            if (year < 2020 || year > 2100) return BadRequest();
            // パスワードは、必ず付ける（12文字以上。2回入れて、打ち間違いを防ぐ。忘れると開けない）
            if (string.IsNullOrEmpty(password) || password.Length < 12)
            { TempData["Error"] = "ZIPのパスワードは、12文字以上で入れてください。"; return RedirectToAction(nameof(Index)); }
            if (password != password2)
            { TempData["Error"] = "パスワードが、2回で合っていません。もう一度、入れてください。"; return RedirectToAction(nameof(Index)); }
            var bytes = await _bundle.BuildAsync(year, password);
            SampleJokaso.Infrastructure.Services.AuditHelper.Add(_db, User.Identity?.Name, "年度まるごとのダウンロード", $"令和{year - 2018}年度", "パスワード付きのZIP");
            await _db.SaveChangesAsync();
            return File(bytes, "application/zip", $"まるごとバックアップ_R{year - 2018}_{BackupService.Jst(DateTime.UtcNow):yyyyMMdd}.zip");
        }
    }
}
