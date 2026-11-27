using Microsoft.AspNetCore.Mvc;
using SampleJokaso.Api.Services;

namespace SampleJokaso.Api.Controllers
{
    /// <summary>パソコンの自動ログアウト用：「いま、使っています」の知らせ（画面が、操作のたびに、1分に1回まで送る）。</summary>
    public class SessionController : Controller
    {
        [HttpPost("/Session/KeepAlive")]
        public IActionResult KeepAlive()
        {
            // ここへ来た時点で、ログインは有効（時間切れなら、その前に、ログイン画面へ移っている）
            if (IdleLogout.AppliesTo(Request)) IdleLogout.Stamp(HttpContext, DateTimeOffset.UtcNow);
            return NoContent();
        }
    }
}
