using SampleJokaso.Api.Controllers;
using SampleJokaso.Infrastructure.Services;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace SampleJokaso.Api.Services
{
    /// <summary>要対応現場サマリー（清掃が必要な現場／ブロワー不良の現場）のPDF。月度まるごとDLに入れる</summary>
    public static class AbnormalSummaryPdf
    {
        public static byte[] Build(LedgerSummaryViewModel m)
        {
            InspectionReportPdfService.EnsureReady();
            const string line = "#94a3b8";
            var doc = Document.Create(container =>
            {
                container.Page(page =>
                {
                    page.Size(PageSizes.A4);   // A4の縦
                    page.Margin(20);
                    page.DefaultTextStyle(x => x.FontSize(8f).FontFamily("Noto Sans JP").FontColor("#1e293b"));
                    page.Header().Column(h =>
                    {
                        h.Item().AlignCenter().Text($"令和{m.TargetYear - 2018}年 {m.TargetMonth} 月度 浄化槽点検 ブロワー不良・清掃一覧表").FontSize(13).Bold();
                        h.Item().PaddingVertical(4).Row(r =>
                        {
                            r.RelativeItem().Text("提出先：サンプル環境(株) / サンプル村役場 / くみ取り業者 各位").FontSize(8);
                            r.AutoItem().Text($"点検月：令和{m.TargetYear - 2018}年 {m.TargetMonth} 月").FontSize(8);
                        });
                    });
                    page.Content().Column(col =>
                    {
                        col.Spacing(8);

                        // 今回の点検の件数（人槽区分ごと）
                        col.Item().Border(0.5f).BorderColor("#cbd5e1").Background("#f8fafc").Padding(6).Text(t =>
                        {
                            t.Span($"今回の点検：{m.InspectedCount} 件").Bold();
                            t.Span($"（対象 {m.TargetCount} 件" + (m.InspectedCount < m.TargetCount ? $"。まだ {m.TargetCount - m.InspectedCount} 件" : "") + "）");
                            if (m.TierCounts.Count > 0) t.Span("　" + string.Join("　／　", m.TierCounts.Select(x => $"{x.Tier} {x.Inspected}件")));
                        });

                        col.Item().Text("1. 清掃依頼・汚泥くみ取りが必要な現場 (◯)").Bold().FontSize(10.5f);
                        col.Item().Table(t =>
                        {
                            t.ColumnsDefinition(c => { c.ConstantColumn(34); c.ConstantColumn(44); c.ConstantColumn(50); c.RelativeColumn(2); c.ConstantColumn(30); c.ConstantColumn(52); c.RelativeColumn(3.2f); });
                            foreach (var name in new[] { "管理No.", "地区", "番地", "使用者名", "人槽", "メーカー", "所見・備考" }) Head(t, name, line);
                            if (m.CleanItems.Count == 0) Empty(t, 7, line);
                            foreach (var x in m.CleanItems)
                            {
                                Cell(t, x.ManagementNo.ToString(), line, true); Cell(t, x.Area, line, true); Cell(t, x.Address, line, true);
                                Cell(t, x.ClientName + " 様", line, false); Cell(t, x.Capacity.HasValue ? x.Capacity + "人" : "-", line, true);
                                Cell(t, x.Maker, line, true); Cell(t, x.Remarks, line, false);
                            }
                        });

                        col.Item().PaddingTop(6).Text("2. ブロワ修理・交換・補修が必要な現場 (△)").Bold().FontSize(10.5f);
                        col.Item().Table(t =>
                        {
                            t.ColumnsDefinition(c => { c.ConstantColumn(34); c.ConstantColumn(40); c.ConstantColumn(48); c.RelativeColumn(1.8f); c.ConstantColumn(28); c.RelativeColumn(1.5f); c.RelativeColumn(1.3f); c.ConstantColumn(44); c.RelativeColumn(2.4f); });
                            foreach (var name in new[] { "管理No.", "地区", "番地", "使用者名", "人槽", "登録メーカー・型式", "所見記載の型番", "対応状況", "状態・所見メモ" }) Head(t, name, line);
                            if (m.BlowerFaultItems.Count == 0) Empty(t, 9, line);
                            foreach (var x in m.BlowerFaultItems)
                            {
                                Cell(t, x.ManagementNo.ToString(), line, true); Cell(t, x.Area, line, true); Cell(t, x.Address, line, true);
                                Cell(t, x.ClientName + " 様", line, false); Cell(t, x.Capacity.HasValue ? x.Capacity + "人" : "-", line, true);
                                Cell(t, string.IsNullOrWhiteSpace(x.BlowerMakerModel) ? "未登録" : x.BlowerMakerModel, line, false);
                                Cell(t, string.IsNullOrWhiteSpace(x.BlowerPartNumber) ? "未記載" : x.BlowerPartNumber, line, false);
                                Cell(t, string.IsNullOrEmpty(x.CaseStage) ? "案件なし" : x.CaseStage, line, true);
                                Cell(t, x.Remarks, line, false);
                            }
                        });

                        col.Item().PaddingTop(6).Text("3. その他装置修繕・異常対応が必要な現場 (△)").Bold().FontSize(10.5f);
                        col.Item().Table(t =>
                        {
                            t.ColumnsDefinition(c => { c.ConstantColumn(34); c.ConstantColumn(44); c.ConstantColumn(50); c.RelativeColumn(2); c.ConstantColumn(30); c.ConstantColumn(52); c.RelativeColumn(3.2f); });
                            foreach (var name in new[] { "管理No.", "地区", "番地", "使用者名", "人槽", "メーカー", "異常箇所・所見メモ" }) Head(t, name, line);
                            if (m.OtherRepairItems.Count == 0) Empty(t, 7, line);
                            foreach (var x in m.OtherRepairItems)
                            {
                                Cell(t, x.ManagementNo.ToString(), line, true); Cell(t, x.Area, line, true); Cell(t, x.Address, line, true);
                                Cell(t, x.ClientName + " 様", line, false); Cell(t, x.Capacity.HasValue ? x.Capacity + "人" : "-", line, true);
                                Cell(t, x.Maker, line, true); Cell(t, x.Remarks, line, false);
                            }
                        });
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

        private static void Head(TableDescriptor t, string text, string line) =>
            t.Cell().Background("#e2e8f0").Border(0.5f).BorderColor(line).PaddingVertical(3).AlignCenter().AlignMiddle().Text(text).Bold().FontSize(8f);

        private static void Cell(TableDescriptor t, string text, string line, bool center)
        {
            var c = t.Cell().Border(0.4f).BorderColor(line).PaddingVertical(3).PaddingHorizontal(3).AlignMiddle();
            if (center) c = c.AlignCenter();
            c.Text(text ?? "").FontSize(8.5f);
        }

        private static void Empty(TableDescriptor t, int cols, string line) =>
            t.Cell().ColumnSpan((uint)cols).Border(0.4f).BorderColor(line).PaddingVertical(6).AlignCenter().Text("該当なし").FontColor("#64748b");
    }
}
