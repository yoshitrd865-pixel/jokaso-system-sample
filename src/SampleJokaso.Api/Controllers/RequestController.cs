using System.Security.Claims;
using SampleJokaso.Api.Services;
using SampleJokaso.Core.Entities;
using SampleJokaso.Infrastructure.Data;
using SampleJokaso.Infrastructure.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace SampleJokaso.Api.Controllers
{
    /// <summary>
    /// 元請けからの依頼（新規の申し込み・修理の依頼）。
    /// 元請け（Viewer）：依頼を出す・自分たちの依頼を見る・受付待ちのうちは取り下げる。
    /// 会社（管理者・事務員・現場担当者）：依頼を見る・受け付ける・完了にする・台帳に登録する。
    /// </summary>
    public class RequestController : Controller
    {
        public const int MaxPhotos = 10;

        private readonly JokasoDbContext _db;
        private readonly RequestPhotoStore _photos;

        public RequestController(JokasoDbContext db, RequestPhotoStore photos)
        {
            _db = db;
            _photos = photos;
        }

        private bool IsViewer => User.IsInRole("Viewer");
        private string Me => User.FindFirstValue(ClaimTypes.Name) ?? "";

        public static string KindName(string kind) => kind == ClientRequest.KindRepair ? "修理の依頼" : "新規の申し込み";
        public static string StatusName(string status) => status switch
        {
            ClientRequest.StatusAccepted => "対応中",
            ClientRequest.StatusDone => "完了",
            ClientRequest.StatusCancelled => "取り消し",
            _ => "受付待ち",
        };

        public record ListItem(ClientRequest Request, int? ManagementNo, int PhotoCount);

        /// <summary>依頼の一覧。元請けには、出した依頼と「依頼を出す」ボタン。会社には、受けた依頼</summary>
        [HttpGet("/Request")]
        public async Task<IActionResult> Index(string? show)
        {
            var q = _db.ClientRequests.AsNoTracking().Include(r => r.JokasoMaster).AsQueryable();
            if (!IsViewer)
            {
                show = show is "open" or "doing" or "done" or "all" ? show : "todo";
                q = show switch
                {
                    "open" => q.Where(r => r.Status == ClientRequest.StatusOpen),
                    "doing" => q.Where(r => r.Status == ClientRequest.StatusAccepted),
                    "done" => q.Where(r => r.Status == ClientRequest.StatusDone || r.Status == ClientRequest.StatusCancelled),
                    "all" => q,
                    _ => q.Where(r => r.Status == ClientRequest.StatusOpen || r.Status == ClientRequest.StatusAccepted),
                };
            }
            var list = await q.OrderByDescending(r => r.RequestedAt).ThenByDescending(r => r.Id).Take(300).ToListAsync();
            var ids = list.Select(r => r.Id).ToList();
            var counts = await _db.ClientRequestPhotos.AsNoTracking().Where(p => ids.Contains(p.ClientRequestId))
                .GroupBy(p => p.ClientRequestId).Select(g => new { g.Key, N = g.Count() }).ToDictionaryAsync(x => x.Key, x => x.N);
            ViewBag.Show = show;
            ViewBag.IsViewer = IsViewer;
            return View(list.Select(r => new ListItem(r, r.JokasoMaster?.ManagementNo, counts.GetValueOrDefault(r.Id))).ToList());
        }

        public record CustomerOption(int Id, int ManagementNo, string Area, string Address, string ClientName);

        /// <summary>依頼を出す画面（元請けだけ）。kind=New（新規）／Repair（修理）</summary>
        [HttpGet("/Request/New")]
        public async Task<IActionResult> New(string? kind)
        {
            if (!IsViewer) return Forbid();
            kind = kind == ClientRequest.KindRepair ? ClientRequest.KindRepair : ClientRequest.KindNew;
            ViewBag.Kind = kind;
            if (kind == ClientRequest.KindRepair)
            {
                // 修理：台帳のお客さん（契約が続いている人）から選ぶ。元請けは、管理簿で同じ内容を見られる
                var year = InspectionUpsertService.ToFiscalYear(DateTime.Today);
                ViewBag.Customers = await _db.JokasoMasters.AsNoTracking()
                    .Where(m => m.LastContractYear == null || m.LastContractYear >= year)
                    .OrderBy(m => m.ManagementNo)
                    .Select(m => new CustomerOption(m.Id, m.ManagementNo, m.Area, m.Address, m.ClientName))
                    .ToListAsync();
            }
            return View();
        }

        /// <summary>依頼を受け取る（元請けだけ）。写真は、スマホ側で小さくした JPEG を、まとめて送る</summary>
        [HttpPost("/Request/Create")]
        [RequestSizeLimit(64 * 1024 * 1024)]
        [RequestFormLimits(MultipartBodyLengthLimit = 64 * 1024 * 1024)]
        public async Task<IActionResult> Create(string? kind, string? clientName, string? address, string? phone, string? modelText,
            string? note, double? latitude, double? longitude, int? jokasoMasterId, List<IFormFile>? photos)
        {
            if (!IsViewer) return Forbid();
            kind = kind == ClientRequest.KindRepair ? ClientRequest.KindRepair : ClientRequest.KindNew;
            string T(string? s, int max) { s = (s ?? "").Trim(); return s.Length > max ? s[..max] : s; }

            var r = new ClientRequest
            {
                Kind = kind,
                ClientName = T(clientName, 100),
                Address = T(address, 200),
                Phone = T(phone, 40),
                ModelText = T(modelText, 100),
                Note = T(note, 1000),
                RequestedBy = Me,
                RequestedAt = DateTime.Now,
            };
            if (latitude is double la && longitude is double lo)
            {
                // 日本の範囲だけ受ける（まちがって 0,0 などが入らないように）
                if (la < 20 || la > 46 || lo < 122 || lo > 154) return BadRequest("地図の位置が正しくありません。もう一度、地図を押してください。");
                r.Latitude = Math.Round(la, 6);
                r.Longitude = Math.Round(lo, 6);
            }

            var errors = new List<string>();
            if (kind == ClientRequest.KindNew)
            {
                if (r.ClientName.Length == 0) errors.Add("名前を入れてください。");
                if (r.Address.Length == 0) errors.Add("住所を入れてください。");
                if (r.Latitude == null) errors.Add("地図で、場所を押してください。");
            }
            else
            {
                var m = jokasoMasterId is int mid ? await _db.JokasoMasters.AsNoTracking().FirstOrDefaultAsync(x => x.Id == mid) : null;
                if (m == null) errors.Add("お客さんを選んでください。");
                else
                {
                    r.JokasoMasterId = m.Id;
                    r.ClientName = m.ClientName;
                    r.Address = (m.Area + " " + m.Address).Trim();
                }
                if (r.Note.Length == 0) errors.Add("どんな具合か、書いてください。");
            }
            var files = (photos ?? new()).Where(f => f != null && f.Length > 0).ToList();
            if (files.Count > MaxPhotos) errors.Add($"写真は、{MaxPhotos}枚までです。");
            var images = new List<byte[]>();
            foreach (var f in files)
            {
                if (f.Length > 6 * 1024 * 1024) { errors.Add("写真が大きすぎます。"); break; }
                using var ms = new MemoryStream();
                await f.CopyToAsync(ms);
                var bytes = ms.ToArray();
                if (!BlowerPhotoStore.LooksLikeJpeg(bytes)) { errors.Add("写真（JPEG）ではないファイルがあります。"); break; }
                images.Add(bytes);
            }
            if (errors.Count > 0) return BadRequest(string.Join("\n", errors));

            _db.ClientRequests.Add(r);
            await _db.SaveChangesAsync();
            foreach (var bytes in images)
            {
                var name = await _photos.SaveAsync(r.Id, bytes);
                _db.ClientRequestPhotos.Add(new ClientRequestPhoto { ClientRequestId = r.Id, FileName = name });
            }
            AuditHelper.Add(_db, Me, "元請けからの依頼", $"{r.Address} {r.ClientName}", $"{KindName(r.Kind)}（写真 {images.Count}枚）");
            await _db.SaveChangesAsync();
            return Json(new { id = r.Id });
        }

        /// <summary>依頼の中身（元請け・会社の両方）</summary>
        [HttpGet("/Request/{id:int}")]
        public async Task<IActionResult> Detail(int id)
        {
            var r = await _db.ClientRequests.AsNoTracking().Include(x => x.JokasoMaster).FirstOrDefaultAsync(x => x.Id == id);
            if (r == null) return NotFound("依頼が見つかりません。");
            ViewBag.PhotoIds = await _db.ClientRequestPhotos.AsNoTracking().Where(p => p.ClientRequestId == id).OrderBy(p => p.Id).Select(p => p.Id).ToListAsync();
            ViewBag.IsViewer = IsViewer;
            return View(r);
        }

        [HttpGet("/Request/Photo/{id:int}")]
        public async Task<IActionResult> Photo(int id)
        {
            var p = await _db.ClientRequestPhotos.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id);
            if (p == null) return NotFound();
            var path = _photos.PathOf(p);
            if (!System.IO.File.Exists(path)) return NotFound();
            Response.Headers["Cache-Control"] = "private, no-store";
            return PhysicalFile(path, "image/jpeg");
        }

        /// <summary>取り下げ（元請け。受付待ちのうちだけ）</summary>
        [HttpPost("/Request/Withdraw")]
        public async Task<IActionResult> Withdraw(int id)
        {
            if (!IsViewer) return Forbid();
            var r = await _db.ClientRequests.FirstOrDefaultAsync(x => x.Id == id);
            if (r == null) return NotFound("依頼が見つかりません。");
            if (r.Status != ClientRequest.StatusOpen) return BadRequest("受け付けたあとの依頼は、取り下げられません。会社に連絡してください。");
            r.Status = ClientRequest.StatusCancelled;
            r.HandledBy = Me;
            r.HandledAt = DateTime.Now;
            AuditHelper.Add(_db, Me, "元請けの依頼の取り下げ", $"{r.Address} {r.ClientName}", KindName(r.Kind));
            await _db.SaveChangesAsync();
            return Ok();
        }

        /// <summary>会社側：受け付ける／完了にする／取り消す／受付待ちに戻す。ひとこと（reply）は、元請けの画面に出る</summary>
        [HttpPost("/Request/SetStatus")]
        public async Task<IActionResult> SetStatus(int id, string? status, string? reply)
        {
            if (IsViewer) return Forbid();
            var allowed = new[] { ClientRequest.StatusOpen, ClientRequest.StatusAccepted, ClientRequest.StatusDone, ClientRequest.StatusCancelled };
            if (status == null || !allowed.Contains(status)) return BadRequest("状態が正しくありません。");
            var r = await _db.ClientRequests.FirstOrDefaultAsync(x => x.Id == id);
            if (r == null) return NotFound("依頼が見つかりません。");
            var before = r.Status;
            r.Status = status;
            if (reply != null)
            {
                reply = reply.Trim();
                r.Reply = reply.Length == 0 ? null : reply.Length > 1000 ? reply[..1000] : reply;
            }
            r.HandledBy = Me;
            r.HandledAt = DateTime.Now;
            AuditHelper.Add(_db, Me, "元請けの依頼", $"{r.Address} {r.ClientName}",
                before == status ? $"{KindName(r.Kind)}：ひとことを保存" : $"{KindName(r.Kind)}：{StatusName(before)}→{StatusName(status)}");
            await _db.SaveChangesAsync();
            return Ok();
        }

        /// <summary>台帳に登録するときの、入力欄の下書き（会社側）</summary>
        [HttpGet("/Request/Prefill/{id:int}")]
        public async Task<IActionResult> Prefill(int id)
        {
            if (IsViewer) return Forbid();
            var r = await _db.ClientRequests.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id);
            if (r == null) return NotFound("依頼が見つかりません。");
            return Ok(new { id = r.Id, clientName = r.ClientName, address = r.Address, modelText = r.ModelText, linked = r.JokasoMasterId != null });
        }

        /// <summary>台帳に登録したお客さんを、依頼につなぐ（新規の申し込みは、これで完了）</summary>
        [HttpPost("/Request/Link")]
        public async Task<IActionResult> Link(int id, int jokasoMasterId)
        {
            if (IsViewer) return Forbid();
            var r = await _db.ClientRequests.FirstOrDefaultAsync(x => x.Id == id);
            if (r == null) return NotFound("依頼が見つかりません。");
            var m = await _db.JokasoMasters.AsNoTracking().FirstOrDefaultAsync(x => x.Id == jokasoMasterId);
            if (m == null) return NotFound("お客さんが見つかりません。");
            r.JokasoMasterId = m.Id;
            r.Status = ClientRequest.StatusDone;
            r.HandledBy = Me;
            r.HandledAt = DateTime.Now;
            if (string.IsNullOrWhiteSpace(r.Reply)) r.Reply = $"台帳に登録しました（No.{m.ManagementNo}）。";
            AuditHelper.Add(_db, Me, "元請けの依頼", $"{r.Address} {r.ClientName}", $"台帳に登録（No.{m.ManagementNo}）");
            await _db.SaveChangesAsync();
            return Ok();
        }

        /// <summary>会社側のメニューに出す、受付待ちの件数</summary>
        public static Task<int> OpenCountAsync(JokasoDbContext db) => db.ClientRequests.CountAsync(r => r.Status == ClientRequest.StatusOpen);
    }
}
