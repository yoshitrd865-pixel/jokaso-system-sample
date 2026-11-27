using System;

namespace SampleJokaso.Core.Entities
{
    /// <summary>
    /// MAUI オフライン端末の担当者ログイン用アカウント区分。
    /// FieldWorker: 現場作業員（点検入力・写真/OCR・PDF保存・担当者切替・型式選び直しのみ許可）
    /// Viewer: 元請け（見るだけ。管理簿の提出モードと、PDFのダウンロードのみ）
    /// Administrator: 管理者（全物件閲覧、編集/提出モード、新規型式追加、異常サマリー閲覧・一括PDF出力）
    /// Office: 事務員（管理者のうち、危ない操作を除いたもの）
    /// </summary>
    public enum AppUserRole
    {
        FieldWorker = 0,
        Administrator = 1,
        /// <summary>元請け：Webで、管理簿（提出モード）の閲覧と、PDF・一覧のダウンロードだけ</summary>
        Viewer = 2,
        /// <summary>事務員：管理者より、できることを絞った役割。バックアップ（復元は除く）・変更履歴・日報の時刻は見られる。アカウントの管理・復元・テストデータの消去・型式データの取り込みなどは、できない</summary>
        Office = 3,
    }

    /// <summary>
    /// ログイン用アカウント。母艦（Web版）のサーバーDBで一元管理する。
    /// アプリ（MAUI）は、ログイン時にサーバーで認証し、オフラインで再ログインできるよう端末にも控えを保持する。
    /// </summary>
    public class AppUser
    {
        public int Id { get; set; }
        public string Username { get; set; } = "";
        public string PasswordHash { get; set; } = "";
        public string DisplayName { get; set; } = "";
        public AppUserRole Role { get; set; } = AppUserRole.FieldWorker;
        public bool IsActive { get; set; } = true;
        public DateTime CreatedAt { get; set; } = DateTime.Now;
        public DateTime? LastLoginAt { get; set; }

        // ---- 2段階認証（認証アプリの6桁の数字）。サーバーのDBだけで使う（端末内のコピーには、持たない）
        /// <summary>秘密の鍵。未設定は null</summary>
        public string? TotpSecret { get; set; }
        /// <summary>2段階認証を、登録し終えた</summary>
        public bool TotpEnabled { get; set; }
        /// <summary>最後に使われた数字の時刻の番号（同じ数字の使い回しを防ぐ）</summary>
        public long TotpLastStep { get; set; }
        /// <summary>「この端末は、月曜まで省く」の印と、アプリのトークンを、無効にするための値。解除・再登録で変わる</summary>
        public string? TotpStamp { get; set; }
        /// <summary>回復コード（1回だけ使える）の、ハッシュ。コンマ区切り</summary>
        public string? RecoveryHashes { get; set; }
    }
}
