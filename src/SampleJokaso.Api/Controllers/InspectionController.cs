using SampleJokaso.Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using System.Security.Claims;
using SampleJokaso.Infrastructure.Data;
using SampleJokaso.Core.Entities;
using System;
using System.Linq;
using System.Threading.Tasks;

namespace SampleJokaso.Api.Controllers
{
    public class InspectionController : Controller
    {
        private const string DefaultInspector = "山田";

        private readonly JokasoDbContext _context;
        private readonly IWebHostEnvironment _env;
        private readonly BackupService _backup;
        private readonly InspectionSaveService _save;

        public InspectionController(JokasoDbContext context, IWebHostEnvironment env, BackupService backup, InspectionSaveService save)
        {
            _context = context;
            _env = env;
            _backup = backup;
            _save = save;
        }

        /// <summary>
        /// サンプル村の6月始まり年度（1〜5月は前年度扱い）
        /// </summary>
        private static int ToFiscalYear(DateTime date) => date.Month < 6 ? date.Year - 1 : date.Year;

        /// <summary>
        /// 指定現場・年度・月度の点検レコードを検索するクエリ。
        /// LedgerController.Index と同じ判定基準で、TargetYear/TargetMonth 未設定の
        /// 旧データ（InspectionDate のみで判定）も同一月度として扱う。
        /// </summary>
        private IQueryable<InspectionRecord> QueryRecords(int jokasoId, int targetYear, int targetMonth) =>
            _context.InspectionRecords.Where(r =>
                r.JokasoMasterId == jokasoId &&
                (
                    (r.TargetYear == targetYear && r.TargetMonth == targetMonth) ||
                    (r.TargetYear == 0 && r.InspectionDate.Year == targetYear &&
                        (r.TargetMonth == targetMonth || (r.TargetMonth == 0 && r.InspectionDate.Month == targetMonth)))
                ));

        /// <summary>
        /// モーダル表示用データの取得（非同期 HTML 返却）
        /// 呼び出し元: Views/Ledger/Index.cshtml の openInputModal()
        /// </summary>
        [HttpGet("/Inspection/GetModalForm/{id}")]
        public async Task<IActionResult> GetModalForm(int id, string? inspector, int? month, int? year)
        {
            var jokaso = await _context.JokasoMasters
                .Include(j => j.JokasoModelMaster)
                .FirstOrDefaultAsync(j => j.Id == id);

            if (jokaso == null) return NotFound("指定された浄化槽マスターが見つかりません。");

            int targetMonth = month ?? DateTime.Now.Month;
            int targetYear = year ?? ToFiscalYear(DateTime.Now);

            // 該当年度・月度の既存点検レコードを取得（重複時は最新の点検日を優先）
            var record = await QueryRecords(id, targetYear, targetMonth)
                .Include(r => r.JokasoModelMaster)
                .OrderByDescending(r => r.InspectionDate)
                .ThenByDescending(r => r.Id)
                .FirstOrDefaultAsync();

            // ★ 担当者名の判定ロジック
            // 1. 保存済みデータがあれば、その担当者名を優先して保護する
            // 2. 未入力データの場合のみ、画面で今選ばれている担当者名（inspector）をセットする
            string assignedInspector = (record != null && !string.IsNullOrWhiteSpace(record.InspectorName))
                ? record.InspectorName
                : (!string.IsNullOrWhiteSpace(inspector) ? inspector : DefaultInspector);

            var viewModel = new InspectionInputViewModel
            {
                JokasoMasterId = id,
                TargetYear = targetYear,
                TargetMonth = targetMonth,
                InspectorName = assignedInspector,
                InspectionDate = record?.InspectionDate ?? DateTime.Now,
                Remarks = record?.Remarks ?? "",
                OverallStatus = record?.OverallStatus ?? "異常なし",
                // 同時保存の見張り：開いたときの保存の回数と、この画面のしるし（InspectionSaveGuard）
                SaveVersion = record?.SaveVersion ?? 0,
                SaveToken = Guid.NewGuid().ToString("N"),
            };

            // 既存レコードがあれば各水質・点検項目をフォーム復元用にセット
            if (record != null)
            {
                viewModel.An1_Appearance = record.An1_Appearance;
                viewModel.An1_Odor = record.An1_Odor;
                viewModel.An1_Clarity = record.An1_Clarity;
                viewModel.An1_Temp = record.An1_Temp;
                viewModel.An1_pH = record.An1_pH;
                viewModel.An1_DO = record.An1_DO?.ToString("F1");
                viewModel.An1_Scum = record.An1_Scum;
                viewModel.An1_Sludge = record.An1_Sludge;
                viewModel.An1_Cleaning = record.An1_Cleaning;

                viewModel.An2_Appearance = record.An2_Appearance;
                viewModel.An2_Odor = record.An2_Odor;
                viewModel.An2_Clarity = record.An2_Clarity;
                viewModel.An2_Temp = record.An2_Temp;
                viewModel.An2_pH = record.An2_pH;
                viewModel.An2_DO = record.An2_DO?.ToString("F1");
                viewModel.An2_Scum = record.An2_Scum;
                viewModel.An2_Sludge = record.An2_Sludge;
                viewModel.An2_Cleaning = record.An2_Cleaning;

                viewModel.Aero_Appearance = record.Aero_Appearance;
                viewModel.Aero_Odor = record.Aero_Odor;
                viewModel.Aero_Clarity = record.Aero_Clarity;
                viewModel.Aero_Temp = record.Aero_Temp;
                viewModel.Aero_pH = record.Aero_pH;
                viewModel.Aero_DO = record.Aero_DO?.ToString("F1");
                viewModel.Aero_Filter = record.Aero_Filter;
                viewModel.Aero_Status = record.Aero_Status;
                viewModel.Aero_Transfer = record.Aero_Transfer;
                viewModel.Aero_TransferRate = record.Aero_TransferRate;
                viewModel.Aero_Meter = record.Aero_Meter;
                viewModel.Aero_SedSludge = record.Aero_SedSludge ?? viewModel.Aero_SedSludge;
                viewModel.Aero_ScumReturn = record.Aero_ScumReturn ?? viewModel.Aero_ScumReturn;

                viewModel.Sed_Appearance = record.Sed_Appearance;
                viewModel.Sed_Odor = record.Sed_Odor;
                viewModel.Sed_Clarity = record.Sed_Clarity;
                viewModel.Sed_Temp = record.Sed_Temp;
                viewModel.Sed_pH = record.Sed_pH;
                viewModel.Sed_DO = record.Sed_DO?.ToString("F1");
                viewModel.Sed_Sludge = record.Sed_Sludge;
                viewModel.Sed_Return = record.Sed_Return;
                viewModel.Sed_Level = record.Sed_Level ?? viewModel.Sed_Level;
                viewModel.Sed_BwCount = record.Sed_BwCount ?? viewModel.Sed_BwCount;
                viewModel.Sed_BwMinutes = record.Sed_BwMinutes ?? viewModel.Sed_BwMinutes;
                viewModel.Ch4_Filter = record.Ch4_Filter ?? viewModel.Ch4_Filter;
                viewModel.Ch4_Transfer = record.Ch4_Transfer ?? viewModel.Ch4_Transfer;
                viewModel.Ch4_TransferRate = record.Ch4_TransferRate ?? viewModel.Ch4_TransferRate;
                viewModel.Ch4_Status = record.Ch4_Status ?? viewModel.Ch4_Status;
                viewModel.Ch4_Meter = record.Ch4_Meter ?? viewModel.Ch4_Meter;
                viewModel.Aero_Outflow = record.Aero_Outflow ?? viewModel.Aero_Outflow;

                // 槽5・槽6（追加槽）。未入力（NULL）の既存記録は ViewModel の既定値のまま
                // Temp・pH は文字列型（未入力の既存記録は既定値「〃」のまま、保存済みの値は数値・「〃」どちらもそのまま表示）
                viewModel.Ch5_Appearance = record.Ch5_Appearance ?? viewModel.Ch5_Appearance;
                viewModel.Ch5_Odor = record.Ch5_Odor ?? viewModel.Ch5_Odor;
                viewModel.Ch5_Clarity = record.Ch5_Clarity ?? "";
                viewModel.Ch5_Temp = record.Ch5_Temp ?? viewModel.Ch5_Temp;
                viewModel.Ch5_pH = record.Ch5_pH ?? viewModel.Ch5_pH;
                viewModel.Ch5_DO = record.Ch5_DO?.ToString("F1") ?? "";
                viewModel.Ch5_Scum = record.Ch5_Scum ?? viewModel.Ch5_Scum;
                viewModel.Ch5_Sludge = record.Ch5_Sludge ?? viewModel.Ch5_Sludge;
                viewModel.Ch5_Cleaning = record.Ch5_Cleaning ?? viewModel.Ch5_Cleaning;
                viewModel.Ch5_ScumReturn = record.Ch5_ScumReturn ?? viewModel.Ch5_ScumReturn;

                viewModel.Ch6_Appearance = record.Ch6_Appearance ?? viewModel.Ch6_Appearance;
                viewModel.Ch6_Odor = record.Ch6_Odor ?? viewModel.Ch6_Odor;
                viewModel.Ch6_Clarity = record.Ch6_Clarity ?? "";
                viewModel.Ch6_Temp = record.Ch6_Temp ?? viewModel.Ch6_Temp;
                viewModel.Ch6_pH = record.Ch6_pH ?? viewModel.Ch6_pH;
                viewModel.Ch6_DO = record.Ch6_DO?.ToString("F1") ?? "";
                viewModel.Ch6_Scum = record.Ch6_Scum ?? viewModel.Ch6_Scum;
                viewModel.Ch6_Sludge = record.Ch6_Sludge ?? viewModel.Ch6_Sludge;
                viewModel.Ch6_Cleaning = record.Ch6_Cleaning ?? viewModel.Ch6_Cleaning;
                viewModel.Ch6_ScumReturn = record.Ch6_ScumReturn ?? viewModel.Ch6_ScumReturn;

                viewModel.Dis_Appearance = record.Dis_Appearance;
                viewModel.Dis_Clarity = record.Dis_Clarity ?? viewModel.Dis_Clarity;
                viewModel.Dis_Temp = record.Dis_Temp ?? viewModel.Dis_Temp;
                viewModel.Dis_Cl = record.Dis_Cl?.ToString("F1");
                viewModel.Dis_Chemical = record.Dis_Chemical;
                viewModel.Dis_ChemicalAmount = record.Dis_ChemicalAmount ?? viewModel.Dis_ChemicalAmount;
                viewModel.Dis_Sludge = record.Dis_Sludge;
                viewModel.Dis_Pipe = record.Dis_Pipe;

                viewModel.Blower_Element = record.Blower_Element;
                viewModel.Blower_Parts = record.Blower_Parts;
                // 補修部品「なし」の選択肢は廃止済み。既存の空欄データ（旧「なし」）は上書きせず、モーダルの既定値（先頭のダイヤフラム）を表示する
                if (!string.IsNullOrWhiteSpace(record.Blower_PartsName))
                {
                    viewModel.Blower_PartsName = record.Blower_PartsName;
                }
                viewModel.Blower_Oil = record.Blower_Oil ?? "";
                viewModel.Recirc_Transfer = record.Recirc_Transfer;
                viewModel.Recirc_TransferRate = record.Recirc_TransferRate;
                viewModel.Recirc_Meter = record.Recirc_Meter;
                viewModel.Pump_RawStatus = record.Pump_RawStatus;
                viewModel.Pump_RawFloat = record.Pump_RawFloat;
                viewModel.Pump_OutStatus = record.Pump_OutStatus;
                viewModel.Pump_OutFloat = record.Pump_OutFloat;
            }

            // 前回の清掃指示が、まだ回収されていないか（入力画面の確認欄用）
            await SampleJokaso.Infrastructure.Services.CleaningFollowUpHelper.FillViewModelAsync(_context, viewModel, record, viewModel.InspectionDate);

            // 型式マスターに登録された「その他」ベースパターン・カスタム槽名があれば、点検入力モーダルにも反映する
            // 保存済みの記録は作成時点の型式（版）を優先し、型式編集後も記録作成時のレイアウトで開く
            // 型式未記録の既存記録も、後から割り当てた現在の型式へはフォールバックしない
            var jokasoModel = record != null ? record.JokasoModelMaster : jokaso.JokasoModelMaster;
            var chamberNames = jokasoModel?.EffectiveChamberNames
                ?? (JokasoModelMaster.DefaultChamber1, JokasoModelMaster.DefaultChamber2, "接触ばっ気槽", "沈殿槽");
            bool isCarrierBase = jokasoModel?.EffectiveBasePattern == JokasoModelMaster.PatternCarrier;
            string chamber12Header = jokasoModel?.EffectiveChamber12Header ?? JokasoModelMaster.ResolveChamber12Header(chamberNames.Chamber1, chamberNames.Chamber2);

            ViewBag.Master = jokaso;
            ViewBag.TargetYear = targetYear;
            ViewBag.TargetMonth = targetMonth;
            ViewBag.InspectorName = assignedInspector;
            ViewBag.Chamber1Name = chamberNames.Chamber1;
            ViewBag.Chamber2Name = chamberNames.Chamber2;
            ViewBag.Chamber3Name = chamberNames.Chamber3;
            ViewBag.Chamber4Name = chamberNames.Chamber4;
            ViewBag.Chamber5Name = jokasoModel?.EffectiveChamber5Name ?? JokasoModelMaster.DefaultChamber5;
            ViewBag.Chamber6Name = jokasoModel?.EffectiveChamber6Name ?? JokasoModelMaster.DefaultChamber6;
            // 槽3〜6の〔各槽の点検〕の項目の種類（型式で選んだ種類 → 槽名 → ベース。入力画面・PDFで共通）
            ViewBag.Layout3 = ChamberKinds.Resolve(3, chamberNames.Chamber3, jokasoModel?.Chamber3Kind, isCarrierBase);
            ViewBag.Layout4 = ChamberKinds.Resolve(4, chamberNames.Chamber4, jokasoModel?.Chamber4Kind, isCarrierBase);
            ViewBag.Layout5 = ChamberKinds.Resolve(5, jokasoModel?.EffectiveChamber5Name ?? JokasoModelMaster.DefaultChamber5, jokasoModel?.Chamber5Kind, isCarrierBase);
            ViewBag.Layout6 = ChamberKinds.Resolve(6, jokasoModel?.EffectiveChamber6Name ?? JokasoModelMaster.DefaultChamber6, jokasoModel?.Chamber6Kind, isCarrierBase);
            ViewBag.Chamber12Header = chamber12Header;
            ViewBag.IsCarrierBase = isCarrierBase;
            // 型式マスターで「使用する」にした行のみ入力画面に描画する（型式未設定は従来の1〜4行目）
            ViewBag.ChamberEnabled = jokasoModel?.ChamberEnabledFlags ?? JokasoModelMaster.DefaultChamberEnabled;
            // 「浄化槽名」欄は PDF と同じ組み立て（型式のメーカー名・型式名 ＋ 記録作成時点／顧客データの人槽・処理能力）
            ViewBag.Inspectors = await _context.AppUsers.AsNoTracking()
                .Where(u => u.IsActive).OrderBy(u => u.Id).Select(u => u.DisplayName).Distinct().ToListAsync();
            ViewBag.JokasoName = SampleJokaso.Infrastructure.Services.InspectionReportPdfService.GetReportJokasoName(jokaso, jokasoModel, record);
            // 処理能力欄の BOD 値・循環移送量の使用有無も記録作成時点の型式（版）に従う
            ViewBag.BodText = JokasoModelMaster.BuildBodText(jokasoModel);
            ViewBag.RecircEnabled = JokasoModelMaster.IsRecircEnabled(jokasoModel);
            ViewBag.RawPumpEnabled = JokasoModelMaster.IsRawPumpEnabled(jokasoModel);
            ViewBag.OutPumpEnabled = JokasoModelMaster.IsOutPumpEnabled(jokasoModel);

            ViewBag.RecordExists = record != null;   // 管理者の「削除」ボタン用

            // ブロワー不良のときに選べる型番（管理者が「ブロワー型番」のページで編集）
            ViewBag.BlowerModels = await _context.BlowerModelOptions.AsNoTracking()
                .Where(b => b.IsActive).OrderBy(b => b.SortOrder).ThenBy(b => b.Id).Select(b => b.Name).ToListAsync();

            return PartialView("ModalForm", viewModel);
        }

        // モーダルからの非同期保存処理。決まり（二度押し・同時保存・確定・点検日）は、アプリの同期と共通（InspectionSaveService）
        [HttpPost("/Inspection/SaveModal")]
        public async Task<IActionResult> Save(InspectionInputViewModel model)
        {
            try
            {
                var result = await _save.SaveAsync(_context, model, User, fromApp: false);
                return result.Status == 200 ? Ok() : StatusCode(result.Status, result.Message);
            }
            catch (Exception ex)
            {
                return BadRequest($"保存エラー詳細: {ex.Message}");
            }
        }
        /// <summary>
        /// 点検記録の削除（管理者のみ）。入力ミス（別の現場に入れた、二重に入れた）を、取り消すためのもの。
        /// 削除の前に、自動でバックアップを取り、バックアップが取れなければ、削除しない。変更履歴に残す。
        /// ブロワー案件は消さず、きっかけの点検への紐づけだけを外す。
        /// </summary>
        [HttpPost("/Inspection/Delete")]
        [Authorize(Roles = "Administrator")]
        public async Task<IActionResult> DeleteInspection(int jokasoId, int year, int month)
        {
            var records = await QueryRecords(jokasoId, year, month).ToListAsync();
            if (records.Count == 0) return NotFound("削除する点検が、見つかりません。");

            var place = await _context.JokasoMasters.AsNoTracking().Where(j => j.Id == jokasoId).Select(j => j.Address + " " + j.ClientName).FirstOrDefaultAsync() ?? $"現場{jokasoId}";
            try { await _backup.RunAsync(); }
            catch (Exception ex) { return BadRequest("削除の前のバックアップに失敗したため、削除しませんでした: " + ex.Message); }

            var ids = records.Select(r => r.Id).ToList();
            var cases = await _context.BlowerCases.Where(c => c.InspectionRecordId != null && ids.Contains(c.InspectionRecordId.Value)).ToListAsync();
            foreach (var c in cases) c.InspectionRecordId = null;

            var detail = string.Join("\n", records.Select(r => $"点検日 {r.InspectionDate:yyyy/M/d}・担当 {r.InspectorName}・総合判定 {r.OverallStatus}"))
                         + "\n（削除の前に、自動でバックアップを取りました）";
            _context.InspectionRecords.RemoveRange(records);
            SampleJokaso.Infrastructure.Services.AuditHelper.Add(_context, User.FindFirstValue(ClaimTypes.Name), "点検の削除", $"{place}／令和{year - 2018}年度 {month}月度", detail);
            await _context.SaveChangesAsync();
            return Ok();
        }

        /// <summary>
        /// 動作確認用：指定した現場・年度・月度の点検データを削除して「未入力」状態に戻す。
        /// ※ Development 環境のみ有効（本番では 404）。
        /// 例: /Inspection/DeleteRecord?jokasoId=1&month=9        （年度は現在の年度）
        ///     /Inspection/DeleteRecord?jokasoId=1&month=9&year=2026
        /// 台帳の判定基準と同じく、TargetYear/TargetMonth 未設定の旧データも対象に含む。
        /// </summary>
        [HttpGet("/Inspection/DeleteRecord")]
        public async Task<IActionResult> DeleteRecord(int jokasoId, int month, int? year)
        {
            if (!_env.IsDevelopment()) return NotFound();

            int targetYear = year ?? ToFiscalYear(DateTime.Now);

            var records = await QueryRecords(jokasoId, targetYear, month).ToListAsync();

            if (records.Count > 0)
            {
                _context.InspectionRecords.RemoveRange(records);
                await _context.SaveChangesAsync();
            }

            // fetch 等からの呼び出しでも結果が分かるよう、Accept が HTML 以外なら件数を返す
            if (Request.Headers.Accept.ToString().Contains("text/html", StringComparison.OrdinalIgnoreCase))
            {
                return Redirect("/Ledger/Index");
            }
            return Ok(new { jokasoId, targetYear, month, deleted = records.Count });
        }
    }
}