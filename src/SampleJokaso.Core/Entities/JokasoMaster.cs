namespace SampleJokaso.Core.Entities
{
    /// <summary>
    /// 設置浄化槽マスター
    /// </summary>
    public class JokasoMaster
    {
        public int Id { get; set; }
        public int ManagementNo { get; set; } // ExcelImportService用に int 型へ変更

        // 顧客基本情報
        public string ClientName { get; set; } = "";
        public string Area { get; set; } = "";
        public string Address { get; set; } = "";

        // スペック情報
        public string Maker { get; set; } = "";
        public string ModelName { get; set; } = "";
        /// <summary>人槽。報告書の「浄化槽名」欄（例: MCH-5型 … 5人槽）はこの値と型式マスターのメーカー名・型式名を組み合わせて印字する</summary>
        public int Capacity { get; set; }

        /// <summary>
        /// 処理能力（日平均汚水量 m³/日）の個別設定。null = 標準値（人槽 × 0.2）を使用する。
        /// </summary>
        public decimal? ProcessingVolume { get; set; }

        /// <summary>報告書に印字する処理能力（個別設定があればその値、無ければ 人槽 × 0.2）</summary>
        [System.ComponentModel.DataAnnotations.Schema.NotMapped]
        public decimal? EffectiveProcessingVolume => ProcessingVolume ?? JokasoModelMaster.StandardProcessingVolume(Capacity);
        public string? CurrentBlowerModel { get; set; }
        public TreatmentType TreatmentType { get; set; } = TreatmentType.合併処理;

        // 契約区分（村案件／別荘案件）。点検記録には保持しないため、変更しても作成済みの点検記録には影響しない
        public ContractType ContractType { get; set; } = ContractType.VillageProject;

        // 業者区分（旧コード互換）
        public ContractorType Contractor { get; set; } = ContractorType.Contractor;

        // --- 新マスターリレーション（正規化用） ---
        public int? ClientMasterId { get; set; }
        public ClientMaster? ClientMaster { get; set; }

        public int? JokasoModelMasterId { get; set; }
        public JokasoModelMaster? JokasoModelMaster { get; set; }

        public int? ContractorMasterId { get; set; }
        public ContractorMaster? ContractorMaster { get; set; }

        public int? SubcontractorId { get; set; }
        public ContractorMaster? Subcontractor { get; set; }

        public ICollection<InspectionRecord> Inspections { get; set; } = new List<InspectionRecord>();
        public ICollection<BlowerMaintenance> BlowerMaintenances { get; set; } = new List<BlowerMaintenance>();
        // 既定の点検担当者名
        public string AssignedInspector { get; set; } = "山田";

        /// <summary>契約の最後の年度（6月始まりの年度。例：2026＝令和8年度）。null は継続中。
        /// この年度までは一覧・進捗・出力に出て、次の年度からは外れる（点検記録は、残る）。</summary>
        public int? LastContractYear { get; set; }

        // 清掃管理（現場で確認した清掃シールの日付・メモ）。点検記録とは独立して保持し、作成済みの報告書には影響しない
        public DateTime? CleaningSealDate { get; set; }
        public string? CleaningMemo { get; set; }
    }
}