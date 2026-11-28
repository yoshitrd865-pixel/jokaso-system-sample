namespace SampleJokaso.Api.Services
{
    /// <summary>
    /// サンプル版の制限：データを壊す操作・ファイルの受け付け・アカウントの操作などを、だれにも使わせない。
    /// 書き込みは、下の「使ってよい」一覧にあるものだけ通す（それ以外は、すべて断る）。
    /// </summary>
    public static class SampleGuard
    {
        // 書き込み（POST など）で、使ってよいもの
        static readonly string[] AllowedWrites =
        {
            "/Account/Login", "/Account/Logout", "/Session/KeepAlive",
            "/Inspection/SaveModal",                       // 点検の入力・保存
            "/Ledger/Assign", "/Ledger/UpdateCleaning", "/Ledger/SaveCustomer",   // 担当の変更・清掃のメモ・お客様の追加と修正
            "/Blower/Step",                                // ブロワー故障の進み具合
            "/Request/SetStatus",                          // 依頼の状態
        };

        // 見るだけでも、使わせない画面（バックアップ・復元・取り込み・アカウント・削除・アプリ配布・まとめてダウンロード など）
        static readonly string[] BlockedPrefixes =
        {
            "/Backup", "/Users", "/Cleanup", "/Apk", "/downloads", "/ModelTransfer", "/Ledger/Import",
            "/Inspection/DeleteRecord", "/Inspection/Delete", "/JokasoModel/Delete",
            "/Ledger/DownloadZip", "/Ledger/MonthBundle",
            "/Account/Setup", "/Account/ChangePassword", "/Account/TwoFactorSetup", "/Account/RecoveryCodes",
            "/api", "/swagger",
        };

        public static async Task<string?> RejectAsync(HttpRequest req)
        {
            var p = req.Path;
            foreach (var b in BlockedPrefixes)
                if (p.StartsWithSegments(b, StringComparison.OrdinalIgnoreCase)) return "この画面は、サンプル版では使えません。";
            bool read = HttpMethods.IsGet(req.Method) || HttpMethods.IsHead(req.Method) || HttpMethods.IsOptions(req.Method);
            if (!read && !p.StartsWithSegments("/hubs") && !AllowedWrites.Any(a => p.Equals(a, StringComparison.OrdinalIgnoreCase)))
                return "この操作は、サンプル版では使えません。";
            // 画面の保存は multipart で送られてくるので、それ自体は通す。中にファイル（写真など）が入っていたら、断る。
            if (req.HasFormContentType && (req.ContentType ?? "").StartsWith("multipart/", StringComparison.OrdinalIgnoreCase))
            {
                var form = await req.ReadFormAsync();
                if (form.Files.Any(f => f.Length > 0))
                    return "サンプル版では、ファイル（写真など）は受け付けません。";
            }
            return null;
        }
    }
}
