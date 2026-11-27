using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SampleJokaso.Infrastructure.Data;
using SampleJokaso.Infrastructure.Services;
using System;
using System.Threading.Tasks;

namespace SampleJokaso.Api.Controllers
{
    public class ReportController : Controller
    {
        private readonly JokasoDbContext _context;
        private readonly InspectionReportPdfService _pdfService;

        public ReportController(JokasoDbContext context, InspectionReportPdfService pdfService)
        {
            _context = context;
            _pdfService = pdfService;
        }

        /// <summary>
        /// 点検報告書PDFを出力
        /// </summary>
        [HttpGet]
        public async Task<IActionResult> DownloadPdf(int jokasoId, int? year, int? month)
        {
            // 年がないときは、今の年度（6月始まり）。暦の年にすると、1〜5月に、別の年度の点検を開いてしまう
            int targetYear = year ?? (DateTime.Now.Month < 6 ? DateTime.Now.Year - 1 : DateTime.Now.Year);
            int targetMonth = month ?? DateTime.Now.Month;

            // 設置浄化槽データを取得（新旧両方のリレーションを安全に読み込み）
            var jokaso = await _context.JokasoMasters
                .Include(j => j.ClientMaster)
                .Include(j => j.JokasoModelMaster)
                .Include(j => j.ContractorMaster)
                .FirstOrDefaultAsync(j => j.Id == jokasoId);

            if (jokaso == null)
            {
                return NotFound("指定された浄化槽マスターが見つかりません。");
            }

            // 点検記録の取得（記録作成時点の型式＝版も読み込み、過去の報告書は作成時の内容で出力する）
            var record = await _context.InspectionRecords
                .Include(r => r.JokasoModelMaster)
                .FirstOrDefaultAsync(r => r.JokasoMasterId == jokasoId && r.TargetYear == targetYear && r.TargetMonth == targetMonth);

            // PDFバイナリの生成
            var pdfBytes = _pdfService.GenerateReportPdf(record, jokaso);

            // 新規タブでPDF表示 (Inline)
            return File(pdfBytes, "application/pdf");
        }
    }
}