using SampleJokaso.Core.Entities;
using SampleJokaso.Infrastructure.Data;
using SampleJokaso.Infrastructure.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using System.Security.Claims;

namespace SampleJokaso.Api.Controllers
{
    /// <summary>
    /// ブロワー型番の選択肢（ブロワー不良のときに、所見メモの「型番：」に入れる）の編集（管理者のみ）。
    /// 追加・名前の直し・並べ替え・非表示（消さずに隠す）。アプリには、同期で配られる。
    /// </summary>
    [Authorize(Roles = "Administrator")]
    public class BlowerModelsController : Controller
    {
        private readonly JokasoDbContext _db;

        public BlowerModelsController(JokasoDbContext db)
        {
            _db = db;
        }

        private string? CurrentUserName => User.FindFirstValue(ClaimTypes.Name);

        public async Task<IActionResult> Index()
        {
            ViewBag.Items = await _db.BlowerModelOptions.AsNoTracking().OrderBy(b => b.SortOrder).ThenBy(b => b.Id).ToListAsync();
            return View();
        }

        [HttpPost, ValidateAntiForgeryToken]
        public async Task<IActionResult> Add(string name)
        {
            name = (name ?? "").Trim();
            if (name.Length == 0 || name.Length > 64) return Fail("型番を入力してください（64文字まで）。");
            if (name.Contains('\n') || name.Contains('【')) return Fail("型番に、改行や「【」は使えません。");
            if (await _db.BlowerModelOptions.AnyAsync(b => b.Name == name)) return Fail("同じ型番が、すでにあります。");
            var next = (await _db.BlowerModelOptions.MaxAsync(b => (int?)b.SortOrder) ?? 0) + 1;
            _db.BlowerModelOptions.Add(new BlowerModelOption { Name = name, SortOrder = next });
            AuditHelper.Add(_db, CurrentUserName, "ブロワー型番の追加", name);
            await _db.SaveChangesAsync();
            TempData["Message"] = $"「{name}」を追加しました。";
            return RedirectToAction(nameof(Index));
        }

        [HttpPost, ValidateAntiForgeryToken]
        public async Task<IActionResult> Rename(int id, string name)
        {
            name = (name ?? "").Trim();
            if (name.Length == 0 || name.Length > 64) return Fail("型番を入力してください（64文字まで）。");
            if (name.Contains('\n') || name.Contains('【')) return Fail("型番に、改行や「【」は使えません。");
            var item = await _db.BlowerModelOptions.FindAsync(id);
            if (item == null) return Fail("型番が見つかりません。");
            if (item.Name == name) return Fail("名前が、変わっていません。");
            if (await _db.BlowerModelOptions.AnyAsync(b => b.Id != id && b.Name == name)) return Fail("同じ型番が、すでにあります。");
            var old = item.Name;
            item.Name = name;
            AuditHelper.Add(_db, CurrentUserName, "ブロワー型番の変更", $"{old} → {name}");
            await _db.SaveChangesAsync();
            TempData["Message"] = $"「{old}」を「{name}」に直しました（過去の所見メモは、そのままです）。";
            return RedirectToAction(nameof(Index));
        }

        /// <summary>表示・非表示（消さずに、選択肢から外す／戻す）</summary>
        [HttpPost, ValidateAntiForgeryToken]
        public async Task<IActionResult> SetActive(int id, bool active)
        {
            var item = await _db.BlowerModelOptions.FindAsync(id);
            if (item == null) return Fail("型番が見つかりません。");
            item.IsActive = active;
            AuditHelper.Add(_db, CurrentUserName, active ? "ブロワー型番を表示" : "ブロワー型番を非表示", item.Name);
            await _db.SaveChangesAsync();
            TempData["Message"] = $"「{item.Name}」を、{(active ? "選択肢に戻しました" : "選択肢から外しました")}。";
            return RedirectToAction(nameof(Index));
        }

        /// <summary>1つ上／下へ（入れ替え）</summary>
        [HttpPost, ValidateAntiForgeryToken]
        public async Task<IActionResult> Move(int id, int direction)
        {
            var list = await _db.BlowerModelOptions.OrderBy(b => b.SortOrder).ThenBy(b => b.Id).ToListAsync();
            var i = list.FindIndex(b => b.Id == id);
            var j = i + (direction < 0 ? -1 : 1);
            if (i < 0 || j < 0 || j >= list.Count) return RedirectToAction(nameof(Index));
            (list[i], list[j]) = (list[j], list[i]);
            for (int k = 0; k < list.Count; k++) list[k].SortOrder = k + 1;
            await _db.SaveChangesAsync();
            return RedirectToAction(nameof(Index));
        }

        private IActionResult Fail(string message)
        {
            TempData["Error"] = message;
            return RedirectToAction(nameof(Index));
        }
    }
}
