namespace SampleJokaso.Core.Entities
{
    /// <summary>
    /// 元請会社マスター
    /// </summary>
    public class ContractorMaster
    {
        public int Id { get; set; }
        public string Name { get; set; } = ""; // 会社名 (例: みどり建設, あおば設備)
        public string? Phone { get; set; }     // 電話番号
        public string? ContactPerson { get; set; } // 担当者名
    }
}