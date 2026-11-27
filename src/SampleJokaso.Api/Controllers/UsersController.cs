using SampleJokaso.Core.Entities;
using SampleJokaso.Core.Security;
using SampleJokaso.Infrastructure.Data;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using System.Security.Claims;
using SampleJokaso.Infrastructure.Services;

namespace SampleJokaso.Api.Controllers
{
    /// <summary>担当者アカウントの管理（管理者のみ）。追加・パスワード再設定・利用停止／再開・削除。</summary>
    [Authorize(Roles = "Administrator")]
    public class UsersController : Controller
    {
        private readonly JokasoDbContext _db;

        public UsersController(JokasoDbContext db)
        {
            _db = db;
        }

        private string? CurrentUserName => User.FindFirstValue(ClaimTypes.Name);

        private int CurrentUserId => int.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var id) ? id : 0;

        public async Task<IActionResult> Index()
        {
            ViewBag.Users = await _db.AppUsers.AsNoTracking().OrderBy(u => u.Id).ToListAsync();
            ViewBag.CurrentUserId = CurrentUserId;
            return View();
        }

        [HttpPost, ValidateAntiForgeryToken]
        public async Task<IActionResult> Create(string username, string displayName, string password, bool isAdmin, bool isViewer = false, bool isOffice = false)
        {
            username = (username ?? "").Trim();
            displayName = (displayName ?? "").Trim();
            if (username.Length == 0 || username.Length > 64) return Fail("IDを入力してください（64文字まで）。");
            if (PasswordPolicy.Validate(password) is { } pwMsg) return Fail(pwMsg);
            if (await _db.AppUsers.AnyAsync(u => u.Username == username)) return Fail("同じIDがすでにあります。");

            _db.AppUsers.Add(new AppUser
            {
                Username = username,
                DisplayName = displayName.Length == 0 ? username : displayName,
                PasswordHash = PasswordHasher.Hash(password!),
                Role = isAdmin ? AppUserRole.Administrator : isOffice ? AppUserRole.Office : isViewer ? AppUserRole.Viewer : AppUserRole.FieldWorker,
            });
            AuditHelper.Add(_db, CurrentUserName, "アカウントの追加", $"{(displayName.Length == 0 ? username : displayName)}（ID {username}）", isAdmin ? "権限：管理者" : isOffice ? "権限：事務員" : isViewer ? "権限：元請け（見るだけ）" : "権限：現場担当者");
            await _db.SaveChangesAsync();
            TempData["Message"] = $"「{(displayName.Length == 0 ? username : displayName)}」さんのアカウントを追加しました。";
            return RedirectToAction(nameof(Index));
        }

        [HttpPost, ValidateAntiForgeryToken]
        public async Task<IActionResult> ResetPassword(int id, string newPassword)
        {
            if (PasswordPolicy.Validate(newPassword) is { } pwMsg2) return Fail(pwMsg2);
            var user = await _db.AppUsers.FindAsync(id);
            if (user == null) return Fail("アカウントが見つかりません。");
            user.PasswordHash = PasswordHasher.Hash(newPassword!);
            AuditHelper.Add(_db, CurrentUserName, "パスワードの変更", $"{user.DisplayName}（ID {user.Username}）");
            await _db.SaveChangesAsync();
            TempData["Message"] = $"「{user.DisplayName}」さんのパスワードを変更しました。";
            return RedirectToAction(nameof(Index));
        }

        /// <summary>利用停止／再開。停止すると、ログイン中のアプリも次の通信でログアウトされる。</summary>
        [HttpPost, ValidateAntiForgeryToken]
        public async Task<IActionResult> SetActive(int id, bool active)
        {
            var user = await _db.AppUsers.FindAsync(id);
            if (user == null) return Fail("アカウントが見つかりません。");
            if (!active && await WouldLoseLastAdminAsync(user)) return Fail("最後の管理者は停止できません。");
            if (!active && user.Id == CurrentUserId) return Fail("ログイン中の自分のアカウントは停止できません。");
            user.IsActive = active;
            AuditHelper.Add(_db, CurrentUserName, active ? "アカウントの再開" : "アカウントの停止", $"{user.DisplayName}（ID {user.Username}）");
            await _db.SaveChangesAsync();
            TempData["Message"] = $"「{user.DisplayName}」さんを{(active ? "再開" : "停止")}しました。";
            return RedirectToAction(nameof(Index));
        }

        [HttpPost, ValidateAntiForgeryToken]
        public async Task<IActionResult> Delete(int id)
        {
            var user = await _db.AppUsers.FindAsync(id);
            if (user == null) return Fail("アカウントが見つかりません。");
            if (user.Id == CurrentUserId) return Fail("ログイン中の自分のアカウントは削除できません。");
            if (await WouldLoseLastAdminAsync(user)) return Fail("最後の管理者は削除できません。");
            _db.AppUsers.Remove(user);
            AuditHelper.Add(_db, CurrentUserName, "アカウントの削除", $"{user.DisplayName}（ID {user.Username}）");
            await _db.SaveChangesAsync();
            TempData["Message"] = $"「{user.DisplayName}」さんのアカウントを削除しました。";
            return RedirectToAction(nameof(Index));
        }

        /// <summary>
        /// 表示名の変更。表示名は、担当者名として、管理簿・日報・点検記録に使われるため、
        /// 「過去の記録も新しい名前に直す」をオンにすると、担当に割り当てた現場と、点検記録の担当者名も、いっしょに直す。
        /// </summary>
        [HttpPost, ValidateAntiForgeryToken]
        public async Task<IActionResult> Rename(int id, string displayName, bool cascade)
        {
            displayName = (displayName ?? "").Trim();
            if (displayName.Length == 0 || displayName.Length > 64) return Fail("表示名を入力してください（64文字まで）。");
            var user = await _db.AppUsers.FindAsync(id);
            if (user == null) return Fail("アカウントが見つかりません。");
            var old = user.DisplayName;
            if (old == displayName) return Fail("表示名が、変わっていません。");
            if (await _db.AppUsers.AnyAsync(u => u.Id != id && u.DisplayName == displayName)) return Fail("同じ表示名が、すでにあります。");

            await using var tx = await _db.Database.BeginTransactionAsync();
            user.DisplayName = displayName;
            await _db.SaveChangesAsync();

            int masters = 0, records = 0;
            if (cascade)
            {
                masters = await _db.JokasoMasters.Where(j => j.AssignedInspector == old).ExecuteUpdateAsync(s => s.SetProperty(j => j.AssignedInspector, displayName));
                records = await _db.InspectionRecords.Where(r => r.InspectorName == old).ExecuteUpdateAsync(s => s.SetProperty(r => r.InspectorName, displayName));
            }
            AuditHelper.Add(_db, CurrentUserName, "表示名の変更", $"{old} → {displayName}（ID {user.Username}）",
                cascade ? $"担当の現場 {masters}件・点検記録 {records}件の担当者名も、新しい名前に直しました" : "過去の記録の担当者名は、そのままです");
            await _db.SaveChangesAsync();
            await tx.CommitAsync();

            TempData["Message"] = cascade
                ? $"表示名を「{old}」から「{displayName}」に変えました（担当の現場 {masters}件・点検記録 {records}件も、直しました）。"
                : $"表示名を「{old}」から「{displayName}」に変えました。";
            return RedirectToAction(nameof(Index));
        }

        /// <summary>2段階認証の解除（スマホをなくして、回復コードもないとき）。次のログインで、登録し直す。解除すると、その人のアプリのログインも、無効になる。</summary>
        [HttpPost, ValidateAntiForgeryToken]
        public async Task<IActionResult> ResetTwoFactor(int id)
        {
            var user = await _db.AppUsers.FindAsync(id);
            if (user == null) return Fail("アカウントが見つかりません。");
            user.TotpEnabled = false; user.TotpSecret = null; user.TotpStamp = null; user.RecoveryHashes = null; user.TotpLastStep = 0;
            AuditHelper.Add(_db, CurrentUserName, "2段階認証の解除", $"{user.DisplayName}（ID {user.Username}）");
            await _db.SaveChangesAsync();
            TempData["Message"] = $"「{user.DisplayName}」さんの2段階認証を解除しました。次のログインで、登録し直してもらいます。";
            return RedirectToAction(nameof(Index));
        }

        private static string RoleName(AppUserRole r) => r == AppUserRole.Administrator ? "管理者" : r == AppUserRole.Office ? "事務員" : r == AppUserRole.Viewer ? "元請け（見るだけ）" : "現場担当者";

        /// <summary>権限（役割）の変更。消して作り直さずに、管理者・事務員・現場担当者・元請けを切り替える。変更は、ログイン中のブラウザにも、次の操作で効く。</summary>
        [HttpPost, ValidateAntiForgeryToken]
        public async Task<IActionResult> SetRole(int id, AppUserRole role)
        {
            if (!Enum.IsDefined(role)) return Fail("権限が正しくありません。");
            var user = await _db.AppUsers.FindAsync(id);
            if (user == null) return Fail("アカウントが見つかりません。");
            if (user.Role == role) return Fail("権限が、変わっていません。");
            if (user.Id == CurrentUserId) return Fail("ログイン中の自分の権限は変えられません（ほかの管理者に頼んでください）。");
            if (role != AppUserRole.Administrator && await WouldLoseLastAdminAsync(user)) return Fail("最後の管理者の権限は変えられません。");
            var old = user.Role;
            user.Role = role;
            AuditHelper.Add(_db, CurrentUserName, "権限の変更", $"{user.DisplayName}（ID {user.Username}）", $"{RoleName(old)} → {RoleName(role)}");
            await _db.SaveChangesAsync();
            TempData["Message"] = $"「{user.DisplayName}」さんの権限を、{RoleName(old)}から{RoleName(role)}に変えました。";
            return RedirectToAction(nameof(Index));
        }

        private async Task<bool> WouldLoseLastAdminAsync(AppUser user) =>
            user.Role == AppUserRole.Administrator && user.IsActive &&
            !await _db.AppUsers.AnyAsync(u => u.Id != user.Id && u.Role == AppUserRole.Administrator && u.IsActive);

        private IActionResult Fail(string message)
        {
            TempData["Error"] = message;
            return RedirectToAction(nameof(Index));
        }
    }
}
