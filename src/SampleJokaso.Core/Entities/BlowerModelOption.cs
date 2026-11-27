namespace SampleJokaso.Core.Entities
{
    /// <summary>
    /// ブロワー不良のときに、所見メモの「型番：」に入れる型番の選択肢（例：高槻CP-80）。
    /// 管理者が、専用のページで、追加・直し・並べ替え・非表示にできる。
    /// 選んだ型番は、所見メモに入ったあとも、自由に打ち直せる（末尾の文字が変わる機種があるため）。
    /// </summary>
    public class BlowerModelOption
    {
        public int Id { get; set; }
        public string Name { get; set; } = "";
        public int SortOrder { get; set; }
        /// <summary>false＝選択肢に出さない（消さずに隠す）</summary>
        public bool IsActive { get; set; } = true;
    }
}
