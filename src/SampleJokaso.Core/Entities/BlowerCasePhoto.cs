namespace SampleJokaso.Core.Entities
{
    /// <summary>
    /// ブロワー故障の案件に付ける写真。修理の写真（会長）と取付の写真（作業員）に分けて持つ。
    /// 写真の実体は、サーバーのデータ用ディスク（データベースと同じ場所の photos フォルダ）に置く。
    /// </summary>
    public class BlowerCasePhoto
    {
        public const string RepairGroup = "Repair";     // 修理の写真（会長）
        public const string InstallGroup = "Install";   // 取付の写真（作業員）

        public int Id { get; set; }

        public int BlowerCaseId { get; set; }
        public BlowerCase? BlowerCase { get; set; }

        /// <summary>Repair（修理）／Install（取付）</summary>
        public string Group { get; set; } = InstallGroup;

        /// <summary>並び順（小さい順に、写真帳の①②③④…に入る）</summary>
        public int SortOrder { get; set; }

        /// <summary>写真帳の見出し（「作業前」「新旧比較」など）</summary>
        public string Caption { get; set; } = "";

        /// <summary>保存したファイル名（photos/案件Id/ の下）</summary>
        public string FileName { get; set; } = "";

        public int Width { get; set; }
        public int Height { get; set; }

        /// <summary>写真を追加した人（表示名）</summary>
        public string? UploadedBy { get; set; }

        public DateTime CreatedAt { get; set; } = DateTime.Now;
    }
}
