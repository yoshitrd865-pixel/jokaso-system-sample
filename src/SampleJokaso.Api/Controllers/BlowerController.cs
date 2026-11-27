using System.Security.Claims;
using SampleJokaso.Api.Services;
using SampleJokaso.Core.Entities;
using SampleJokaso.Infrastructure.Data;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SampleJokaso.Infrastructure.Services;

namespace SampleJokaso.Api.Controllers
{
    /// <summary>ブロワー故障の案件の管理（診断 → 部品 → 修理 → 取付 → 請求）。点検で「ブロワ不良」が付くと、案件が自動で作られる。</summary>
    public class BlowerController : Controller
    {
        private readonly JokasoDbContext _db;
        private readonly BlowerPhotoStore _photos;
        private readonly BlowerPhotoBookService _book;

        public BlowerController(JokasoDbContext db, BlowerPhotoStore photos, BlowerPhotoBookService book)
        {
            _db = db;
            _photos = photos;
            _book = book;
        }

        /// <summary>ブロワーの画面では、職員（会長・社長・事務所・作業員）の区別はしない。誰でも、見て、押せる。元請け（Viewer）は、見るだけ（別の画面）。押した人は、記録する</summary>
        private bool IsAdmin => !User.IsInRole("Viewer");
        private bool IsViewer => User.IsInRole("Viewer");

        /// <summary>
        /// 完了（請求した）・取消した案件の写真は、管理者だけが、足す・直す・並べ替える・消す（報告に使った写真が、あとから変わらないように）。
        /// 断るときは 403 と理由を返す。アプリが圏外で撮って、完了のあとに届いた写真は、端末に残る（送り直さない）
        /// </summary>
        private async Task<IActionResult?> PhotoLockedAsync(int caseId)
        {
            if (User.IsInRole("Administrator")) return null;
            var c = await _db.BlowerCases.AsNoTracking().Where(x => x.Id == caseId)
                .Select(x => new { x.BilledDate, x.IsCancelled }).FirstOrDefaultAsync();
            if (c != null && (c.BilledDate != null || c.IsCancelled))
                return StatusCode(403, "完了・取消した案件の写真は、管理者だけが直せます。");
            return null;
        }

        private static string? Clean(string? s, params string[] allowed) =>
            string.IsNullOrWhiteSpace(s) || !allowed.Contains(s) ? null : s;

        /// <param name="all">true なら、完了・取消した案件も出す</param>
        public async Task<IActionResult> Index(bool all = false, bool everyone = false)
        {
            // 一覧は、受付順。完了しても、消さない（取消だけ、外す）
            var cases = (await LoadAsync(true, everyone)).Where(c => !c.IsCancelled).OrderBy(c => c.ReportedDate).ThenBy(c => c.Id).ToList();
            ViewBag.All = all;
            ViewBag.Everyone = everyone;
            ViewBag.OnlyMine = !IsAdmin && !everyone;     // 現場担当者は、自分の担当の案件だけを出す
            ViewBag.IsAdmin = IsAdmin;
            ViewBag.PhotoCounts = (await _db.BlowerCasePhotos.AsNoTracking()
                .GroupBy(p => p.BlowerCaseId).Select(g => new { g.Key, N = g.Count() }).ToListAsync())
                .ToDictionary(x => x.Key, x => x.N);
            ViewBag.Masters = await _db.JokasoMasters.AsNoTracking()
                .OrderBy(m => m.ManagementNo == 0 ? int.MaxValue : m.ManagementNo).ThenBy(m => m.Id)
                .Select(m => new { m.Id, Label = (m.ManagementNo > 0 ? m.ManagementNo + " " : "") + m.Area + " " + m.Address + " " + m.ClientName })
                .ToListAsync();
            return View(cases);
        }

        private async Task<List<BlowerCase>> LoadAsync(bool all, bool everyone = false)
        {
            var q = _db.BlowerCases.AsNoTracking().Include(c => c.JokasoMaster).AsQueryable();
            if (!all) q = q.Where(c => !c.IsCancelled && c.BilledDate == null);
            // 現場担当者は、自分の担当（表示名が、現場の担当者名と同じ）の案件だけ。「全員の分」を選べば、全部
            if (!IsAdmin && !IsViewer && !everyone)
            {
                var me = User.FindFirstValue(ClaimTypes.Name) ?? "";
                q = q.Where(c => c.JokasoMaster != null && c.JokasoMaster.AssignedInspector == me);
            }
            var list = await q.ToListAsync();
            return list.OrderBy(c => Array.IndexOf(BlowerCase.StageOrder, c.Stage)).ThenBy(c => c.ReportedDate).ThenBy(c => c.Id).ToList();
        }

        public class StepForm
        {
            public int Id { get; set; }
            public string Field { get; set; } = "";
            /// <summary>日付の項目は、「today」（今日）、「yyyy-MM-dd」、空（取り消し）。</summary>
            public string? Value { get; set; }
        }

        /// <summary>
        /// 案件の1つの項目だけを、その場で保存する（編集画面のボタン用。押した瞬間に、保存される）。
        /// 診断・部品・各段階の日付（「今日」で、サーバーの日本時間の今日）・メモ・機種・取消。金額と請求日は、管理者だけ。
        /// 変更後の案件の状態を返す。
        /// </summary>
        [HttpPost("/Blower/Step")]
        public async Task<IActionResult> Step(StepForm f)
        {
            var c = await _db.BlowerCases.Include(x => x.JokasoMaster).FirstOrDefaultAsync(x => x.Id == f.Id);
            if (c == null) return NotFound();
            var v = (f.Value ?? "").Trim();

            DateTime? ParseDate()
            {
                if (v == "today") return DateTime.Today;
                return DateTime.TryParse(v, out var d) ? d.Date : null;
            }

            var prevCancelled = c.IsCancelled;
            var prevAmount = c.AmountYen;
            var prevBilled = c.BilledDate;
            var me = User.FindFirstValue(ClaimTypes.Name) ?? "";
            var prevResolution = c.Resolution;
            var prevParts = c.PartsStatus;
            var prevRepaired = c.RepairedDate;
            var prevInstalled = c.InstalledDate;
            var prevApproved = c.ApprovedDate;
            var prevRequested = c.ApprovalRequestedDate;

            // 別荘案件は、元請けの許可が出るまで、部品・修理・取付・請求を進めない（お金がもらえなくなるため）
            if (c.RequiresApproval && c.ApprovedDate == null && v.Length > 0
                && (f.Field is "parts" or "repairedDate" or "installedDate" or "billedDate"))
                return BadRequest("別荘案件は、元請けの許可が出るまで、進められません。先に、「1 診断」の下で、許可をお願いしてください。");
            if (c.RequiresApproval && f.Field == "approvalRequestedDate" && v.Length > 0 && c.AmountYen == null)
                return BadRequest("別荘案件は、請求金額（円）を入れてから、許可をお願いしてください。（金額は、社長が入れます）");

            switch (f.Field)
            {
                case "resolution": c.Resolution = Clean(v, BlowerCase.Repair, BlowerCase.Replace); break;
                case "parts":
                    // 部品は、「社長に発注を依頼した（部品待ち）」だけ。届いたら、空に戻す
                    if (v == BlowerCase.Requested)
                    {
                        c.PartsStatus = BlowerCase.Requested;
                        c.OrderRequestedDate ??= DateTime.Today;
                    }
                    else
                    {
                        c.PartsStatus = null;
                        c.OrderRequestedDate = null;
                        c.OrderedDate = null;
                    }
                    break;
                case "repairedDate":
                    c.RepairedDate = ParseDate();
                    // 修理が終わったら、部品待ちの印は、自動で消す（「届いた」ボタンは、押されないため、なくした）
                    if (c.RepairedDate != null) { c.PartsStatus = null; c.OrderRequestedDate = null; }
                    break;
                case "installedDate": c.InstalledDate = ParseDate(); break;
                case "billedDate":
                    if (!IsAdmin) return Forbid();
                    c.BilledDate = ParseDate();
                    break;
                case "amount":
                    if (!IsAdmin) return Forbid();
                    c.AmountYen = int.TryParse(v.Replace(",", ""), out var yen) && yen >= 0 ? yen : null;
                    break;
                case "approvalRequestedDate":
                    c.ApprovalRequestedDate = ParseDate();
                    if (c.ApprovalRequestedDate == null) { c.ApprovedDate = null; c.ApprovedBy = null; }
                    break;
                case "approvedDate":
                    // 元請けから、LINEや電話で許可をもらったら、管理者が記録する
                    if (!IsAdmin) return Forbid();
                    c.ApprovedDate = ParseDate();
                    c.ApprovedBy = c.ApprovedDate == null ? null : User.FindFirstValue(ClaimTypes.Name);   // 記録した人
                    if (c.ApprovedDate != null) c.ApprovalRequestedDate ??= c.ApprovedDate;
                    break;
                case "memo": c.Memo = v.Length == 0 ? null : v; break;
                case "model": c.BlowerModel = v; break;
                case "cancelled": c.IsCancelled = v == "true"; break;
                default: return BadRequest("項目が正しくありません。");
            }
            // 押した人を、記録する
            if (f.Field == "resolution") { c.ResolutionDate = c.Resolution != null ? DateTime.Today : null; c.ResolutionBy = c.Resolution != null ? me : null; }
            if (f.Field == "repairedDate") c.RepairedBy = c.RepairedDate != null ? me : null;
            if (f.Field == "installedDate") c.InstalledBy = c.InstalledDate != null ? me : null;
            if (f.Field == "billedDate") c.BilledBy = c.BilledDate != null ? me : null;
            if (f.Field is not ("memo" or "model")) c.LastActionBy = me;
            c.UpdatedAt = DateTime.Now;

            // 変更履歴（取消・金額・請求は、あとから確かめられるように）
            var place = await _db.JokasoMasters.AsNoTracking().Where(j => j.Id == c.JokasoMasterId).Select(j => j.Address + " " + j.ClientName).FirstOrDefaultAsync();
            var target = $"ブロワー案件 {place}";
            var who = User.FindFirstValue(ClaimTypes.Name);
            if (prevCancelled != c.IsCancelled) AuditHelper.Add(_db, who, c.IsCancelled ? "ブロワー案件の取消" : "ブロワー案件の取消の解除", target);
            if (prevAmount != c.AmountYen || prevBilled != c.BilledDate)
                AuditHelper.Add(_db, who, "ブロワー案件の金額・請求", target,
                    $"金額 {(prevAmount?.ToString("N0") ?? "未入力")}円 → {(c.AmountYen?.ToString("N0") ?? "未入力")}円\n請求日 {(prevBilled?.ToString("yyyy/M/d") ?? "－")} → {(c.BilledDate?.ToString("yyyy/M/d") ?? "－")}");
            if (prevApproved != c.ApprovedDate || prevRequested != c.ApprovalRequestedDate)
                AuditHelper.Add(_db, who, "ブロワー案件の許可", target,
                    $"許可の依頼 {(prevRequested?.ToString("yyyy/M/d") ?? "－")} → {(c.ApprovalRequestedDate?.ToString("yyyy/M/d") ?? "－")}\n許可 {(prevApproved?.ToString("yyyy/M/d") ?? "－")} → {(c.ApprovedDate?.ToString("yyyy/M/d") ?? "－")}");
            // 段階を進めた・戻したことを、誰が押したか、変更履歴に残す
            string? stepNote = f.Field switch
            {
                "resolution" when prevResolution != c.Resolution => "診断：" + (c.Resolution == BlowerCase.Repair ? "修理で直す" : c.Resolution == BlowerCase.Replace ? "新品に交換" : "取り消し"),
                "parts" when prevParts != c.PartsStatus => c.PartsStatus == BlowerCase.Requested ? "部品が必要（社長に発注を依頼）" : "部品の依頼を取り消し",
                "repairedDate" when prevRepaired != c.RepairedDate => c.RepairedDate != null ? "修理が終わった" : "修理が終わったを取り消し",
                "installedDate" when prevInstalled != c.InstalledDate => c.InstalledDate != null ? "取り付けた" : "取り付けたを取り消し",
                _ => null,
            };
            if (stepNote != null) AuditHelper.Add(_db, who, "ブロワー案件の操作", target, stepNote);
            await _db.SaveChangesAsync();

            string? D(DateTime? d) => d?.ToString("yyyy-MM-dd");
            return Json(new
            {
                stage = c.Stage,
                requiresApproval = c.RequiresApproval,
                next = c.NextText(IsAdmin, c.JokasoMaster?.AssignedInspector),
                turn = c.Turn,
                waitingDays = c.WaitingSince.HasValue ? (int?)Math.Max(0, (DateTime.Today - c.WaitingSince.Value.Date).Days) : null,
                resolution = c.Resolution,
                parts = c.PartsStatus,
                partsWaiting = c.PartsWaiting,
                resolutionBy = c.ResolutionBy,
                resolutionDate = D(c.ResolutionDate),
                repairedBy = c.RepairedBy,
                installedBy = c.InstalledBy,
                billedBy = c.BilledBy,
                lastBy = c.LastActionBy,
                repaired = D(c.RepairedDate),
                installed = D(c.InstalledDate),
                billed = IsAdmin ? D(c.BilledDate) : null,
                amount = IsAdmin ? c.AmountYen : null,
                approvalRequested = D(c.ApprovalRequestedDate),
                approved = D(c.ApprovedDate),
                approvedBy = c.ApprovedBy,
                memo = c.Memo,
                model = c.BlowerModel,
                cancelled = c.IsCancelled,
            });
        }

        /// <summary>点検以外で見つかった故障を、手で案件に追加する</summary>
        [HttpPost]
        public async Task<IActionResult> Create(int jokasoId, string? blowerModel)
        {
            var master = await _db.JokasoMasters.AsNoTracking().FirstOrDefaultAsync(j => j.Id == jokasoId);
            if (master == null) { TempData["Error"] = "現場が見つかりません。"; return RedirectToAction(nameof(Index)); }
            _db.BlowerCases.Add(new BlowerCase
            {
                JokasoMasterId = jokasoId,
                ReportedDate = DateTime.Today,
                BlowerModel = string.IsNullOrWhiteSpace(blowerModel) ? (master.CurrentBlowerModel ?? "") : blowerModel.Trim(),
            });
            await _db.SaveChangesAsync();
            TempData["Message"] = "案件を追加しました。";
            return RedirectToAction(nameof(Index));
        }

        /// <summary>故障リスト（紙の「ブロワー故障リスト」の電子版）。Excel または PDF</summary>
        [HttpGet("/Blower/Export")]
        public async Task<IActionResult> Export(string? format, bool all = false)
        {
            var cases = await LoadAsync(all);
            var name = $"ブロワー故障リスト_{DateTime.Now:yyyyMMdd}";
            if (string.Equals(format, "pdf", StringComparison.OrdinalIgnoreCase))
                return File(BlowerListExportService.BuildPdf(cases), "application/pdf", name + ".pdf");
            return File(BlowerListExportService.BuildExcel(cases, includeAmount: IsAdmin || IsViewer),
                "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", name + ".xlsx");
        }

        // ------------------------------------------------------------------ 写真
        public record PhotoDto(int Id, string Group, string Caption, string Url);

        private static PhotoDto ToDto(BlowerCasePhoto p) => new(p.Id, p.Group, p.Caption, $"/Blower/Photos/File/{p.Id}");

        /// <summary>案件の写真の一覧（編集ダイアログ用）</summary>
        [HttpGet("/Blower/Photos/{caseId:int}")]
        public async Task<IActionResult> Photos(int caseId)
        {
            var list = await _db.BlowerCasePhotos.AsNoTracking().Where(p => p.BlowerCaseId == caseId)
                .OrderBy(p => p.Group).ThenBy(p => p.SortOrder).ThenBy(p => p.Id).ToListAsync();
            return Json(list.Select(ToDto));
        }

        /// <summary>写真を1枚追加する（スマホ側で小さくした JPEG）</summary>
        [HttpPost("/Blower/Photos/Add")]
        [RequestSizeLimit(8 * 1024 * 1024)]
        public async Task<IActionResult> AddPhoto(int caseId, string group, string? caption, int width, int height, IFormFile file)
        {
            if (!await _db.BlowerCases.AnyAsync(c => c.Id == caseId)) return NotFound();
            if (await PhotoLockedAsync(caseId) is { } locked) return locked;
            if (group != BlowerCasePhoto.RepairGroup && group != BlowerCasePhoto.InstallGroup) return BadRequest("種類が正しくありません。");
            if (!IsAdmin && group != BlowerCasePhoto.InstallGroup) return Forbid();   // 作業員は、取付の写真だけ
            if (file == null || file.Length == 0 || file.Length > 6 * 1024 * 1024) return BadRequest("写真の大きさが正しくありません。");

            using var ms = new MemoryStream();
            await file.CopyToAsync(ms);
            var bytes = ms.ToArray();
            if (!BlowerPhotoStore.LooksLikeJpeg(bytes)) return BadRequest("写真（JPEG）ではありません。");

            var name = await _photos.SaveAsync(caseId, bytes);
            var maxOrder = await _db.BlowerCasePhotos.Where(p => p.BlowerCaseId == caseId && p.Group == group)
                .Select(p => (int?)p.SortOrder).MaxAsync() ?? -1;
            var photo = new BlowerCasePhoto
            {
                BlowerCaseId = caseId,
                Group = group,
                SortOrder = maxOrder + 1,
                Caption = (caption ?? "").Trim(),
                FileName = name,
                Width = Math.Clamp(width, 0, 10000),
                Height = Math.Clamp(height, 0, 10000),
                UploadedBy = User.FindFirstValue(ClaimTypes.Name),
            };
            _db.BlowerCasePhotos.Add(photo);
            await _db.SaveChangesAsync();
            return Json(ToDto(photo));
        }

        [HttpPost("/Blower/Photos/Caption")]
        public async Task<IActionResult> SetCaption(int id, string? caption)
        {
            var p = await _db.BlowerCasePhotos.FirstOrDefaultAsync(x => x.Id == id);
            if (p == null) return NotFound();
            if (await PhotoLockedAsync(p.BlowerCaseId) is { } locked) return locked;
            p.Caption = (caption ?? "").Trim();
            await _db.SaveChangesAsync();
            return Ok();
        }

        /// <summary>写真の並びを、1つ前（dir=-1）・1つ後ろ（dir=1）に動かす</summary>
        [HttpPost("/Blower/Photos/Move")]
        public async Task<IActionResult> Move(int id, int dir)
        {
            var p = await _db.BlowerCasePhotos.FirstOrDefaultAsync(x => x.Id == id);
            if (p == null) return NotFound();
            if (await PhotoLockedAsync(p.BlowerCaseId) is { } locked) return locked;
            var list = await _db.BlowerCasePhotos.Where(x => x.BlowerCaseId == p.BlowerCaseId && x.Group == p.Group)
                .OrderBy(x => x.SortOrder).ThenBy(x => x.Id).ToListAsync();
            int i = list.FindIndex(x => x.Id == id), j = i + (dir < 0 ? -1 : 1);
            if (i >= 0 && j >= 0 && j < list.Count) (list[i], list[j]) = (list[j], list[i]);
            for (int k = 0; k < list.Count; k++) list[k].SortOrder = k;
            await _db.SaveChangesAsync();
            return Ok();
        }

        [HttpPost("/Blower/Photos/Delete")]
        public async Task<IActionResult> DeletePhoto(int id)
        {
            var p = await _db.BlowerCasePhotos.FirstOrDefaultAsync(x => x.Id == id);
            if (p == null) return NotFound();
            if (await PhotoLockedAsync(p.BlowerCaseId) is { } locked) return locked;
            // 写真を消したことは、変更履歴に残す（誰が・どの案件の・どの写真を）
            var place = await _db.BlowerCases.AsNoTracking().Where(c => c.Id == p.BlowerCaseId)
                .Select(c => c.JokasoMaster != null ? c.JokasoMaster.Address + " " + c.JokasoMaster.ClientName : "").FirstOrDefaultAsync();
            SampleJokaso.Infrastructure.Services.AuditHelper.Add(_db, User.FindFirstValue(ClaimTypes.Name), "写真の削除",
                $"{place}／ブロワー故障の案件", $"{(p.Group == BlowerCasePhoto.RepairGroup ? "修理" : "取付")}の写真「{p.Caption}」（{p.UploadedBy} が追加）");
            _photos.Delete(p);
            _db.BlowerCasePhotos.Remove(p);
            await _db.SaveChangesAsync();
            return Ok();
        }

        [HttpGet("/Blower/Photos/File/{id:int}")]
        public async Task<IActionResult> PhotoFile(int id)
        {
            var p = await _db.BlowerCasePhotos.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id);
            if (p == null) return NotFound();
            var path = _photos.PathOf(p);
            if (!System.IO.File.Exists(path)) return NotFound();
            Response.Headers.CacheControl = "private, max-age=86400";
            return PhysicalFile(path, "image/jpeg");
        }

        /// <summary>写真帳（工事写真）。ids はカンマ区切りの案件Id。Excel（1案件1シート）または PDF</summary>
        [HttpGet("/Blower/PhotoBook")]
        public async Task<IActionResult> PhotoBook(string ids, string? format)
        {
            var idList = (ids ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Select(s => int.TryParse(s, out var n) ? n : 0).Where(n => n > 0).Distinct().ToList();
            if (idList.Count == 0) return BadRequest("案件が指定されていません。");

            var cases = await _db.BlowerCases.AsNoTracking().Include(c => c.JokasoMaster)
                .Where(c => idList.Contains(c.Id)).OrderBy(c => c.ReportedDate).ThenBy(c => c.Id).ToListAsync();
            var photos = await _db.BlowerCasePhotos.AsNoTracking().Where(p => idList.Contains(p.BlowerCaseId)).ToListAsync();
            var items = cases.Select(c => (c, photos.Where(p => p.BlowerCaseId == c.Id).ToList())).ToList();

            var first = cases.FirstOrDefault();
            var name = cases.Count == 1 && first?.JokasoMaster != null
                ? $"工事写真_{first.JokasoMaster.ClientName}_{DateTime.Now:yyyyMMdd}"
                : $"工事写真_{DateTime.Now:yyyyMMdd}";
            if (string.Equals(format, "pdf", StringComparison.OrdinalIgnoreCase))
                return File(_book.BuildPdf(items), "application/pdf", name + ".pdf");
            return File(_book.BuildExcel(items),
                "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", name + ".xlsx");
        }
    }
}
