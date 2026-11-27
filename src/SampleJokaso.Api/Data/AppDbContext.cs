using SampleJokaso.Core.Entities;
using Microsoft.EntityFrameworkCore;

namespace SampleJokaso.Api.Data
{
    public class AppDbContext : DbContext
    {
        public AppDbContext(DbContextOptions<AppDbContext> options) : base(options)
        {
        }

        // ステップ1：基礎マスター
        public DbSet<ContractorMaster> ContractorMasters { get; set; } = null!;
        public DbSet<JokasoModelMaster> JokasoModelMasters { get; set; } = null!;
        // ステップ2：ユーザー・顧客マスター
        public DbSet<UserMaster> UserMasters { get; set; } = null!;
        public DbSet<ClientMaster> ClientMasters { get; set; } = null!;
        // ステップ3・4：設置浄化槽・点検記録マスター
        public DbSet<JokasoMaster> JokasoMasters { get; set; } = null!;
        public DbSet<InspectionRecord> InspectionRecords { get; set; } = null!;
    }
}