using System;

namespace SampleJokaso.Core.Entities
{
    /// <summary>
    /// 点検記録マスター（実際の点検データ履歴）
    /// </summary>
    public class InspectionRecord
    {
        public int Id { get; set; }

        // どの設置浄化槽か
        public int JokasoMasterId { get; set; }
        public JokasoMaster? JokasoMaster { get; set; }

        // 記録作成時点の型式マスター（版）。型式を後から編集しても、この記録の報告書は作成時の内容で表示される。
        // null の場合は設置浄化槽の現在の型式を使用する（旧データ互換）。
        public int? JokasoModelMasterId { get; set; }
        public JokasoModelMaster? JokasoModelMaster { get; set; }

        // 記録作成時点の人槽・処理能力（報告書「浄化槽名」欄の印字用）。顧客データの人槽を後から変更しても、この記録の報告書は作成時の値で表示される。
        // null の場合は設置浄化槽の現在の値を使用する。
        public int? Capacity { get; set; }
        public decimal? ProcessingVolume { get; set; }

        // 対象年月・点検情報
        public int TargetYear { get; set; }
        public int TargetMonth { get; set; }
        public DateTime InspectionDate { get; set; } = DateTime.Now;
        public string InspectorName { get; set; } = "";

        /// <summary>点検を最初に保存した日時（日報の「何時に点検したか」に使う）。旧データは未設定（null）。</summary>
        public DateTime? RecordedAt { get; set; }

        /// <summary>点検入力画面を最初に開いた日時（点検の開始時刻。日報に使う）。旧データ・Web入力は未設定（null）。</summary>
        public DateTime? StartedAt { get; set; }

        // ===== 同時保存の見張り =====
        /// <summary>保存の回数。保存のたびに1つ増える。入力画面を開いたときの回数と違えば、その間に、ほかの人が保存している</summary>
        public int SaveVersion { get; set; }
        /// <summary>最後に保存した入力画面のしるし（画面を開くたびに作る）。同じ画面からの押し直しは、回数が違っても止めない</summary>
        public string? LastSaveToken { get; set; }
        /// <summary>最後に保存した人（表示名）。止めたときの知らせに使う</summary>
        public string? LastSavedBy { get; set; }

        // ===== 清掃指示の回収（前回の清掃指示への対応） =====
        /// <summary>前回の清掃指示への対応。SealConfirmed＝清掃済（シール確認）／JudgedDone＝清掃済（シールなし・槽の状態から判断）／Reissue＝未清掃・追いついていない・疑わしい（再指示）。前回の指示がなかった点検は null。</summary>
        public string? CleaningFollowUp { get; set; }
        /// <summary>「清掃済（シール確認）」で確認した、清掃シールの日付。</summary>
        public DateTime? CleaningSealSeen { get; set; }
        /// <summary>この点検が清掃指示のとき、何回目の指示か（1＝初回、2以上＝再指示）。清掃指示でないときは 0。</summary>
        public int CleaningCount { get; set; }
        /// <summary>この清掃指示の、最初の指示日（再指示しても変わらない）。</summary>
        public DateTime? CleaningFirstDate { get; set; }
        /// <summary>再指示のとき、前回の指示日（報告書の「前回要清掃 ○月○日」に使う）。</summary>
        public DateTime? CleaningPrevDate { get; set; }

        // 〔1. 水質状況〕
        // 透視度・水温・pH は文字列型（数値のほか、連動入力による既定値「〃（同上）」もそのまま保存・印字する）。DOは対象外のため数値型のまま
        public string? An1_Appearance { get; set; }
        public string? An1_Odor { get; set; }
        public string? An1_Clarity { get; set; }
        public string? An1_Temp { get; set; }
        public string? An1_pH { get; set; }
        public double? An1_DO { get; set; }

        public string? An2_Appearance { get; set; }
        public string? An2_Odor { get; set; }
        public string? An2_Clarity { get; set; }
        public string? An2_Temp { get; set; }
        public string? An2_pH { get; set; }
        public double? An2_DO { get; set; }

        public string? Aero_Appearance { get; set; }
        public string? Aero_Odor { get; set; }
        public string? Aero_Clarity { get; set; }
        public string? Aero_Temp { get; set; }
        public string? Aero_pH { get; set; }
        public double? Aero_DO { get; set; }

        public string? Sed_Appearance { get; set; }
        public string? Sed_Odor { get; set; }
        public string? Sed_Clarity { get; set; }
        public string? Sed_Temp { get; set; }
        public string? Sed_pH { get; set; }
        public double? Sed_DO { get; set; }

        // 槽5・槽6（追加槽）。型式マスターで 5・6行目を有効にした場合のみ使用（既存記録は NULL）
        public string? Ch5_Appearance { get; set; }
        public string? Ch5_Odor { get; set; }
        public string? Ch5_Clarity { get; set; }
        public string? Ch5_Temp { get; set; }
        public string? Ch5_pH { get; set; }
        public double? Ch5_DO { get; set; }

        public string? Ch6_Appearance { get; set; }
        public string? Ch6_Odor { get; set; }
        public string? Ch6_Clarity { get; set; }
        public string? Ch6_Temp { get; set; }
        public string? Ch6_pH { get; set; }
        public double? Ch6_DO { get; set; }

        // 消毒槽（pH・DOは消毒槽では扱わない）
        public string? Dis_Appearance { get; set; }
        public string? Dis_Clarity { get; set; }
        public string? Dis_Temp { get; set; }
        public double? Dis_Cl { get; set; }
        /// <summary>薬剤補給の量（例: "0.5"。単位 kg は画面・帳票側で付与）</summary>
        public string? Dis_ChemicalAmount { get; set; }

        // 〔2. 各槽の点検〕
        public string? An1_Scum { get; set; }
        public string? An1_Sludge { get; set; }
        public string? An1_Cleaning { get; set; }
        public string? An2_Scum { get; set; }
        public string? An2_Sludge { get; set; }
        public string? An2_Cleaning { get; set; }

        public string? Aero_Filter { get; set; }
        /// <summary>担体流動ベースの槽3（担体流動槽）：担体の流出（無／有）。ろ材汚泥は Aero_Filter（良／逆洗）</summary>
        public string? Aero_Outflow { get; set; }
        public string? Aero_Transfer { get; set; }
        public string? Aero_TransferRate { get; set; }
        public string? Aero_Status { get; set; }
        public string? Aero_Meter { get; set; }
        // 槽3の名称が「処理水槽／沈殿槽」を含む場合の専用項目（沈殿汚泥・スカム返送：無・有）
        public string? Aero_SedSludge { get; set; }
        public string? Aero_ScumReturn { get; set; }

        public string? Sed_Sludge { get; set; }
        public string? Sed_Return { get; set; }
        /// <summary>高速固液分離槽：水位の上昇（無／有）と、逆洗タイマー（1日の回数・1回の運転分）</summary>
        public string? Sed_Level { get; set; }
        public string? Sed_BwCount { get; set; }
        public string? Sed_BwMinutes { get; set; }

        /// <summary>槽4の名称が「接触ばっ気槽」の場合の、接触ばっ気用の項目（ろ材汚れ・移送水量・ばっ気状況・パイプ汚れ）</summary>
        public string? Ch4_Filter { get; set; }
        public string? Ch4_Transfer { get; set; }
        public string? Ch4_TransferRate { get; set; }
        public string? Ch4_Status { get; set; }
        public string? Ch4_Meter { get; set; }

        public string? Ch5_Scum { get; set; }
        public string? Ch5_Sludge { get; set; }
        public string? Ch5_Cleaning { get; set; }
        public string? Ch6_Scum { get; set; }
        public string? Ch6_Sludge { get; set; }
        public string? Ch6_Cleaning { get; set; }
        // 槽5・槽6の名称が「処理水槽／沈殿槽」を含む場合のスカム返送（沈殿汚泥は Ch5_Sludge / Ch6_Sludge を使用）
        public string? Ch5_ScumReturn { get; set; }
        public string? Ch6_ScumReturn { get; set; }

        public string? Dis_Chemical { get; set; }
        public string? Dis_Sludge { get; set; }
        public string? Dis_Pipe { get; set; }

        // 〔3. 装置の点検〕
        public string? Blower_Element { get; set; }
        public string? Blower_PartsName { get; set; }
        public string? Blower_Parts { get; set; }
        public string? Blower_Oil { get; set; }

        public string? Recirc_Transfer { get; set; }
        public string? Recirc_TransferRate { get; set; }
        public string? Recirc_Meter { get; set; }

        public string? Pump_RawStatus { get; set; }
        public string? Pump_RawFloat { get; set; }
        public string? Pump_OutStatus { get; set; }
        public string? Pump_OutFloat { get; set; }

        // 〔4. 総合判定〕
        public string OverallStatus { get; set; } = "異常なし";
        public string? Remarks { get; set; }
    }
}