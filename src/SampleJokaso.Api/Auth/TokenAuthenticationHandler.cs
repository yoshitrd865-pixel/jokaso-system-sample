using System.Security.Claims;
using System.Text.Encodings.Web;
using SampleJokaso.Infrastructure.Data;
using Microsoft.AspNetCore.Authentication;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace SampleJokaso.Api.Auth
{
    /// <summary>アプリ（MAUI）からの API 呼び出しを、「Authorization: Bearer トークン」で認証する。</summary>
    public sealed class TokenAuthenticationHandler : AuthenticationHandler<AuthenticationSchemeOptions>
    {
        public const string SchemeName = "Token";

        private readonly TokenService _tokens;
        private readonly JokasoDbContext _db;
        private readonly SampleJokaso.Api.Services.TwoFactorPolicy _tf;

        public TokenAuthenticationHandler(
            IOptionsMonitor<AuthenticationSchemeOptions> options, ILoggerFactory logger, UrlEncoder encoder,
            TokenService tokens, JokasoDbContext db, SampleJokaso.Api.Services.TwoFactorPolicy tf) : base(options, logger, encoder)
        {
            _tokens = tokens;
            _db = db;
            _tf = tf;
        }

        protected override async Task<AuthenticateResult> HandleAuthenticateAsync()
        {
            var header = Request.Headers.Authorization.ToString();
            string? token = null;
            if (header.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase)) token = header.Substring(7).Trim();
            else if (Request.Path.StartsWithSegments("/hubs") && Request.Query.TryGetValue("access_token", out var q)) token = q.ToString();
            if (string.IsNullOrEmpty(token)) return AuthenticateResult.NoResult();

            var userId = _tokens.Validate(token, out var twoFactorTag);
            if (userId == null) return AuthenticateResult.Fail("トークンが無効です。");

            // アカウントが削除・無効化されたら、その時点でログインできなくする
            var user = await _db.AppUsers.AsNoTracking().FirstOrDefaultAsync(u => u.Id == userId.Value);
            if (user == null || !user.IsActive) return AuthenticateResult.Fail("アカウントが無効です。");
            // 2段階認証が必要な人は、2段階認証を通して渡したトークンだけを認める（すでに渡した、印のないトークンも、使えなくする）。
            // 解除・再登録をすると、印（TotpStamp）が変わり、古いトークンは、無効になる
            if (_tf.IsRequiredFor(user)
                && (!user.TotpEnabled || string.IsNullOrEmpty(user.TotpStamp) || twoFactorTag == null || !user.TotpStamp.StartsWith(twoFactorTag, StringComparison.Ordinal)))
                return AuthenticateResult.Fail("2段階認証が必要です。");

            var principal = new ClaimsPrincipal(new ClaimsIdentity(UserClaims(user), SchemeName));
            return AuthenticateResult.Success(new AuthenticationTicket(principal, SchemeName));
        }

        public static IEnumerable<Claim> UserClaims(SampleJokaso.Core.Entities.AppUser user) => new[]
        {
            new Claim(ClaimTypes.NameIdentifier, user.Id.ToString()),
            new Claim(ClaimTypes.Name, user.DisplayName),
            new Claim("username", user.Username),
            new Claim(ClaimTypes.Role, user.Role.ToString()),
        };
    }
}
