using ClosedXML.Excel;
using SampleJokaso.Core.Entities;
using SampleJokaso.Infrastructure.Services;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace SampleJokaso.Api.Services
{
    /// <summary>ブロワー故障リスト（紙の「ブロワー故障リスト」の電子版）を、Excel・PDF にして出力する。</summary>
    public static class BlowerListExportService
    {
        private static readonly string[] PdfHeaders = { "状況", "担当", "管理先", "ブロワー機種", "修理/交換", "部品", "担当者へ連絡", "修理済み", "取付日", "メモ" };
        private static readonly string[] ExcelHeaders = { "状況", "担当", "管理先", "ブロワー機種", "修理/交換", "部品", "担当者へ連絡", "修理済み", "取付日", "金額(円)", "請求日", "メモ" };

        private static string D(DateTime? d) => d.HasValue ? $"{d.Value.Month}/{d.Value.Day}" : "";
        private static string Res(BlowerCase c) => c.Resolution == BlowerCase.Repair ? "修理" : c.Resolution == BlowerCase.Replace ? "交換" : "";
        private static string Parts(BlowerCase c) => c.PartsStatus == BlowerCase.Requested || c.PartsStatus == BlowerCase.Ordered ? "部品待ち" + (c.OrderRequestedDate.HasValue ? $" {D(c.OrderRequestedDate)}" : "") : "";
        private static string Place(BlowerCase c) => c.JokasoMaster == null ? "" : $"{c.JokasoMaster.Area} {c.JokasoMaster.Address} {c.JokasoMaster.ClientName}".Trim();

        public static byte[] BuildExcel(List<BlowerCase> cases, bool includeAmount = true)
        {
            using var wb = new XLWorkbook();
            var ws = wb.Worksheets.Add("ブロワー故障リスト");
            ws.Cell(1, 1).Value = "ブロワー故障リスト";
            ws.Range(1, 1, 1, 6).Merge().Style.Font.SetBold().Font.SetFontSize(14);
            ws.Cell(1, 10).Value = "出力日 " + DateTime.Now.ToString("yyyy/M/d");

            for (int c = 0; c < ExcelHeaders.Length; c++) ws.Cell(3, c + 1).Value = ExcelHeaders[c];
            var head = ws.Range(3, 1, 3, ExcelHeaders.Length);
            head.Style.Font.SetBold().Fill.SetBackgroundColor(XLColor.FromHtml("#e2e8f0"));
            head.Style.Alignment.SetHorizontal(XLAlignmentHorizontalValues.Center);

            for (int i = 0; i < cases.Count; i++)
            {
                var c = cases[i];
                var v = new[] { c.Stage, c.JokasoMaster?.AssignedInspector ?? "", Place(c), c.BlowerModel, Res(c), Parts(c), D(c.ContactedDate), D(c.RepairedDate), D(c.InstalledDate), "", D(c.BilledDate), c.Memo ?? "" };
                for (int k = 0; k < v.Length; k++) ws.Cell(4 + i, k + 1).Value = v[k];
                if (includeAmount && c.AmountYen.HasValue) ws.Cell(4 + i, 10).Value = c.AmountYen.Value;
            }
            if (cases.Count > 0)
            {
                var body = ws.Range(3, 1, 3 + cases.Count, ExcelHeaders.Length);
                body.Style.Border.SetInsideBorder(XLBorderStyleValues.Thin).Border.SetOutsideBorder(XLBorderStyleValues.Thin);
                ws.Range(4, 10, 3 + cases.Count, 10).Style.NumberFormat.SetFormat("#,##0");
            }
            double[] widths = { 10, 8, 30, 18, 10, 12, 12, 10, 10, 12, 10, 30 };
            for (int c = 0; c < widths.Length; c++) ws.Column(c + 1).Width = widths[c];
            ws.SheetView.FreezeRows(3);
            ws.PageSetup.PageOrientation = XLPageOrientation.Landscape;
            ws.PageSetup.PaperSize = XLPaperSize.A4Paper;
            ws.PageSetup.FitToPages(1, 0);

            using var ms = new MemoryStream();
            wb.SaveAs(ms);
            return ms.ToArray();
        }

        /// <summary>PDF（印刷用。金額は載せない）</summary>
        public static byte[] BuildPdf(List<BlowerCase> cases)
        {
            InspectionReportPdfService.EnsureReady();
            const string line = "#94a3b8";
            var doc = Document.Create(container =>
            {
                container.Page(page =>
                {
                    page.Size(PageSizes.A4.Landscape());
                    page.Margin(20);
                    page.DefaultTextStyle(x => x.FontSize(9f).FontFamily("Noto Sans JP").FontColor("#1e293b"));
                    page.Header().PaddingBottom(6).Row(r =>
                    {
                        r.RelativeItem().Text("ブロワー故障リスト").FontSize(14).Bold();
                        r.AutoItem().AlignBottom().Text("出力日 " + DateTime.Now.ToString("yyyy/M/d")).FontSize(8);
                    });
                    page.Content().Table(t =>
                    {
                        t.ColumnsDefinition(c =>
                        {
                            c.ConstantColumn(44);   // 状況
                            c.ConstantColumn(34);   // 担当
                            c.RelativeColumn(3f);   // 管理先
                            c.RelativeColumn(1.6f); // 機種
                            c.ConstantColumn(40);   // 修理/交換
                            c.ConstantColumn(58);   // 部品
                            c.ConstantColumn(56);   // 連絡
                            c.ConstantColumn(40);   // 修理済み
                            c.ConstantColumn(40);   // 取付日
                            c.RelativeColumn(1.6f); // メモ
                        });
                        t.Header(h =>
                        {
                            foreach (var name in PdfHeaders)
                                h.Cell().Background("#e2e8f0").Border(0.5f).BorderColor(line).PaddingVertical(2).AlignCenter().AlignMiddle().Text(name).Bold().FontSize(8);
                        });
                        foreach (var c in cases)
                        {
                            var v = new[] { c.Stage, c.JokasoMaster?.AssignedInspector ?? "", Place(c), c.BlowerModel, Res(c), Parts(c), D(c.ContactedDate), D(c.RepairedDate), D(c.InstalledDate), c.Memo ?? "" };
                            for (int k = 0; k < v.Length; k++)
                            {
                                var cell = t.Cell().Border(0.4f).BorderColor(line).PaddingVertical(3).PaddingHorizontal(2).MinHeight(18).AlignMiddle();
                                if (k is 0 or 1 or 4 or 5 or 6 or 7 or 8) cell = cell.AlignCenter();
                                cell.Text(v[k]).FontSize(k == 2 ? 9f : 8.5f);
                            }
                        }
                    });
                });
            });
            return doc.GeneratePdf();
        }
    }
}
