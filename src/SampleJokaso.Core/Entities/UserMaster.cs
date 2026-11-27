namespace SampleJokaso.Core.Entities
{
    /// <summary>
    /// ユーザーマスター（アカウント・権限管理）
    /// </summary>
    public class UserMaster
    {
        public int Id { get; set; }
        public string Username { get; set; } = "";     // ログインID
        public string PasswordHash { get; set; } = ""; // パスワード
        public string RealName { get; set; } = "";     // 表示名 (例: 山田)

        /// <summary>
        /// ロール区分 ("Admin":自社, "Subcontractor":下請, "Contractor":元請, "Government":役場)
        /// </summary>
        public string Role { get; set; } = "Admin";

        // 下請・元請アカウントの場合に紐付ける会社ID
        public int? ContractorId { get; set; }
        public ContractorMaster? Contractor { get; set; }
    }
}