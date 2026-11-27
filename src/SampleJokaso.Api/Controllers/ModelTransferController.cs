using System.Security.Claims;
using SampleJokaso.Api.Services;
using SampleJokaso.Infrastructure.Data;
using SampleJokaso.Infrastructure.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace SampleJokaso.Api.Controllers
{
    /// <summary>型式マスターの、Excelでの書き出し（バックアップ・見本）と、取り込み。管理者のみ。</summary>
    [Authorize(Roles = "Administrator")]
    public class ModelTransferController : Controller
    {
        private const long MaxFileSize = 5 * 1024 * 1024;
        private const string XlsxType = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";

        private readonly ModelMasterExcelService _service;
        private readonly JokasoDbContext _db;

        public ModelTransferController(ModelMasterExcelService service, JokasoDbContext db)
        {
            _service = service;
            _db = db;
        }

        private string? CurrentUserName => User.FindFirstValue(ClaimTypes.Name);

        [HttpGet("/ModelTransfer")]
        public IActionResult Index() => View();

        /// <summary>いまの型式マスターを、Excelで書き出す（バックアップにも、一括入力の見本にもなる）</summary>
        [HttpGet("/ModelTransfer/Export")]
        public async Task<IActionResult> Export()
        {
            var bytes = await _service.ExportAsync();
            var name = $"型式マスター_{DateTime.UtcNow.AddHours(9):yyyyMMdd_HHmm}.xlsx";
            return File(bytes, XlsxType, name);
        }

        [HttpGet("/ModelTransfer/Template")]
        public IActionResult Template() => File(ModelMasterExcelService.BuildTemplate(), XlsxType, "型式マスター_テンプレート.xlsx");

        [HttpPost("/ModelTransfer/Preview")]
        public async Task<IActionResult> Preview(IFormFile? file)
        {
            var error = ValidateFile(file);
            if (error != null) return BadRequest(error);
            using var ms = new MemoryStream();
            await file!.CopyToAsync(ms);
            ms.Position = 0;
            var r = await _service.PreviewAsync(ms);
            return Ok(new
            {
                fatalError = r.FatalError,
                newCount = r.NewCount, updateCount = r.UpdateCount, sameCount = r.SameCount, errorCount = r.ErrorCount,
                rows = r.Rows.Select(x => new { x.RowNumber, x.Maker, x.ModelName, x.TreatmentType, x.Status, x.Errors, x.Changes })
            });
        }

        [HttpPost("/ModelTransfer/Execute")]
        public async Task<IActionResult> Execute(IFormFile? file)
        {
            var error = ValidateFile(file);
            if (error != null) return BadRequest(error);
            using var ms = new MemoryStream();
            await file!.CopyToAsync(ms);
            ms.Position = 0;
            var r = await _service.ExecuteAsync(ms);
            AuditHelper.Add(_db, CurrentUserName, "型式マスターの取り込み", "型式マスター",
                $"新規{r.Created}件・更新{r.Updated}件・取り込まず{r.Skipped}件" + (r.Failures.Count > 0 ? $"・失敗{r.Failures.Count}件" : ""));
            await _db.SaveChangesAsync();
            return Ok(new { created = r.Created, updated = r.Updated, skipped = r.Skipped, failures = r.Failures });
        }

        private static string? ValidateFile(IFormFile? file)
        {
            if (file == null || file.Length == 0) return "ファイルが選ばれていません。";
            if (file.Length > MaxFileSize) return "ファイルが大きすぎます（5MBまで）。";
            if (!Path.GetExtension(file.FileName).Equals(".xlsx", StringComparison.OrdinalIgnoreCase)) return ".xlsx のファイルを選んでください。";
            return null;
        }
    }
}
