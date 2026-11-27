using System;

namespace SampleJokaso.Core.Entities
{
    /// <summary>
    /// 契約区分（村案件・別荘案件）。DB には int（1 / 2）で保存される。
    /// ※ 元請・下請の区分は ContractorType を使用する。
    /// </summary>
    public enum ContractType
    {
        /// <summary>村案件（既定値）</summary>
        VillageProject = 1,
        /// <summary>別荘案件</summary>
        VillaProject = 2
    }

    public static class ContractTypeExtensions
    {
        public const string VillageLabel = "村";
        public const string VillaLabel = "別荘";

        /// <summary>画面・Excel 表示用の名称（村 / 別荘）</summary>
        public static string ToLabel(this ContractType type) => type == ContractType.VillaProject ? VillaLabel : VillageLabel;

        /// <summary>URL の絞り込みパラメータ用キー（village / villa）</summary>
        public static string ToKey(this ContractType type) => type == ContractType.VillaProject ? "villa" : "village";

        /// <summary>
        /// 「村」「村案件」「別荘」「別荘案件」「village」「villa」「1」「2」等を契約区分に変換する。
        /// 空欄・解釈できない値は false。
        /// </summary>
        public static bool TryParse(string? text, out ContractType type)
        {
            type = ContractType.VillageProject;
            var s = (text ?? "").Replace("　", "").Replace(" ", "").Trim();
            if (s.Length == 0) return false;

            switch (s.ToLowerInvariant())
            {
                case "村": case "村案件": case "village": case "villageproject": case "1": case "１":
                    type = ContractType.VillageProject;
                    return true;
                case "別荘": case "別荘案件": case "villa": case "villaproject": case "2": case "２":
                    type = ContractType.VillaProject;
                    return true;
                default:
                    return false;
            }
        }
    }
}
