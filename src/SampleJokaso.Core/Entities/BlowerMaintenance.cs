namespace SampleJokaso.Core.Entities
{
    /// <summary>
    /// ブロワー点検情報
    /// </summary>
    public class BlowerMaintenance
    {
        public int Id { get; set; }
        public int InspectionRecordId { get; set; }
        public string? ElementStatus { get; set; }
        public string? OilStatus { get; set; }
        public string? PartsStatus { get; set; }
        public string? Remarks { get; set; }
    }
}