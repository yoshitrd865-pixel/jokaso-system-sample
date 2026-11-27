using System;
using System.Security.Cryptography;

namespace SampleJokaso.Core.Security
{
    /// <summary>PBKDF2 によるパスワードのハッシュ化・検証（外部パッケージ不要）。</summary>
    public static class PasswordHasher
    {
        private const int SaltSize = 16;
        private const int KeySize = 32;
        /// <summary>計算回数（OWASP の推奨：PBKDF2-SHA256 で 600,000回）。以前の100,000回で保存したものは、ログインのときに、自動で作り直す</summary>
        public const int Iterations = 600_000;

        public static string Hash(string password)
        {
            var salt = RandomNumberGenerator.GetBytes(SaltSize);
            var key = Rfc2898DeriveBytes.Pbkdf2(password, salt, Iterations, HashAlgorithmName.SHA256, KeySize);
            return $"{Iterations}.{Convert.ToBase64String(salt)}.{Convert.ToBase64String(key)}";
        }

        /// <summary>保存されているハッシュの計算回数が、いまの推奨より少ないか（ログインに成功したときに、作り直す）</summary>
        public static bool NeedsRehash(string hash)
        {
            var parts = hash.Split('.');
            return parts.Length == 3 && int.TryParse(parts[0], out var it) && it < Iterations;
        }

        public static bool Verify(string password, string hash)
        {
            var parts = hash.Split('.');
            if (parts.Length != 3 || !int.TryParse(parts[0], out var iterations)) return false;

            var salt = Convert.FromBase64String(parts[1]);
            var expectedKey = Convert.FromBase64String(parts[2]);
            var actualKey = Rfc2898DeriveBytes.Pbkdf2(password, salt, iterations, HashAlgorithmName.SHA256, expectedKey.Length);
            return CryptographicOperations.FixedTimeEquals(actualKey, expectedKey);
        }

        private static readonly Lazy<string> DummyHash = new(() => Hash("dummy-password-for-equal-timing"));

        /// <summary>
        /// ログインの確認。IDが見つからない（hash が null）ときも、同じ時間をかけて確かめ、false を返す
        /// （返事の速さの違いから、IDがあるかどうかを推測させない）
        /// </summary>
        public static bool VerifyLogin(string password, string? hash)
        {
            if (hash == null)
            {
                Verify(password, DummyHash.Value);
                return false;
            }
            return Verify(password, hash);
        }
    }

    /// <summary>パスワードの決まり（新しくパスワードを決めるときだけ。いま使っているパスワードは、そのまま使える）</summary>
    public static class PasswordPolicy
    {
        public const int MinLength = 8;

        /// <summary>問題があれば、画面に出す文章。なければ null</summary>
        public static string? Validate(string? password) =>
            (password ?? "").Length < MinLength ? $"パスワードは{MinLength}文字以上にしてください。" : null;
    }
}
