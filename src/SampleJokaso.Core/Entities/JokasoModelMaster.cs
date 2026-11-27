using System;
using System.Linq;
using System.ComponentModel.DataAnnotations.Schema;

namespace SampleJokaso.Core.Entities
{
    /// <summary>
    /// 浄化槽機種（型式）マスター
    /// 画面（管理簿の「＋ 新規型式を追加」モーダル）から 1 件ずつ登録される。
    /// </summary>
    public class JokasoModelMaster
    {
        /// <summary>処理方式「その他」選択時のベース項目パターンの選択肢名（接触ばっ気ベース）</summary>
        public const string PatternContact = "接触ばっ気";

        /// <summary>処理方式「その他」選択時のベース項目パターンの選択肢名（担体流動ベース）</summary>
        public const string PatternCarrier = "担体流動";

        /// <summary>槽1〜2（嫌気濾床室）の既定名。両ベースパターン共通。</summary>
        public const string DefaultChamber1 = "嫌気濾床1室";
        public const string DefaultChamber2 = "嫌気濾床2室";

        /// <summary>
        /// 〔水質状況〕〔各槽の点検〕の槽の最大行数（消毒槽を除く）。
        /// 1〜4行目は既存の槽（嫌気濾床1室・2室 / 接触ばっ気槽・担体流動槽 / 沈殿槽・高速固液分離槽）、5・6行目は追加槽。
        /// </summary>
        public const int MaxChamberRows = 6;

        /// <summary>槽5・槽6（追加槽）の名称が未入力のときの既定名</summary>
        public const string DefaultChamber5 = "第5槽";
        public const string DefaultChamber6 = "第6槽";

        /// <summary>BOD 値が未設定の型式・型式未設定の記録で印字する既定値（mg/ℓ）</summary>
        public const string DefaultBodValue = "20";

        /// <summary>BOD 値の最大文字数</summary>
        public const int BodValueMaxLength = 20;

        /// <summary>型式未設定の記録・新規型式の既定の行有効状態（1〜4行目のみ有効 = 従来レイアウト）</summary>
        public static readonly bool[] DefaultChamberEnabled = { true, true, true, true, false, false };

        public int Id { get; set; }
        public string Maker { get; set; } = "";     // メーカー名 (例: ダイキ, クボタ, 西原ネオ)
        public string ModelName { get; set; } = ""; // 型式名 (例: MCH, KZ)。人槽は含めない（人槽は顧客データ JokasoMaster.Capacity で管理）

        /// <summary>処理方式（例: 接触ばっ気, 担体流動, その他）。選択肢は JokasoModelController.TreatmentTypeOptions を参照</summary>
        public string TreatmentType { get; set; } = "接触ばっ気";

        /// <summary>
        /// TreatmentType = "その他" のときのみ有効な、ベースとなる点検項目パターン（"接触ばっ気" or "担体流動"）。
        /// それ以外の TreatmentType では null（未使用）。
        /// </summary>
        public string? OtherBasePattern { get; set; }

        /// <summary>
        /// 槽名（1〜4室）のカスタム名。TreatmentType = "その他" のときのみユーザーが自由入力した値を保持する。
        /// それ以外の TreatmentType では null（既定名を都度算出して使う）。
        /// 例: Chamber3Name = "沈殿分離槽", Chamber4Name = "生物濾過槽"
        /// </summary>
        public string? Chamber1Name { get; set; }
        public string? Chamber2Name { get; set; }
        public string? Chamber3Name { get; set; }
        public string? Chamber4Name { get; set; }

        /// <summary>
        /// 槽5・槽6（追加槽）の名称。処理方式に関係なく保存する（既定名が無いため）。
        /// 点検項目は槽1〜2と同じ汎用項目（スカム・沈殿汚泥・清掃）を使用する。
        /// </summary>
        public string? Chamber5Name { get; set; }
        public string? Chamber6Name { get; set; }

        /// <summary>
        /// 〔水質状況〕〔各槽の点検〕の1〜6行目を報告書で使用するか（false = 入力画面・PDFで非表示にして詰める）。
        /// 既存データはマイグレーションで 1〜4行目 = true、5・6行目 = false として引き継ぐ。
        /// </summary>
        public bool Chamber1Enabled { get; set; } = true;
        public bool Chamber2Enabled { get; set; } = true;
        public bool Chamber3Enabled { get; set; } = true;
        public bool Chamber4Enabled { get; set; } = true;
        public bool Chamber5Enabled { get; set; }
        public bool Chamber6Enabled { get; set; }

        /// <summary>
        /// 槽3〜6の〔各槽の点検〕の「項目の種類」（ChamberKinds）。null・空は「自動」（槽の名前とベースで決める）。
        /// メーカー独自の槽など、名前で決まらないときに、型式の画面で直接選ぶ。
        /// </summary>
        public string? Chamber3Kind { get; set; }
        public string? Chamber4Kind { get; set; }
        public string? Chamber5Kind { get; set; }
        public string? Chamber6Kind { get; set; }

        /// <summary>
        /// 処理能力欄の BOD 値（mg/ℓ）。自由記述（例: "20", "10以下"）。null・空欄は既定値 20 として印字する。
        /// 報告書・点検入力画面の「処理能力：BOD : XX mg/ℓ」に印字する。単位は保存時に取り除く。
        /// </summary>
        public string? BodValue { get; set; }

        /// <summary>
        /// 〔装置の点検〕の「循環移送量」行を使用するか（false = 点検入力画面で非表示、PDF はハイフン表示）。
        /// 既存データはマイグレーションで true（使用する）として引き継ぐ。
        /// </summary>
        public bool RecircEnabled { get; set; } = true;

        /// <summary>〔装置の点検〕の「原水ポンプ」行を使用するか（false = 点検入力画面で非表示、PDF はハイフン表示）。既存データは true。</summary>
        public bool RawPumpEnabled { get; set; } = true;

        /// <summary>〔装置の点検〕の「放流ポンプ」行を使用するか（false = 点検入力画面で非表示、PDF はハイフン表示）。既存データは true。</summary>
        public bool OutPumpEnabled { get; set; } = true;

        /// <summary>登録日時</summary>
        public DateTime CreatedAt { get; set; } = DateTime.Now;

        /// <summary>最終更新日時（編集で内容を書き換えたとき）</summary>
        public DateTime? UpdatedAt { get; set; }

        /// <summary>論理削除フラグ。true の型式はプルダウンに表示しないが、過去の報告書からの参照は維持される。</summary>
        public bool IsDeleted { get; set; }

        /// <summary>論理削除日時</summary>
        public DateTime? DeletedAt { get; set; }

        /// <summary>
        /// 旧版（履歴）の場合、後継となる最新版の型式Id。null なら最新版。
        /// 報告書作成済みの型式を編集すると、編集前の内容をこの履歴行へ退避し、過去の点検記録はこの履歴行を参照し続ける。
        /// </summary>
        public int? SupersededById { get; set; }

        /// <summary>プルダウンに表示する有効な最新版か</summary>
        [NotMapped]
        public bool IsActive => !IsDeleted && SupersededById == null;

        /// <summary>管理簿のプルダウンに表示する名称（例: ダイキ MCH）</summary>
        [NotMapped]
        public string ShortName => $"{Maker} {ModelName}".Trim();

        /// <summary>ツールチップ・確認メッセージ等に表示する名称（例: ダイキ MCH（接触ばっ気））</summary>
        [NotMapped]
        public string DisplayName => TreatmentType == "その他"
            ? $"{ShortName}（その他: {EffectiveChamberNames.Chamber3}・{EffectiveChamberNames.Chamber4}）"
            : $"{ShortName}（{TreatmentType}）";

        /// <summary>
        /// 「浄化槽名」欄の文字列を組み立てる（PDF・点検入力画面・型式プレビュー共通の書式）。
        /// 書式: [メーカー名] [型式名]-[人槽]型 [処理能力] m³/日 [人槽]人槽（例: ダイキ MCH-5型 1.0 m³/日 5人槽）
        /// メーカー名・型式名は型式マスター、人槽・処理能力は顧客データ（または点検記録作成時点の値）から渡す。未設定の要素は詰めて出力する。
        /// </summary>
        public static string BuildJokasoName(string? maker, string? modelName, int capacity, decimal? processingVolume, string separator = " ")
        {
            var parts = new[]
            {
                maker?.Trim(),
                BuildModelWithCapacity(modelName, capacity),
                processingVolume.HasValue ? $"{FormatProcessingVolume(processingVolume.Value)} m³/日" : null,
                capacity > 0 ? $"{capacity}人槽" : null
            };
            return string.Join(separator, parts.Where(p => !string.IsNullOrEmpty(p)));
        }

        /// <summary>
        /// 型式名と人槽から「MCH-5型」を組み立てる。人槽が未設定なら型式名のみ。
        /// 型式名に人槽入りの旧表記（MCH-5型 / MCH-5）や末尾の「型」が残っていても二重にならないよう取り除いてから付与する。
        /// </summary>
        public static string BuildModelWithCapacity(string? modelName, int capacity)
        {
            if (capacity <= 0) return (modelName ?? "").Trim();
            var name = StripCapacitySuffix(modelName, capacity);
            if (name.Length == 0) return "";
            if (name.EndsWith("型")) name = name.Substring(0, name.Length - 1).TrimEnd();
            return name.Length == 0 ? $"{capacity}型" : $"{name}-{capacity}型";
        }

        /// <summary>
        /// 型式名の末尾にある人槽表記（例: 人槽 5 のとき「MCH-5型」「MCH-5」→「MCH」）を取り除く。
        /// Excel の型式列やマイグレーション前の型式名を、人槽を含まない型式名に揃える用途。capacity 未指定時は任意の数字を対象にする。
        /// </summary>
        public static string StripCapacitySuffix(string? modelName, int? capacity)
        {
            var name = (modelName ?? "").Trim();
            var digits = capacity.HasValue ? capacity.Value.ToString() : @"\d+";
            var m = System.Text.RegularExpressions.Regex.Match(name, $@"^(.+?)\s*[-‐－]\s*{digits}\s*型?$");
            return m.Success ? m.Groups[1].Value.Trim() : name;
        }

        /// <summary>
        /// 処理能力の標準値（人槽 × 0.2 m³/日。例: 5人槽 → 1.0, 7人槽 → 1.4）。顧客データに処理能力が未設定の場合に使う。
        /// </summary>
        public static decimal? StandardProcessingVolume(int capacity) =>
            capacity > 0 ? Math.Round(capacity * 0.2m, 3) : null;

        /// <summary>処理能力の表示書式（小数1桁以上。例: 1 → "1.0", 1.25 → "1.25"）</summary>
        public static string FormatProcessingVolume(decimal value) =>
            value.ToString("0.0##", System.Globalization.CultureInfo.InvariantCulture);

        /// <summary>報告書に印字する BOD 値（未設定なら既定値 20）</summary>
        [NotMapped]
        public string EffectiveBodValue => string.IsNullOrWhiteSpace(BodValue) ? DefaultBodValue : BodValue.Trim();

        /// <summary>
        /// BOD 値の入力を正規化する。前後の空白と末尾の単位（mg/ℓ, mg/L, mg/l。全角含む）を取り除き、空欄なら null（= 既定値 20）。
        /// </summary>
        public static string? NormalizeBodValue(string? raw)
        {
            var s = (raw ?? "").Normalize(System.Text.NormalizationForm.FormKC).Trim();
            s = System.Text.RegularExpressions.Regex.Replace(s, @"\s*mg\s*/\s*[lLℓ]\s*$", "").Trim();
            return s.Length == 0 ? null : s;
        }

        /// <summary>処理能力欄の文字列（例: "BOD : 20mg/ℓ"）。PDF・点検入力画面・型式プレビュー共通</summary>
        public static string BuildBodText(JokasoModelMaster? model) =>
            $"BOD : {model?.EffectiveBodValue ?? DefaultBodValue}mg/ℓ";

        /// <summary>循環移送量の行を使用するか（型式未設定の記録は従来どおり使用する）</summary>
        public static bool IsRecircEnabled(JokasoModelMaster? model) => model?.RecircEnabled ?? true;

        /// <summary>原水ポンプの行を使用するか（型式未設定の記録は従来どおり使用する）</summary>
        public static bool IsRawPumpEnabled(JokasoModelMaster? model) => model?.RawPumpEnabled ?? true;

        /// <summary>放流ポンプの行を使用するか（型式未設定の記録は従来どおり使用する）</summary>
        public static bool IsOutPumpEnabled(JokasoModelMaster? model) => model?.OutPumpEnabled ?? true;

        /// <summary>指定したベースパターンにおける槽1〜4の既定名を返す</summary>
        public static (string Chamber1, string Chamber2, string Chamber3, string Chamber4) GetPatternDefaults(string? basePattern) =>
            basePattern == PatternCarrier
                ? (DefaultChamber1, DefaultChamber2, "担体流動槽", "高速固液分離槽")
                : (DefaultChamber1, DefaultChamber2, "接触ばっ気槽", "沈殿槽");

        /// <summary>
        /// この型式で実際に採用する点検項目パターン（"接触ばっ気" または "担体流動"）。
        /// TreatmentType が "その他" の場合は OtherBasePattern（未設定時は接触ばっ気）を返す。
        /// </summary>
        [NotMapped]
        public string EffectiveBasePattern => TreatmentType == "その他"
            ? (string.IsNullOrWhiteSpace(OtherBasePattern) ? PatternContact : OtherBasePattern!)
            : TreatmentType;

        /// <summary>
        /// 画面・報告書で実際に表示すべき槽1〜4の名称。
        /// TreatmentType = "その他" の場合はカスタム名（未入力項目のみベースパターンの既定名で補完）、
        /// それ以外は TreatmentType に対応する既定名を返す。
        /// </summary>
        [NotMapped]
        public (string Chamber1, string Chamber2, string Chamber3, string Chamber4) EffectiveChamberNames
        {
            get
            {
                var defaults = GetPatternDefaults(EffectiveBasePattern);
                if (TreatmentType != "その他") return defaults;

                return (
                    string.IsNullOrWhiteSpace(Chamber1Name) ? defaults.Chamber1 : Chamber1Name!,
                    string.IsNullOrWhiteSpace(Chamber2Name) ? defaults.Chamber2 : Chamber2Name!,
                    string.IsNullOrWhiteSpace(Chamber3Name) ? defaults.Chamber3 : Chamber3Name!,
                    string.IsNullOrWhiteSpace(Chamber4Name) ? defaults.Chamber4 : Chamber4Name!
                );
            }
        }
        /// <summary>槽5・槽6（追加槽）の表示名（未入力時は既定名）</summary>
        [NotMapped]
        public string EffectiveChamber5Name => string.IsNullOrWhiteSpace(Chamber5Name) ? DefaultChamber5 : Chamber5Name!;
        [NotMapped]
        public string EffectiveChamber6Name => string.IsNullOrWhiteSpace(Chamber6Name) ? DefaultChamber6 : Chamber6Name!;

        /// <summary>1〜6行目の有効状態（添字 0 = 1行目）</summary>
        [NotMapped]
        public bool[] ChamberEnabledFlags => new[] { Chamber1Enabled, Chamber2Enabled, Chamber3Enabled, Chamber4Enabled, Chamber5Enabled, Chamber6Enabled };

        /// <summary>有効な行数（消毒槽を除く）</summary>
        [NotMapped]
        public int EnabledChamberCount => ChamberEnabledFlags.Count(e => e);

        /// <summary>
        /// カスタム槽名（1〜4室）が設定されているか、または処理方式「その他」等で個別表示が必要かどうかを判定
        /// </summary>
        [NotMapped]
        public bool HasCustomChambers => TreatmentType == "その他" ||
            (!string.IsNullOrWhiteSpace(Chamber1Name) && Chamber1Name != DefaultChamber1) ||
            (!string.IsNullOrWhiteSpace(Chamber2Name) && Chamber2Name != DefaultChamber2) ||
            (!string.IsNullOrWhiteSpace(Chamber3Name)) ||
            (!string.IsNullOrWhiteSpace(Chamber4Name));

        /// <summary>
        /// 〔各槽の点検〕の槽1〜2（嫌気濾床槽エリア）の左側見出しとして表示すべき名称。
        /// 1室と2室が合体している場合やカスタム名（例: 沈殿分離槽）が登録されている場合はその名称を反映する。
        /// </summary>
        [NotMapped]
        public string EffectiveChamber12Header => ResolveChamber12Header(Chamber1Name, Chamber2Name);

        /// <summary>
        /// 槽1・槽2の名称から〔各槽の点検〕の左側見出し（親見出し）を導出する。
        /// </summary>
        public static string ResolveChamber12Header(string? c1, string? c2)
        {
            c1 = c1?.Trim();
            c2 = c2?.Trim();

            if (string.IsNullOrEmpty(c1) && string.IsNullOrEmpty(c2))
                return "嫌気濾床槽";

            if ((c1 == null || c1 == DefaultChamber1) && (c2 == null || c2 == DefaultChamber2))
                return "嫌気濾床槽";

            static string EnsureTankSuffix(string s)
            {
                if (string.IsNullOrEmpty(s)) return "嫌気濾床槽";
                return s.EndsWith("槽") ? s : s + "槽";
            }

            string s1 = StripRoomSuffix(c1 ?? "");
            string s2 = StripRoomSuffix(c2 ?? "");

            // 1室と2室が合体、またはプレフィックスが共通（例: 沈殿分離1室・2室）
            if (!string.IsNullOrEmpty(s1) && s1 == s2)
                return EnsureTankSuffix(s1);

            // c1 にカスタム入力があり c2 が未入力またはデフォルトの場合（1室と2室合体で槽1のみ入力されたケース）
            string primary = !string.IsNullOrEmpty(c1) && c1 != DefaultChamber1
                ? c1
                : (!string.IsNullOrEmpty(c2) && c2 != DefaultChamber2 ? c2 : (c1 ?? c2 ?? "嫌気濾床槽"));

            return EnsureTankSuffix(StripRoomSuffix(primary));
        }

        /// <summary>
        /// 〔各槽の点検〕で槽1・槽2を1つの見出し（rowspan）にまとめて「第1室／第2室」表示できるか。
        /// 既定名（嫌気濾床1室・2室）、または「沈殿分離槽1室・2室」のように室番号を除いた名称が共通の場合に true。
        /// </summary>
        public static bool IsChamber12Merged(string? c1, string? c2)
        {
            c1 = c1?.Trim();
            c2 = c2?.Trim();
            if ((string.IsNullOrEmpty(c1) || c1 == DefaultChamber1) && (string.IsNullOrEmpty(c2) || c2 == DefaultChamber2))
                return true;

            string s1 = StripRoomSuffix(c1 ?? "");
            return s1.Length > 0 && s1 != c1 && s1 == StripRoomSuffix(c2 ?? "") && c1 != c2;
        }

        /// <summary>
        /// 槽名に「処理水槽」または「沈殿槽」を含む槽か。該当する槽3〜6は〔各槽の点検〕を
        /// 専用項目（沈殿汚泥：無・有 ／ スカム返送：無・有）に切り替える（入力画面・PDF・型式プレビュー共通の判定）。
        /// </summary>
        public static bool IsSedimentationChamber(string? name) =>
            !string.IsNullOrWhiteSpace(name) && (name.Contains("処理水槽") || name.Contains("沈殿槽"));

        /// <summary>
        /// 槽名に「接触ばっ気」を含む槽（接触ばっ気槽）か。該当する槽は、担体流動ベースの型式でも、
        /// 〔各槽の点検〕を接触ばっ気用の項目（ろ材汚れ・移送水量・ばっ気状況・パイプ汚れ）で出す。
        /// 槽3は Aero_ の欄、槽4は Ch4_ の欄に記録する（入力画面・PDF・型式プレビュー共通の判定）。
        /// </summary>
        public static bool IsContactAerationChamber(string? name) =>
            !string.IsNullOrWhiteSpace(name) && (name.Contains("接触ばっ気") || name.Contains("接触曝気"));

        /// <summary>槽n（3〜6）に設定された「項目の種類」（自動は null）</summary>
        public string? KindOf(int chamber) => chamber switch
        {
            3 => Chamber3Kind, 4 => Chamber4Kind, 5 => Chamber5Kind, 6 => Chamber6Kind, _ => null
        };

        /// <summary>槽n（3〜6）の、実際の〔各槽の点検〕の項目の種類（ChamberKinds.Contact など）。型式の設定・槽の名前・ベースから決める</summary>
        public string LayoutOf(int chamber)
        {
            var names = EffectiveChamberNames;
            string name = chamber switch { 3 => names.Chamber3, 4 => names.Chamber4, 5 => EffectiveChamber5Name, 6 => EffectiveChamber6Name, _ => "" };
            return ChamberKinds.Resolve(chamber, name, KindOf(chamber), EffectiveBasePattern == PatternCarrier);
        }

        private static string StripRoomSuffix(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            string[] suffixes = { "第1室", "第2室", "第１室", "第２室", "1室", "2室", "１室", "２室", "室" };
            foreach (var suf in suffixes)
            {
                if (s.EndsWith(suf))
                    return s.Substring(0, s.Length - suf.Length).TrimEnd();
            }
            return s;
        }
    }

    /// <summary>
    /// 槽3〜6の〔各槽の点検〕の「項目の種類」。点検入力画面（Web・アプリ）・報告書PDF・型式のプレビューで、共通に使う。
    /// 槽ごとに使える種類は、記録の欄が、用意されているものだけ（槽3：接触ばっ気／担体流動／沈殿、槽4：沈殿／高速固液分離／接触ばっ気、槽5・6：汎用／沈殿）。
    /// </summary>
    public static class ChamberKinds
    {
        public const string Contact = "接触ばっ気";     // ろ材汚れ・移送水量・ばっ気状況・パイプ汚れ
        public const string Carrier = "担体流動";       // 担体の流出・ばっ気状況・ろ材汚泥・移送水量・計量器・パイプ内部汚れ（槽3）
        public const string Sediment = "沈殿";          // 沈殿汚泥・スカム返送
        public const string Separator = "高速固液分離"; // 担体の流出・返送水量・水位の上昇・逆洗タイマー（槽4）
        public const string General = "汎用";           // スカム・沈殿汚泥・清掃（槽5・6）

        public static string[] AllowedFor(int chamber) => chamber switch
        {
            3 => new[] { Contact, Carrier, Sediment },
            4 => new[] { Sediment, Separator, Contact },
            _ => new[] { General, Sediment }
        };

        /// <summary>その槽で使える種類だけを返す。「自動」（空）や、使えない値は、null（自動）</summary>
        public static string? Normalize(int chamber, string? raw)
        {
            var v = (raw ?? "").Trim();
            if (v.Length == 0 || v == "自動") return null;
            return AllowedFor(chamber).Contains(v) ? v : null;
        }

        /// <summary>
        /// 槽の、実際の項目の種類。優先の順：①型式で選んだ種類／②名前に「処理水槽」「沈殿槽」を含む→沈殿／
        /// ③槽3・4で、名前に「接触ばっ気」を含む→接触ばっ気／④ベースの既定（槽3：担体流動ベースなら担体流動、そうでなければ接触ばっ気。
        /// 槽4：担体流動ベースなら高速固液分離、そうでなければ沈殿。槽5・6：汎用）。
        /// </summary>
        public static string Resolve(int chamber, string? name, string? kind, bool carrierBase)
        {
            var k = Normalize(chamber, kind);
            if (k != null) return k;
            if (JokasoModelMaster.IsSedimentationChamber(name)) return Sediment;
            if ((chamber == 3 || chamber == 4) && JokasoModelMaster.IsContactAerationChamber(name)) return Contact;
            return chamber switch
            {
                3 => carrierBase ? Carrier : Contact,
                4 => carrierBase ? Separator : Sediment,
                _ => General
            };
        }
    }
}
