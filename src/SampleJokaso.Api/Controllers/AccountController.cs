using SampleJokaso.Infrastructure.Services;
using SampleJokaso.Api.Services;
using System.Security.Claims;
using SampleJokaso.Api.Auth;
using SampleJokaso.Core.Entities;
using SampleJokaso.Core.Security;
using SampleJokaso.Infrastructure.Data;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using QRCoder;

namespace SampleJokaso.Api.Controllers
{
    /// <summary>Web版のログイン・ログアウト・初回設定（最初の管理者アカウント作成）。</summary>
    [AllowAnonymous]
    public class AccountController : Controller
    {
        private readonly JokasoDbContext _db;
        private readonly LoginThrottle _throttle;
        private readonly TwoFactorPolicy _tf;
        private readonly IDataProtector _protector;
        private const string PendingCookie = "jokaso_2fa";
        private const string TrustCookie = "jokaso_td";
        /// <summary>信頼した端末のしるしは、アカウントごとに別（1つだと、別のアカウントでログインしたとき、前のアカウントの分が、上書きされて消える）</summary>
        private static string TrustName(AppUser user) => TrustCookie + "_" + user.Id;
        private static readonly TimeSpan PendingTime = TimeSpan.FromMinutes(10);

        public AccountController(JokasoDbContext db, LoginThrottle throttle, TwoFactorPolicy tf, IDataProtectionProvider dp)
        {
            _db = db;
            _throttle = throttle;
            _tf = tf;
            _protector = dp.CreateProtector("SampleJokaso.TwoFactor.v1");
        }

        [HttpGet]
        public async Task<IActionResult> Login(string? returnUrl = null)
        {
            // アカウントが1件もないときは、最初の管理者を作る画面へ
            if (!await _db.AppUsers.AnyAsync()) return RedirectToAction(nameof(Setup));
            // 自動ログアウト（idle）で来たときは、画面の時計のほうが、サーバーより先に切れていることがある。そのときは、ここで、ログアウトする
            if (Request.Query.ContainsKey("idle") && User.Identity?.IsAuthenticated == true) await HttpContext.SignOutAsync("Cookies");
            else if (User.Identity?.IsAuthenticated == true) return LocalRedirect(SafeUrl(returnUrl));
            ViewBag.ReturnUrl = returnUrl;
            // ログインの画面は、残さない（古い画面の、使えなくなった「しるし」で、送信が、はねられるのを防ぐ）
            Response.Headers["Cache-Control"] = "no-store, no-cache, must-revalidate";
            if (Request.Query.ContainsKey("idle")) ViewBag.Error = "しばらく使わなかったので、ログアウトしました。もう一度、ログインしてください。";
            return View();
        }

        [HttpPost, ValidateAntiForgeryToken]
        public async Task<IActionResult> Login(string username, string password, string? returnUrl = null)
        {
            username = (username ?? "").Trim();
            var ip = HttpContext.Connection.RemoteIpAddress?.ToString() ?? "";

            // 失敗が続いたIDは、しばらくロックする（正しいパスワードでも、入れない）
            if (_throttle.IsLocked(username, ip, out var wait))
            {
                AuditHelper.Add(_db, username, "ログイン拒否（ロック中）", "Web", $"接続元 {ip}");
                await _db.SaveChangesAsync();
                ViewBag.Error = LoginThrottle.Message(wait);
                ViewBag.Username = username;
                ViewBag.ReturnUrl = returnUrl;
                return View();
            }

            var user = await _db.AppUsers.FirstOrDefaultAsync(u => u.Username == username);
            if (!PasswordHasher.VerifyLogin(password ?? "", user?.PasswordHash) || !user!.IsActive)
            {
                await Task.Delay(500); // 総当たりを遅くする
                _throttle.Fail(username, ip);
                AuditHelper.Add(_db, username, "ログイン失敗", "Web", $"接続元 {ip}");
                await _db.SaveChangesAsync();
                ViewBag.Error = "IDまたはパスワードが違います。";
                ViewBag.Username = username;
                ViewBag.ReturnUrl = returnUrl;
                return View();
            }

            // 2段階認証が必要な人は、数字まで通ってから、失敗の数を戻す（パスワードが合うたびに戻ると、数字を、何度でも、試せてしまう）
            if (!_tf.IsRequiredFor(user)) _throttle.Succeed(username);
            // 保存の強度が、いまの推奨より弱いパスワードは、ログインに成功したときに、強いもので保存し直す
            if (PasswordHasher.NeedsRehash(user.PasswordHash)) user.PasswordHash = PasswordHasher.Hash(password!);

            // 2段階認証が必要な人：登録済みで、信頼した端末なら、省く。そうでなければ、2段階目へ
            if (_tf.IsRequiredFor(user))
            {
                if (!(user.TotpEnabled && HasTrust(user)))
                {
                    await _db.SaveChangesAsync();
                    SetPending(user.Id, SafeUrl(returnUrl));
                    return RedirectToAction(user.TotpEnabled ? nameof(TwoFactor) : nameof(TwoFactorSetup));
                }
            }
            await CompleteLoginAsync(user, ip, _tf.IsRequiredFor(user) ? "（2段階認証：信頼した端末）" : "");
            return LocalRedirect(SafeUrl(returnUrl));
        }

        // ---------- パスワードの変更（ログイン中の、自分のぶん）----------

        [HttpGet]
        public IActionResult ChangePassword()
        {
            if (User.Identity?.IsAuthenticated != true) return RedirectToAction(nameof(Login));
            Response.Headers["Cache-Control"] = "no-store, no-cache, must-revalidate";
            return View();
        }

        [HttpPost, ValidateAntiForgeryToken]
        public async Task<IActionResult> ChangePassword(string? currentPassword, string? newPassword, string? confirmPassword)
        {
            if (User.Identity?.IsAuthenticated != true) return RedirectToAction(nameof(Login));
            int.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var id);
            var user = await _db.AppUsers.FirstOrDefaultAsync(u => u.Id == id);
            if (user == null || !user.IsActive) return RedirectToAction(nameof(Login));

            // いまのパスワードの入れまちがいも、ログインと同じように数える（乗っ取られたセッションで、総当たりされないように）
            if (_throttle.IsLocked(user.Username, Ip, out var wait))
            {
                ViewBag.Error = LoginThrottle.Message(wait);
                return View();
            }
            if (!PasswordHasher.VerifyLogin(currentPassword ?? "", user.PasswordHash))
            {
                await Task.Delay(500);
                _throttle.Fail(user.Username, Ip);
                AuditHelper.Add(_db, user.DisplayName, "パスワード変更の失敗", $"ID {user.Username}", "いまのパスワードが違う");
                await _db.SaveChangesAsync();
                ViewBag.Error = "いまのパスワードが違います。";
                return View();
            }
            if (PasswordPolicy.Validate(newPassword) is { } msg) { ViewBag.Error = msg; return View(); }
            if (newPassword != confirmPassword) { ViewBag.Error = "新しいパスワードが、2回で一致しません。"; return View(); }
            if (newPassword == currentPassword) { ViewBag.Error = "いまと同じパスワードです。別のものにしてください。"; return View(); }

            user.PasswordHash = PasswordHasher.Hash(newPassword!);
            AuditHelper.Add(_db, user.DisplayName, "パスワードの変更（自分で）", $"ID {user.Username}");
            await _db.SaveChangesAsync();
            ViewBag.Done = true;
            return View();
        }

        // ---------- 2段階認証 ----------

        private string Ip => HttpContext.Connection.RemoteIpAddress?.ToString() ?? "";

        private CookieOptions CookieOpts(TimeSpan life) => new()
        {
            HttpOnly = true, SameSite = SameSiteMode.Lax, Secure = Request.IsHttps, Expires = DateTimeOffset.UtcNow.Add(life), IsEssential = true,
        };

        private void SetPending(int userId, string returnUrl)
        {
            var exp = DateTime.UtcNow.Add(PendingTime).Ticks;
            Response.Cookies.Append(PendingCookie, _protector.Protect($"{userId}\n{exp}\n{returnUrl}"), CookieOpts(PendingTime));
        }

        private async Task<(AppUser? user, string returnUrl)> PendingAsync()
        {
            if (!Request.Cookies.TryGetValue(PendingCookie, out var v) || string.IsNullOrEmpty(v)) return (null, "/");
            try
            {
                var parts = _protector.Unprotect(v).Split('\n');
                if (parts.Length < 3 || !int.TryParse(parts[0], out var id) || !long.TryParse(parts[1], out var exp) || exp < DateTime.UtcNow.Ticks) return (null, "/");
                var user = await _db.AppUsers.FirstOrDefaultAsync(u => u.Id == id && u.IsActive);
                return user != null && _tf.IsRequiredFor(user) ? (user, SafeUrl(parts[2])) : (null, "/");
            }
            catch { return (null, "/"); }
        }

        private bool HasTrust(AppUser user)
        {
            if (!Request.Cookies.TryGetValue(TrustName(user), out var v) || string.IsNullOrEmpty(v) || string.IsNullOrEmpty(user.TotpStamp)) return false;
            try
            {
                var parts = _protector.Unprotect(v).Split('\n');
                return parts.Length >= 3 && parts[0] == user.Id.ToString() && parts[1] == user.TotpStamp && long.TryParse(parts[2], out var exp) && exp > DateTime.UtcNow.Ticks;
            }
            catch { return false; }
        }

        private void SetTrust(AppUser user)
        {
            var until = TwoFactorPolicy.NextExpiry(DateTimeOffset.UtcNow);   // 次の月曜の朝まで
            Response.Cookies.Append(TrustName(user), _protector.Protect($"{user.Id}\n{user.TotpStamp}\n{until.UtcDateTime.Ticks}"), CookieOpts(until - DateTimeOffset.UtcNow));
        }

        private async Task CompleteLoginAsync(AppUser user, string ip, string note)
        {
            Response.Cookies.Delete(PendingCookie);
            user.LastLoginAt = DateTime.Now;
            AuditHelper.Add(_db, user.DisplayName, "ログイン", "Web", $"接続元 {ip}{note}");
            await _db.SaveChangesAsync();
            await SignInAsync(user);
        }

        [HttpGet]
        public async Task<IActionResult> TwoFactor()
        {
            var (user, _) = await PendingAsync();
            if (user == null) return RedirectToAction(nameof(Login));
            if (!user.TotpEnabled) return RedirectToAction(nameof(TwoFactorSetup));
            return View();
        }

        [HttpPost, ValidateAntiForgeryToken]
        public async Task<IActionResult> TwoFactor(string? code, bool trust)
        {
            var (user, returnUrl) = await PendingAsync();
            if (user == null) return RedirectToAction(nameof(Login));
            if (!user.TotpEnabled) return RedirectToAction(nameof(TwoFactorSetup));
            var ip = Ip;
            if (_throttle.IsLocked(user.Username, ip, out var wait))
            {
                ViewBag.Error = LoginThrottle.Message(wait);
                return View();
            }
            bool ok = false;
            if (Totp.Verify(user.TotpSecret, code, user.TotpLastStep, out var step)) { ok = true; user.TotpLastStep = step; }
            else
            {
                // 回復コード（1回だけ使える）
                var h = Totp.HashRecovery(code);
                var list = (user.RecoveryHashes ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries).ToList();
                if (Totp.NormalizeRecovery(code).Length >= 8 && list.Remove(h))
                {
                    ok = true; user.RecoveryHashes = string.Join(",", list);
                    AuditHelper.Add(_db, user.DisplayName, "2段階認証：回復コードを使った", "Web", $"のこり {list.Count} 個");
                }
            }
            if (!ok)
            {
                await Task.Delay(500);
                _throttle.Fail(user.Username, ip);
                AuditHelper.Add(_db, user.DisplayName, "2段階認証の失敗", "Web", $"接続元 {ip}");
                await _db.SaveChangesAsync();
                ViewBag.Error = "数字が違います。認証アプリの、いまの6桁を入れてください。";
                return View();
            }
            _throttle.Succeed(user.Username);
            if (trust) SetTrust(user);
            await CompleteLoginAsync(user, ip, trust ? "（2段階認証。この端末は、次の月曜の朝まで、省く）" : "（2段階認証）");
            return LocalRedirect(returnUrl);
        }

        [HttpGet]
        public async Task<IActionResult> TwoFactorSetup()
        {
            var (user, _) = await PendingAsync();
            if (user == null) return RedirectToAction(nameof(Login));
            if (user.TotpEnabled) return RedirectToAction(nameof(TwoFactor));
            await PrepareSetupAsync(user);
            return View();
        }

        private async Task PrepareSetupAsync(AppUser user)
        {
            if (string.IsNullOrEmpty(user.TotpSecret)) { user.TotpSecret = Totp.NewSecret(); await _db.SaveChangesAsync(); }
            var uri = Totp.OtpAuthUri("浄化槽 点検管理（サンプル）", user.Username, user.TotpSecret!);
            using var gen = new QRCodeGenerator();
            using var data = gen.CreateQrCode(uri, QRCodeGenerator.ECCLevel.M);
            var svg = new SvgQRCode(data).GetGraphic(5, "#000000", "#ffffff", drawQuietZones: true);
            // viewBox が無いと、画面で縮めたとき、絵が縮まず、一部しか見えない（QRが切れる）。大きさは、画面側で決める
            svg = System.Text.RegularExpressions.Regex.Replace(svg, @"<svg ([^>]*?)width=""(\d+)"" height=""(\d+)""", @"<svg $1viewBox=""0 0 $2 $3""", System.Text.RegularExpressions.RegexOptions.None, TimeSpan.FromSeconds(1));
            ViewBag.Qr = svg;
            ViewBag.OtpUri = uri;   // 同じ端末で、認証アプリを開くためのリンク用
            var sec = user.TotpSecret!;
            ViewBag.SecretRaw = user.TotpSecret!;
            ViewBag.Secret = string.Join(" ", Enumerable.Range(0, (sec.Length + 3) / 4).Select(i => sec.Substring(i * 4, Math.Min(4, sec.Length - i * 4))));
        }

        [HttpPost, ValidateAntiForgeryToken]
        public async Task<IActionResult> TwoFactorSetup(string? code, bool trust)
        {
            var (user, returnUrl) = await PendingAsync();
            if (user == null) return RedirectToAction(nameof(Login));
            if (user.TotpEnabled) return RedirectToAction(nameof(TwoFactor));
            var ip = Ip;
            if (_throttle.IsLocked(user.Username, ip, out var wait))
            {
                await PrepareSetupAsync(user);
                ViewBag.Error = LoginThrottle.Message(wait);
                return View();
            }
            if (!Totp.Verify(user.TotpSecret, code, 0, out var step))
            {
                _throttle.Fail(user.Username, ip);
                await PrepareSetupAsync(user);
                ViewBag.Error = "数字が違います。認証アプリに出ている、いまの6桁を入れてください。";
                return View();
            }
            _throttle.Succeed(user.Username);
            var codes = Totp.NewRecoveryCodes();
            user.TotpEnabled = true;
            user.TotpLastStep = step;
            user.TotpStamp = Guid.NewGuid().ToString("N");
            user.RecoveryHashes = string.Join(",", codes.Select(Totp.HashRecovery));
            AuditHelper.Add(_db, user.DisplayName, "2段階認証を登録した", "Web", $"接続元 {ip}");
            if (trust) SetTrust(user);
            await CompleteLoginAsync(user, ip, "（2段階認証を登録）");
            ViewBag.Codes = codes;
            ViewBag.ReturnUrl = returnUrl;
            return View("RecoveryCodes");
        }

        [HttpPost, ValidateAntiForgeryToken]
        public async Task<IActionResult> Logout()
        {
            await HttpContext.SignOutAsync("Cookies");
            return RedirectToAction(nameof(Login));
        }

        /// <summary>初回設定：アカウントが1件もないときだけ使える、最初の管理者の作成。</summary>
        [HttpGet]
        public async Task<IActionResult> Setup()
        {
            if (await _db.AppUsers.AnyAsync()) return RedirectToAction(nameof(Login));
            return View();
        }

        [HttpPost, ValidateAntiForgeryToken]
        public async Task<IActionResult> Setup(string username, string displayName, string password)
        {
            if (await _db.AppUsers.AnyAsync()) return RedirectToAction(nameof(Login));

            username = (username ?? "").Trim();
            displayName = (displayName ?? "").Trim();
            if (username.Length == 0 || PasswordPolicy.Validate(password) != null)
            {
                ViewBag.Error = "IDを入力し、パスワードは" + PasswordPolicy.MinLength + "文字以上にしてください。";
                ViewBag.Username = username;
                ViewBag.DisplayName = displayName;
                return View();
            }

            var user = new AppUser
            {
                Username = username,
                DisplayName = displayName.Length == 0 ? username : displayName,
                PasswordHash = PasswordHasher.Hash(password!),
                Role = AppUserRole.Administrator,
                LastLoginAt = DateTime.Now,
            };
            _db.AppUsers.Add(user);
            await _db.SaveChangesAsync();
            await SignInAsync(user);
            return Redirect("/");
        }

        private async Task SignInAsync(AppUser user)
        {
            var identity = new ClaimsIdentity(TokenAuthenticationHandler.UserClaims(user), "Cookies");
            var props = new AuthenticationProperties { IsPersistent = true };
            // 2段階認証が必要な人（パソコンも、スマホ・タブレットも）：ログインは、次の月曜の朝まで。使っていても、延ばさない
            if (_tf.IsRequiredFor(user)) { props.ExpiresUtc = TwoFactorPolicy.NextExpiry(DateTimeOffset.UtcNow); props.AllowRefresh = false; }
            await HttpContext.SignInAsync("Cookies", new ClaimsPrincipal(identity), props);
            IdleLogout.Stamp(HttpContext, DateTimeOffset.UtcNow);   // パソコンの自動ログアウトの数え始め（ログインし直したら、30分を、数え直す）
        }

        private string SafeUrl(string? returnUrl) => !string.IsNullOrEmpty(returnUrl) && Url.IsLocalUrl(returnUrl) ? returnUrl : "/";
    }
}
