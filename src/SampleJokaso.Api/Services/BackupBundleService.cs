using System.IO.Compression;
using ICSharpCode.SharpZipLib.Zip;
using System.Text;
using SampleJokaso.Core.Entities;
using SampleJokaso.Infrastructure.Data;
using SampleJokaso.Infrastructure.Services;
using SampleJokaso.Infrastructure.Services.Maui;
using Microsoft.EntityFrameworkCore;

namespace SampleJokaso.Api.Services
{
    /// <summary>
    /// 「年度まるごとバックアップ」。事務所のPCに保存して、そのまま使える形（Excel・PDF・写真）に、復旧用のデータベースを添えて、1つのZIPにする。
    /// </summary>
    public class BackupBundleService
    {
        private readonly JokasoDbContext _db;
        private readonly InspectionReportPdfService _pdf;
        private readonly BackupService _backup;
        private readonly BlowerPhotoStore _photos;
        private readonly BlowerPhotoBookService _book;

        public BackupBundleService(JokasoDbContext db, InspectionReportPdfService pdf, BackupService backup, BlowerPhotoStore photos, BlowerPhotoBookService book)
        {
            _db = db;
            _pdf = pdf;
            _backup = backup;
            _photos = photos;
            _book = book;
        }

        private static string Safe(string s)
        {
            var bad = Path.GetInvalidFileNameChars();
            return new string(s.Where(ch => !bad.Contains(ch)).ToArray()).Trim();
        }

        private static async Task AddAsync(ZipArchive zip, string name, byte[] bytes)
        {
            var entry = zip.CreateEntry(name, CompressionLevel.Fastest);
            using var s = entry.Open();
            await s.WriteAsync(bytes);
        }

        /// <summary>
        /// ふつうのZIPを、パスワード（AES-256）つきのZIPに作り直す。
        /// 標準のZIPのパスワード（ZipCrypto）は、簡単に破られるため、強い方式にする。開くには、7-Zip などが要る（Windows標準では、開けないことがある）
        /// </summary>
        public static byte[] EncryptZip(byte[] plain, string password)
        {
            using var src = new ZipArchive(new MemoryStream(plain), ZipArchiveMode.Read);
            using var outMs = new MemoryStream();
            using (var zos = new ZipOutputStream(outMs) { IsStreamOwner = false })
            {
                zos.Password = password;
                zos.SetLevel(1);
                foreach (var e in src.Entries)
                {
                    var ze = new ICSharpCode.SharpZipLib.Zip.ZipEntry(e.FullName) { AESKeySize = 256, IsUnicodeText = true, DateTime = e.LastWriteTime.DateTime };
                    zos.PutNextEntry(ze);
                    using (var s = e.Open()) s.CopyTo(zos);
                    zos.CloseEntry();
                }
                zos.Finish();
            }
            return outMs.ToArray();
        }

        public async Task<byte[]> BuildAsync(int year, string? password = null)
        {
            var reiwa = year - 2018;
            using var ms = new MemoryStream();
            using (var zip = new ZipArchive(ms, ZipArchiveMode.Create, true))
            {
                var counts = new Dictionary<string, int>();

                // ① 管理表（一覧）Excel・PDF
                var data = await new LedgerQueryService(_db).GetIndexAsync(year, null, null);
                var rows = LedgerListExportService.BuildRows(data);
                await AddAsync(zip, $"1_管理表/管理表_R{reiwa}.xlsx", LedgerListExportService.BuildExcel(year, rows));
                await AddAsync(zip, $"1_管理表/管理表_R{reiwa}.pdf", LedgerListExportService.BuildPdf(year, rows));
                counts["管理表"] = rows.Count;

                // ② 維持管理報告書PDF（その年度の全件。現場・月度ごとの最新の点検）
                var records = await _db.InspectionRecords.AsNoTracking()
                    .Where(r => r.TargetYear == year || (r.TargetYear == 0 && r.InspectionDate.Year == year))
                    .Include(r => r.JokasoModelMaster).ToListAsync();
                var latest = records
                    .GroupBy(r => new { r.JokasoMasterId, M = r.TargetMonth > 0 ? r.TargetMonth : r.InspectionDate.Month })
                    .Select(g => g.OrderByDescending(r => r.InspectionDate).ThenByDescending(r => r.Id).First()).ToList();
                var masters = await _db.JokasoMasters.AsNoTracking().Include(j => j.JokasoModelMaster).ToDictionaryAsync(j => j.Id);
                int reports = 0;
                foreach (var r in latest.OrderBy(r => r.JokasoMasterId).ThenBy(r => r.InspectionDate))
                {
                    if (!masters.TryGetValue(r.JokasoMasterId, out var master)) continue;
                    int month = r.TargetMonth > 0 ? r.TargetMonth : r.InspectionDate.Month;
                    var name = $"2_維持管理報告書/{month}月度/{r.JokasoMasterId:D3}_{Safe(master.ClientName)}_{r.InspectionDate:yyyyMMdd}.pdf";
                    await AddAsync(zip, name, _pdf.GenerateReportPdf(r, master));
                    reports++;
                }
                counts["報告書PDF"] = reports;

                // ③ ブロワー故障リストと、工事写真帳
                var cases = await _db.BlowerCases.AsNoTracking().Include(c => c.JokasoMaster)
                    .OrderBy(c => c.ReportedDate).ThenBy(c => c.Id).ToListAsync();
                if (cases.Count > 0)
                {
                    await AddAsync(zip, "3_ブロワー故障/ブロワー故障リスト.xlsx", BlowerListExportService.BuildExcel(cases));
                    counts["ブロワー案件"] = cases.Count;
                }
                var photos = await _db.BlowerCasePhotos.AsNoTracking().ToListAsync();
                var withPhotos = cases.Where(c => photos.Any(p => p.BlowerCaseId == c.Id)).ToList();
                if (withPhotos.Count > 0)
                {
                    var items = withPhotos.Select(c => (c, photos.Where(p => p.BlowerCaseId == c.Id).ToList())).ToList();
                    await AddAsync(zip, "3_ブロワー故障/工事写真帳.xlsx", _book.BuildExcel(items));
                    await AddAsync(zip, "3_ブロワー故障/工事写真帳.pdf", _book.BuildPdf(items));
                    // 写真の元データ（撮り直せないため）
                    foreach (var p in photos)
                    {
                        var bytes = _photos.Read(p);
                        if (bytes == null) continue;
                        var c = withPhotos.FirstOrDefault(x => x.Id == p.BlowerCaseId);
                        var folder = $"4_写真の元データ/案件{p.BlowerCaseId:D4}_{Safe(c?.JokasoMaster?.ClientName ?? "")}";
                        await AddAsync(zip, $"{folder}/{(p.Group == BlowerCasePhoto.RepairGroup ? "修理" : "取付")}{p.SortOrder + 1:D2}_{Safe(p.Caption)}.jpg", bytes);
                    }
                    counts["写真"] = photos.Count;
                }

                // ④ 復旧用のデータベース（いまの状態のコピー）
                var tmp = Path.Combine(Path.GetTempPath(), $"jokaso_bundle_{Guid.NewGuid():N}.db");
                try
                {
                    _backup.CopyDatabase(tmp);
                    await AddAsync(zip, $"5_復旧用データベース/jokaso_jokaso_{BackupService.Jst(DateTime.UtcNow):yyyyMMdd}.db", await File.ReadAllBytesAsync(tmp));
                }
                finally
                {
                    try { if (File.Exists(tmp)) File.Delete(tmp); } catch { /* 無視 */ }
                }

                // 説明
                var sb = new StringBuilder();
                sb.AppendLine($"サンプル村浄化槽管理システム　令和{reiwa}年度　まるごとバックアップ");
                sb.AppendLine($"作成日時：{BackupService.Jst(DateTime.UtcNow):yyyy/M/d H:mm}");
                sb.AppendLine();
                sb.AppendLine("【中身】");
                sb.AppendLine($"  1_管理表　　　　　　紙のリスト用紙と同じ一覧（Excel・PDF）。{counts.GetValueOrDefault("管理表")}件");
                sb.AppendLine($"  2_維持管理報告書　　月度ごとの報告書PDF。{counts.GetValueOrDefault("報告書PDF")}件");
                sb.AppendLine($"  3_ブロワー故障　　　故障リストと、工事写真帳（Excel・PDF）。案件{counts.GetValueOrDefault("ブロワー案件")}件");
                sb.AppendLine($"  4_写真の元データ　　ブロワー案件の写真（撮り直せないため）。{counts.GetValueOrDefault("写真")}枚");
                sb.AppendLine("  5_復旧用データベース　システムが壊れたときに、元に戻すためのデータ。普段は、開かなくて大丈夫です");
                sb.AppendLine();
                sb.AppendLine("【困ったとき】");
                sb.AppendLine("  システムが動かなくなったり、データが消えたりしたら、このZIPを開発担当者に渡してください。");
                sb.AppendLine();
                sb.AppendLine("【このZIPについて】");
                sb.AppendLine("  お客さんの氏名と、一覧・データベースには番地が入っています。パスワードを付けて、事務所のPCの、決めた場所だけに保存してください。");
                sb.AppendLine("  パスワードを忘れると、開けません。パスワード管理アプリなどに、控えてください。開くには、7-Zip（無料）などが要ります。");
                await AddAsync(zip, "はじめにお読みください.txt", Encoding.UTF8.GetBytes(sb.ToString()));
            }
            _backup.MarkEverythingDownloaded();
            var plainZip = ms.ToArray();
            return string.IsNullOrEmpty(password) ? plainZip : EncryptZip(plainZip, password);
        }

        /// <summary>
        /// 「月度まるごと」（元請け・事務所向け）。その月度の、本当に必要な4つだけ：
        /// 1_点検リスト（記録が乗った一覧。Excel・PDF）／2_ブロワー不良・清掃一覧（清掃が必要な現場・ブロワー不良の現場・今回の点検の件数）／3_維持管理報告書（原本。その月度の全件PDF）／4_ブロワー写真（修理・取付の写真帳。Excel・PDF）。
        /// 復旧用のデータベースや、写真の元データは入れない（それは、バックアップの年度まるごと）。
        /// </summary>
        public async Task<(byte[] Bytes, string FileName)> BuildMonthAsync(int year, int month)
        {
            var reiwa = year - 2018;
            var label = $"R{reiwa}_{month}月度";
            using var ms = new MemoryStream();
            using (var zip = new ZipArchive(ms, ZipArchiveMode.Create, true))
            {
                var counts = new Dictionary<string, int>();

                // ① 記録が乗ってるリスト（管理簿の一覧）
                var data = await new LedgerQueryService(_db).GetIndexAsync(year, null, null);
                var rows = LedgerListExportService.BuildRows(data);
                await AddAsync(zip, $"1_点検リスト/点検リスト_{label}.xlsx", LedgerListExportService.BuildExcel(year, rows));
                await AddAsync(zip, $"1_点検リスト/点検リスト_{label}.pdf", LedgerListExportService.BuildPdf(year, rows));
                counts["点検リスト"] = rows.Count;

                // ② ブロワー不良と清掃箇所の報告サマリー（要対応現場）
                var summary = await SampleJokaso.Api.Controllers.LedgerController.BuildSummaryModelAsync(_db, year, month);
                await AddAsync(zip, $"2_ブロワー不良・清掃一覧/ブロワー不良・清掃一覧_{label}.pdf", AbnormalSummaryPdf.Build(summary));
                counts["清掃"] = summary.CleanItems.Count;
                counts["ブロワー不良"] = summary.BlowerFaultItems.Count;
                counts["その他修繕"] = summary.OtherRepairItems.Count;

                // ③ 報告書の原本（その月度の全件。現場ごとの最新の点検）
                var records = await _db.InspectionRecords.AsNoTracking()
                    .Where(r => r.TargetYear == year || (r.TargetYear == 0 && r.InspectionDate.Year == year))
                    .Where(r => r.TargetMonth > 0 ? r.TargetMonth == month : r.InspectionDate.Month == month)
                    .Include(r => r.JokasoModelMaster).ToListAsync();
                var latest = records
                    .GroupBy(r => r.JokasoMasterId)
                    .Select(g => g.OrderByDescending(r => r.InspectionDate).ThenByDescending(r => r.Id).First()).ToList();
                var masters = await _db.JokasoMasters.AsNoTracking().Include(j => j.JokasoModelMaster).ToDictionaryAsync(j => j.Id);
                int reports = 0;
                foreach (var r in latest.OrderBy(r => r.JokasoMasterId))
                {
                    if (!masters.TryGetValue(r.JokasoMasterId, out var master)) continue;
                    await AddAsync(zip, $"3_維持管理報告書/{r.JokasoMasterId:D3}_{Safe(master.ClientName)}_{r.InspectionDate:yyyyMMdd}.pdf", _pdf.GenerateReportPdf(r, master));
                    reports++;
                }
                counts["報告書PDF"] = reports;

                // ④ ブロワー修理・取付の写真（その月度の案件。ブロワー不良の点検から生まれた案件。点検以外で見つかった分は、見つかった月）
                var cases = await _db.BlowerCases.AsNoTracking().Include(c => c.JokasoMaster).Where(c => !c.IsCancelled).ToListAsync();
                var recIds = cases.Where(c => c.InspectionRecordId != null).Select(c => c.InspectionRecordId!.Value).ToList();
                var recMap = await _db.InspectionRecords.AsNoTracking().Where(r => recIds.Contains(r.Id))
                    .Select(r => new { r.Id, r.TargetYear, r.TargetMonth, r.InspectionDate }).ToDictionaryAsync(r => r.Id);
                var calYear = month >= 6 ? year : year + 1;
                bool InMonth(BlowerCase c) =>
                    c.InspectionRecordId is int rid && recMap.TryGetValue(rid, out var r)
                        ? (r.TargetYear == year || (r.TargetYear == 0 && r.InspectionDate.Year == year)) && (r.TargetMonth > 0 ? r.TargetMonth == month : r.InspectionDate.Month == month)
                        : c.ReportedDate.Year == calYear && c.ReportedDate.Month == month;
                var monthCases = cases.Where(InMonth).OrderBy(c => c.ReportedDate).ThenBy(c => c.Id).ToList();
                var ids = monthCases.Select(c => c.Id).ToList();
                var photos = await _db.BlowerCasePhotos.AsNoTracking().Where(p => ids.Contains(p.BlowerCaseId)).ToListAsync();
                var withPhotos = monthCases.Where(c => photos.Any(p => p.BlowerCaseId == c.Id)).ToList();
                if (withPhotos.Count > 0)
                {
                    var items = withPhotos.Select(c => (c, photos.Where(p => p.BlowerCaseId == c.Id).ToList())).ToList();
                    await AddAsync(zip, $"4_ブロワー写真/ブロワー修理・取付写真帳_{label}.pdf", _book.BuildPdf(items));
                    await AddAsync(zip, $"4_ブロワー写真/ブロワー修理・取付写真帳_{label}.xlsx", _book.BuildExcel(items));
                }
                counts["写真"] = photos.Count;

                // 説明
                var sb = new StringBuilder();
                sb.AppendLine($"サンプル村浄化槽管理システム　令和{reiwa}年度　{month}月度　まるごとダウンロード");
                sb.AppendLine($"作成日時：{BackupService.Jst(DateTime.UtcNow):yyyy/M/d H:mm}");
                sb.AppendLine();
                sb.AppendLine("【中身】");
                sb.AppendLine($"  1_点検リスト　　　　記録が乗った一覧（Excel・PDF）。{counts.GetValueOrDefault("点検リスト")}件");
                sb.AppendLine($"  2_ブロワー不良・清掃一覧　　清掃が必要な現場{counts.GetValueOrDefault("清掃")}件、ブロワー不良の現場{counts.GetValueOrDefault("ブロワー不良")}件、その他装置修繕の現場{counts.GetValueOrDefault("その他修繕")}件（PDF）");
                sb.AppendLine($"  3_維持管理報告書　　{month}月度の報告書（原本）PDF。{counts.GetValueOrDefault("報告書PDF")}件");
                sb.AppendLine($"  4_ブロワー写真　　　ブロワー修理・取付の写真帳（PDF・Excel）。写真{counts.GetValueOrDefault("写真")}枚");
                sb.AppendLine();
                sb.AppendLine("【お願い】");
                sb.AppendLine("  お客さんの氏名と、点検リストには番地が入っています。送る前に、宛先を確かめてください。使い終わったら、PCから消してください。");
                await AddAsync(zip, "はじめにお読みください.txt", Encoding.UTF8.GetBytes(sb.ToString()));
            }
            return (ms.ToArray(), $"{label}_まるごと.zip");
        }
    }
}
