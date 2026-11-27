using System.Text.Json;
using Amazon.Runtime;
using Amazon.S3;
using Amazon.S3.Model;
using SampleJokaso.Api.Auth;

namespace SampleJokaso.Api.Services
{
    /// <summary>
    /// サーバーの外（Cloudflare R2）への保存。毎日のバックアップのあとで、データベースのコピーと、まだ送っていない写真を送る。
    /// Render の環境変数 R2_ACCOUNT_ID / R2_ACCESS_KEY_ID / R2_SECRET_ACCESS_KEY / R2_BUCKET が、すべて入っているときだけ動く（なければ、何もしない）。
    /// 写真は、R2 に送ったあとも、サーバーから消さない。R2 側のデータベースのコピーは、直近30日分を残す。
    /// </summary>
    internal static class R2RequestExtensions
    {
        /// <summary>
        /// R2 は、AWS のチャンク方式の署名（STREAMING-AWS4-HMAC-SHA256-PAYLOAD）に対応していないため、その方式をやめる。
        /// 署名の省略（UNSIGNED-PAYLOAD）は、HTTPS のときだけ使える（R2 は HTTPS。試験用のHTTPの受け口では、通常の署名のまま）。
        /// </summary>
        public static PutObjectRequest ForR2(this PutObjectRequest r, bool https)
        {
            r.UseChunkEncoding = false;
            if (https) r.DisablePayloadSigning = true;
            return r;
        }
    }

    public class OffsiteBackupService
    {
        public const int KeepRemoteDbCount = 30;

        private readonly string? _account, _accessKey, _secretKey, _bucket, _endpoint;
        private readonly string _dataDir;
        private readonly string _statusFile;
        private readonly BackupService _backup;
        private readonly ILogger<OffsiteBackupService> _log;
        private readonly SemaphoreSlim _gate = new(1, 1);

        public OffsiteBackupService(IConfiguration config, BackupService backup, ILogger<OffsiteBackupService> log)
        {
            _backup = backup;
            _log = log;
            _account = config["R2_ACCOUNT_ID"];
            _accessKey = config["R2_ACCESS_KEY_ID"];
            _secretKey = config["R2_SECRET_ACCESS_KEY"];
            _bucket = config["R2_BUCKET"];
            _endpoint = config["R2_ENDPOINT"];   // 試験用：R2 の代わりの受け口を指定する（通常は空）
            _dataDir = TokenService.DataDirectory(config);
            _statusFile = Path.Combine(_dataDir, "backups", "offsite_status.json");
        }

        public bool IsConfigured =>
            !string.IsNullOrWhiteSpace(_accessKey) && !string.IsNullOrWhiteSpace(_secretKey) && !string.IsNullOrWhiteSpace(_bucket)
            && (!string.IsNullOrWhiteSpace(_account) || !string.IsNullOrWhiteSpace(_endpoint));

        public string? BucketName => _bucket;

        public record Status(DateTime? LastSuccessUtc, string? LastError, int DbCount, int PhotosUploaded, int PhotosTotal, DateTime? LastAttemptUtc);

        public Status GetStatus()
        {
            try
            {
                if (File.Exists(_statusFile))
                    return JsonSerializer.Deserialize<Status>(File.ReadAllText(_statusFile)) ?? new Status(null, null, 0, 0, 0, null);
            }
            catch { /* 読めなければ、未実施として扱う */ }
            return new Status(null, null, 0, 0, 0, null);
        }

        private void Save(Status s)
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(_statusFile)!);
                File.WriteAllText(_statusFile, JsonSerializer.Serialize(s));
            }
            catch (Exception ex) { _log.LogWarning(ex, "外部保存の状況を、記録できませんでした。"); }
        }

        private bool UseHttps => string.IsNullOrWhiteSpace(_endpoint) || _endpoint!.StartsWith("https", StringComparison.OrdinalIgnoreCase);

        private AmazonS3Client CreateClient()
        {
            var cfg = new AmazonS3Config
            {
                ServiceURL = !string.IsNullOrWhiteSpace(_endpoint) ? _endpoint : $"https://{_account}.r2.cloudflarestorage.com",
                ForcePathStyle = true,
                AuthenticationRegion = "auto",
                // R2 は、新しい SDK の既定のチェックサム方式に対応していないため、必要なときだけ計算する
                RequestChecksumCalculation = RequestChecksumCalculation.WHEN_REQUIRED,
                ResponseChecksumValidation = ResponseChecksumValidation.WHEN_REQUIRED,
                Timeout = TimeSpan.FromMinutes(2),
            };
            return new AmazonS3Client(new BasicAWSCredentials(_accessKey, _secretKey), cfg);
        }

        /// <summary>データベースの最新のコピーと、未送信の写真を、サーバーの外へ送る。失敗しても、例外は投げず、状況に記録する。</summary>
        public async Task<Status> RunAsync()
        {
            if (!IsConfigured) return GetStatus();
            await _gate.WaitAsync();
            var before = GetStatus();
            try
            {
                using var s3 = CreateClient();

                // ① データベースの、最新のコピー（サーバー内のバックアップのうち、一番新しいもの）
                var latest = _backup.List().FirstOrDefault();
                int dbCount = before.DbCount;
                if (latest != null)
                {
                    await s3.PutObjectAsync(new PutObjectRequest
                    {
                        BucketName = _bucket,
                        Key = "db/" + latest.Name,
                        FilePath = _backup.PathOf(latest.Name),
                        ContentType = "application/octet-stream",
                    }.ForR2(UseHttps));
                }

                // R2 側のデータベースのコピーは、新しい順に30個だけ残す
                var dbKeys = await ListKeysAsync(s3, "db/");
                dbCount = dbKeys.Count;
                foreach (var old in dbKeys.OrderByDescending(k => k).Skip(KeepRemoteDbCount))
                    await s3.DeleteObjectAsync(_bucket, old);
                dbCount = Math.Min(dbCount, KeepRemoteDbCount);

                // ② 写真：R2 にまだないものだけを送る（撮り直せないため、消さない）
                var photosDir = Path.Combine(_dataDir, "photos");
                int uploaded = 0, total = 0;
                if (Directory.Exists(photosDir))
                {
                    var remote = (await ListKeysAsync(s3, "photos/")).ToHashSet();
                    foreach (var file in Directory.EnumerateFiles(photosDir, "*.jpg", SearchOption.AllDirectories))
                    {
                        total++;
                        var key = "photos/" + Path.GetRelativePath(photosDir, file).Replace('\\', '/');
                        if (remote.Contains(key)) continue;
                        await s3.PutObjectAsync(new PutObjectRequest { BucketName = _bucket, Key = key, FilePath = file, ContentType = "image/jpeg" }.ForR2(UseHttps));
                        uploaded++;
                    }
                }

                var ok = new Status(DateTime.UtcNow, null, dbCount, uploaded, total, DateTime.UtcNow);
                Save(ok);
                _log.LogInformation("外部（R2）に保存しました。データベース {Db}個、写真 {Up}/{Total}枚を新しく送信。", dbCount, uploaded, total);
                return ok;
            }
            catch (Exception ex)
            {
                _log.LogError(ex, "外部（R2）への保存に失敗しました。");
                var ng = new Status(before.LastSuccessUtc, Shorten(ex.Message), before.DbCount, before.PhotosUploaded, before.PhotosTotal, DateTime.UtcNow);
                Save(ng);
                return ng;
            }
            finally
            {
                _gate.Release();
            }
        }

        private static string Shorten(string s) => s.Length > 200 ? s[..200] + "…" : s;

        private async Task<List<string>> ListKeysAsync(AmazonS3Client s3, string prefix)
        {
            var keys = new List<string>();
            string? token = null;
            do
            {
                var res = await s3.ListObjectsV2Async(new ListObjectsV2Request { BucketName = _bucket, Prefix = prefix, ContinuationToken = token });
                keys.AddRange((res.S3Objects ?? new()).Select(o => o.Key));
                token = res.IsTruncated == true ? res.NextContinuationToken : null;
            } while (token != null);
            return keys;
        }
    }
}
