using System.Security.Cryptography;
using System.Text;

namespace SampleJokaso.Api.Auth
{
    /// <summary>
    /// アプリ（MAUI）用のログイントークン（「ユーザーID.有効期限.署名」形式、HMAC-SHA256 署名）。
    /// 署名の秘密鍵は、環境変数 AUTH_SECRET、なければデータベースと同じ場所の auth_secret.key（初回に自動生成）を使う。
    /// Render では永続ディスク上に置かれるため、再デプロイしてもトークンは有効なまま。
    /// アカウントの無効化・削除は、リクエストごとにDBを確認して反映する（トークン自体は失効させなくてよい）。
    /// </summary>
    public sealed class TokenService
    {
        private readonly byte[] _key;

        public TokenService(IConfiguration config, ILogger<TokenService> logger)
        {
            var secret = Environment.GetEnvironmentVariable("AUTH_SECRET");
            if (!string.IsNullOrWhiteSpace(secret))
            {
                _key = SHA256.HashData(Encoding.UTF8.GetBytes(secret));
                return;
            }

            var dir = DataDirectory(config);
            Directory.CreateDirectory(dir);
            var path = Path.Combine(dir, "auth_secret.key");
            if (!File.Exists(path))
            {
                File.WriteAllText(path, Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)));
                logger.LogInformation("ログイン用の署名鍵を新規作成しました: {Path}", path);
            }
            _key = Convert.FromBase64String(File.ReadAllText(path).Trim());
        }

        /// <summary>データベースファイルがあるディレクトリ（Render では永続ディスクの場所）</summary>
        public static string DataDirectory(IConfiguration config)
        {
            var cs = config.GetConnectionString("Default") ?? "Data Source=sample.db";
            var part = cs.Split(';', StringSplitOptions.RemoveEmptyEntries)
                .Select(p => p.Trim())
                .FirstOrDefault(p => p.StartsWith("Data Source", StringComparison.OrdinalIgnoreCase));
            var file = part?.Substring(part.IndexOf('=') + 1).Trim() ?? "sample.db";
            return Path.GetDirectoryName(Path.GetFullPath(file)) ?? AppContext.BaseDirectory;
        }

        /// <param name="twoFactorStamp">2段階認証を通ったとき、その人の TotpStamp。トークンに（頭の8文字だけ）入れる。解除・再登録で、古いトークンは、無効になる</param>
        public string Create(int userId, TimeSpan life, string? twoFactorStamp = null)
        {
            var expires = DateTimeOffset.UtcNow.Add(life).ToUnixTimeSeconds();
            var payload = string.IsNullOrEmpty(twoFactorStamp)
                ? $"{userId}.{expires}"
                : $"{userId}.{expires}.2f{twoFactorStamp[..Math.Min(8, twoFactorStamp.Length)]}";
            return $"{payload}.{Sign(payload)}";
        }

        /// <summary>トークンが正しく、期限内なら、ユーザーIDを返す。</summary>
        public int? Validate(string? token) => Validate(token, out _);

        /// <param name="twoFactorTag">2段階認証の印（なければ null）</param>
        public int? Validate(string? token, out string? twoFactorTag)
        {
            twoFactorTag = null;
            if (string.IsNullOrWhiteSpace(token)) return null;
            var parts = token.Split('.');
            if (parts.Length != 3 && parts.Length != 4) return null;
            if (parts.Length == 4 && !parts[2].StartsWith("2f", StringComparison.Ordinal)) return null;
            if (!int.TryParse(parts[0], out var userId) || !long.TryParse(parts[1], out var expires)) return null;
            if (DateTimeOffset.UtcNow.ToUnixTimeSeconds() > expires) return null;

            var payload = parts.Length == 4 ? $"{parts[0]}.{parts[1]}.{parts[2]}" : $"{parts[0]}.{parts[1]}";
            var expected = Sign(payload);
            var a = Encoding.ASCII.GetBytes(expected);
            var b = Encoding.ASCII.GetBytes(parts[^1]);
            if (!CryptographicOperations.FixedTimeEquals(a, b)) return null;
            if (parts.Length == 4) twoFactorTag = parts[2][2..];
            return userId;
        }

        private string Sign(string payload)
        {
            using var h = new HMACSHA256(_key);
            return Convert.ToBase64String(h.ComputeHash(Encoding.UTF8.GetBytes(payload)))
                .TrimEnd('=').Replace('+', '-').Replace('/', '_');
        }
    }
}
