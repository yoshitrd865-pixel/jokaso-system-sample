using System.Text.RegularExpressions;
using ClosedXML.Excel;
using SampleJokaso.Infrastructure.Services;
using SampleJokaso.Infrastructure.Services.Maui;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace SampleJokaso.Api.Services
{
    /// <summary>
    /// 管理簿（顧客リスト）を、紙のリスト用紙と同じ使い方ができる Excel・PDF にして出力する。
    /// 列は、画面の管理簿と同じ（NO. / 地区名 / 番地 / 使用者名 / 人槽 / メーカー / 担当 / 装置状態 / 清掃状況 / 6・9・12・3月度）。
    /// 月度のセルは、画面と同じ「10/1 〇」（点検日と印。〇＝清掃依頼、△＝ブロワー要対応）。地区が変わるところに赤線を引く。
    /// </summary>
    public static class LedgerListExportService
    {
        private static readonly string[] Headers =
            { "NO.", "地区名", "番地", "使用者名", "人槽", "メーカー", "担当", "装置状態", "清掃状況", "6月度", "9月度", "12月度", "3月度" };

        // バッジの先頭の絵文字（⚠️ ✅ 🚨）は、PDFのフォントで表示できないため取り除く
        private static readonly Regex LeadingEmoji = new(@"^[^\p{L}\p{N}（(]+");

        public record ListRow(string No, string Area, string Address, string Client, string Capacity, string Maker,
            string Inspector, string Device, string Cleaning, string[] Months, bool AreaStart, string OtherDevice = "")
        {
            public string[] Values => new[] { No, Area, Address, Client, Capacity, Maker, Inspector, Device, Cleaning }.Concat(Months).ToArray();
            /// <summary>印刷用：「装置状態」の列を「備考」にして、点検の所見・特記事項メモ（自由記入）を書く</summary>
            public string[] PrintValues => new[] { No, Area, Address, Client, Capacity, Maker, Inspector, OtherDevice, Cleaning }.Concat(Months).ToArray();
        }

        /// <summary>
        /// 印刷用の「備考」：点検の「所見・特記事項メモ」（自由記入）。ブロワーの型番の行・清掃の自動の文（清掃状況の列に出る）・「【要修繕】」の見出しは、取り除く。
        /// 長いときは、先頭の約30文字だけ（全文は、管理簿の画面か、報告書で）。メモが空のときは、空欄。
        /// </summary>
        public static string RemarkNote(string? remarks)
        {
            var r = remarks ?? "";
            r = Regex.Replace(r, @"【ブロワ不良】型番[：:][^\n【]*", "");
            r = Regex.Replace(r, @"汚泥の引抜清掃が必要です。（前回要清掃[^）]*）", "");
            r = r.Replace("【要修繕】", "");
            r = Regex.Replace(r, @"\s*\r?\n\s*", " ").Trim();
            return r.Length > 30 ? r.Substring(0, 30) + "…" : r;
        }

        public static string Title(int year) => $"令和{year - 2018}年度 サンプル村浄化槽管理表 サンプル環境(株)";
        public const string Legend = "〇印は清掃依頼　△印はブロワー要対応";

        public static List<ListRow> BuildRows(LedgerIndexResult data)
        {
            var rows = new List<ListRow>();
            string? prevArea = null;
            // 地区ごとにまとめて並べる（地区の順番は、各地区で最初に出てくる管理ナンバー順。地区の中は管理ナンバー順）。
            // 管理ナンバー順のままだと、地区が入り交じるデータで、赤線だらけになるため
            static int No(LedgerRowDto i) => i.ManagementNo == 0 ? int.MaxValue : i.ManagementNo;
            var areaOrder = data.Items.GroupBy(i => i.Area).ToDictionary(g => g.Key, g => g.Min(No));
            foreach (var r in data.Items.OrderBy(i => areaOrder[i.Area]).ThenBy(No).ThenBy(i => i.Id))
            {
                var months = LedgerQueryService.TargetMonths.Select(m =>
                {
                    if (!r.MonthStatuses.TryGetValue(m, out var st) || !st.IsDone) return "";
                    return (st.InspectionDateText + " " + st.StatusMark.Trim()).Trim();
                }).ToArray();

                var device = string.Join("・", r.DeviceAlerts.Select(a => LeadingEmoji.Replace(a.Text, "").Trim()));
                var cleaning = r.CleaningBadge is { } cb ? LeadingEmoji.Replace(cb.Text, "").Trim() : "";
                // ブロワー以外の不良（ポンプなど）。印刷用の「備考」に書く
                var otherDevice = string.Join("・", r.DeviceAlerts.Where(a => !a.Text.Contains("ブロワ")).Select(a => LeadingEmoji.Replace(a.Text, "").Trim()));

                rows.Add(new ListRow(
                    r.ManagementNo > 0 ? r.ManagementNo.ToString() : "",
                    r.Area, r.Address, r.ClientName,
                    r.Capacity?.ToString() ?? "", r.Maker, r.AssignedInspector, device, cleaning, months,
                    AreaStart: prevArea != null && prevArea != r.Area, OtherDevice: RemarkNote(r.LatestRemarks)));
                prevArea = r.Area;
            }
            return rows;
        }

        // ---------------------------------------------------------------- 担当の突き合わせ表
        public record CheckRow(string Inspector, int ManagementNo, string Contract, string Area, string Address, string Client,
            string Capacity, string Maker, string Model);

        /// <summary>
        /// 担当の突き合わせ表（A4の縦）：担当者ごとにページを分け、受け持ちの家を、管理ナンバーの順（村 → 別荘）に並べる。
        /// 左はしの「確認」の欄に、紙のリストと合っていたら、印を付けてもらう。
        /// </summary>
        public static byte[] BuildCheckPdf(int year, List<CheckRow> rows, List<string> inspectorOrder)
        {
            InspectionReportPdfService.EnsureReady();
            const string line = "#94a3b8";
            static int No(CheckRow r) => r.ManagementNo == 0 ? int.MaxValue : r.ManagementNo;
            int Order(string n) { var i = inspectorOrder.IndexOf(n); return i < 0 ? 999 : i; }
            var groups = rows.GroupBy(r => r.Inspector).OrderBy(g => Order(g.Key)).ThenBy(g => g.Key).ToList();
            string[] heads = { "確認", "NO.", "区分", "地区名", "番地", "使用者名", "人槽", "メーカー", "型式" };

            var doc = Document.Create(container =>
            {
                if (groups.Count == 0)
                {
                    container.Page(page =>
                    {
                        page.Size(PageSizes.A4);
                        page.Margin(24);
                        page.DefaultTextStyle(x => x.FontSize(11).FontFamily("Noto Sans JP"));
                        page.Content().Text("この担当者の受け持ちは、ありません。");
                    });
                    return;
                }
                foreach (var g in groups)
                {
                    var list = g.OrderBy(No).ToList();
                    container.Page(page =>
                    {
                        page.Size(PageSizes.A4);
                        page.Margin(22);
                        page.DefaultTextStyle(x => x.FontSize(9).FontFamily("Noto Sans JP").FontColor("#1e293b"));
                        page.Header().PaddingBottom(6).Row(r =>
                        {
                            r.RelativeItem().Text($"令和{year - 2018}年度　担当の確認表").FontSize(13).Bold();
                            r.AutoItem().AlignBottom().Text($"担当：{(g.Key.Length > 0 ? g.Key : "（未設定）")}　{list.Count}件").FontSize(12).Bold();
                        });
                        page.Content().Table(t =>
                        {
                            t.ColumnsDefinition(c =>
                            {
                                c.ConstantColumn(30);     // 確認
                                c.ConstantColumn(38);     // NO.
                                c.ConstantColumn(30);     // 区分
                                c.ConstantColumn(56);     // 地区名
                                c.ConstantColumn(70);     // 番地
                                c.RelativeColumn(2f);     // 使用者名
                                c.ConstantColumn(28);     // 人槽
                                c.ConstantColumn(62);     // メーカー
                                c.RelativeColumn(1.4f);   // 型式
                            });
                            t.Header(h =>
                            {
                                foreach (var hd in heads)
                                    h.Cell().Background("#e2e8f0").Border(0.5f).BorderColor(line).PaddingVertical(3).AlignCenter().AlignMiddle().Text(hd).Bold();
                            });
                            foreach (var r in list)
                            {
                                string[] vals = { "", r.ManagementNo > 0 ? r.ManagementNo.ToString() : "未採番", r.Contract, r.Area, r.Address, r.Client, r.Capacity, r.Maker, r.Model };
                                for (int i = 0; i < vals.Length; i++)
                                {
                                    var cell = t.Cell().Border(0.4f).BorderColor(line).PaddingVertical(3).PaddingHorizontal(3).MinHeight(20).AlignMiddle();
                                    if (i is 0 or 1 or 2 or 6) cell = cell.AlignCenter();
                                    cell.Text(vals[i]).FontSize(i == 1 || i == 5 ? 10 : 9);
                                }
                            }
                        });
                        page.Footer().AlignRight().Text(x =>
                        {
                            x.Span("出力日 " + DateTime.Now.ToString("yyyy/M/d") + "　").FontSize(7);
                            x.CurrentPageNumber().FontSize(7);
                            x.Span(" / ").FontSize(7);
                            x.TotalPages().FontSize(7);
                        });
                    });
                }
            });
            return doc.GeneratePdf();
        }

        // ---------------------------------------------------------------- Excel
        public static byte[] BuildExcel(int year, List<ListRow> rows)
        {
            using var wb = new XLWorkbook();
            var ws = wb.Worksheets.Add("管理表");
            int cols = Headers.Length;

            ws.Cell(1, 1).Value = Title(year);
            ws.Range(1, 1, 1, cols - 3).Merge().Style.Font.SetBold().Font.SetFontSize(14);
            ws.Cell(1, cols - 2).Value = Legend;
            ws.Range(1, cols - 2, 1, cols).Merge().Style.Font.SetFontSize(9);

            for (int c = 0; c < cols; c++) ws.Cell(3, c + 1).Value = Headers[c];
            var head = ws.Range(3, 1, 3, cols);
            head.Style.Font.SetBold().Fill.SetBackgroundColor(XLColor.FromHtml("#e2e8f0"));
            head.Style.Alignment.SetHorizontal(XLAlignmentHorizontalValues.Center);

            int r0 = 4;
            for (int i = 0; i < rows.Count; i++)
            {
                var values = rows[i].Values;
                for (int c = 0; c < values.Length; c++) ws.Cell(r0 + i, c + 1).Value = values[c];
            }

            if (rows.Count > 0)
            {
                var body = ws.Range(3, 1, r0 + rows.Count - 1, cols);
                body.Style.Border.SetInsideBorder(XLBorderStyleValues.Thin).Border.SetInsideBorderColor(XLColor.FromHtml("#94a3b8"));
                body.Style.Border.SetOutsideBorder(XLBorderStyleValues.Thin).Border.SetOutsideBorderColor(XLColor.FromHtml("#94a3b8"));
                // 地区が変わるところに、赤線（内側の罫線のあとに引いて、上書きされないようにする）
                for (int i = 0; i < rows.Count; i++)
                {
                    if (!rows[i].AreaStart) continue;
                    ws.Range(r0 + i, 1, r0 + i, cols).Style
                        .Border.SetTopBorder(XLBorderStyleValues.Medium).Border.SetTopBorderColor(XLColor.Red);
                }
                // 人槽・月度は中央そろえ
                ws.Range(r0, 5, r0 + rows.Count - 1, 5).Style.Alignment.SetHorizontal(XLAlignmentHorizontalValues.Center);
                ws.Range(r0, 10, r0 + rows.Count - 1, cols).Style.Alignment.SetHorizontal(XLAlignmentHorizontalValues.Center);
            }

            double[] widths = { 6, 11, 14, 18, 6, 14, 8, 16, 22, 11, 11, 11, 11 };
            for (int c = 0; c < cols; c++) ws.Column(c + 1).Width = widths[c];

            ws.SheetView.FreezeRows(3);
            ws.PageSetup.PageOrientation = XLPageOrientation.Landscape;
            ws.PageSetup.PaperSize = XLPaperSize.A4Paper;
            ws.PageSetup.FitToPages(1, 0);
            ws.PageSetup.SetRowsToRepeatAtTop(3, 3);

            using var ms = new MemoryStream();
            wb.SaveAs(ms);
            return ms.ToArray();
        }

        // ---------------------------------------------------------------- PDF
        /// <param name="includeDevice">false：印刷用（A4縦）。「装置状態」の列を「備考」にして、所見・特記事項メモを書く。ブロワー不良の「△」の印は、出す</param>
        public static byte[] BuildPdf(int year, List<ListRow> rows, bool includeDevice = true)
        {
            var keep = Enumerable.Range(0, Headers.Length).ToArray();
            InspectionReportPdfService.EnsureReady();
            const string line = "#94a3b8";

            var doc = Document.Create(container =>
            {
                container.Page(page =>
                {
                    page.Size(includeDevice ? PageSizes.A4.Landscape() : PageSizes.A4);   // 印刷用（includeDevice=false）は、A4の縦
                    page.Margin(includeDevice ? 20 : 18);
                    page.DefaultTextStyle(x => x.FontSize(includeDevice ? 8f : 7.5f).FontFamily("Noto Sans JP").FontColor("#1e293b"));

                    page.Header().PaddingBottom(6).Row(r =>
                    {
                        r.RelativeItem().Text(Title(year)).FontSize(13).Bold();
                        r.AutoItem().AlignBottom().Text(Legend).FontSize(8);
                    });

                    page.Content().Table(t =>
                    {
                        t.ColumnsDefinition(c =>
                        {
                            foreach (var i in keep)
                            {
                                if (includeDevice)
                                {
                                    switch (i)
                                    {
                                        case 0: c.ConstantColumn(24); break;     // NO.
                                        case 1: c.ConstantColumn(48); break;     // 地区名
                                        case 2: c.ConstantColumn(58); break;     // 番地
                                        case 3: c.RelativeColumn(2.2f); break;   // 使用者名
                                        case 4: c.ConstantColumn(26); break;     // 人槽
                                        case 5: c.ConstantColumn(52); break;     // メーカー
                                        case 6: c.ConstantColumn(34); break;     // 担当
                                        case 7: c.RelativeColumn(1.5f); break;   // 装置状態
                                        case 8: c.RelativeColumn(1.9f); break;   // 清掃状況
                                        default: c.ConstantColumn(50); break;    // 月度
                                    }
                                }
                                else
                                {
                                    // A4の縦（幅 約555pt）に収める
                                    switch (i)
                                    {
                                        case 0: c.ConstantColumn(22); break;     // NO.
                                        case 1: c.ConstantColumn(40); break;     // 地区名
                                        case 2: c.ConstantColumn(48); break;     // 番地
                                        case 3: c.RelativeColumn(1.7f); break;   // 使用者名
                                        case 4: c.ConstantColumn(22); break;     // 人槽
                                        case 5: c.ConstantColumn(58); break;     // メーカー（「ハウステック」が、折り返さない幅）
                                        case 6: c.ConstantColumn(28); break;     // 担当
                                        case 7: c.RelativeColumn(2.1f); break;   // 備考（所見・特記事項メモ）
                                        case 8: c.RelativeColumn(1.0f); break;   // 清掃状況
                                    default: c.ConstantColumn(38); break;    // 月度
                                    }
                                }
                            }
                        });

                        t.Header(h =>
                        {
                            foreach (var hi in keep)
                                h.Cell().Background("#e2e8f0").Border(0.5f).BorderColor(line)
                                    .PaddingVertical(2).AlignCenter().AlignMiddle().Text(!includeDevice && hi == 7 ? "備考" : Headers[hi]).Bold();
                        });

                        foreach (var r in rows)
                        {
                            var vals = includeDevice ? r.Values : r.PrintValues;
                            foreach (var c in keep)
                            {
                                bool center = c is 0 or 4 or 6 || c >= 9;
                                IContainer cell = t.Cell();
                                // 地区が変わる行は、上の線だけ赤くする（赤線の中に、通常の罫線を入れ子にする）
                                if (r.AreaStart) cell = cell.BorderTop(1.4f).BorderColor("#dc2626").Element(inner => inner);
                                cell = cell.Border(0.4f).BorderColor(line);
                                cell = cell.PaddingVertical(2).PaddingHorizontal(2).MinHeight(14).AlignMiddle();
                                if (center) cell = cell.AlignCenter();
                                cell.Text(vals[c]).FontSize(c == 3 ? 8.5f : 8f);
                            }
                        }
                    });

                    page.Footer().AlignRight().Text(x =>
                    {
                        x.Span("出力日 " + DateTime.Now.ToString("yyyy/M/d") + "　").FontSize(7);
                        x.CurrentPageNumber().FontSize(7);
                        x.Span(" / ").FontSize(7);
                        x.TotalPages().FontSize(7);
                    });
                });
            });
            return doc.GeneratePdf();
        }
    }
}
