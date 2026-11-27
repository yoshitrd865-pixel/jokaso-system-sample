namespace SampleJokaso.Core.Entities
{
    /// <summary>
    /// 顧客マスター（お施主様情報）
    /// </summary>
    public class ClientMaster
    {
        public int Id { get; set; }
        public string ClientName { get; set; } = ""; // お施主様名 (例: 見本 花子)
        public string Area { get; set; } = "";       // 地区名 (例: 板橋)
        public string Address { get; set; } = "";    // 番地 (例: 板橋101番地)
        public string? Phone { get; set; }           // 電話番号

        // 元請会社への参照
        public int? ContractorId { get; set; }
        public ContractorMaster? Contractor { get; set; }
    }
}