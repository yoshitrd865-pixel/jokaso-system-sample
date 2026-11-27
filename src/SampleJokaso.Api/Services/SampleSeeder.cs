using SampleJokaso.Core.Entities;
using SampleJokaso.Core.Security;
using SampleJokaso.Infrastructure.Data;
using SampleJokaso.Infrastructure.Services;
using System.Security.Cryptography;

namespace SampleJokaso.Api.Services
{
    /// <summary>
    /// サンプル版：起動したとき、データが空なら、作り物のお客様・点検の記録・アカウントを入れる。
    /// 名前・住所は、すべて作り物。サーバーを作り直すと、この状態に戻る。
    /// </summary>
    public static class SampleSeeder
    {
        static readonly string[] Surnames = { "青木", "石井", "上田", "江口", "大森", "小川", "加藤", "木村", "久保", "小林", "斉藤", "清水", "杉山", "関口", "武田", "千葉", "土屋", "中野", "西村", "野口", "原田", "藤井", "本田", "松本", "宮本", "村上", "森田", "安田", "吉川", "渡辺" };
        static readonly string[] Givens = { "一郎", "花子", "健太", "美咲", "誠", "由美", "大輔", "恵子", "翔", "陽子" };
        static readonly string[] Areas = { "東地区", "西地区", "南地区", "北地区" };
        static readonly string[] Makers = { "メーカーA", "メーカーB", "メーカーC" };
        static readonly string[] Staff = { "山田", "鈴木", "高橋", "田中" };

        public static async Task SeedAsync(IServiceProvider services, ILogger logger)
        {
            var db = services.GetRequiredService<JokasoDbContext>();
            if (db.JokasoMasters.Any()) return;

            // --- アカウント。お試し用は、パスワードを環境変数 DEMO_PASSWORD から（リポジトリには書かない）
            var demoUser = Environment.GetEnvironmentVariable("DEMO_USERNAME");
            var demoPass = Environment.GetEnvironmentVariable("DEMO_PASSWORD");
            if (string.IsNullOrWhiteSpace(demoUser)) demoUser = "sensei";
            if (string.IsNullOrWhiteSpace(demoPass))
                logger.LogWarning("DEMO_PASSWORD が未設定です。お試しアカウントでログインできません。");
            else
                db.AppUsers.Add(new AppUser { Username = demoUser.Trim(), DisplayName = "お試し", PasswordHash = PasswordHasher.Hash(demoPass), Role = AppUserRole.Administrator });
            // 作業員（作り物）。パスワードは、だれにも分からない値にする（ログインには使わない）
            string[] ids = { "yamada", "suzuki", "takahashi", "tanaka" };
            for (int i = 0; i < Staff.Length; i++)
                db.AppUsers.Add(new AppUser { Username = ids[i], DisplayName = Staff[i], PasswordHash = PasswordHasher.Hash(Convert.ToBase64String(RandomNumberGenerator.GetBytes(24))), Role = AppUserRole.FieldWorker });

            // --- お客様（作り物）：村 No.1〜30、別荘 No.10001〜10002
            var rnd = new Random(20261127);
            var list = new List<JokasoMaster>();
            for (int n = 1; n <= 32; n++)
            {
                bool villa = n > 30;
                list.Add(new JokasoMaster
                {
                    ManagementNo = villa ? 10000 + (n - 30) : n,
                    ContractType = villa ? ContractType.VillaProject : ContractType.VillageProject,
                    ClientName = $"{Surnames[(n - 1) % Surnames.Length]} {Givens[rnd.Next(Givens.Length)]}",
                    Area = Areas[n % Areas.Length],
                    Address = $"{n * 10 + rnd.Next(1, 9)}番地",
                    Maker = Makers[n % Makers.Length],
                    Capacity = new[] { 5, 7, 10 }[n % 3],
                    TreatmentType = n % 5 == 0 ? TreatmentType.CarrierFluidFilter : TreatmentType.合併処理,
                    AssignedInspector = Staff[n % Staff.Length],
                });
            }
            db.JokasoMasters.AddRange(list);
            await db.SaveChangesAsync();

            // --- 点検の記録（作り物）：今年度の6月は全員、9月は一部。12月・3月は、これから入れる分
            var upsert = services.GetRequiredService<InspectionUpsertService>();
            int fy = InspectionUpsertService.ToFiscalYear(DateTime.Now);
            foreach (var m in list)
            {
                foreach (var month in new[] { 6, 9 })
                {
                    if (month == 9 && m.ManagementNo % 4 == 0) continue;   // 9月は、まだの家を残す
                    var when = new DateTime(fy, month, 1 + (m.ManagementNo * 3 % 25), 10, 0, 0);
                    if (when > DateTime.Now) continue;
                    var (vm, _, _) = await upsert.BuildInputViewModelAsync(db, m.Id, m.AssignedInspector, month, fy);
                    vm.InspectionDate = when;
                    vm.InspectorName = m.AssignedInspector;
                    string t = (month == 6 ? 20 + rnd.Next(0, 4) : 18 + rnd.Next(0, 4)).ToString();
                    vm.An1_Temp = t; vm.Aero_Temp = t; vm.Sed_Temp = t;
                    vm.Aero_pH = (6.8 + rnd.Next(0, 5) / 10.0).ToString("0.0");
                    vm.Sed_pH = vm.Aero_pH;
                    vm.Aero_DO = (1.5 + rnd.Next(0, 20) / 10.0).ToString("0.0");
                    vm.Sed_Clarity = (25 + rnd.Next(0, 6) * 5).ToString();
                    await upsert.UpsertAsync(db, vm, m.AssignedInspector);
                }
            }

            // --- 元請けからの依頼（作り物）を1件
            db.ClientRequests.Add(new ClientRequest
            {
                Kind = ClientRequest.KindNew,
                Status = ClientRequest.StatusOpen,
                ClientName = "見本 太郎",
                Address = "サンプル村 北地区 999番地",
                ModelText = "",
                Note = "赤い屋根の家です（作り物のデータ）",
                Latitude = 35.681236,
                Longitude = 139.767125,
                RequestedBy = "元請け（見本）",
                RequestedAt = DateTime.Now.AddDays(-1),
            });
            await db.SaveChangesAsync();
            logger.LogInformation("サンプルのデータを入れました（お客様 {Count} 軒）。", list.Count);
        }
    }
}
