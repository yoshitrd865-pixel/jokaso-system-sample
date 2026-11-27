using System.Security.Claims;
using SampleJokaso.Api.Auth;
using SampleJokaso.Core.Security;
using SampleJokaso.Infrastructure.Data;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace SampleJokaso.Api.Controllers
{
    /// <summary>アプリ（MAUI）のログインAPI。IDとパスワードを送ると、以降の通信に使うトークンを返す。</summary>
    [ApiController]
    [Route("api/auth")]
    public class AuthApiController : ControllerBase
    {
        public record LoginRequest(string? Username, string? Password, string? Code = null);
        public record UserInfo(int Id, string Username, string DisplayName, string Role);
        public record LoginResponse(string Token, UserInfo User);

        private readonly JokasoDbContext _db;
        private readonly TokenService _tokens;
        private readonly SampleJokaso.Api.Services.LoginThrottle _throttle;
        private readonly SampleJokaso.Api.Services.TwoFactorPolicy _tf;

        public AuthApiController(JokasoDbContext db, TokenService tokens, SampleJokaso.Api.Services.LoginThrottle throttle, SampleJokaso.Api.Services.TwoFactorPolicy tf)
        {
            _db = db;
            _tokens = tokens;
            _throttle = throttle;
            _tf = tf;
        }

        [AllowAnonymous]
        [HttpPost("login")]
        public async Task<IActionResult> Login([FromBody] LoginRequest req)
        {
            var username = (req.Username ?? "").Trim();
            var ip = HttpContext.Connection.RemoteIpAddress?.ToString() ?? "";
            if (_throttle.IsLocked(username, ip, out var wait))
            {
                SampleJokaso.Infrastructure.Services.AuditHelper.Add(_db, username, "ログイン拒否（ロック中）", "アプリ", $"接続元 {ip}");
                await _db.SaveChangesAsync();
                return StatusCode(429, new { error = "locked", minutes = Math.Max(1, (int)Math.Ceiling(wait.TotalMinutes)) });
            }
            var user = await _db.AppUsers.FirstOrDefaultAsync(u => u.Username == username);
            if (!PasswordHasher.VerifyLogin(req.Password ?? "", user?.PasswordHash))
            {
                await Task.Delay(500); // 総当たりを遅くする
                _throttle.Fail(username, ip);
                SampleJokaso.Infrastructure.Services.AuditHelper.Add(_db, username, "ログイン失敗", "アプリ", $"接続元 {ip}");
                await _db.SaveChangesAsync();
                return Unauthorized(new { error = "invalid" });
            }
            var twoFactor = _tf.IsRequiredFor(user);
            if (!twoFactor) _throttle.Succeed(username);   // 2段階認証が必要な人は、数字まで通ってから、失敗の数を戻す
            if (PasswordHasher.NeedsRehash(user.PasswordHash)) user.PasswordHash = PasswordHasher.Hash(req.Password ?? "");
            if (!user.IsActive) return StatusCode(403, new { error = "disabled" });
            if (user.Role == SampleJokaso.Core.Entities.AppUserRole.Viewer) return StatusCode(403, new { error = "viewer" });   // 元請けは、Webだけ

            if (twoFactor)
            {
                // 登録は、Web版で（QRコードを読む）。アプリでは、数字（または回復コード）を入れるだけ
                if (!user.TotpEnabled) return StatusCode(403, new { error = "twofactor_setup_required" });
                if (string.IsNullOrWhiteSpace(req.Code)) return StatusCode(403, new { error = "twofactor_required" });
                bool ok = false;
                if (SampleJokaso.Api.Services.Totp.Verify(user.TotpSecret, req.Code, user.TotpLastStep, out var step)) { ok = true; user.TotpLastStep = step; }
                else
                {
                    var list = (user.RecoveryHashes ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries).ToList();
                    if (SampleJokaso.Api.Services.Totp.NormalizeRecovery(req.Code).Length >= 8 && list.Remove(SampleJokaso.Api.Services.Totp.HashRecovery(req.Code)))
                    {
                        ok = true; user.RecoveryHashes = string.Join(",", list);
                        SampleJokaso.Infrastructure.Services.AuditHelper.Add(_db, user.DisplayName, "2段階認証：回復コードを使った", "アプリ", $"のこり {list.Count} 個");
                    }
                }
                if (!ok)
                {
                    await Task.Delay(500);
                    _throttle.Fail(username, ip);
                    SampleJokaso.Infrastructure.Services.AuditHelper.Add(_db, user.DisplayName, "2段階認証の失敗", "アプリ", $"接続元 {ip}");
                    await _db.SaveChangesAsync();
                    return Unauthorized(new { error = "invalid_code" });
                }
                _throttle.Succeed(username);
            }

            user.LastLoginAt = DateTime.Now;
            SampleJokaso.Infrastructure.Services.AuditHelper.Add(_db, user.DisplayName, "ログイン", "アプリ", twoFactor ? $"接続元 {ip}（2段階認証）" : $"接続元 {ip}");
            await _db.SaveChangesAsync();
            // 2段階認証が必要な人のトークンは、次の月曜の朝まで。そのあと、パスワード＋数字で、入れ直し
            var token = twoFactor
                ? _tokens.Create(user.Id, SampleJokaso.Api.Services.TwoFactorPolicy.NextExpiry(DateTimeOffset.UtcNow) - DateTimeOffset.UtcNow, user.TotpStamp)
                : _tokens.Create(user.Id, TimeSpan.FromDays(180));
            return Ok(new LoginResponse(token, ToInfo(user)));
        }

        /// <summary>トークンが有効かの確認と、最新のアカウント情報（表示名・権限）の取得。</summary>
        [Authorize(AuthenticationSchemes = TokenAuthenticationHandler.SchemeName)]
        [HttpGet("me")]
        public async Task<IActionResult> Me()
        {
            var id = int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
            var user = await _db.AppUsers.AsNoTracking().FirstAsync(u => u.Id == id);
            return Ok(ToInfo(user));
        }

        private static UserInfo ToInfo(SampleJokaso.Core.Entities.AppUser u) => new(u.Id, u.Username, u.DisplayName, u.Role.ToString());
    }
}
