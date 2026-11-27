using SampleJokaso.Core.Entities;
using SampleJokaso.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace SampleJokaso.Infrastructure.Services
{
    /// <summary>
    /// 点検レコードの検索・更新（新規 or 更新の判定を含む）ロジック。
    /// Web（InspectionController）・Render 同期API（SyncController）・MAUI オフライン保存のいずれからも、
    /// 同一のロジックで「現場 × 年度 × 月度」につき1件を保つ（JokasoDbContext を渡す先が Web/サーバーDBかローカルミラーDBかを問わない）。
    /// </summary>
    public class InspectionUpsertService
    {
        public const string DefaultInspector = "山田";

        /// <summary>サンプル村の6月始まり年度（1〜5月は前年度扱い）</summary>
        public static int ToFiscalYear(DateTime date) => date.Month < 6 ? date.Year - 1 : date.Year;

        /// <summary>保存先の年度・月度。入力画面を開いた月度（TargetYear/TargetMonth）を優先し、なければ点検日から決める</summary>
        public static (int Year, int Month) ResolveTarget(InspectionInputViewModel model)
        {
            var date = model.InspectionDate == default ? DateTime.Now : model.InspectionDate;
            return (model.TargetYear > 0 ? model.TargetYear : ToFiscalYear(date), model.TargetMonth > 0 ? model.TargetMonth : date.Month);
        }

        /// <summary>
        /// 指定現場・年度・月度の点検レコードを検索するクエリ。
        /// TargetYear/TargetMonth 未設定の旧データ（InspectionDate のみで判定）も同一月度として扱う。
        /// </summary>
        public static IQueryable<InspectionRecord> QueryRecords(JokasoDbContext context, int jokasoId, int targetYear, int targetMonth) =>
            context.InspectionRecords.Where(r =>
                r.JokasoMasterId == jokasoId &&
                (
                    (r.TargetYear == targetYear && r.TargetMonth == targetMonth) ||
                    (r.TargetYear == 0 && r.InspectionDate.Year == targetYear &&
                        (r.TargetMonth == targetMonth || (r.TargetMonth == 0 && r.InspectionDate.Month == targetMonth)))
                ));

        /// <summary>
        /// モーダル/オフライン入力フォーム表示用の初期値を組み立てる（既存レコードがあれば復元、無ければ既定値）。
        /// </summary>
        public async Task<(InspectionInputViewModel ViewModel, JokasoMaster Jokaso, JokasoModelMaster? EffectiveModel)> BuildInputViewModelAsync(
            JokasoDbContext context, int jokasoId, string? inspector, int? month, int? year)
        {
            var jokaso = await context.JokasoMasters
                .Include(j => j.JokasoModelMaster)
                .FirstOrDefaultAsync(j => j.Id == jokasoId)
                ?? throw new InvalidOperationException("指定された浄化槽マスターが見つかりません。");

            int targetMonth = month ?? DateTime.Now.Month;
            int targetYear = year ?? ToFiscalYear(DateTime.Now);

            var record = await QueryRecords(context, jokasoId, targetYear, targetMonth)
                .Include(r => r.JokasoModelMaster)
                .OrderByDescending(r => r.InspectionDate)
                .ThenByDescending(r => r.Id)
                .FirstOrDefaultAsync();

            string assignedInspector = (record != null && !string.IsNullOrWhiteSpace(record.InspectorName))
                ? record.InspectorName
                : (!string.IsNullOrWhiteSpace(inspector) ? inspector : DefaultInspector);

            var viewModel = new InspectionInputViewModel
            {
                JokasoMasterId = jokasoId,
                TargetYear = targetYear,
                TargetMonth = targetMonth,
                InspectorName = assignedInspector,
                InspectionDate = record?.InspectionDate ?? DateTime.Now,
                Remarks = record?.Remarks ?? "",
                OverallStatus = record?.OverallStatus ?? "異常なし",
                // 同時保存の見張り：開いたときの保存の回数と、この画面のしるし
                SaveVersion = record?.SaveVersion ?? 0,
                SaveToken = Guid.NewGuid().ToString("N"),
            };

            if (record != null)
            {
                viewModel.An1_Appearance = record.An1_Appearance ?? viewModel.An1_Appearance;
                viewModel.An1_Odor = record.An1_Odor ?? viewModel.An1_Odor;
                viewModel.An1_Clarity = record.An1_Clarity ?? "";
                viewModel.An1_Temp = record.An1_Temp ?? "";
                viewModel.An1_pH = record.An1_pH ?? "";
                viewModel.An1_DO = record.An1_DO?.ToString("F1") ?? "";
                viewModel.An1_Scum = record.An1_Scum ?? viewModel.An1_Scum;
                viewModel.An1_Sludge = record.An1_Sludge ?? viewModel.An1_Sludge;
                viewModel.An1_Cleaning = record.An1_Cleaning ?? viewModel.An1_Cleaning;

                viewModel.An2_Appearance = record.An2_Appearance ?? viewModel.An2_Appearance;
                viewModel.An2_Odor = record.An2_Odor ?? viewModel.An2_Odor;
                viewModel.An2_Clarity = record.An2_Clarity ?? "";
                viewModel.An2_Temp = record.An2_Temp ?? "";
                viewModel.An2_pH = record.An2_pH ?? "";
                viewModel.An2_DO = record.An2_DO?.ToString("F1") ?? "";
                viewModel.An2_Scum = record.An2_Scum ?? viewModel.An2_Scum;
                viewModel.An2_Sludge = record.An2_Sludge ?? viewModel.An2_Sludge;
                viewModel.An2_Cleaning = record.An2_Cleaning ?? viewModel.An2_Cleaning;

                viewModel.Aero_Appearance = record.Aero_Appearance ?? viewModel.Aero_Appearance;
                viewModel.Aero_Odor = record.Aero_Odor ?? viewModel.Aero_Odor;
                viewModel.Aero_Clarity = record.Aero_Clarity ?? "";
                viewModel.Aero_Temp = record.Aero_Temp ?? "";
                viewModel.Aero_pH = record.Aero_pH ?? "";
                viewModel.Aero_DO = record.Aero_DO?.ToString("F1") ?? "";
                viewModel.Aero_Filter = record.Aero_Filter ?? viewModel.Aero_Filter;
                viewModel.Aero_Status = record.Aero_Status ?? viewModel.Aero_Status;
                viewModel.Aero_Transfer = record.Aero_Transfer ?? viewModel.Aero_Transfer;
                viewModel.Aero_TransferRate = record.Aero_TransferRate ?? "";
                viewModel.Aero_Meter = record.Aero_Meter ?? viewModel.Aero_Meter;
                viewModel.Aero_SedSludge = record.Aero_SedSludge ?? viewModel.Aero_SedSludge;
                viewModel.Aero_ScumReturn = record.Aero_ScumReturn ?? viewModel.Aero_ScumReturn;

                viewModel.Sed_Appearance = record.Sed_Appearance ?? viewModel.Sed_Appearance;
                viewModel.Sed_Odor = record.Sed_Odor ?? viewModel.Sed_Odor;
                viewModel.Sed_Clarity = record.Sed_Clarity ?? "";
                viewModel.Sed_Temp = record.Sed_Temp ?? "";
                viewModel.Sed_pH = record.Sed_pH ?? "";
                viewModel.Sed_DO = record.Sed_DO?.ToString("F1") ?? "";
                viewModel.Sed_Sludge = record.Sed_Sludge ?? viewModel.Sed_Sludge;
                viewModel.Sed_Return = record.Sed_Return ?? viewModel.Sed_Return;
                viewModel.Sed_Level = record.Sed_Level ?? viewModel.Sed_Level;
                viewModel.Sed_BwCount = record.Sed_BwCount ?? viewModel.Sed_BwCount;
                viewModel.Sed_BwMinutes = record.Sed_BwMinutes ?? viewModel.Sed_BwMinutes;
                viewModel.Ch4_Filter = record.Ch4_Filter ?? viewModel.Ch4_Filter;
                viewModel.Ch4_Transfer = record.Ch4_Transfer ?? viewModel.Ch4_Transfer;
                viewModel.Ch4_TransferRate = record.Ch4_TransferRate ?? viewModel.Ch4_TransferRate;
                viewModel.Ch4_Status = record.Ch4_Status ?? viewModel.Ch4_Status;
                viewModel.Ch4_Meter = record.Ch4_Meter ?? viewModel.Ch4_Meter;
                viewModel.Aero_Outflow = record.Aero_Outflow ?? viewModel.Aero_Outflow;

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

                viewModel.Dis_Appearance = record.Dis_Appearance ?? viewModel.Dis_Appearance;
                viewModel.Dis_Clarity = record.Dis_Clarity ?? viewModel.Dis_Clarity;
                viewModel.Dis_Temp = record.Dis_Temp ?? viewModel.Dis_Temp;
                viewModel.Dis_Cl = record.Dis_Cl?.ToString("F1") ?? viewModel.Dis_Cl;
                viewModel.Dis_Chemical = record.Dis_Chemical ?? viewModel.Dis_Chemical;
                viewModel.Dis_ChemicalAmount = record.Dis_ChemicalAmount ?? viewModel.Dis_ChemicalAmount;
                viewModel.Dis_Sludge = record.Dis_Sludge ?? viewModel.Dis_Sludge;
                viewModel.Dis_Pipe = record.Dis_Pipe ?? viewModel.Dis_Pipe;

                viewModel.Blower_Element = record.Blower_Element ?? viewModel.Blower_Element;
                viewModel.Blower_Parts = record.Blower_Parts ?? viewModel.Blower_Parts;
                if (!string.IsNullOrWhiteSpace(record.Blower_PartsName))
                {
                    viewModel.Blower_PartsName = record.Blower_PartsName;
                }
                viewModel.Blower_Oil = record.Blower_Oil ?? viewModel.Blower_Oil;
                viewModel.Recirc_Transfer = record.Recirc_Transfer ?? viewModel.Recirc_Transfer;
                viewModel.Recirc_TransferRate = record.Recirc_TransferRate ?? "";
                viewModel.Recirc_Meter = record.Recirc_Meter ?? viewModel.Recirc_Meter;
                viewModel.Pump_RawStatus = record.Pump_RawStatus ?? viewModel.Pump_RawStatus;
                viewModel.Pump_RawFloat = record.Pump_RawFloat ?? viewModel.Pump_RawFloat;
                viewModel.Pump_OutStatus = record.Pump_OutStatus ?? viewModel.Pump_OutStatus;
                viewModel.Pump_OutFloat = record.Pump_OutFloat ?? viewModel.Pump_OutFloat;
            }

            // 前回の清掃指示が、まだ回収されていないか（入力画面の確認欄用）
            await CleaningFollowUpHelper.FillViewModelAsync(context, viewModel, record, viewModel.InspectionDate);

            var effectiveModel = record != null ? record.JokasoModelMaster : jokaso.JokasoModelMaster;
            return (viewModel, jokaso, effectiveModel);
        }

        /// <summary>
        /// 点検入力フォームの保存（新規 or 既存レコードの更新）。
        /// 呼び出し先の JokasoDbContext がサーバーDBかローカルミラーDBかは問わない。
        /// サーバーでは、先に InspectionSaveGuard で確かめてから呼ぶ（端末のミラーDBでは、確かめない）。
        /// </summary>
        /// <param name="savedBy">保存した人の表示名（サーバーだけ。止めたときの知らせに使う）</param>
        public async Task UpsertAsync(JokasoDbContext context, InspectionInputViewModel model, string? savedBy = null)
        {
            static double? ToD(string? s) => double.TryParse(s, out var d) ? d : null;

            // 水温・pH・DO の入力ルール（pH・DOは小数第1位まで。65 → 6.5 など）を、保存の前にもう一度かける
            InspectionNumberRules.NormalizeModel(model);

            var date = model.InspectionDate == default ? DateTime.Now : model.InspectionDate;
            var (targetYear, targetMonth) = ResolveTarget(model);

            var record = await QueryRecords(context, model.JokasoMasterId, targetYear, targetMonth)
                .Include(r => r.JokasoModelMaster)
                .OrderByDescending(r => r.InspectionDate)
                .ThenByDescending(r => r.Id)
                .FirstOrDefaultAsync();

            bool isNew = false;
            if (record == null)
            {
                record = new InspectionRecord { JokasoMasterId = model.JokasoMasterId };
                isNew = true;
            }

            if (isNew)
            {
                var jokaso = await context.JokasoMasters.AsNoTracking().FirstOrDefaultAsync(j => j.Id == model.JokasoMasterId);
                record.JokasoModelMasterId = jokaso?.JokasoModelMasterId;
                record.Capacity = jokaso?.Capacity;
                record.ProcessingVolume = jokaso?.EffectiveProcessingVolume;
            }

            // MAUI オフライン版：現場での型式選び直し（イレギュラー対応）。Web版は送信しないため既存動作に影響しない
            if (model.SelectedJokasoModelMasterId.HasValue)
            {
                record.JokasoModelMasterId = model.SelectedJokasoModelMasterId;
                record.JokasoModelMaster = null; // 下の再取得で新しい型式のチャンバー設定を反映させる
            }

            var recordModel = record.JokasoModelMaster
                ?? (record.JokasoModelMasterId.HasValue ? await context.JokasoModelMasters.FindAsync(record.JokasoModelMasterId.Value) : null);
            bool[] enabled = recordModel?.ChamberEnabledFlags ?? JokasoModelMaster.DefaultChamberEnabled;

            record.TargetYear = targetYear;
            record.TargetMonth = targetMonth;
            record.InspectionDate = date;
            // 最初に保存した日時を残す（再編集しても変えない）。端末で保存した時刻をそのまま使い、同期が遅れても実際の時刻が残る
            record.RecordedAt ??= model.RecordedAt ?? DateTime.Now;
            record.StartedAt ??= model.StartedAt;
            record.InspectorName = string.IsNullOrWhiteSpace(model.InspectorName) ? DefaultInspector : model.InspectorName;
            record.Remarks = model.Remarks;
            record.OverallStatus = model.OverallStatus;
            // 同時保存の見張り：保存のたびに回数を増やし、どの画面から・誰が保存したかを残す
            record.SaveVersion++;
            record.LastSaveToken = model.SaveToken;
            if (!string.IsNullOrWhiteSpace(savedBy)) record.LastSavedBy = savedBy;

            if (enabled[0])
            {
                record.An1_Appearance = model.An1_Appearance;
                record.An1_Odor = model.An1_Odor;
                record.An1_Clarity = model.An1_Clarity;
                record.An1_Temp = model.An1_Temp;
                record.An1_pH = model.An1_pH;
                record.An1_DO = ToD(model.An1_DO);
                record.An1_Scum = model.An1_Scum;
                record.An1_Sludge = model.An1_Sludge;
                record.An1_Cleaning = model.An1_Cleaning;
            }

            if (enabled[1])
            {
                record.An2_Appearance = model.An2_Appearance;
                record.An2_Odor = model.An2_Odor;
                record.An2_Clarity = model.An2_Clarity;
                record.An2_Temp = model.An2_Temp;
                record.An2_pH = model.An2_pH;
                record.An2_DO = ToD(model.An2_DO);
                record.An2_Scum = model.An2_Scum;
                record.An2_Sludge = model.An2_Sludge;
                record.An2_Cleaning = model.An2_Cleaning;
            }

            if (enabled[2])
            {
                record.Aero_Appearance = model.Aero_Appearance;
                record.Aero_Odor = model.Aero_Odor;
                record.Aero_Clarity = model.Aero_Clarity;
                record.Aero_Temp = model.Aero_Temp;
                record.Aero_pH = model.Aero_pH;
                record.Aero_DO = ToD(model.Aero_DO);
                record.Aero_Filter = model.Aero_Filter;
                record.Aero_Status = model.Aero_Status;
                record.Aero_Transfer = model.Aero_Transfer;
                record.Aero_TransferRate = model.Aero_TransferRate;
                record.Aero_Meter = model.Aero_Meter;
                record.Aero_SedSludge = model.Aero_SedSludge;
                record.Aero_ScumReturn = model.Aero_ScumReturn;
            }

            if (enabled[3])
            {
                record.Sed_Appearance = model.Sed_Appearance;
                record.Sed_Odor = model.Sed_Odor;
                record.Sed_Clarity = model.Sed_Clarity;
                record.Sed_Temp = model.Sed_Temp;
                record.Sed_pH = model.Sed_pH;
                record.Sed_DO = ToD(model.Sed_DO);
                record.Sed_Sludge = model.Sed_Sludge;
                record.Sed_Return = model.Sed_Return;
                record.Sed_Level = model.Sed_Level;
                record.Sed_BwCount = model.Sed_BwCount;
                record.Sed_BwMinutes = model.Sed_BwMinutes;
                record.Ch4_Filter = model.Ch4_Filter;
                record.Ch4_Transfer = model.Ch4_Transfer;
                record.Ch4_TransferRate = model.Ch4_TransferRate;
                record.Ch4_Status = model.Ch4_Status;
                record.Ch4_Meter = model.Ch4_Meter;
                record.Aero_Outflow = model.Aero_Outflow;
            }

            if (enabled[4])
            {
                record.Ch5_Appearance = model.Ch5_Appearance;
                record.Ch5_Odor = model.Ch5_Odor;
                record.Ch5_Clarity = model.Ch5_Clarity;
                record.Ch5_Temp = model.Ch5_Temp;
                record.Ch5_pH = model.Ch5_pH;
                record.Ch5_DO = ToD(model.Ch5_DO);
                record.Ch5_Scum = model.Ch5_Scum;
                record.Ch5_Sludge = model.Ch5_Sludge;
                record.Ch5_Cleaning = model.Ch5_Cleaning;
                record.Ch5_ScumReturn = model.Ch5_ScumReturn;
            }

            if (enabled[5])
            {
                record.Ch6_Appearance = model.Ch6_Appearance;
                record.Ch6_Odor = model.Ch6_Odor;
                record.Ch6_Clarity = model.Ch6_Clarity;
                record.Ch6_Temp = model.Ch6_Temp;
                record.Ch6_pH = model.Ch6_pH;
                record.Ch6_DO = ToD(model.Ch6_DO);
                record.Ch6_Scum = model.Ch6_Scum;
                record.Ch6_Sludge = model.Ch6_Sludge;
                record.Ch6_Cleaning = model.Ch6_Cleaning;
                record.Ch6_ScumReturn = model.Ch6_ScumReturn;
            }

            record.Dis_Appearance = model.Dis_Appearance;
            record.Dis_Clarity = model.Dis_Clarity;
            record.Dis_Temp = model.Dis_Temp;
            record.Dis_Cl = ToD(model.Dis_Cl);
            record.Dis_Chemical = model.Dis_Chemical;
            record.Dis_ChemicalAmount = model.Dis_ChemicalAmount;
            record.Dis_Sludge = model.Dis_Sludge;
            record.Dis_Pipe = model.Dis_Pipe;

            record.Blower_Element = model.Blower_Element;
            record.Blower_Parts = model.Blower_Parts;
            record.Blower_PartsName = InspectionInputViewModel.ResolveBlowerPartsName(model.Blower_PartsName, model.Blower_PartsNameOther);
            record.Blower_Oil = InspectionInputViewModel.ResolveBlowerOil(record.Blower_PartsName, model.Blower_Oil);
            if (JokasoModelMaster.IsRecircEnabled(recordModel))
            {
                record.Recirc_Transfer = model.Recirc_Transfer;
                record.Recirc_TransferRate = model.Recirc_TransferRate;
                record.Recirc_Meter = model.Recirc_Meter;
            }
            if (JokasoModelMaster.IsRawPumpEnabled(recordModel))
            {
                record.Pump_RawStatus = model.Pump_RawStatus;
                record.Pump_RawFloat = model.Pump_RawFloat;
            }
            if (JokasoModelMaster.IsOutPumpEnabled(recordModel))
            {
                record.Pump_OutStatus = model.Pump_OutStatus;
                record.Pump_OutFloat = model.Pump_OutFloat;
            }

            // 前回の清掃指示への対応（回収）・指示の回数・所見の自動文
            await CleaningFollowUpHelper.ApplyAsync(context, record, model);

            if (isNew)
            {
                context.InspectionRecords.Add(record);
            }
            else
            {
                context.Entry(record).State = EntityState.Modified;
            }

            await context.SaveChangesAsync();
        }
    }
}
