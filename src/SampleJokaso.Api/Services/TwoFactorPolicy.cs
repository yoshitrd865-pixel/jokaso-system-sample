using SampleJokaso.Core.Entities;

namespace SampleJokaso.Api.Services
{
    /// <summary>
    /// 2段階認証が、必要な人。全員（管理者・事務員・現場担当者・元請け）。
    /// 設定：環境変数 TwoFactor__Required（true／false）。決めなければ、false（まず、アプリを配ってから、true にする）。
    /// 対象の役割を変えるとき：環境変数 TwoFactor__Roles（例：Administrator,Office,FieldWorker,Viewer）。
    /// </summary>
    public class TwoFactorPolicy
    {
        public bool Required { get; }
        private readonly HashSet<AppUserRole> _roles;

        public static readonly AppUserRole[] DefaultRoles = { AppUserRole.Administrator, AppUserRole.Office, AppUserRole.FieldWorker, AppUserRole.Viewer };

        public TwoFactorPolicy(bool required, IEnumerable<AppUserRole>? roles = null)
        {
            Required = required;
            _roles = new HashSet<AppUserRole>(roles ?? DefaultRoles);
        }

        public bool AppliesToRole(AppUserRole role) => Required && _roles.Contains(role);

        public bool IsRequiredFor(AppUser user) => AppliesToRole(user.Role);

        /// <summary>環境変数の文字（コンマ区切りの役割名）を、役割の一覧にする。空・まちがいなら、既定</summary>
        public static IEnumerable<AppUserRole> ParseRoles(string? text)
        {
            var list = new List<AppUserRole>();
            foreach (var s in (text ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
                if (Enum.TryParse<AppUserRole>(s, true, out var r) && Enum.IsDefined(r)) list.Add(r);
            return list.Count == 0 ? DefaultRoles : list;
        }

        /// <summary>ログインと「信頼した端末」の期限：次の月曜の朝4時（日本時間）。毎週月曜に、入れ直し＋2段階認証</summary>
        public static DateTimeOffset NextExpiry(DateTimeOffset now)
        {
            var jst = now.ToOffset(TimeSpan.FromHours(9));
            int add = ((int)DayOfWeek.Monday - (int)jst.DayOfWeek + 7) % 7;
            var t = new DateTimeOffset(jst.Date.AddDays(add).AddHours(4), TimeSpan.FromHours(9));
            if (t <= jst) t = t.AddDays(7);
            return t;
        }
    }
}
