using System;
using System.Collections.Generic;

namespace SampleJokaso.Core.Entities
{
    public class JokasoSelectItem
    {
        public int Id { get; set; }
        public string DisplayName { get; set; } = string.Empty;
    }

    public class InspectionInputViewModel
    {
        /// <summary>ブロワー補修部品の選択肢（これ以外の部品名は「その他（手入力）」で入力する）。既定は先頭の「ダイヤフラム」</summary>
        public static readonly string[] BlowerPartsOptions = { "ダイヤフラム", "Vベルト", "ピストン" };

        /// <summary>補修部品で「その他（手入力）」を選んだときにフォームから送信される値</summary>
        public const string BlowerPartsOtherValue = "__other";

        /// <summary>
        /// 「沈殿槽より下の槽」（槽5・槽6・消毒槽）の水温・pHで、未入力時に表示する既定値。
        /// 紙の帳票で技師が直上の槽と同じ値を「〃」と書く運用を再現するため、保存・PDF印字までそのまま扱う。
        /// </summary>
        public const string DittoValue = "〃";

        /// <summary>
        /// 送信された補修部品（選択肢 or "__other"）と手入力値から、保存する部品名を決める。
        /// 旧データのように選択肢以外の部品名が直接送信された場合も、その値をそのまま使う。
        /// </summary>
        /// <summary>オイル補給を選べる、補修部品名（オイル式のブロワー）</summary>
        public const string BlowerOilPartsName = "Vベルト";

        /// <summary>保存する「オイル補給」：補修部品が「Vベルト」の現場だけ。それ以外は、空（古いアプリが「良」を送ってきても、空にする）</summary>
        public static string ResolveBlowerOil(string? partsName, string? oil) =>
            (partsName ?? "").Trim() == BlowerOilPartsName ? (oil ?? "").Trim() : "";

        public static string ResolveBlowerPartsName(string? selected, string? other)
        {
            var s = (selected ?? "").Trim();
            return s == BlowerPartsOtherValue ? (other ?? "").Trim() : s;
        }

        public int JokasoMasterId { get; set; }

        // 対象年度（6月始まり）・月度。モーダルを開いた月度を保存時にそのまま引き継ぐ
        public int TargetYear { get; set; }
        public int TargetMonth { get; set; }

        /// <summary>
        /// MAUI オフライン版のみ使用：現場でのイレギュラー対応として、この点検レコードに紐付ける型式マスターを
        /// 入力画面から選び直した場合の Id。null なら従来通り（新規時は設置浄化槽の現在の型式、既存時は記録作成時の型式を維持）。
        /// Web版（ModalForm.cshtml）はこの値を送信しないため、既存の動作に影響しない。
        /// </summary>
        public int? SelectedJokasoModelMasterId { get; set; }

        public DateTime InspectionDate { get; set; } = DateTime.Now;

        /// <summary>点検入力画面を開いた日時／最初に保存した日時（端末で記録。日報用）</summary>
        public DateTime? StartedAt { get; set; }
        public DateTime? RecordedAt { get; set; }

        // ===== 同時保存の見張り・確定の判断 =====
        /// <summary>入力画面を開いたときの、記録の保存の回数（新規は 0）。古いアプリは送らない（null＝見張らない）</summary>
        public int? SaveVersion { get; set; }
        /// <summary>入力画面のしるし（開くたびに作る）。同じ画面からの押し直しを、止めないため</summary>
        public string? SaveToken { get; set; }
        /// <summary>アプリだけ：この保存を、端末で押した日時。圏外で保存して、翌日に届いた点検を、確定の判断で断らないため</summary>
        public DateTime? SavedAt { get; set; }

        // ===== 清掃指示の回収（前回の清掃指示への対応）=====
        /// <summary>入力：SealConfirmed／JudgedDone／Reissue。前回の指示が開いていないときは空。</summary>
        public string? CleaningFollowUp { get; set; }
        /// <summary>入力：「清掃済（シール確認）」のときの、清掃シールの日付（yyyy-MM-dd）。</summary>
        public string? CleaningSealSeen { get; set; }
        /// <summary>表示用：前回の点検が清掃指示のまま、まだ回収されていないときの、前回の指示日。なければ null。</summary>
        public DateTime? PrevCleaningDate { get; set; }
        /// <summary>表示用：前回の指示の回数（1＝初回）。</summary>
        public int PrevCleaningCount { get; set; }
        public string InspectorName { get; set; } = "山田";

        // 〔水質状況〕
        public string An1_Appearance { get; set; } = "白濁色";
        public string An1_Odor { get; set; } = "微";
        public string An1_Clarity { get; set; } = "";
        public string An1_Temp { get; set; } = "";
        public string An1_pH { get; set; } = "";
        public string An1_DO { get; set; } = "";

        public string An2_Appearance { get; set; } = "白濁色";
        public string An2_Odor { get; set; } = "微";
        public string An2_Clarity { get; set; } = "";
        public string An2_Temp { get; set; } = "";
        public string An2_pH { get; set; } = "";
        public string An2_DO { get; set; } = "";

        public string Aero_Appearance { get; set; } = "無色";
        public string Aero_Odor { get; set; } = "無";
        public string Aero_Clarity { get; set; } = "";
        public string Aero_Temp { get; set; } = "";
        public string Aero_pH { get; set; } = "";
        public string Aero_DO { get; set; } = "";

        public string Sed_Appearance { get; set; } = "無色";
        public string Sed_Odor { get; set; } = "無";
        public string Sed_Clarity { get; set; } = "";
        public string Sed_Temp { get; set; } = "";
        public string Sed_pH { get; set; } = "";
        public string Sed_DO { get; set; } = "";

        // 槽5・槽6（追加槽）
        // Temp・pH は「沈殿槽より下の槽」。最初は空欄で、直上の槽に数値を入れると「〃（同上）」が自動で入る（DO は対象外）
        public string Ch5_Appearance { get; set; } = "無色";
        public string Ch5_Odor { get; set; } = "無";
        public string Ch5_Clarity { get; set; } = "";
        public string Ch5_Temp { get; set; } = "";
        public string Ch5_pH { get; set; } = "";
        public string Ch5_DO { get; set; } = "";

        public string Ch6_Appearance { get; set; } = "無色";
        public string Ch6_Odor { get; set; } = "無";
        public string Ch6_Clarity { get; set; } = "";
        public string Ch6_Temp { get; set; } = "";
        public string Ch6_pH { get; set; } = "";
        public string Ch6_DO { get; set; } = "";

        public string Dis_Appearance { get; set; } = "無色";
        public string Dis_Clarity { get; set; } = "50";
        public string Dis_Temp { get; set; } = "";
        public string Dis_Cl { get; set; } = "0.1";
        /// <summary>薬剤補給の量（デフォルト 0.5kg）。単位 kg は画面・帳票側で付与するため数値のみ保持</summary>
        public string Dis_ChemicalAmount { get; set; } = "0.5";

        // 〔各槽の点検〕
        public string An1_Scum { get; set; } = "無";
        public string An1_Sludge { get; set; } = "少";
        public string An1_Cleaning { get; set; } = "不要";

        public string An2_Scum { get; set; } = "無";
        public string An2_Sludge { get; set; } = "少";
        public string An2_Cleaning { get; set; } = "不要";

        public string Aero_Filter { get; set; } = "良";
        /// <summary>担体流動ベースの槽3：担体の流出（無／有）</summary>
        public string Aero_Outflow { get; set; } = "無";
        public string Aero_Transfer { get; set; } = "良";
        public string Aero_TransferRate { get; set; } = "";
        public string Aero_Meter { get; set; } = "良";
        public string Aero_Status { get; set; } = "良";
        // 槽3が「処理水槽／沈殿槽」の場合の専用項目
        public string Aero_SedSludge { get; set; } = "無";
        public string Aero_ScumReturn { get; set; } = "無";

        public string Sed_Sludge { get; set; } = "無";
        public string Sed_Return { get; set; } = "無";
        /// <summary>高速固液分離槽：水位の上昇（無／有）。逆洗タイマーは、初期値「1日1回・5分運転」</summary>
        public string Sed_Level { get; set; } = "無";
        public string Sed_BwCount { get; set; } = "1";
        public string Sed_BwMinutes { get; set; } = "5";

        /// <summary>槽4の名称が「接触ばっ気槽」の場合の、接触ばっ気用の項目（槽3の Aero_ と同じ初期値）</summary>
        public string Ch4_Filter { get; set; } = "良";
        public string Ch4_Transfer { get; set; } = "良";
        public string Ch4_TransferRate { get; set; } = "";
        public string Ch4_Status { get; set; } = "良";
        public string Ch4_Meter { get; set; } = "良";

        public string Ch5_Scum { get; set; } = "無";
        public string Ch5_Sludge { get; set; } = "無";
        public string Ch5_Cleaning { get; set; } = "不要";
        public string Ch5_ScumReturn { get; set; } = "無";

        public string Ch6_Scum { get; set; } = "無";
        public string Ch6_Sludge { get; set; } = "無";
        public string Ch6_Cleaning { get; set; } = "不要";
        public string Ch6_ScumReturn { get; set; } = "無";

        public string Dis_Chemical { get; set; } = "補給";
        public string Dis_Sludge { get; set; } = "無";
        public string Dis_Pipe { get; set; } = "良";

        // 〔装置の点検〕
        public string Blower_Element { get; set; } = "良";
        /// <summary>
        /// ブロワー補修部品名。入力画面では BlowerPartsOptions から選択、または「その他」で手入力する。
        /// 既定は先頭の「ダイヤフラム」（選択肢に「なし」は無い）。
        /// 「その他」選択時はフォームから BlowerPartsOtherValue が送信され、Blower_PartsNameOther の手入力値を使う。
        /// </summary>
        public string Blower_PartsName { get; set; } = BlowerPartsOptions[0];
        /// <summary>補修部品「その他（手入力）」の入力値（保存時に Blower_PartsName へ統合する）</summary>
        public string? Blower_PartsNameOther { get; set; }
        public string Blower_Parts { get; set; } = "良";
        /// <summary>オイル補給（良・補給）。オイル式のブロワー（補修部品が「Vベルト」）だけ。それ以外は、空（選ばない）</summary>
        public string Blower_Oil { get; set; } = "";

        public string Recirc_Transfer { get; set; } = "良";
        public string Recirc_TransferRate { get; set; } = "";
        public string Recirc_Meter { get; set; } = "良";

        public string Pump_RawStatus { get; set; } = "";   // 初期値は、未選択（ポンプがある現場だけ、選ぶ）
        public string Pump_RawFloat { get; set; } = "";   // 初期値は、未選択（ポンプがある現場だけ、選ぶ）

        public string Pump_OutStatus { get; set; } = "";   // 初期値は、未選択（ポンプがある現場だけ、選ぶ）
        public string Pump_OutFloat { get; set; } = "";   // 初期値は、未選択（ポンプがある現場だけ、選ぶ）

        // 〔総合判定〕
        public string OverallStatus { get; set; } = "異常なし";
        public string Remarks { get; set; } = "";

        public List<JokasoSelectItem>? JokasoList { get; set; }
    }
}