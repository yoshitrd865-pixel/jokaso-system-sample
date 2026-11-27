namespace SampleJokaso.Api.Services
{
    /// <summary>
    /// 「このアプリについて」に出す、バージョンの情報。手で書き換える番号は、持たない。
    ///   ・版の日付：このプログラムを、作った（ビルドした）日。Render では、デプロイした日になる。
    ///   ・番号：Render が、環境変数 RENDER_GIT_COMMIT で、教えてくれるコミットの番号（先頭の7文字）。自分のパソコンでは、空。
    /// </summary>
    public static class AppVersion
    {
        public const string AppName = "浄化槽 点検管理（サンプル）";
        public const string SystemName = "Jokaso Field Management System (Sample)";
        public const string Company = "サンプル環境株式会社";

        private static readonly DateTime Built = ReadBuilt();

        private static DateTime ReadBuilt()
        {
            try
            {
                var path = typeof(AppVersion).Assembly.Location;
                if (!string.IsNullOrEmpty(path) && File.Exists(path)) return File.GetLastWriteTime(path);
            }
            catch { /* 読めなければ、日付なし */ }
            return DateTime.MinValue;
        }

        /// <summary>版（例：2026.10.28）。読めないときは、空</summary>
        public static string Version => Built == DateTime.MinValue ? "" : Built.ToString("yyyy.MM.dd");

        /// <summary>デプロイした日時（例：2026年10月28日 22:40）。読めないときは、空</summary>
        public static string BuiltText => Built == DateTime.MinValue ? "" : Built.ToString("yyyy年M月d日 HH:mm");

        /// <summary>コミットの番号（先頭の7文字）。わからないときは、空</summary>
        public static string Commit
        {
            get
            {
                var c = (Environment.GetEnvironmentVariable("RENDER_GIT_COMMIT") ?? "").Trim();
                return c.Length >= 7 ? c[..7] : c;
            }
        }
    }
}
