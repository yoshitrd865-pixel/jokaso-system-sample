using SampleJokaso.Core.Entities;
using System.Net;
using System.Text;

namespace SampleJokaso.Infrastructure.Services
{
    /// <summary>
    /// Web版PDF（QuestPDF）と同じ構成・同じ見た目の報告書を HTML で組み立てる。
    /// QuestPDF は Android 上では動作しないため、端末（MAUI）ではこの HTML を画像化して A4 の PDF にする（オフライン対応）。
    /// 〔水質状況〕〔各槽の点検〕〔装置の点検〕〔総合判定〕の内容・並び・丸囲みは GenerateReportPdf と揃えること。
    /// </summary>
    public partial class InspectionReportPdfService
    {
        private const string ReportHtmlCss = """
            .rpt, .rpt * { box-sizing: border-box; }
            .rpt { width: 595pt; padding: 15pt 35pt; background: #fff; color: #1e293b; font-family: "Noto Sans JP","Noto Sans CJK JP","Hiragino Kaku Gothic ProN","Yu Gothic","Meiryo",sans-serif; font-size: 8.5pt; font-weight: 400; line-height: 1.25; --ip: 2.5pt; --wp: 4pt; }
            .rpt.compact { --ip: 1.6pt; --wp: 2.5pt; }
            .rpt .title { font-weight: 500; text-align: center; font-size: 14pt; text-decoration: underline; padding: 0 0 6pt; }
            .rpt .row2 { display: flex; padding-bottom: 2pt; }
            .rpt .client { font-weight: 500; width: 320pt; border-bottom: .8pt solid #000; padding: 0 24pt 2pt 16pt; font-size: 18pt; line-height: 1.3; white-space: nowrap; overflow: hidden; }
            .rpt .date { font-weight: 500; width: 205pt; display: flex; align-items: flex-end; justify-content: flex-end; padding-bottom: 2pt; font-size: 12pt; white-space: nowrap; }
            .rpt .row3 { display: flex; }
            .rpt .info { width: 320pt; }
            .rpt .info > div { display: flex; border-bottom: .5pt solid #000; padding: 2pt 0; font-size: 9.5pt; }
            .rpt .info > div:first-child { padding-top: 0; }
            .rpt .info .k { white-space: pre; }
            .rpt .co { width: calc((595pt - 140pt) / 7 * 2.5); margin-left: auto; white-space: nowrap; }
            .rpt .co .n { font-weight: 500; font-size: 14pt; letter-spacing: .2em; }
            .rpt .co .l { font-size: 8.5pt; padding-top: 2pt; }
            .rpt .sec { font-size: 9pt; padding: 2pt 0 1pt 15pt; }
            .rpt .tbl { display: grid; border-top: .6pt solid #000; border-left: .6pt solid #000; }
            .rpt .tbl > * { border-right: .6pt solid #000; border-bottom: .6pt solid #000; min-width: 0; }
            .rpt .th { background: #eee; display: flex; align-items: center; justify-content: center; text-align: center; padding: 2pt 1.5pt; }
            .rpt .th2 { background: #f5f5f5; display: flex; align-items: center; justify-content: center; text-align: center; padding: var(--wp) 1.5pt; }
            .rpt .wq { grid-template-columns: 40pt 30pt repeat(7, 1fr); }
            .rpt .wq .c { display: flex; align-items: center; justify-content: center; padding: var(--wp) 1.5pt; text-align: center; min-height: 1em; }
            .rpt .wq .num { font-weight: 500; flex: 1; text-align: center; font-size: 10.5pt; }
            .rpt .wq .unit { font-size: 8.5pt; padding-right: 2pt; margin-left: auto; white-space: nowrap; }
            .rpt .wq .u-only { justify-content: flex-end; }
            .rpt .ins { grid-template-columns: 70pt 1fr; }
            .rpt .ins > .in { padding: 0; display: block; }
            .rpt .ins > .th2 { padding: 2pt; }
            .rpt .inner { display: grid; border: 0; margin: 0 -.6pt -.6pt 0; height: calc(100% + .6pt); }
            .rpt .inner > * { border-right: .6pt solid #000; border-bottom: .5pt solid #000; min-width: 0; }
            .rpt .inner > .inner-last { border-bottom: .6pt solid #000; }
            .rpt .rs2 { grid-row: span 2; }
            .rpt .sp2 { grid-column: span 2; }
            .rpt .cc { display: flex; align-items: center; padding: var(--ip) 4pt; }
            .rpt .cc .lb { font-size: 9pt; flex: none; white-space: nowrap; }
            .rpt .cc .co2 { font-size: 9pt; flex: none; }
            .rpt .cc .ch { flex: 1; display: flex; align-items: center; justify-content: center; gap: 1em; font-size: 9.5pt; white-space: nowrap; min-width: 0; }
            .rpt .cc .val { flex: 1; text-align: center; font-size: 10pt; }
            .rpt .cc .tx { font-size: 8.5pt; }
            .rpt .ch .b { border: .4pt solid #b8bdc6; border-radius: 999pt; padding: 1.5pt 4.5pt; line-height: 1.2; color: #000; }
            .rpt .ch .b.on { border: 1pt solid #000; font-weight: 500; }
            .rpt .ch .sfx { font-size: .9em; padding-left: 2pt; }
            .rpt .ch.fs { justify-content: flex-start; }
            .rpt .half2 { display: flex; }
            .rpt .half2 > .cc { flex: 0 0 50%; min-width: 0; }
            .rpt .fg2 .ch { justify-content: flex-start; padding-left: 50pt; }
            .rpt .fg .ch { justify-content: flex-start; padding-left: 10pt; }
            .rpt .ch.fs::before { content: ""; flex: 0 0 calc(35% - 1em); }
            .rpt .cc.parts .ch { gap: 3pt; }
            .rpt .odor { display: flex; align-items: center; justify-content: center; gap: 2pt; font-size: 9pt; white-space: nowrap; }
            .rpt .odor .b { border: .4pt solid #b8bdc6; border-radius: 999pt; padding: 1.5pt 3.5pt; line-height: 1.2; color: #000; }
            .rpt .odor .b.on { border: 1pt solid #000; font-weight: 500; }
            .rpt .judge { border: .6pt solid #000; padding: 6pt; }
            .rpt .judge .jrow { position: relative; min-height: 92pt; }
            .rpt.compact .judge .jrow { min-height: 62pt; }
            .rpt .judge .jl { flex: 1; min-width: 0; }
            .rpt .judge .jb { display: flex; justify-content: center; gap: 9pt; font-size: 11pt; white-space: nowrap; }
            .rpt .judge .jb .b { border: .4pt solid #b8bdc6; border-radius: 999pt; padding: 2pt 8pt; line-height: 1.2; color: #000; }
            .rpt .judge .jb .b.on { border: 1pt solid #000; font-weight: 500; }
            .rpt .judge .rm { flex: 1; min-width: 0; font-size: 11pt; line-height: 1.35; padding-top: 8pt; white-space: pre-wrap; word-break: break-all; }
            .rpt .judge .who { position: absolute; right: 0; bottom: 0; font-weight: 500; padding: 0 4pt 2pt 0; font-size: 12pt; white-space: nowrap; }
            """;

        /// <summary>保存済みの点検記録から報告書の HTML を返す（動作確認・サーバー側での利用向け）</summary>
        public string BuildReportHtmlFromRecord(InspectionRecord record, JokasoMaster master)
        {
            var jm = record is { Id: > 0 } ? record.JokasoModelMaster : master?.JokasoModelMaster;
            return BuildReportHtml(master, MapRecordToViewModel(record), jm, record.InspectionDate);
        }

        /// <summary>
        /// 点検入力の内容から、報告書の HTML（スタイル付き）を返す。端末（MAUI）での PDF 作成用。
        /// </summary>
        public string BuildReportHtml(JokasoMaster? master, InspectionInputViewModel model, JokasoModelMaster? jokasoModel, DateTime? inspectionDate)
        {
            var reportType = GetJokasoReportType(master!, jokasoModel);
            var chamberNames = jokasoModel?.EffectiveChamberNames;
            bool[] enabled = jokasoModel?.ChamberEnabledFlags ?? JokasoModelMaster.DefaultChamberEnabled;
            string chamber5Name = jokasoModel?.EffectiveChamber5Name ?? JokasoModelMaster.DefaultChamber5;
            string chamber6Name = jokasoModel?.EffectiveChamber6Name ?? JokasoModelMaster.DefaultChamber6;
            var chambers = GetChamberLabels(master!, reportType, model, chamberNames, chamber5Name, chamber6Name)
                .Where((_, i) => i >= enabled.Length || enabled[i])
                .ToList();
            string chamber1Name = chamberNames?.Chamber1 ?? JokasoModelMaster.DefaultChamber1;
            string chamber2Name = chamberNames?.Chamber2 ?? JokasoModelMaster.DefaultChamber2;
            string chamber3Name = chamberNames?.Chamber3 ?? (reportType == JokasoReportType.Mcb ? "担体流動槽" : "接触ばっ気槽");
            string chamber4Name = chamberNames?.Chamber4 ?? (reportType == JokasoReportType.Mcb ? "高速固液分離槽" : "沈殿槽");
            // 槽3〜6の〔各槽の点検〕の項目の種類：型式で選んだ種類 → 槽名（処理水槽・沈殿槽→沈殿、接触ばっ気→接触ばっ気）→ ベースの既定
            bool carrierBase = reportType == JokasoReportType.Mcb;
            string lay3 = ChamberKinds.Resolve(3, chamber3Name, jokasoModel?.Chamber3Kind, carrierBase);
            string lay4 = ChamberKinds.Resolve(4, chamber4Name, jokasoModel?.Chamber4Kind, carrierBase);
            string lay5 = ChamberKinds.Resolve(5, chamber5Name, jokasoModel?.Chamber5Kind, carrierBase);
            string lay6 = ChamberKinds.Resolve(6, chamber6Name, jokasoModel?.Chamber6Kind, carrierBase);
            bool sed3 = lay3 == ChamberKinds.Sediment;
            bool sed4 = lay4 == ChamberKinds.Sediment;
            bool sed5 = lay5 == ChamberKinds.Sediment;
            bool sed6 = lay6 == ChamberKinds.Sediment;
            bool aero3 = lay3 == ChamberKinds.Contact;
            bool aero4 = lay4 == ChamberKinds.Contact;
            string chamber12Header = chamberNames.HasValue
                ? JokasoModelMaster.ResolveChamber12Header(chamberNames.Value.Chamber1, chamberNames.Value.Chamber2)
                : "嫌気濾床槽";
            string jokasoName = GetReportJokasoName(master, jokasoModel, null);
            string bodText = JokasoModelMaster.BuildBodText(jokasoModel);
            bool recircEnabled = JokasoModelMaster.IsRecircEnabled(jokasoModel);
            bool rawPumpEnabled = JokasoModelMaster.IsRawPumpEnabled(jokasoModel);
            bool outPumpEnabled = JokasoModelMaster.IsOutPumpEnabled(jokasoModel);
            bool compact = enabled.Count(e => e) > 4;
            bool isContact = reportType == JokasoReportType.ContactAeration;

            string E(string? s) => WebUtility.HtmlEncode(s ?? "");
            var sb = new StringBuilder();

            // 丸囲みの選択肢（選んだものを太い黒丸、それ以外は細いグレーの丸）
            string Bubbles(ChoiceSet c, string cls = "b")
            {
                var b = new StringBuilder();
                foreach (var o in c.Options) b.Append($"<span class=\"{cls}{(o == c.Selected ? " on" : "")}\">{E(o)}</span>");
                if (!string.IsNullOrEmpty(c.Suffix)) b.Append($"<span class=\"sfx\">{E(c.Suffix)}</span>");
                return b.ToString();
            }
            string CellChoice(string label, ChoiceSet c, int labelW, string extra = "") =>
                $"<div class=\"cc {extra}\"><span class=\"lb\" style=\"width:{labelW}pt\">{E(label)}</span><span class=\"co2\">：</span><div class=\"ch{(labelW is 45 or 48 ? " fs" : "")}\">{Bubbles(c)}</div></div>";
            string CellValue(string label, string value, int labelW, string extra = "") =>
                $"<div class=\"cc {extra}\"><span class=\"lb\" style=\"width:{labelW}pt\">{E(label)}</span><span class=\"co2\">：</span><span class=\"val\">{E(value)}</span></div>";
            string CellText(string text, string extra = "") => $"<div class=\"cc {extra}\"><span class=\"tx\">{E(text)}</span></div>";
            string Inner(string cols, string cells) => $"<div class=\"in\"><div class=\"inner\" style=\"grid-template-columns:{cols}\">{cells}</div></div>";
            string Th(string name) => $"<div class=\"th2\">{E(name)}</div>";

            string Sed(string name, string sludge, string scumReturn)
            {
                static string YesNo(string v) => v is "無" or "有" ? v : "";
                return Th(name) + Inner("1fr 1fr",
                    CellChoice("沈 殿 汚 泥", Choice("無 ・ 有", YesNo(sludge)), 45) +
                    CellChoice("スカム返送", Choice("無 ・ 有", YesNo(scumReturn)), 45));
            }
            string General(string name, string scum, string sludge, string cleaning) =>
                Th(name) + Inner("1fr 1fr 1fr",
                    CellChoice("スカム", Choice("無 ・ 少 ・ 多", scum), 28) +
                    CellChoice("沈殿汚泥", Choice("無 ・ 少 ・ 多", sludge), 38) +
                    CellChoice("清掃", Choice("不要 ・ 要 ・ 実施", cleaning), 20));

            sb.Append($"<style>{ReportHtmlCss}</style>");
            sb.Append($"<div class=\"rpt{(compact ? " compact" : "")}\">");
            sb.Append("<div class=\"title\">合併処理浄化槽維持管理報告書</div>");

            // --- 顧客名 & 年月日 ---
            string dateText = inspectionDate.HasValue ? inspectionDate.Value.ToString("yyyy年 M月 d日") : "年    月    日";
            sb.Append($"<div class=\"row2\"><div class=\"client\" style=\"font-size:{ClientNameFontSize(master?.ClientName).ToString("0.#", System.Globalization.CultureInfo.InvariantCulture)}pt\">{E(master?.ClientName)}  様</div><div class=\"date\">{E(dateText)}</div></div>");

            // --- 浄化槽基本情報 & 会社情報 ---
            string treatmentText = isContact
                ? "■ 接触ばっ気     □ 担体流動生物ろ過     □ その他 (         )"
                : "□ 接触ばっ気     ■ 担体流動生物ろ過     □ その他 (         )";
            sb.Append("<div class=\"row3\"><div class=\"info\">");
            sb.Append($"<div><span class=\"k\">浄化槽名： </span><span>{E(jokasoName)}</span></div>");
            sb.Append($"<div><span class=\"k\">処理方式： </span><span style=\"white-space:pre\">{E(treatmentText)}</span></div>");
            sb.Append($"<div><span class=\"k\">処理能力： </span><span>{E(bodText)}</span></div>");
            sb.Append("</div><div class=\"co\"><div class=\"n\">サンプル環境株式会社</div>");
            sb.Append("<div class=\"l\">〒000-0000 サンプル県サンプル郡サンプル村1-2-3</div>");
            sb.Append("<div class=\"l\">TEL 000-000-0000 FAX 000-000-0000</div>");
            sb.Append("<div class=\"l\">○○県知事登録(00)第000号</div></div></div>");

            // --- 〔水質状況〕 ---
            sb.Append("<div class=\"sec\">〔水質状況〕</div><div class=\"tbl wq\">");
            sb.Append("<div class=\"th\" style=\"grid-column:span 2\">槽 / 項目</div>");
            foreach (var h in new[] { "外観", "臭気", "透視度", "水温", "pH", "Do", "残留塩素" }) sb.Append($"<div class=\"th\">{h}</div>");
            foreach (var ch in chambers)
            {
                sb.Append($"<div class=\"th2\" style=\"grid-column:span 2\">{E(ch.MainName)}</div>");
                for (int vi = 0; vi < ch.DefaultValues.Length; vi++)
                {
                    var val = ch.DefaultValues[vi] ?? "";
                    if (vi == 1 && val != "-")
                    {
                        sb.Append($"<div class=\"c\"><div class=\"odor\">{Bubbles(Choice("無 ・ 微 ・ 有", val))}</div></div>");
                    }
                    else if (val is "cm" or "℃" or "mg/l")
                    {
                        sb.Append($"<div class=\"c u-only\"><span class=\"unit\">{E(val)}</span></div>");
                    }
                    else if (val == "-")
                    {
                        sb.Append("<div class=\"c\">-</div>");
                    }
                    else if (val.Contains(' '))
                    {
                        var parts = val.Split(' ', 2);
                        sb.Append($"<div class=\"c\"><span class=\"num\">{E(parts[0])}</span><span class=\"unit\">{E(parts[1])}</span></div>");
                    }
                    else
                    {
                        sb.Append($"<div class=\"c\"><span class=\"num\"{(vi == 0 ? " style=\"font-size:10pt\"" : "")}>{E(val)}</span></div>");
                    }
                }
            }
            sb.Append("</div>");

            // --- 〔各槽の点検〕 ---
            sb.Append("<div class=\"sec\">〔各槽の点検〕</div><div class=\"tbl ins\">");
            if (enabled[0] && enabled[1])
            {
                sb.Append(Th(chamber12Header));
                sb.Append($"<div class=\"in\"><div class=\"inner\" style=\"grid-template-columns:34pt 1fr 1fr 1fr\">");
                sb.Append("<div class=\"cc\" style=\"justify-content:center;white-space:nowrap\">第１室</div>");
                sb.Append(CellChoice("スカム", Choice("無 ・ 少 ・ 多", model.An1_Scum), 28));
                sb.Append(CellChoice("沈殿汚泥", Choice("無 ・ 少 ・ 多", model.An1_Sludge), 38));
                sb.Append(CellChoice("清掃", Choice("不要 ・ 要 ・ 実施", model.An1_Cleaning), 20));
                sb.Append("<div class=\"cc inner-last\" style=\"justify-content:center;white-space:nowrap\">第２室</div>");
                sb.Append(CellChoice("スカム", Choice("無 ・ 少 ・ 多", model.An2_Scum), 28, "inner-last"));
                sb.Append(CellChoice("沈殿汚泥", Choice("無 ・ 少 ・ 多", model.An2_Sludge), 38, "inner-last"));
                sb.Append(CellChoice("清掃", Choice("不要 ・ 要 ・ 実施", model.An2_Cleaning), 20, "inner-last"));
                sb.Append("</div></div>");
            }
            else
            {
                if (enabled[0]) sb.Append(General(chamber1Name, model.An1_Scum, model.An1_Sludge, model.An1_Cleaning));
                if (enabled[1]) sb.Append(General(chamber2Name, model.An2_Scum, model.An2_Sludge, model.An2_Cleaning));
            }

            if (enabled[2])
            {
                if (sed3)
                {
                    sb.Append(Sed(chamber3Name, model.Aero_SedSludge, model.Aero_ScumReturn));
                }
                else
                {
                    var transfer = Choice("良 ・ 調整 ・ 停止", model.Aero_Transfer, RateSuffix(model.Aero_TransferRate));
                    sb.Append(Th(chamber3Name));
                    if (aero3)
                    {
                        sb.Append(Inner("1fr 1fr",
                            CellChoice("ろ 材 汚 れ", Choice("良 ・ 逆洗", model.Aero_Filter), 45) +
                            CellChoice("ばっ気状況", Choice("良 ・ 詰り ・ 停止", model.Aero_Status), 45, "rs2") +
                            CellChoice("移 送 水 量", transfer, 45) +
                            CellChoice("計量器内部及びパイプ内部汚れ", Choice("良 ・ 洗浄", model.Aero_Meter), 130, "sp2")));
                    }
                    else
                    {
                        sb.Append(Inner("1fr 1fr",
                            CellChoice("担体の流出", Choice("無 ・ 有", model.Aero_Outflow), 45) +
                            CellChoice("ばっ気状況", Choice("良 ・ 詰り ・ 停止", model.Aero_Status), 45, "rs2") +
                            CellChoice("ろ 材 汚 泥", Choice("良 ・ 逆洗", model.Aero_Filter), 45) +
                            CellChoice("移 送 水 量", transfer, 45) +
                            CellChoice("計量器内部及びパイプ内部汚れ", Choice("良 ・ 洗浄", model.Aero_Meter), 130)));
                    }
                }
            }

            if (enabled[3])
            {
                if (aero4)
                {
                    // 槽4が「接触ばっ気槽」：接触ばっ気用の項目（Ch4_ の欄）
                    sb.Append(Th(chamber4Name));
                    sb.Append(Inner("1fr 1fr",
                        CellChoice("ろ 材 汚 れ", Choice("良 ・ 逆洗", model.Ch4_Filter), 45) +
                        CellChoice("ばっ気状況", Choice("良 ・ 詰り ・ 停止", model.Ch4_Status), 45, "rs2") +
                        CellChoice("移 送 水 量", Choice("良 ・ 調整 ・ 停止", model.Ch4_Transfer, RateSuffix(model.Ch4_TransferRate)), 45) +
                        CellChoice("計量器内部及びパイプ内部汚れ", Choice("良 ・ 洗浄", model.Ch4_Meter), 130, "sp2")));
                }
                else if (sed4)
                {
                    sb.Append(Sed(chamber4Name, model.Sed_Sludge, model.Sed_Return));
                }
                else
                {
                    sb.Append(Th(chamber4Name));
                    sb.Append(Inner("1fr 1fr",
                        CellChoice("担体の流出", Choice("無 ・ 有", model.Sed_Sludge), 45) +
                        CellChoice("返 送 水 量", Choice("良 ・ 調整 ・ 停止", model.Sed_Return), 45) +
                        CellChoice("水位の上昇", Choice("無 ・ 有", model.Sed_Level), 45) +
                        CellText(BackwashText(model))));
                }
            }
            if (enabled[4])
                sb.Append(sed5 ? Sed(chamber5Name, model.Ch5_Sludge, model.Ch5_ScumReturn) : General(chamber5Name, model.Ch5_Scum, model.Ch5_Sludge, model.Ch5_Cleaning));
            if (enabled[5])
                sb.Append(sed6 ? Sed(chamber6Name, model.Ch6_Sludge, model.Ch6_ScumReturn) : General(chamber6Name, model.Ch6_Scum, model.Ch6_Sludge, model.Ch6_Cleaning));

            var chemical = Choice("有 ・ 補給", model.Dis_Chemical, string.IsNullOrWhiteSpace(model.Dis_ChemicalAmount) ? "" : $"({model.Dis_ChemicalAmount}kg)");
            sb.Append(Th("消 毒 槽"));
            sb.Append(Inner("1fr 1fr",
                CellChoice("薬 剤 補 給", chemical, 45) +
                CellChoice("堆 積 汚 泥", Choice("無 ・ 有", model.Dis_Sludge), 45) +
                CellChoice("放流管の状況", Choice("良 ・ 水位高い", model.Dis_Pipe), 55, "sp2 fg2")));
            sb.Append("</div>");

            // --- 〔装置の点検〕 ---
            sb.Append("<div class=\"sec\">〔装置の点検〕</div><div class=\"tbl ins\">");
            sb.Append(Th("ブ ロ ワ ー"));
            string partsName = string.IsNullOrWhiteSpace(model.Blower_PartsName) ? "        " : $" {model.Blower_PartsName} ";
            sb.Append(Inner("1fr 1fr",
                CellChoice("エレメント", Choice("良 ・ 清掃 ・ 交換", model.Blower_Element), 48) +
                CellChoice("オイル補給", Choice("良 ・ 補給", model.Blower_Oil), 48) +
                // 補修部品：全幅の1つの欄（間に縦罫線は入れない）。左半分に丸（エレメントと同じ位置）、右半分に部品名
                $"<div class=\"sp2 half2\"><div class=\"cc\">" +
                $"<span class=\"lb\" style=\"width:48pt\">補修部品</span><span class=\"co2\">：</span><div class=\"ch fs\">{Bubbles(Choice("良 ・ 不良 ・ 交換", model.Blower_Parts))}</div></div>" +
                $"<div class=\"cc\"><span class=\"tx\" style=\"white-space:pre-wrap;word-break:break-all\">({E(partsName)})</span></div></div>"));

            sb.Append(Th("循環移送量"));
            sb.Append(Inner("1fr 1fr", recircEnabled
                ? CellChoice("移 送 水 量", Choice("良 ・ 調整 ・ 停止", model.Recirc_Transfer, RateSuffix(model.Recirc_TransferRate)), 45) +
                  CellChoice("計量器内部及びパイプ内部汚れ", Choice("良 ・ 洗浄", model.Recirc_Meter), 130)
                : CellValue("移 送 水 量", "－", 45) + CellValue("計量器内部及びパイプ内部汚れ", "－", 130)));

            sb.Append(Th("原水ポンプ"));
            sb.Append(Inner("1fr 1fr", rawPumpEnabled
                ? CellChoice("運 転 状 況", Choice("良 ・ 不良", model.Pump_RawStatus), 45) +
                  CellChoice("フロートスイッチの作動", Choice("良 ・ 調整", model.Pump_RawFloat), 100, "fg")
                : CellValue("運 転 状 況", "－", 45) + CellValue("フロートスイッチの作動", "－", 100)));

            sb.Append(Th("放流ポンプ"));
            sb.Append(Inner("1fr 1fr", outPumpEnabled
                ? CellChoice("運 転 状 況", Choice("良 ・ 不良", model.Pump_OutStatus), 45) +
                  CellChoice("フロートスイッチの作動", Choice("良 ・ 調整", model.Pump_OutFloat), 100, "fg")
                : CellValue("運 転 状 況", "－", 45) + CellValue("フロートスイッチの作動", "－", 100)));
            sb.Append("</div>");

            // --- 〔総合判定〕 ---
            string overall = model.OverallStatus ?? "";
            string Judge(string text, bool on) => $"<span class=\"b{(on ? " on" : "")}\">{E(text)}</span>";
            sb.Append("<div class=\"sec\">〔総合判定〕</div><div class=\"judge\"><div class=\"jb\">");
            sb.Append(Judge("異常なし", overall.Contains("異常なし")));
            sb.Append(Judge("要修繕・異常有り", overall.Contains("異常有り")));
            sb.Append(Judge("汚泥引き抜き必要", overall.Contains("汚泥引き抜き")));
            sb.Append(Judge("ブロワ不良", overall.Contains("ブロワ不良")));
            sb.Append("</div>");
            sb.Append($"<div class=\"jrow\"><div class=\"rm\">{E(model.Remarks)}</div><div class=\"who\">担当者： {E(model.InspectorName)}</div></div></div>");

            sb.Append("</div>");
            return sb.ToString();
        }
    }
}
