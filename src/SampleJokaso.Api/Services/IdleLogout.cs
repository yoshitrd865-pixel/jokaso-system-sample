using Microsoft.AspNetCore.DataProtection;

namespace SampleJokaso.Api.Services
{
    /// <summary>
    /// パソコンの、使っていないあいだの自動ログアウト。
    /// 最後に操作した時刻を、しるしの Cookie（jokaso_seen）に持つ。画面（_Layout）が、操作のたびに、1分に1回まで知らせる（/Session/KeepAlive）。
    /// サーバーでも、この時刻から30分（＋余裕2分）たっていたら、ログインを無効にする（画面を閉じても、止めても、効く）。
    /// 対象はパソコン（スマホ・タブレットは、現場の入力が途中で消えないように、対象外）。アプリ（トークン）も、対象外。
    /// </summary>
    public static class IdleLogout
    {
        public const int Minutes = 30;
        /// <summary>画面の時計と、サーバーの時計の、ずれと、知らせの遅れの分（サーバーが、先に切らないように）</summary>
        public const int GraceMinutes = 2;
        public const string CookieName = "jokaso_seen";
        private const string Purpose = "jokaso.idle.v1";

        /// <summary>パソコンか（スマホ・タブレットの端末名が入っていなければ、パソコン）</summary>
        public static bool AppliesTo(HttpRequest r)
        {
            var ua = r.Headers.UserAgent.ToString();
            return !(ua.Contains("Mobi", StringComparison.OrdinalIgnoreCase) || ua.Contains("Android", StringComparison.OrdinalIgnoreCase)
                || ua.Contains("iPhone", StringComparison.OrdinalIgnoreCase) || ua.Contains("iPad", StringComparison.OrdinalIgnoreCase)
                || ua.Contains("Tablet", StringComparison.OrdinalIgnoreCase));
        }

        public static void Stamp(HttpContext ctx, DateTimeOffset now)
        {
            var p = ctx.RequestServices.GetRequiredService<IDataProtectionProvider>().CreateProtector(Purpose);
            ctx.Response.Cookies.Append(CookieName, p.Protect(now.ToUnixTimeSeconds().ToString()), new CookieOptions
            {
                HttpOnly = true,
                SameSite = SameSiteMode.Lax,
                Secure = ctx.Request.IsHttps,
                MaxAge = TimeSpan.FromDays(8),   // ブラウザを閉じても残す（閉じて開き直しても、時間切れは、効く）
            });
        }

        /// <summary>最後に操作した時刻。しるしがない・壊れている→ null</summary>
        public static DateTimeOffset? LastSeen(HttpContext ctx)
        {
            if (!ctx.Request.Cookies.TryGetValue(CookieName, out var v) || string.IsNullOrEmpty(v)) return null;
            try
            {
                var p = ctx.RequestServices.GetRequiredService<IDataProtectionProvider>().CreateProtector(Purpose);
                return long.TryParse(p.Unprotect(v), out var s) ? DateTimeOffset.FromUnixTimeSeconds(s) : null;
            }
            catch { return null; }
        }

        /// <summary>ログインを無効にするか。しるしがなければ、いまを、しるしとして付ける（デプロイの前から、ログインしていた人・ログインの直後）</summary>
        public static bool IsExpired(HttpContext ctx, DateTimeOffset now)
        {
            if (!AppliesTo(ctx.Request)) return false;
            var seen = LastSeen(ctx);
            // 試験用（開発・試験のときだけ）：「最後の操作から、何秒たっているか」を、ヘッダーで決める。本番では、効かない
            if (ctx.RequestServices.GetRequiredService<IWebHostEnvironment>().IsDevelopment()
                && ctx.Request.Headers.TryGetValue("X-Test-Idle-Seconds", out var testAge) && int.TryParse(testAge, out var sec))
                seen = now - TimeSpan.FromSeconds(sec);
            if (seen == null) { Stamp(ctx, now); return false; }
            return now - seen.Value > TimeSpan.FromMinutes(Minutes + GraceMinutes);
        }
    }
}
