using ClosedXML.Excel;
using SampleJokaso.Core.Entities;
using SampleJokaso.Infrastructure.Services;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace SampleJokaso.Api.Services
{
    /// <summary>
    /// ブロワー案件の写真帳（工事写真）。役場への請求に添える。
    /// 1ページに写真4枚を2×2で並べ、「①作業前」のような見出しを付ける。題名は「2026/9/14 丸紅3-17 白坂公子様 新規ブロワー取付」の形。
    /// 修理の写真（会長）と取付の写真（作業員）は、別のページにする。Excel は1案件につき1シート。
    /// </summary>
    public class BlowerPhotoBookService
    {
        private readonly BlowerPhotoStore _store;

        public BlowerPhotoBookService(BlowerPhotoStore store)
        {
            _store = store;
        }

        private static readonly string[] Circled = { "①", "②", "③", "④" };

        /// <summary>写真帳の1ページ（写真4枚まで）</summary>
        public record Page(string Title, List<(string Caption, byte[] Bytes, int W, int H)> Photos);

        public static string WorkTitle(BlowerCase c, string group) =>
            group == BlowerCasePhoto.RepairGroup ? "ブロワー修理"
            : c.Resolution == BlowerCase.Replace ? "新規ブロワー取付" : "ブロワー取付";

        /// <summary>案件の写真を、写真帳のページにまとめる（修理 → 取付の順。写真がなければ、ページは作らない）</summary>
        public List<Page> BuildPages(BlowerCase c, List<BlowerCasePhoto> photos)
        {
            var pages = new List<Page>();
            var place = c.JokasoMaster == null ? "" : $"{c.JokasoMaster.Address} {c.JokasoMaster.ClientName}様".Trim();
            foreach (var group in new[] { BlowerCasePhoto.RepairGroup, BlowerCasePhoto.InstallGroup })
            {
                var list = photos.Where(p => p.Group == group).OrderBy(p => p.SortOrder).ThenBy(p => p.Id).ToList();
                if (list.Count == 0) continue;
                var date = group == BlowerCasePhoto.RepairGroup
                    ? (c.RepairedDate ?? c.ReportedDate)
                    : (c.InstalledDate ?? c.RepairedDate ?? c.ReportedDate);
                var title = $"{date:yyyy/M/d} {place} {WorkTitle(c, group)}".Replace("  ", " ");
                foreach (var chunk in list.Chunk(4))
                {
                    var items = new List<(string, byte[], int, int)>();
                    for (int i = 0; i < chunk.Length; i++)
                    {
                        var bytes = _store.Read(chunk[i]);
                        if (bytes == null) continue;
                        var cap = string.IsNullOrWhiteSpace(chunk[i].Caption) ? "" : " " + chunk[i].Caption;
                        items.Add((Circled[i] + cap, bytes, chunk[i].Width, chunk[i].Height));
                    }
                    pages.Add(new Page(title, items));
                }
            }
            return pages;
        }

        // ---------------------------------------------------------------- Excel
        // A4 横向き、1ページに 2×2。写真は、横持ち 4:3 の枠（400×300px）。
        // 1ページ＝34行（20px×34＝680px）× 15列（64px×15＝960px）。縮小せず、そのまま、A4横に収まる大きさ
        private const int BoxW = 400, BoxH = 300;     // 1枚の写真を入れる枠（ピクセル）
        private const int PageRows = 34;              // 1ページ分の行数
        private const int RightCol = 9;               // 右側の写真の開始列（I）

        private static (int w, int h) Fit(int w, int h)
        {
            if (w <= 0 || h <= 0) return (BoxW, BoxH);
            var k = Math.Min((double)BoxW / w, (double)BoxH / h);
            return ((int)(w * k), (int)(h * k));
        }

        private static string SheetName(string s, HashSet<string> used)
        {
            var bad = new[] { ':', '\\', '/', '?', '*', '[', ']' };
            var name = new string(s.Where(ch => !bad.Contains(ch)).ToArray()).Trim();
            if (name.Length == 0) name = "案件";
            if (name.Length > 28) name = name[..28];
            var n = name; int i = 2;
            while (!used.Add(n)) n = $"{name} ({i++})";
            return n;
        }

        public byte[] BuildExcel(List<(BlowerCase Case, List<BlowerCasePhoto> Photos)> items)
        {
            using var wb = new XLWorkbook();
            var used = new HashSet<string>();
            int made = 0;
            foreach (var (c, photos) in items)
            {
                var pages = BuildPages(c, photos);
                if (pages.Count == 0) continue;
                var ws = wb.Worksheets.Add(SheetName(c.JokasoMaster?.ClientName ?? $"案件{c.Id}", used));
                made++;
                for (int p = 0; p < pages.Count; p++)
                {
                    int b = 1 + p * PageRows;
                    ws.Cell(b, 2).Value = pages[p].Title;
                    ws.Cell(b, 2).Style.Font.SetFontSize(12);
                    for (int i = 0; i < pages[p].Photos.Count; i++)
                    {
                        var (cap, bytes, w, h) = pages[p].Photos[i];
                        int row = i < 2 ? b + 1 : b + 17;
                        int col = i % 2 == 0 ? 2 : RightCol;
                        ws.Cell(row, col).Value = cap;
                        var (fw, fh) = Fit(w, h);
                        ws.AddPicture(new MemoryStream(bytes)).MoveTo(ws.Cell(row + 1, col)).WithSize(fw, fh);
                    }
                    ws.PageSetup.AddHorizontalPageBreak(b + PageRows - 1);
                }
                ws.PageSetup.PageOrientation = XLPageOrientation.Landscape;
                ws.PageSetup.PaperSize = XLPaperSize.A4Paper;
                ws.PageSetup.Margins.Left = 0.4; ws.PageSetup.Margins.Right = 0.4;
                ws.PageSetup.Margins.Top = 0.4; ws.PageSetup.Margins.Bottom = 0.4;
                ws.PageSetup.PrintAreas.Add(1, 1, pages.Count * PageRows, 15);
            }
            if (made == 0) wb.Worksheets.Add("写真なし").Cell(1, 1).Value = "写真がありません。";
            using var ms = new MemoryStream();
            wb.SaveAs(ms);
            return ms.ToArray();
        }

        // ---------------------------------------------------------------- PDF
        public byte[] BuildPdf(List<(BlowerCase Case, List<BlowerCasePhoto> Photos)> items)
        {
            InspectionReportPdfService.EnsureReady();
            var pages = items.SelectMany(i => BuildPages(i.Case, i.Photos)).ToList();

            var doc = Document.Create(container =>
            {
                if (pages.Count == 0)
                {
                    container.Page(pg => { pg.Size(PageSizes.A4.Landscape()); pg.Margin(30); pg.DefaultTextStyle(x => x.FontFamily("Noto Sans JP")); pg.Content().Text("写真がありません。"); });
                    return;
                }
                foreach (var page in pages)
                {
                    container.Page(pg =>
                    {
                        pg.Size(PageSizes.A4.Landscape());
                        pg.Margin(24);
                        pg.DefaultTextStyle(x => x.FontSize(11).FontFamily("Noto Sans JP").FontColor("#111827"));
                        pg.Header().PaddingBottom(6).Text(page.Title).FontSize(13).Bold();
                        pg.Content().Column(col =>
                        {
                            col.Spacing(8);
                            for (int row = 0; row < 2; row++)
                            {
                                col.Item().Height(245).Row(r =>
                                {
                                    r.Spacing(8);
                                    for (int k = 0; k < 2; k++)
                                    {
                                        int idx = row * 2 + k;
                                        if (idx >= page.Photos.Count) { r.RelativeItem(); continue; }
                                        var ph = page.Photos[idx];
                                        r.RelativeItem().Column(cc =>
                                        {
                                            cc.Item().PaddingBottom(3).Text(ph.Caption).FontSize(10.5f);
                                            cc.Item().AlignLeft().Border(0.6f).BorderColor("#374151").Padding(1).Image(ph.Bytes).FitArea();
                                        });
                                    }
                                });
                            }
                        });
                    });
                }
            });
            return doc.GeneratePdf();
        }
    }
}
