using SampleJokaso.Core.Entities;
using Microsoft.EntityFrameworkCore;

namespace SampleJokaso.Infrastructure.Data
{
    public class JokasoDbContext : DbContext
    {
        public JokasoDbContext(DbContextOptions<JokasoDbContext> options) : base(options) { }

        // テーブル定義
        public DbSet<JokasoMaster> JokasoMasters => Set<JokasoMaster>();
        public DbSet<InspectionRecord> InspectionRecords => Set<InspectionRecord>();
        public DbSet<BlowerMaintenance> BlowerMaintenances => Set<BlowerMaintenance>();
        public DbSet<JokasoModelMaster> JokasoModelMasters => Set<JokasoModelMaster>();
        /// <summary>ログイン用アカウント。母艦（Web版）で一元管理し、アプリ（MAUI）はログイン時にサーバーで認証する。</summary>
        public DbSet<AppUser> AppUsers => Set<AppUser>();
        public DbSet<BlowerCase> BlowerCases => Set<BlowerCase>();
        public DbSet<BlowerCasePhoto> BlowerCasePhotos => Set<BlowerCasePhoto>();
        public DbSet<AuditLog> AuditLogs => Set<AuditLog>();
        public DbSet<BlowerModelOption> BlowerModelOptions => Set<BlowerModelOption>();
        /// <summary>元請けからの依頼（新規の申し込み・修理の依頼）と、その写真</summary>
        public DbSet<ClientRequest> ClientRequests => Set<ClientRequest>();
        public DbSet<ClientRequestPhoto> ClientRequestPhotos => Set<ClientRequestPhoto>();

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            base.OnModelCreating(modelBuilder);

            modelBuilder.Entity<AppUser>(e =>
            {
                e.HasIndex(u => u.Username).IsUnique();
                e.Property(u => u.Username).HasMaxLength(64);
                e.Property(u => u.DisplayName).HasMaxLength(64);
            });

            // ブロワー故障の案件：現場ごとの検索（対応中の案件があるかの判定）
            modelBuilder.Entity<BlowerCase>().HasIndex(b => b.JokasoMasterId);
            // 案件の写真：案件を消したら、写真の記録も消える（ファイルは別に片付ける）
            modelBuilder.Entity<BlowerCasePhoto>()
                .HasOne(p => p.BlowerCase).WithMany().HasForeignKey(p => p.BlowerCaseId).OnDelete(DeleteBehavior.Cascade);
            modelBuilder.Entity<BlowerCasePhoto>().HasIndex(p => p.BlowerCaseId);
            // 元請けからの依頼：お客さんを消しても、依頼は残す（つながりだけ外す）。写真は、依頼といっしょに消える
            modelBuilder.Entity<ClientRequest>(e =>
            {
                e.HasOne(r => r.JokasoMaster).WithMany().HasForeignKey(r => r.JokasoMasterId).OnDelete(DeleteBehavior.SetNull);
                e.HasIndex(r => r.Status);
                e.Property(r => r.ClientName).HasMaxLength(100);
                e.Property(r => r.Address).HasMaxLength(200);
                e.Property(r => r.Phone).HasMaxLength(40);
                e.Property(r => r.ModelText).HasMaxLength(100);
                e.Property(r => r.Note).HasMaxLength(1000);
                e.Property(r => r.Reply).HasMaxLength(1000);
            });
            modelBuilder.Entity<ClientRequestPhoto>()
                .HasOne(p => p.ClientRequest).WithMany().HasForeignKey(p => p.ClientRequestId).OnDelete(DeleteBehavior.Cascade);
            modelBuilder.Entity<ClientRequestPhoto>().HasIndex(p => p.ClientRequestId);
            // 変更履歴：新しい順に見るための索引
            modelBuilder.Entity<AuditLog>().HasIndex(a => a.At);

            // ブロワーの型番の選択肢（最初の7つ。あとは、管理者が、専用のページで直す）
            modelBuilder.Entity<BlowerModelOption>(e =>
            {
                e.Property(b => b.Name).HasMaxLength(64);
                e.HasData(
                    new BlowerModelOption { Id = 1, Name = "高槻CP-80", SortOrder = 1 },
                    new BlowerModelOption { Id = 2, Name = "高槻CP-60", SortOrder = 2 },
                    new BlowerModelOption { Id = 3, Name = "高槻HP-80", SortOrder = 3 },
                    new BlowerModelOption { Id = 4, Name = "安永AP-80", SortOrder = 4 },
                    new BlowerModelOption { Id = 5, Name = "安永AP-80F", SortOrder = 5 },
                    new BlowerModelOption { Id = 6, Name = "安永LP-80", SortOrder = 6 },
                    new BlowerModelOption { Id = 7, Name = "安永EP-80", SortOrder = 7 });
            });

            // 元請け区分 ＋ 管理No. で爆速検索できるようにインデックスを設定
            modelBuilder.Entity<JokasoMaster>()
                .HasIndex(j => new { j.Contractor, j.ManagementNo });

            // 点検日付での検索インデックス
            modelBuilder.Entity<InspectionRecord>()
                .HasIndex(i => i.InspectionDate);

            // 点検記録 → 作成時点の型式（版）。型式は物理削除しないため Restrict で参照を保護
            modelBuilder.Entity<InspectionRecord>()
                .HasOne(i => i.JokasoModelMaster)
                .WithMany()
                .HasForeignKey(i => i.JokasoModelMasterId)
                .OnDelete(DeleteBehavior.Restrict);

            // 型式マスター：既存テーブル名（単数形）を維持し、同一メーカー・型式名の重複登録をDBレベルでも防止（人槽は顧客データ側で管理）
            // （論理削除済み・旧版の履歴行は重複チェックの対象外）
            modelBuilder.Entity<JokasoModelMaster>(e =>
            {
                e.ToTable("JokasoModelMaster");
                e.HasIndex(m => new { m.Maker, m.ModelName })
                    .IsUnique()
                    .HasFilter("\"IsDeleted\" = 0 AND \"SupersededById\" IS NULL");
            });
        }
    }
}