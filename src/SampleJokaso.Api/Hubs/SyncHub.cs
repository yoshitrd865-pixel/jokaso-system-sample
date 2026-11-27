using Microsoft.AspNetCore.SignalR;

namespace SampleJokaso.Api
{
    /// <summary>
    /// 「更新あり」を、接続中の端末（Web画面・アプリ）へ知らせるためのハブ。
    /// 端末から呼ぶメソッドはなく、サーバーが "changed" を送るだけ。データ本体は載せず、受け取った側が各自で取り直す。
    /// </summary>
    public class SyncHub : Hub
    {
    }
}
