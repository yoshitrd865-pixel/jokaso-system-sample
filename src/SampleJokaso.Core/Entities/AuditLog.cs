namespace SampleJokaso.Core.Entities
{
    /// <summary>
    /// 変更履歴（誰が、いつ、何をしたか）。消す・直す・戻すなど、あとから確かめたい操作を記録する。
    /// 管理者の画面（変更履歴）で見られる。
    /// </summary>
    public class AuditLog
    {
        public int Id { get; set; }

        /// <summary>操作した日時（日本時間）</summary>
        public DateTime At { get; set; } = DateTime.Now;

        /// <summary>操作した人の表示名（アカウントがないときは、「システム」）</summary>
        public string UserName { get; set; } = "";

        /// <summary>操作の種類（例：点検の削除、契約終了、表示名の変更、バックアップの復元）</summary>
        public string Action { get; set; } = "";

        /// <summary>操作の対象（例：「121番地 見本 次郎／令和8年度 9月度」）</summary>
        public string Target { get; set; } = "";

        /// <summary>詳しい内容（変更前と変更後など）</summary>
        public string? Detail { get; set; }
    }
}
