namespace SampleJokaso.Core.Entities
{
    /// <summary>
    /// ブロワー故障の「案件」。点検で総合判定「ブロワ不良」が付いたときに自動で作り、
    /// 診断 → 部品の手配 → 修理 → 取付 → 請求 まで、各段階の日付を記録して追う。
    /// （請求書の作成は別ソフト。ここでは金額と請求済みの記録だけを持つ）
    /// </summary>
    public class BlowerCase
    {
        public const string Repair = "Repair";      // 修理
        public const string Replace = "Replace";    // 新品交換
        public const string InStock = "InStock";    // 部品：在庫あり
        public const string Requested = "Requested"; // 部品：社長に、発注を依頼した（会長 → 社長）
        public const string Ordered = "Ordered";    // 部品：発注済み（社長・事務が、発注した）

        public int Id { get; set; }

        public int JokasoMasterId { get; set; }
        public JokasoMaster? JokasoMaster { get; set; }

        /// <summary>案件のきっかけになった点検記録（手動で作った案件は null）</summary>
        public int? InspectionRecordId { get; set; }

        /// <summary>故障の確認日（点検日）</summary>
        public DateTime ReportedDate { get; set; } = DateTime.Today;

        /// <summary>ブロワーの機種・型番（所見欄の「【ブロワ不良】型番：」、無ければ顧客データの登録）</summary>
        public string BlowerModel { get; set; } = "";

        /// <summary>診断の結果：Repair（修理）／Replace（新品交換）。未診断は null</summary>
        public string? Resolution { get; set; }

        /// <summary>部品：Requested（社長に発注を依頼した＝部品待ち）。なければ null（古いデータの InStock／Ordered も残っている）</summary>
        public string? PartsStatus { get; set; }
        /// <summary>社長に、発注を依頼した日（会長 → 社長）</summary>
        public DateTime? OrderRequestedDate { get; set; }
        /// <summary>（使わない。以前の「発注した日」）</summary>
        public DateTime? OrderedDate { get; set; }

        /// <summary>（使わない。以前の「連絡を依頼した日」）</summary>
        public DateTime? ContactRequestedDate { get; set; }
        /// <summary>（使わない。以前の「担当者へ連絡した日」。連絡は、LINE WORKSで伝えるだけにした）</summary>
        public DateTime? ContactedDate { get; set; }
        /// <summary>修理が終わった日（新品交換のときは、交換品の準備ができた日）</summary>
        public DateTime? RepairedDate { get; set; }
        /// <summary>取り付けた日</summary>
        public DateTime? InstalledDate { get; set; }

        /// <summary>請求金額（円）。請求書は別ソフトで作る</summary>
        public int? AmountYen { get; set; }

        /// <summary>（使わない。以前の「めやす」。金額は、請求金額に一本化した）</summary>
        public int? EstimateYen { get; set; }
        /// <summary>元請けに、修理（交換）の許可をお願いした日</summary>
        public DateTime? ApprovalRequestedDate { get; set; }
        /// <summary>元請けが、許可した日（元請けが画面で押すか、電話などでもらったら、管理者が記録する）</summary>
        public DateTime? ApprovedDate { get; set; }
        /// <summary>許可した人（元請けの表示名。管理者が代わりに記録したときは「（代理）」つき）</summary>
        public string? ApprovedBy { get; set; }

        /// <summary>別荘案件は、元請けの許可（別荘の持ち主の了解）がないと、お金がもらえなくなる。許可が出るまで、修理などを進めない。村案件は、ふんわり（任意）。</summary>
        public bool RequiresApproval => JokasoMaster?.ContractType == ContractType.VillaProject;

        /// <summary>元請けの許可の状態：未依頼／依頼中／許可済み（診断前は、空）。作業は、許可を待たずに進められる</summary>
        public string ApprovalState => Resolution == null && ApprovalRequestedDate == null ? ""
            : ApprovedDate != null ? "許可済み"
            : ApprovalRequestedDate != null ? "依頼中"
            : RequiresApproval ? "未依頼（必須）" : "未依頼";
        public DateTime? BilledDate { get; set; }

        /// <summary>診断を押した日・人</summary>
        public DateTime? ResolutionDate { get; set; }
        public string? ResolutionBy { get; set; }
        /// <summary>「修理が終わった」「取り付けた」「請求した」を押した人（日付は、RepairedDate などに入っている）</summary>
        public string? RepairedBy { get; set; }
        public string? InstalledBy { get; set; }
        public string? BilledBy { get; set; }
        /// <summary>最後に、何かを押した人（一覧に出す）</summary>
        public string? LastActionBy { get; set; }

        public string? Memo { get; set; }
        public bool IsCancelled { get; set; }

        public DateTime CreatedAt { get; set; } = DateTime.Now;
        public DateTime UpdatedAt { get; set; } = DateTime.Now;

        /// <summary>
        /// いま、どの段階か。診断待ち → （別荘案件だけ）許可待ち → 修理中 → 取付待ち → 請求待ち → 完了。
        /// 部品の手配は、段階にせず、修理中の「部品待ち」の印にする（PartsWaiting）。担当者への連絡は、LINE WORKSで伝えるだけで、記録しない。
        /// </summary>
        public string Stage =>
            IsCancelled ? "取消"
            : BilledDate != null ? "完了"
            : InstalledDate != null ? "請求待ち"
            : RepairedDate != null ? "取付待ち"
            : Resolution == null ? "診断待ち"
            : RequiresApproval && ApprovedDate == null ? "許可待ち"
            : "修理中";

        /// <summary>修理中で、部品を待っている（社長に、発注を依頼した）。「修理が終わった」を押すと、自動で消える。古いデータの「発注済み」も、同じ扱い</summary>
        public bool PartsWaiting => Stage == "修理中" && (PartsStatus == Requested || PartsStatus == Ordered);

        /// <summary>いま、誰の番か（待ち先）。会長／社長／事務所／作業員／元請け。完了・取消は、空。</summary>
        public string Turn => Stage switch
        {
            "診断待ち" => "会長",
            "許可待ち" => ApprovalRequestedDate == null ? "社長" : "元請け",   // 別荘案件：社長が、請求金額を入れて、元請けにお願いする → 元請けが、許可する
            "修理中" => "会長",
            "取付待ち" => "作業員",
            "請求待ち" => "事務所",
            _ => "",
        };

        /// <summary>いまの段階に入った日（待ち始めた日）</summary>
        public DateTime? WaitingSince => Stage switch
        {
            "診断待ち" => ReportedDate,
            "許可待ち" => ApprovalRequestedDate ?? ReportedDate,
            "修理中" => PartsWaiting ? (OrderRequestedDate ?? ReportedDate) : (ApprovedDate ?? ReportedDate),
            "取付待ち" => RepairedDate,
            "請求待ち" => InstalledDate,
            _ => null,
        };

        /// <summary>「次にやること」の文章（一覧のカードと、案件の画面で、同じものを使う）</summary>
        public string NextText(bool isAdmin, string? inspector) => Stage switch
        {
            "診断待ち" => "ブロワーを分解して、修理で直せるか、新品に交換かを決めてください。",
            "許可待ち" => ApprovalRequestedDate == null
                ? "別荘案件です。請求金額を入れて、元請けに許可をお願いしてください。（許可が出るまで、修理は進められません）"
                : "元請けの返事を待っています。LINE WORKSや電話で許可をもらったら、「許可をもらった」を押してください。",
            "修理中" => PartsWaiting
                ? "部品の発注を、社長に依頼しました。部品が届いて、修理が終わったら、「修理が終わった」を押してください。"
                : "修理（交換のときは、交換品の準備）が終わったら、「修理が終わった」を押してください。部品が必要なら、社長に発注を頼めます。",
            "取付待ち" => "現場で取り付けたら、「取り付けた」を押してください。（担当者への連絡は、社長が、LINE WORKSで行います）",
            "請求待ち" => isAdmin ? "金額を確認して、請求したら、「請求した」を押してください。" + (RequiresApproval && ApprovedDate == null ? "（別荘案件：元請けの許可がまだです）" : "") : "取り付けまで終わりました。請求は、事務所で行います。",
            "完了" => "完了しました。",
            _ => "取り消した案件です。",
        };

        /// <summary>対応が終わっていない（取付前で、取消でもない）案件か</summary>
        public bool IsOpen => !IsCancelled && InstalledDate == null;

        public static readonly string[] StageOrder = { "診断待ち", "許可待ち", "修理中", "取付待ち", "請求待ち", "完了", "取消" };

        /// <summary>待ち先の、並び順（画面の「誰の番？」ボタン）</summary>
        public static readonly string[] TurnOrder = { "会長", "社長", "事務所", "作業員", "元請け" };
    }
}
