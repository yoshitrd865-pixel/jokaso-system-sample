using SampleJokaso.Core.Entities;
using SampleJokaso.Infrastructure.Data;
using SampleJokaso.Infrastructure.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace SampleJokaso.Api.Controllers
{
    /// <summary>
    /// MAUI オフライン端末との背景自動同期用 API（JSON専用、新設）。
    /// 既存の Web（Views/Controllers）とは独立しており、既存機能には影響しない。
    /// v1 のスコープ: マスター類（浄化槽・型式）と点検レコードの全件スナップショット取得（Pull）、
    /// および現場作業員がオフラインで入力した点検レコードの反映（Push）。
    /// 完全新規型式の追加（マスター拡張）は既存の /JokasoModel/Save をオンライン時に呼び出す想定で、本APIの対象外。
    /// </summary>
    [ApiController]
    [Route("api/sync")]
    public class SyncController : ControllerBase
    {
        private readonly JokasoDbContext _context;
        private readonly SampleJokaso.Api.Services.InspectionSaveService _save;

        public SyncController(JokasoDbContext context, SampleJokaso.Api.Services.InspectionSaveService save)
        {
            _context = context;
            _save = save;
        }

        public record JokasoMasterDto(
            int Id, int ManagementNo, string ClientName, string Area, string Address,
            string Maker, string ModelName, int Capacity, decimal? ProcessingVolume,
            string? CurrentBlowerModel, string TreatmentType, string ContractType, string Contractor,
            int? JokasoModelMasterId, string AssignedInspector,
            DateTime? CleaningSealDate, string? CleaningMemo, int? LastContractYear = null);

        public record JokasoModelMasterDto(
            int Id, string Maker, string ModelName, string TreatmentType, string? OtherBasePattern,
            string? Chamber1Name, string? Chamber2Name, string? Chamber3Name, string? Chamber4Name,
            string? Chamber5Name, string? Chamber6Name,
            bool Chamber1Enabled, bool Chamber2Enabled, bool Chamber3Enabled, bool Chamber4Enabled, bool Chamber5Enabled, bool Chamber6Enabled,
            string? BodValue, bool RecircEnabled, bool IsDeleted, int? SupersededById,
            bool RawPumpEnabled = true, bool OutPumpEnabled = true,
            string? Chamber3Kind = null, string? Chamber4Kind = null, string? Chamber5Kind = null, string? Chamber6Kind = null);

        [HttpGet("snapshot")]
        public async Task<IActionResult> GetSnapshot()
        {
            var jokasoMasters = await _context.JokasoMasters.AsNoTracking()
                .Select(j => new JokasoMasterDto(
                    j.Id, j.ManagementNo, j.ClientName, j.Area, j.Address,
                    j.Maker, j.ModelName, j.Capacity, j.ProcessingVolume,
                    j.CurrentBlowerModel, j.TreatmentType.ToString(), j.ContractType.ToString(), j.Contractor.ToString(),
                    j.JokasoModelMasterId, j.AssignedInspector,
                    j.CleaningSealDate, j.CleaningMemo, j.LastContractYear))
                .ToListAsync();

            var jokasoModelMasters = await _context.JokasoModelMasters.AsNoTracking()
                .Select(m => new JokasoModelMasterDto(
                    m.Id, m.Maker, m.ModelName, m.TreatmentType, m.OtherBasePattern,
                    m.Chamber1Name, m.Chamber2Name, m.Chamber3Name, m.Chamber4Name, m.Chamber5Name, m.Chamber6Name,
                    m.Chamber1Enabled, m.Chamber2Enabled, m.Chamber3Enabled, m.Chamber4Enabled, m.Chamber5Enabled, m.Chamber6Enabled,
                    m.BodValue, m.RecircEnabled, m.IsDeleted, m.SupersededById,
                    m.RawPumpEnabled, m.OutPumpEnabled,
                    m.Chamber3Kind, m.Chamber4Kind, m.Chamber5Kind, m.Chamber6Kind))
                .ToListAsync();

            var inspectionRecords = await _context.InspectionRecords.AsNoTracking().ToListAsync();

            // 担当者名の選択肢（利用中アカウントの表示名）。Webで担当者を追加・停止すると、アプリの選択肢にも反映される
            var inspectors = await _context.AppUsers.AsNoTracking()
                .Where(u => u.IsActive).OrderBy(u => u.Id).Select(u => u.DisplayName).Distinct().ToListAsync();

            // ブロワー不良のときに選べる型番（管理者が編集）。アプリでは、電波がなくても選べるよう、端末に保存する
            var blowerModels = await _context.BlowerModelOptions.AsNoTracking()
                .Where(b => b.IsActive).OrderBy(b => b.SortOrder).ThenBy(b => b.Id).Select(b => b.Name).ToListAsync();

            return Ok(new
            {
                generatedAt = DateTime.UtcNow,
                inspectors,
                blowerModels,
                jokasoMasters,
                jokasoModelMasters,
                inspectionRecords,
            });
        }

        /// <summary>
        /// オフライン端末で入力・編集された点検レコード1件をサーバーへ反映する（Push）。決まりは、Web の保存と共通（InspectionSaveService）。
        /// 返す番号：200＝受け付けた／409＝ほかの人が先に保存した／422＝点検日・確定のため断った（この2つは、何度送っても通らないので、
        /// アプリは、送り直さずに端末に残して、赤い知らせを出す）／500＝サーバーの一時的な失敗（アプリは、あとで送り直す）。
        /// </summary>
        [HttpPost("inspection")]
        public async Task<IActionResult> PushInspection([FromBody] InspectionInputViewModel model)
        {
            try
            {
                var result = await _save.SaveAsync(_context, model, User, fromApp: true);
                return result.Status == 200 ? Ok() : StatusCode(result.Status, result.Message);
            }
            catch (Exception ex)
            {
                return StatusCode(500, $"同期エラー: {ex.Message}");
            }
        }
    }
}
