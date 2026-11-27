using System.Security.Cryptography;
using System.Text;

namespace SampleJokaso.Api.Services
{
    /// <summary>
    /// 2段階認証（認証アプリの6桁の数字。RFC 6238 の TOTP。30秒ごとに変わる）。
    /// Google Authenticator・Microsoft Authenticator・Authy・1Password など、標準の認証アプリで使える。
    /// </summary>
    public static class Totp
    {
        private const string Alphabet = "ABCDEFGHIJKLMNOPQRSTUVWXYZ234567";
        public const int StepSeconds = 30;

        /// <summary>秘密の鍵を作る（20バイト＝32文字の英数字）</summary>
        public static string NewSecret() => Base32(RandomNumberGenerator.GetBytes(20));

        public static string Base32(byte[] data)
        {
            var sb = new StringBuilder();
            int buffer = 0, bits = 0;
            foreach (var b in data)
            {
                buffer = (buffer << 8) | b; bits += 8;
                while (bits >= 5) { sb.Append(Alphabet[(buffer >> (bits - 5)) & 31]); bits -= 5; }
            }
            if (bits > 0) sb.Append(Alphabet[(buffer << (5 - bits)) & 31]);
            return sb.ToString();
        }

        public static byte[]? FromBase32(string? s)
        {
            if (string.IsNullOrWhiteSpace(s)) return null;
            var clean = new string(s.ToUpperInvariant().Where(c => c != ' ' && c != '-' && c != '=').ToArray());
            var bytes = new List<byte>();
            int buffer = 0, bits = 0;
            foreach (var c in clean)
            {
                int v = Alphabet.IndexOf(c);
                if (v < 0) return null;
                buffer = (buffer << 5) | v; bits += 5;
                if (bits >= 8) { bytes.Add((byte)((buffer >> (bits - 8)) & 255)); bits -= 8; }
            }
            return bytes.ToArray();
        }

        public static long StepNow(DateTime? utcNow = null) => (long)((utcNow ?? DateTime.UtcNow) - DateTime.UnixEpoch).TotalSeconds / StepSeconds;

        public static string Code(byte[] key, long step)
        {
            var msg = BitConverter.GetBytes(step);
            if (BitConverter.IsLittleEndian) Array.Reverse(msg);
            using var h = new HMACSHA1(key);
            var hash = h.ComputeHash(msg);
            int o = hash[^1] & 0x0F;
            int bin = ((hash[o] & 0x7F) << 24) | (hash[o + 1] << 16) | (hash[o + 2] << 8) | hash[o + 3];
            return (bin % 1_000_000).ToString("D6");
        }

        /// <summary>
        /// 数字が合っているか。前後30秒のずれは、許す。lastStep 以前の数字は、使えない（同じ数字の使い回しを防ぐ）。
        /// 合えば、その時刻の番号を matchedStep に入れる。
        /// </summary>
        public static bool Verify(string? secret, string? code, long lastStep, out long matchedStep, DateTime? utcNow = null)
        {
            matchedStep = 0;
            var key = FromBase32(secret);
            var c = new string((code ?? "").Where(char.IsDigit).ToArray());
            if (key == null || c.Length != 6) return false;
            var now = StepNow(utcNow);
            for (long s = now - 1; s <= now + 1; s++)
            {
                if (s <= lastStep) continue;
                if (CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(Code(key, s)), Encoding.ASCII.GetBytes(c))) { matchedStep = s; return true; }
            }
            return false;
        }

        /// <summary>認証アプリに登録するための、otpauth の文字列（QRコードにする）</summary>
        public static string OtpAuthUri(string issuer, string account, string secret) =>
            $"otpauth://totp/{Uri.EscapeDataString(issuer)}:{Uri.EscapeDataString(account)}?secret={secret}&issuer={Uri.EscapeDataString(issuer)}&algorithm=SHA1&digits=6&period={StepSeconds}";

        /// <summary>回復コード（スマホをなくしたとき用。1回だけ使える）。「abcd-efgh」の形</summary>
        public static List<string> NewRecoveryCodes(int n = 8)
        {
            const string chars = "abcdefghjkmnpqrstuvwxyz23456789";
            var list = new List<string>();
            for (int i = 0; i < n; i++)
            {
                var b = RandomNumberGenerator.GetBytes(8);
                var s = new string(b.Select(x => chars[x % chars.Length]).ToArray());
                list.Add(s[..4] + "-" + s[4..]);
            }
            return list;
        }

        public static string NormalizeRecovery(string? s) => new string((s ?? "").ToLowerInvariant().Where(char.IsLetterOrDigit).ToArray());

        public static string HashRecovery(string? code) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(NormalizeRecovery(code))));
    }
}
