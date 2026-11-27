using System.Collections.Concurrent;

namespace SampleJokaso.Api.Services
{
    /// <summary>
    /// ログインの総当たり対策。同じIDで5回続けて失敗したら、15分、ロックする（そのIDは、正しいパスワードでも、入れない）。
    /// 同じ接続元（IP）からの失敗が、15分で30回を超えたときも、ロックする（事務所など、1つの回線を、みんなで使う場合に備えて、多めにしてある）。
    /// 記憶は、サーバーのメモリの中だけ（再起動で、ロックは解ける）。
    /// </summary>
    public class LoginThrottle
    {
        public const int MaxFailuresPerUser = 5;
        public const int MaxFailuresPerIp = 30;
        public static readonly TimeSpan Window = TimeSpan.FromMinutes(15);
        public static readonly TimeSpan LockTime = TimeSpan.FromMinutes(15);

        private class Entry
        {
            public int Count;
            public DateTime FirstAt;
            public DateTime? LockedUntil;
        }

        private readonly ConcurrentDictionary<string, Entry> _entries = new();

        private static string UserKey(string username) => "u:" + (username ?? "").Trim().ToLowerInvariant();
        private static string IpKey(string ip) => "ip:" + (ip ?? "");

        /// <summary>ロック中なら true。remaining に、あと何分くらいかを入れる</summary>
        public bool IsLocked(string username, string ip, out TimeSpan remaining)
        {
            var now = DateTime.UtcNow;
            remaining = TimeSpan.Zero;
            foreach (var k in new[] { UserKey(username), IpKey(ip) })
            {
                if (_entries.TryGetValue(k, out var e) && e.LockedUntil is { } until && until > now)
                {
                    var r = until - now;
                    if (r > remaining) remaining = r;
                }
            }
            return remaining > TimeSpan.Zero;
        }

        /// <summary>失敗を、数える。上限を超えたら、ロックする</summary>
        public void Fail(string username, string ip)
        {
            Count(UserKey(username), MaxFailuresPerUser);
            Count(IpKey(ip), MaxFailuresPerIp);
        }

        /// <summary>成功したら、そのIDの失敗の数を、0に戻す</summary>
        public void Succeed(string username) => _entries.TryRemove(UserKey(username), out _);

        private void Count(string key, int max)
        {
            var now = DateTime.UtcNow;
            var e = _entries.GetOrAdd(key, _ => new Entry { FirstAt = now });
            lock (e)
            {
                if (now - e.FirstAt > Window || (e.LockedUntil is { } u && u <= now))
                {
                    e.Count = 0;
                    e.FirstAt = now;
                    e.LockedUntil = null;
                }
                e.Count++;
                if (e.Count >= max) e.LockedUntil = now + LockTime;
            }
        }

        public static string Message(TimeSpan remaining) =>
            $"ログインに失敗した回数が多いため、ロックしています。約{Math.Max(1, (int)Math.Ceiling(remaining.TotalMinutes))}分後に、もう一度、お試しください。";
    }
}
