using System;

namespace SampleJokaso.Core.Entities
{
    /// <summary>
    /// 元請けからの依頼（新規の申し込み・修理の依頼）。元請けが Web で出し、会社（下請け）が受けて、台帳に登録する・対応する。
    /// サーバーの DB だけで使う（アプリには、持たない）。
    /// </summary>
    public class ClientRequest
    {
        public const string KindNew = "New";         // 新しい浄化槽の申し込み
        public const string KindRepair = "Repair";   // 修理の依頼（台帳にあるお客さん）

        public const string StatusOpen = "Open";           // 受付待ち
        public const string StatusAccepted = "Accepted";   // 受け付けた（対応中）
        public const string StatusDone = "Done";           // 完了（新規は、台帳に登録した）
        public const string StatusCancelled = "Cancelled"; // 取り下げ・取り消し

        public int Id { get; set; }
        public string Kind { get; set; } = KindNew;
        public string Status { get; set; } = StatusOpen;

        public string ClientName { get; set; } = "";
        public string Address { get; set; } = "";
        public string Phone { get; set; } = "";
        /// <summary>浄化槽の機種（分かれば。自由に書く）</summary>
        public string ModelText { get; set; } = "";
        /// <summary>ひとこと（目印など）。修理の依頼では、どんな具合か</summary>
        public string Note { get; set; } = "";

        /// <summary>地図で指定した位置（緯度・経度）</summary>
        public double? Latitude { get; set; }
        public double? Longitude { get; set; }

        /// <summary>修理：対象のお客さん。新規：台帳に登録したあとのお客さん</summary>
        public int? JokasoMasterId { get; set; }
        public JokasoMaster? JokasoMaster { get; set; }

        public string RequestedBy { get; set; } = "";
        public DateTime RequestedAt { get; set; } = DateTime.Now;

        /// <summary>会社側で、最後に状態を変えた人・日時</summary>
        public string? HandledBy { get; set; }
        public DateTime? HandledAt { get; set; }
        /// <summary>会社からのひとこと（元請けの画面に出る）</summary>
        public string? Reply { get; set; }
    }

    /// <summary>依頼に付ける写真（外観など）。ファイルは、データ用ディスクの photos/requests/依頼Id/ に置く</summary>
    public class ClientRequestPhoto
    {
        public int Id { get; set; }
        public int ClientRequestId { get; set; }
        public ClientRequest? ClientRequest { get; set; }
        public string FileName { get; set; } = "";
        public int Width { get; set; }
        public int Height { get; set; }
        public DateTime CreatedAt { get; set; } = DateTime.Now;
    }
}
