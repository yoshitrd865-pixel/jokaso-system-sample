using SampleJokaso.Api.Auth;
using Microsoft.Data.Sqlite;

namespace SampleJokaso.Api.Services
{
    /// <summary>
    /// データベースの自動バックアップ。毎日1回（日本時間の午前3時）、動いているデータベースを、そのままの状態でコピーする
    /// （SQLite のバックアップ機能を使うので、使用中でも壊れない）。コピーは、データベースと同じディスクの backups フォルダに、直近14日分を残す。
    /// </summary>
    public class BackupService
    {
        public const int KeepCount = 14;

        private readonly string _connectionString;
        private readonly string _dbFile;
        private readonly string _dataDir;
        private readonly string _backupDir;
        private readonly ILogger<BackupService> _log;
        private readonly SemaphoreSlim _gate = new(1, 1);

        public string? LastError { get; private set; }

        public BackupService(IConfiguration config, ILogger<BackupService> log)
        {
            _log = log;
            _connectionString = config.GetConnectionString("Default") ?? "Data Source=sample.db";
            var part = _connectionString.Split(';', StringSplitOptions.RemoveEmptyEntries)
                .Select(p => p.Trim()).FirstOrDefault(p => p.StartsWith("Data Source", StringComparison.OrdinalIgnoreCase));
            _dbFile = Path.GetFullPath(part?.Substring(part.IndexOf('=') + 1).Trim() ?? "sample.db");
            _dataDir = TokenService.DataDirectory(config);
            _backupDir = Path.Combine(_dataDir, "backups");
        }

        /// <summary>日本時間（サーバーは世界標準時のため、表示用に+9時間する）</summary>
        public static DateTime Jst(DateTime utc) => utc.AddHours(9);

        public record BackupFile(string Name, DateTime CreatedUtc, long Bytes)
        {
            public DateTime CreatedJst => Jst(CreatedUtc);
        }

        public List<BackupFile> List()
        {
            if (!Directory.Exists(_backupDir)) return new();
            return new DirectoryInfo(_backupDir).GetFiles("jokaso_*.db")
                .Select(f => new BackupFile(f.Name, f.LastWriteTimeUtc, f.Length))
                .OrderByDescending(f => f.CreatedUtc).ToList();
        }

        public string PathOf(string name)
        {
            // フォルダの外のファイルを指定されないよう、名前だけを受け付ける
            if (name != Path.GetFileName(name) || !name.StartsWith("jokaso_") || !name.EndsWith(".db")) throw new ArgumentException("名前が正しくありません。");
            return Path.Combine(_backupDir, name);
        }

        /// <summary>バックアップを1つ作る（作った先のファイル名を返す）。同時に2つは走らない</summary>
        public async Task<BackupFile> RunAsync(string? suffix = null)
        {
            await _gate.WaitAsync();
            try
            {
                Directory.CreateDirectory(_backupDir);
                var stamp = Jst(DateTime.UtcNow).ToString("yyyyMMdd_HHmmss");
                var name = $"jokaso_{stamp}{suffix}.db";
                // 同じ1秒に、もう1つ取るとき、すでにあるファイル（復元の元になるものなど）を、上書きしない
                for (var n = 2; File.Exists(Path.Combine(_backupDir, name)); n++) name = $"jokaso_{stamp}{suffix}_{n}.db";
                var dest = Path.Combine(_backupDir, name);
                try
                {
                    CopyDatabase(dest);
                    VerifyIntegrity(dest);
                    Prune();
                    LastError = null;
                }
                catch (Exception ex)
                {
                    LastError = ex.Message;
                    try { if (File.Exists(dest)) File.Delete(dest); } catch { /* 壊れたコピーは残さない */ }
                    _log.LogError(ex, "バックアップに失敗しました。");
                    throw;
                }
                var fi = new FileInfo(dest);
                _log.LogInformation("バックアップを作りました: {Name} ({Bytes} bytes)", name, fi.Length);
                return new BackupFile(name, fi.LastWriteTimeUtc, fi.Length);
            }
            finally
            {
                _gate.Release();
            }
        }

        /// <summary>使用中のデータベースを、そのままの状態で、指定の場所にコピーする（SQLite のバックアップ機能）</summary>
        public void CopyDatabase(string destFile)
        {
            using var src = new SqliteConnection(_connectionString + ";Pooling=False");
            src.Open();
            using var dst = new SqliteConnection($"Data Source={destFile};Pooling=False");
            dst.Open();
            src.BackupDatabase(dst);
            // コピーは、-wal / -shm の作業ファイルを伴わない、1つのファイルにする（ダウンロード・保存・移動が、そのままできるように）
            using var cmd = dst.CreateCommand();
            cmd.CommandText = "PRAGMA journal_mode=DELETE;";
            cmd.ExecuteNonQuery();
        }

        /// <summary>
        /// バックアップの内容を、いまのデータベースへ書き戻す（SQLite のバックアップ機能。サーバーは止めない）。
        /// 他の処理が使っていて、書き込めないときは、少し待って、やり直す。
        /// </summary>
        public void RestoreDatabaseFrom(string backupFile)
        {
            if (!File.Exists(backupFile)) throw new FileNotFoundException("バックアップのファイルが見つかりません。");
            VerifyIntegrity(backupFile);   // 壊れたバックアップを、書き戻さない

            for (var attempt = 1; ; attempt++)
            {
                try
                {
                    using var src = new SqliteConnection($"Data Source={backupFile};Mode=ReadOnly;Pooling=False");
                    src.Open();
                    using var dst = new SqliteConnection(_connectionString + ";Pooling=False");
                    dst.Open();
                    src.BackupDatabase(dst);
                    break;
                }
                catch (SqliteException ex) when (attempt < 6 && (ex.SqliteErrorCode == 5 || ex.SqliteErrorCode == 6))
                {
                    Thread.Sleep(500);   // 使用中（BUSY／LOCKED）：少し待つ
                }
            }
            SqliteConnection.ClearAllPools();
        }

        private static void VerifyIntegrity(string file)
        {
            using var c = new SqliteConnection($"Data Source={file};Mode=ReadOnly;Pooling=False");
            c.Open();
            using var cmd = c.CreateCommand();
            cmd.CommandText = "PRAGMA integrity_check;";
            var result = cmd.ExecuteScalar()?.ToString();
            if (result != "ok") throw new InvalidOperationException("バックアップの確認で問題が見つかりました: " + result);
        }

        private void Prune()
        {
            foreach (var old in List().Skip(KeepCount))
            {
                foreach (var ext in new[] { "", "-wal", "-shm" })
                {
                    try { File.Delete(Path.Combine(_backupDir, old.Name + ext)); } catch { /* 消せなくても、次の機会に消す */ }
                }
            }
        }

        // ---------------------------------------------------------------- 状況
        public record Usage(long DbBytes, long PhotoBytes, int PhotoCount, long BackupBytes, long TotalBytes);

        public Usage GetUsage()
        {
            long Size(string dir, string pattern = "*") =>
                Directory.Exists(dir) ? new DirectoryInfo(dir).EnumerateFiles(pattern, SearchOption.AllDirectories).Sum(f => f.Length) : 0;
            var photosDir = Path.Combine(_dataDir, "photos");
            int photoCount = Directory.Exists(photosDir) ? Directory.EnumerateFiles(photosDir, "*.jpg", SearchOption.AllDirectories).Count() : 0;
            long db = File.Exists(_dbFile) ? new FileInfo(_dbFile).Length : 0;
            long photos = Size(photosDir);
            long backups = Size(_backupDir);
            long total = Directory.Exists(_dataDir) ? new DirectoryInfo(_dataDir).EnumerateFiles("*", SearchOption.AllDirectories).Sum(f => f.Length) : 0;
            return new Usage(db, photos, photoCount, backups, total);
        }

        // 「まるごとダウンロード」をした日（事務所のPCに保存した日）の記録
        private string DownloadMarker => Path.Combine(_backupDir, "last_download.txt");

        public void MarkEverythingDownloaded()
        {
            Directory.CreateDirectory(_backupDir);
            File.WriteAllText(DownloadMarker, DateTime.UtcNow.ToString("O"));
        }

        public DateTime? LastEverythingDownloadUtc()
        {
            try { return File.Exists(DownloadMarker) && DateTime.TryParse(File.ReadAllText(DownloadMarker), null, System.Globalization.DateTimeStyles.RoundtripKind, out var d) ? d.ToUniversalTime() : null; }
            catch { return null; }
        }
    }

    /// <summary>毎日、日本時間の午前3時に、バックアップを取る。起動したとき、最後のバックアップが古ければ、すぐ取る（再デプロイで取り逃がさないため）。</summary>
    public class BackupHostedService : BackgroundService
    {
        private readonly BackupService _backup;
        private readonly OffsiteBackupService _offsite;
        private readonly ILogger<BackupHostedService> _log;

        public BackupHostedService(BackupService backup, OffsiteBackupService offsite, ILogger<BackupHostedService> log)
        {
            _backup = backup;
            _offsite = offsite;
            _log = log;
        }

        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            try
            {
                // 起動直後は、データベースの準備を待つ
                await Task.Delay(TimeSpan.FromMinutes(1), stoppingToken);
                var last = _backup.List().FirstOrDefault();
                if (last == null || DateTime.UtcNow - last.CreatedUtc > TimeSpan.FromHours(20)) await RunSafely();

                while (!stoppingToken.IsCancellationRequested)
                {
                    // 次の午前3時（日本時間）＝ 世界標準時の18時
                    var now = DateTime.UtcNow;
                    var next = new DateTime(now.Year, now.Month, now.Day, 18, 0, 0, DateTimeKind.Utc);
                    if (next <= now) next = next.AddDays(1);
                    await Task.Delay(next - now, stoppingToken);
                    await RunSafely();
                }
            }
            catch (OperationCanceledException) { /* 終了 */ }
        }

        private async Task RunSafely()
        {
            try { await _backup.RunAsync(); }
            catch (Exception ex) { _log.LogError(ex, "自動バックアップに失敗しました。"); }
            // サーバーの外（R2）にも送る（設定があるときだけ。失敗しても、例外は出さない）
            await _offsite.RunAsync();
        }
    }
}
