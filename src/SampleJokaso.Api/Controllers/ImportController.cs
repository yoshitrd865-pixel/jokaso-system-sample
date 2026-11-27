using System;
using System.IO;
using System.Threading.Tasks;
using SampleJokaso.Infrastructure.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace SampleJokaso.Api.Controllers
{
    /// <summary>
    /// Excel 顧客リストの一括インポート。
    /// 呼び出し元: Views/Ledger/Index.cshtml の「📥 Excelインポート」モーダル
    ///   1. GET  /Ledger/Import/Template … 見出しのみの空テンプレート（.xlsx）
    ///   2. POST /Ledger/Import/Preview  … 新規・更新件数と行ごとの内容を確認（DB は変更しない）
    ///   3. POST /Ledger/Import/Execute  … 同じファイルを再送信して登録・更新（エラー行は取り込まない）
    /// </summary>
    public class ImportController : Controller
    {
        private const long MaxFileSize = 5 * 1024 * 1024;

        private readonly ExcelImportService _importService;

        public ImportController(ExcelImportService importService)
        {
            _importService = importService;
        }

        [HttpGet("/Ledger/Import/Template")]
        public IActionResult Template()
        {
            return File(ExcelImportService.BuildTemplate(),
                "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
                "顧客リスト_インポート用テンプレート.xlsx");
        }

        [HttpPost("/Ledger/Import/Preview")]
        public async Task<IActionResult> Preview(IFormFile? file)
        {
            var error = ValidateFile(file);
            if (error != null) return BadRequest(error);

            using var stream = await CopyToMemoryAsync(file!);
            return Ok(await _importService.PreviewAsync(stream));
        }

        [HttpPost("/Ledger/Import/Execute")]
        public async Task<IActionResult> Execute(IFormFile? file)
        {
            var error = ValidateFile(file);
            if (error != null) return BadRequest(error);

            try
            {
                using var stream = await CopyToMemoryAsync(file!);
                var result = await _importService.ImportAsync(stream);
                if (result.Preview.FileErrors.Count > 0) return BadRequest(string.Join("\n", result.Preview.FileErrors));
                return Ok(result);
            }
            catch (Exception ex)
            {
                return BadRequest($"インポート中にエラーが発生したため、登録を中止しました（データは変更されていません）。\n詳細: {ex.InnerException?.Message ?? ex.Message}");
            }
        }

        private static string? ValidateFile(IFormFile? file)
        {
            if (file == null || file.Length == 0) return "インポートする Excel ファイルを選択してください。";
            if (file.Length > MaxFileSize) return "ファイルサイズが大きすぎます（5MB まで）。";
            var ext = Path.GetExtension(file.FileName).ToLowerInvariant();
            if (ext != ".xlsx" && ext != ".xls") return "Excel ファイル（.xlsx / .xls）を選択してください。";
            return null;
        }

        // ExcelDataReader はシーク可能なストリームを必要とするため、メモリへコピーしてから読み込む
        private static async Task<MemoryStream> CopyToMemoryAsync(IFormFile file)
        {
            var ms = new MemoryStream();
            await file.CopyToAsync(ms);
            ms.Position = 0;
            return ms;
        }
    }
}
