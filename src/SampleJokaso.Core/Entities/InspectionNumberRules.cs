using System.Globalization;
using System.Text.RegularExpressions;

namespace SampleJokaso.Core.Entities
{
    /// <summary>
    /// 点検入力の数値（水温・pH・DO）の入力ルール。Web版・アプリ・サーバーで同じものを使う（画面側の JavaScript も、同じ規則）。
    ///  ・水温：整数、または小数第1位まで（第2位は入れられない）。0〜60℃（温泉の流れ込みで50℃になることがある）。数字だけ入れて、範囲を超えるときは、小数第1位とみなす（253 → 25.3）
    ///  ・pH ：小数第1位まで必ず付ける。0〜14。7 → 7.0、65 → 6.5、70 → 7.0
    ///  ・DO ：pH と同様。0〜20 mg/l。5 → 5.0、56 → 5.6、100 → 10.0
    ///  ・残留塩素：pH と同様。0〜5.0 mg/l。1 → 1.0、15 → 1.5（0.1 は「0.1」と入れる）
    /// 数字だけのときの読み方：整数として範囲に収まるなら整数（pH・DOは「.0」を付ける）、収まらなければ「最後の1桁を小数」として読み、それも範囲外なら、入力できない。
    /// 「〃」（同上）と空欄は、そのまま。
    /// </summary>
    public static class InspectionNumberRules
    {
        public const decimal TempMax = 60m;
        public const decimal PhMax = 14m;
        public const decimal DoMax = 20m;
        public const decimal ClMax = 5m;

        /// <summary>項目名（例: Aero_Temp）から、種類（temp／ph／do）を返す。対象外は null</summary>
        public static string? KindOf(string? name)
        {
            if (string.IsNullOrEmpty(name)) return null;
            var i = name.LastIndexOf('_');
            var suffix = i >= 0 ? name[(i + 1)..] : name;
            return suffix switch { "Temp" => "temp", "pH" => "ph", "DO" => "do", "Cl" => "cl", _ => null };
        }

        private static decimal MaxOf(string kind) => kind == "temp" ? TempMax : kind == "ph" ? PhMax : kind == "cl" ? ClMax : DoMax;

        private static readonly Regex DigitsOrDecimal = new(@"^\d*\.?\d*$", RegexOptions.Compiled);

        /// <summary>確定したときの値に直す。入力できない値は null（元の値は、変えない）</summary>
        public static string? Normalize(string? kind, string? raw)
        {
            if (kind == null) return raw;
            var s = (raw ?? "").Trim();
            if (s.Length == 0 || s == "〃") return s;
            if (s == "." || !DigitsOrDecimal.IsMatch(s)) return null;
            var max = MaxOf(kind);

            if (s.Contains('.'))
            {
                var d = decimal.Parse(s.StartsWith('.') ? "0" + s : s.TrimEnd('.') , CultureInfo.InvariantCulture);
                d = Math.Round(d, 1, MidpointRounding.AwayFromZero);
                if (d > max) return null;
                // 水温は、小数点だけで終わるとき（25.）は整数。それ以外は、小数第1位まで
                if (kind == "temp" && s.EndsWith('.')) return d.ToString("0", CultureInfo.InvariantCulture);
                return d.ToString("0.0", CultureInfo.InvariantCulture);
            }

            if (s.Length > 4) return null;
            var n = long.Parse(s, CultureInfo.InvariantCulture);
            if (n <= max)
                return kind == "temp" ? n.ToString(CultureInfo.InvariantCulture) : n.ToString(CultureInfo.InvariantCulture) + ".0";
            var tenth = n / 10m;
            if (tenth <= max) return tenth.ToString("0.0", CultureInfo.InvariantCulture);
            return null;
        }

        /// <summary>入力の途中として、あり得る文字列か（テンキーで、範囲を超える・小数第2位になるキーを、受け付けない）</summary>
        public static bool Possible(string? kind, string? raw)
        {
            if (kind == null) return true;
            var s = raw ?? "";
            if (s.Length == 0 || s == "〃") return true;
            var max = MaxOf(kind);
            if (s.Contains('.'))
            {
                if (!Regex.IsMatch(s, @"^\d{0,2}\.\d?$")) return false;
                var d = decimal.Parse((s.StartsWith('.') ? "0" : "") + (s.EndsWith('.') ? s + "0" : s), CultureInfo.InvariantCulture);
                return d <= max;
            }
            if (!Regex.IsMatch(s, @"^\d{1,3}$")) return false;
            return long.Parse(s, CultureInfo.InvariantCulture) <= (long)(max * 10);
        }

        /// <summary>保存の前に、水温・pH・DO を、すべて確定の形に直す（直せない値は、そのまま）</summary>
        public static void NormalizeModel(InspectionInputViewModel m)
        {
            foreach (var p in typeof(InspectionInputViewModel).GetProperties())
            {
                if (p.PropertyType != typeof(string) || !p.CanWrite) continue;
                var kind = KindOf(p.Name);
                if (kind == null) continue;
                var cur = p.GetValue(m) as string;
                var n = Normalize(kind, cur);
                if (n != null && n != cur) p.SetValue(m, n);
            }
        }
    }
}
