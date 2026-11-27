using System.IO.Compression;
using SampleJokaso.Api.Auth;
using SampleJokaso.Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Http.Features;

namespace SampleJokaso.Api.Controllers
{
    /// <summary>
    /// Androidアプリ（APK）の配布。ログインした人だけがダウンロードできる（公開の置き場には置かない）。
    /// APKは、リポジトリには入れず、データの置き場（永続ディスク）に、管理者がアップロードする。
    /// アプリは、起動したときに「/api/app/version」で、置いてあるAPKの版の番号を聞き、自分より新しければ、「更新があります」と出す。
    /// </summary>
    public class ApkController : Controller
    {
        private const long MaxBytes = 150L * 1024 * 1024;
        /// <summary>このシステムのアプリの、パッケージ名（ほかのアプリのAPKを、置かせない）</summary>
        public const string AppPackage = "com.example.samplejokaso";
        private readonly string _dir;

        // 版の番号の読み取りの控え（APKのファイルが変わるまで、読み直さない）
        private static readonly object CacheLock = new();
        private static (string Path, DateTime Stamp, long Length, ApkManifestReader.Info? Info)? _cache;

        public ApkController(IConfiguration config)
        {
            _dir = Path.Combine(TokenService.DataDirectory(config), "apk");
        }

        private string FilePath => Path.Combine(_dir, "sample-jokaso.apk");

        /// <summary>いま置いてあるAPKの、版の情報。置いていない・読めないときは null</summary>
        private ApkManifestReader.Info? CurrentInfo()
        {
            var fi = new FileInfo(FilePath);
            if (!fi.Exists) return null;
            lock (CacheLock)
            {
                if (_cache is { } c && c.Path == fi.FullName && c.Stamp == fi.LastWriteTimeUtc && c.Length == fi.Length) return c.Info;
                var info = ApkManifestReader.TryRead(fi.FullName);
                _cache = (fi.FullName, fi.LastWriteTimeUtc, fi.Length, info);
                return info;
            }
        }

        // ログインが必要（全体の設定）。元請け（Viewer）は、別の仕組みで断られる。
        // アプリのダウンロードは、途中から続きができるようにする（電波が切れても、やり直しにならない）
        [HttpGet("/downloads/sample-jokaso.apk")]
        public IActionResult Download()
        {
            if (!System.IO.File.Exists(FilePath)) return NotFound("アプリの準備ができていません。管理者に、アップロードを依頼してください。");
            Response.Headers["Cache-Control"] = "no-store";
            return PhysicalFile(FilePath, "application/vnd.android.package-archive", "sample-jokaso.apk", enableRangeProcessing: true);
        }

        /// <summary>アプリ用：いま置いてあるAPKの版の番号。アプリは、自分の番号より大きければ、「更新があります」と出す。</summary>
        [HttpGet("/api/app/version")]
        public IActionResult Version()
        {
            Response.Headers["Cache-Control"] = "no-store";
            var info = CurrentInfo();
            if (info == null) return Ok(new { available = false });
            var fi = new FileInfo(FilePath);
            return Ok(new
            {
                available = true,
                versionCode = info.VersionCode,
                versionName = info.VersionName,
                sizeBytes = fi.Length,
                uploadedAt = fi.LastWriteTime.ToString("yyyy-MM-dd HH:mm")
            });
        }

        [Authorize(Roles = "Administrator")]
        [HttpGet("/Apk")]
        public IActionResult Index()
        {
            var fi = new FileInfo(FilePath);
            ViewBag.Exists = fi.Exists;
            ViewBag.SizeMb = fi.Exists ? Math.Round(fi.Length / 1024.0 / 1024.0, 1) : 0;
            ViewBag.Updated = fi.Exists ? fi.LastWriteTime.ToString("yyyy年M月d日 HH:mm") : "";
            var info = CurrentInfo();
            ViewBag.VersionCode = info?.VersionCode;
            return View();
        }

        [Authorize(Roles = "Administrator")]
        [HttpPost("/Apk")]
        [ValidateAntiForgeryToken]
        [RequestSizeLimit(MaxBytes + 1024 * 1024)]
        [RequestFormLimits(MultipartBodyLengthLimit = MaxBytes + 1024 * 1024)]
        public async Task<IActionResult> Upload(IFormFile? file)
        {
            if (file == null || file.Length == 0) { TempData["Err"] = "ファイルを選んでください。"; return RedirectToAction(nameof(Index)); }
            if (file.Length > MaxBytes) { TempData["Err"] = "ファイルが大きすぎます。"; return RedirectToAction(nameof(Index)); }
            if (!file.FileName.EndsWith(".apk", StringComparison.OrdinalIgnoreCase)) { TempData["Err"] = "APKファイル（.apk）を選んでください。"; return RedirectToAction(nameof(Index)); }

            Directory.CreateDirectory(_dir);
            var tmp = Path.Combine(_dir, Guid.NewGuid().ToString("N") + ".tmp");
            try
            {
                await using (var fs = System.IO.File.Create(tmp)) await file.CopyToAsync(fs);

                // APKの中身の確認（ZIPで、AndroidManifest.xml と classes.dex があるもの）
                try
                {
                    using var zip = ZipFile.OpenRead(tmp);
                    bool ok = zip.GetEntry("AndroidManifest.xml") != null && zip.Entries.Any(e => e.FullName.StartsWith("classes", StringComparison.Ordinal) && e.FullName.EndsWith(".dex"));
                    if (!ok) { TempData["Err"] = "アプリのファイルではないようです。"; return RedirectToAction(nameof(Index)); }
                }
                catch (InvalidDataException) { TempData["Err"] = "アプリのファイルではないようです。"; return RedirectToAction(nameof(Index)); }

                // このシステムのアプリか（別のアプリを置くと、端末で「更新」ではなく、別のアプリとして入ってしまう）、版の番号は読めるか
                var info = ApkManifestReader.TryRead(tmp);
                if (info != null && info.Package != AppPackage)
                {
                    TempData["Err"] = "このシステムのアプリではないようです（アプリの名前が違います）。";
                    return RedirectToAction(nameof(Index));
                }
                var before = CurrentInfo();

                System.IO.File.Move(tmp, FilePath, overwrite: true);
                tmp = "";
                if (info == null)
                {
                    TempData["Ok"] = "アップロードしました。";
                    TempData["Warn"] = "アプリの版の番号が読み取れませんでした。アプリの中の「更新があります」の知らせは、出ません。";
                }
                else if (before != null && info.VersionCode <= before.VersionCode)
                {
                    TempData["Ok"] = "アップロードしました。";
                    TempData["Warn"] = $"前に置いてあった版（番号 {before.VersionCode}）より、新しくありません（番号 {info.VersionCode}）。アプリの中の「更新があります」の知らせは、出ません。";
                }
                else
                {
                    TempData["Ok"] = $"アップロードしました（版の番号 {info.VersionCode}）。アプリを開いた人に、「更新があります」と出ます。";
                }
            }
            finally
            {
                if (tmp != "" && System.IO.File.Exists(tmp)) System.IO.File.Delete(tmp);
            }
            return RedirectToAction(nameof(Index));
        }
    }
}
