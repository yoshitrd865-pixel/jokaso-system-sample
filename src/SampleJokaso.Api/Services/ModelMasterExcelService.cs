using System.Globalization;
using System.Text;
using ClosedXML.Excel;
using SampleJokaso.Api.Controllers;
using SampleJokaso.Core.Entities;
using Microsoft.EntityFrameworkCore;
using SampleJokaso.Infrastructure.Data;

namespace SampleJokaso.Api.Services
{
    /// <summary>
    /// 型式マスターの、Excelでの書き出し（バックアップ・見本）と、取り込み（プレビュー付き）。
    /// 1行が1つの型式。取り込みは、画面の「保存」と同じ処理（JokasoModelController.Save）を使うので、
    /// 重複の禁止・入力の検証・「報告書ができた型式は、旧版を残して更新」の決まりが、そのまま守られる。
    /// </summary>
    public class ModelMasterExcelService
    {
        public static readonly string[] Headers =
        {
            "メーカー", "型式", "処理方式", "その他のベース",
            "槽1の名前", "槽2の名前", "槽3の名前", "槽4の名前", "槽5の名前", "槽6の名前",
            "槽1を使う", "槽2を使う", "槽3を使う", "槽4を使う", "槽5を使う", "槽6を使う",
            "BOD", "循環移送量を使う", "原水ポンプを使う", "放流ポンプを使う",
            "槽3の項目", "槽4の項目", "槽5の項目", "槽6の項目"
        };

        private readonly JokasoDbContext _db;

        public ModelMasterExcelService(JokasoDbContext db) { _db = db; }

        private IQueryable<JokasoModelMaster> Active => _db.JokasoModelMasters.Where(m => !m.IsDeleted && m.SupersededById == null);

        // ------------------------------------------------------------ 書き出し
        public async Task<byte[]> ExportAsync()
        {
            var models = await Active.AsNoTracking().OrderBy(m => m.Maker).ThenBy(m => m.ModelName).ToListAsync();
            return BuildWorkbook(models.Select(ToCells));
        }

        public static byte[] BuildTemplate() => BuildWorkbook(Array.Empty<string[]>());

        private static string[] ToCells(JokasoModelMaster m)
        {
            string Mark(bool b) => b ? "○" : "×";
            var other = m.TreatmentType == "その他";
            var f = m.ChamberEnabledFlags;
            return new[]
            {
                m.Maker, m.ModelName, m.TreatmentType, m.TreatmentType == "その他" ? m.OtherBasePattern ?? "" : "",
                // 槽1〜4の名前は、処理方式が「その他」のときだけ、使われる（ほかの方式では、書き出さない）
                other ? m.Chamber1Name ?? "" : "", other ? m.Chamber2Name ?? "" : "", other ? m.Chamber3Name ?? "" : "", other ? m.Chamber4Name ?? "" : "",
                m.Chamber5Name ?? "", m.Chamber6Name ?? "",
                Mark(f[0]), Mark(f[1]), Mark(f[2]), Mark(f[3]), Mark(f[4]), Mark(f[5]),
                m.BodValue ?? "", Mark(m.RecircEnabled), Mark(m.RawPumpEnabled), Mark(m.OutPumpEnabled),
                m.Chamber3Kind ?? "自動", m.Chamber4Kind ?? "自動", m.Chamber5Kind ?? "自動", m.Chamber6Kind ?? "自動"
            };
        }

        private static byte[] BuildWorkbook(IEnumerable<string[]> rows)
        {
            using var wb = new XLWorkbook();
            var ws = wb.AddWorksheet("型式マスター");
            for (int c = 0; c < Headers.Length; c++)
            {
                var cell = ws.Cell(1, c + 1);
                cell.Value = Headers[c];
                cell.Style.Font.Bold = true;
                cell.Style.Fill.BackgroundColor = XLColor.FromHtml("#E2E8F0");
            }
            int r = 2;
            foreach (var row in rows)
            {
                for (int c = 0; c < row.Length; c++) ws.Cell(r, c + 1).SetValue(row[c]);   // 全セル文字列（先頭の0などを、保つ）
                r++;
            }
            ws.SheetView.FreezeRows(1);
            ws.Columns().AdjustToContents();

            var help = wb.AddWorksheet("書き方");
            var lines = new[]
            {
                "■ 1行が、1つの型式です。必須は、「メーカー」「型式」「処理方式」の3つだけ。あとは、空欄なら、画面で新しく作るときと、同じ初期値になります。",
                "■ 処理方式：接触ばっ気／担体流動／その他　（「その他」のときは、「その他のベース」に、接触ばっ気か担体流動を書く）",
                "■ 槽1〜4の名前：処理方式が「その他」のときだけ、使います（空欄なら、ベースの既定の名前）。槽5・6の名前は、どの処理方式でも使えます（空欄なら、「第5槽」「第6槽」）。",
                "■ 「槽○を使う」「循環移送量を使う」「原水ポンプを使う」「放流ポンプを使う」：○（使う）か ×（使わない）。空欄は、初期値（槽1〜4は○、槽5・6は×、循環移送量・ポンプは○）。",
                "■ BOD：空欄なら20。",
                "■ 「槽3の項目」〜「槽6の項目」：その槽の〔各槽の点検〕の項目の種類。空欄・「自動」は、槽の名前とベースで決める。槽3：接触ばっ気／担体流動／沈殿、槽4：沈殿／高速固液分離／接触ばっ気、槽5・6：汎用／沈殿。",
                "■ 同じメーカー・型式が、すでにあれば、内容を更新します。報告書が、できている型式は、更新前の内容が、過去の報告書に、残ります。",
                "■ このファイルは、「書き出し」で出したファイルと、同じ形です。そのまま、取り込めます（バックアップの復元にも使えます）。",
                "■ 人槽は、型式に含めません（人槽は、お客さんごとに持ちます）。型式は「CXN」のように、人槽なしで書きます。"
            };
            for (int i = 0; i < lines.Length; i++) help.Cell(i + 1, 1).Value = lines[i];
            help.Column(1).Width = 140;

            using var ms = new MemoryStream();
            wb.SaveAs(ms);
            return ms.ToArray();
        }

        // ------------------------------------------------------------ 読み取り
        public class Row
        {
            public int RowNumber { get; set; }
            public string Maker { get; set; } = "";
            public string ModelName { get; set; } = "";
            public string TreatmentType { get; set; } = "";
            public string Status { get; set; } = "";           // 新規／更新／変更なし／エラー
            public List<string> Errors { get; set; } = new();
            public List<string> Changes { get; set; } = new();
            public int? ExistingId { get; set; }
            public JokasoModelSaveRequest Request { get; set; } = new();
        }

        public class PreviewResult
        {
            public List<Row> Rows { get; set; } = new();
            public string? FatalError { get; set; }
            public int NewCount => Rows.Count(r => r.Status == "新規");
            public int UpdateCount => Rows.Count(r => r.Status == "更新");
            public int SameCount => Rows.Count(r => r.Status == "変更なし");
            public int ErrorCount => Rows.Count(r => r.Status == "エラー");
        }

        private static string N(string? s) => string.IsNullOrWhiteSpace(s) ? "" : s.Normalize(NormalizationForm.FormKC).Trim();

        private static bool? ParseMark(string? raw, string label, List<string> errors)
        {
            var s = N(raw).ToLowerInvariant();
            if (s.Length == 0) return null;
            if (s is "○" or "〇" or "◯" or "o" or "1" or "true" or "はい" or "使う" or "あり" or "有" or "使用" or "yes" or "y") return true;
            if (s is "×" or "✕" or "x" or "0" or "false" or "いいえ" or "使わない" or "なし" or "無" or "不使用" or "no" or "n" or "-" or "－") return false;
            errors.Add($"「{label}」は、○か×で書いてください（「{raw}」）。");
            return null;
        }

        private static string NormalizeTreatment(string s)
        {
            s = N(s);
            if (s.Contains("接触")) return "接触ばっ気";
            if (s.Contains("担体")) return "担体流動";
            if (s.Contains("その他")) return "その他";
            return s;
        }

        public async Task<PreviewResult> PreviewAsync(Stream stream)
        {
            var result = new PreviewResult();
            XLWorkbook wb;
            try { wb = new XLWorkbook(stream); }
            catch { result.FatalError = "Excelファイルを、開けませんでした（.xlsx の形式にしてください）。"; return result; }
            using (wb)
            {
                var ws = wb.Worksheets.FirstOrDefault(w => w.Name != "書き方") ?? wb.Worksheets.First();
                int headerRow = -1;
                var cols = new Dictionary<string, int>();
                foreach (var row in ws.RowsUsed().Take(10))
                {
                    var map = new Dictionary<string, int>();
                    foreach (var c in row.CellsUsed())
                    {
                        var key = N(c.GetString()).Replace(" ", "");
                        if (Headers.Contains(key)) map[key] = c.Address.ColumnNumber;
                    }
                    if (map.ContainsKey("メーカー") && map.ContainsKey("型式")) { headerRow = row.RowNumber(); cols = map; break; }
                }
                if (headerRow < 0)
                {
                    result.FatalError = "見出しの行（メーカー・型式・処理方式…）が、見つかりません。「書き出し」か「テンプレート」のファイルを使ってください。";
                    return result;
                }

                string Cell(IXLRow r, string h) => cols.TryGetValue(h, out var c) ? r.Cell(c).GetString().Trim() : "";

                var existing = await Active.AsNoTracking().ToListAsync();
                var seen = new Dictionary<string, int>();
                foreach (var row in ws.RowsUsed().Where(r => r.RowNumber() > headerRow))
                {
                    var maker = N(Cell(row, "メーカー"));
                    var model = N(Cell(row, "型式"));
                    if (maker.Length == 0 && model.Length == 0 && Headers.All(h => Cell(row, h).Length == 0)) continue;

                    var pr = new Row { RowNumber = row.RowNumber(), Maker = maker, ModelName = model };
                    var treatment = NormalizeTreatment(Cell(row, "処理方式"));
                    pr.TreatmentType = treatment;
                    var errors = pr.Errors;

                    // --- 検証（画面の「保存」と、同じ決まり） ---
                    if (maker.Length == 0) errors.Add("メーカーが、空欄です。");
                    if (model.Length == 0) errors.Add("型式が、空欄です。");
                    if (maker.Length > 50) errors.Add("メーカーは50文字以内にしてください。");
                    if (model.Length > 50) errors.Add("型式は50文字以内にしてください。");
                    if (!JokasoModelController.TreatmentTypeOptions.Contains(treatment)) errors.Add($"処理方式は、接触ばっ気・担体流動・その他のどれかにしてください（「{Cell(row, "処理方式")}」）。");
                    string? basePattern = null;
                    if (treatment == "その他")
                    {
                        var b = N(Cell(row, "その他のベース"));
                        basePattern = b.Contains("担体") ? JokasoModelMaster.PatternCarrier : b.Contains("接触") ? JokasoModelMaster.PatternContact : b;
                        if (!JokasoModelController.OtherBasePatternOptions.Contains(basePattern))
                            errors.Add("処理方式が「その他」のときは、「その他のベース」に、接触ばっ気か担体流動を書いてください。");
                    }
                    string? Name(string h) { var v = Cell(row, h); return v.Length == 0 ? null : v; }
                    var names = new[] { Name("槽1の名前"), Name("槽2の名前"), Name("槽3の名前"), Name("槽4の名前"), Name("槽5の名前"), Name("槽6の名前") };
                    for (int i = 0; i < 6; i++) if (names[i] != null && names[i]!.Length > 30) errors.Add($"槽{i + 1}の名前は30文字以内にしてください。");
                    var enabled = new bool[6];
                    for (int i = 0; i < 6; i++)
                        enabled[i] = ParseMark(Cell(row, $"槽{i + 1}を使う"), $"槽{i + 1}を使う", errors) ?? JokasoModelMaster.DefaultChamberEnabled[i];
                    if (!enabled.Any(e => e)) errors.Add("槽を使う行を、1つ以上、○にしてください。");
                    var recirc = ParseMark(Cell(row, "循環移送量を使う"), "循環移送量を使う", errors) ?? true;
                    var rawPump = ParseMark(Cell(row, "原水ポンプを使う"), "原水ポンプを使う", errors) ?? true;
                    var outPump = ParseMark(Cell(row, "放流ポンプを使う"), "放流ポンプを使う", errors) ?? true;
                    var kinds = new string?[4];
                    for (int i = 0; i < 4; i++)
                    {
                        var rk = N(Cell(row, $"槽{i + 3}の項目"));
                        kinds[i] = ChamberKinds.Normalize(i + 3, rk);
                        if (rk.Length > 0 && rk != "自動" && kinds[i] == null)
                            errors.Add($"槽{i + 3}の項目は、{string.Join("・", ChamberKinds.AllowedFor(i + 3))}か「自動」にしてください（「{rk}」）。");
                    }
                    var bod = JokasoModelMaster.NormalizeBodValue(Cell(row, "BOD"));
                    if (bod != null && bod.Length > JokasoModelMaster.BodValueMaxLength) errors.Add($"BODは{JokasoModelMaster.BodValueMaxLength}文字以内にしてください。");

                    var key = maker + "\u0001" + model;
                    if (maker.Length > 0 && model.Length > 0)
                    {
                        if (seen.TryGetValue(key, out var first)) errors.Add($"同じメーカー・型式が、ファイルの中で、重複しています（{first}行目と同じ）。");
                        else seen[key] = pr.RowNumber;
                    }

                    var isOther = treatment == "その他";
                    pr.Request = new JokasoModelSaveRequest
                    {
                        Maker = maker, ModelName = model, TreatmentType = treatment,
                        OtherBasePattern = isOther ? basePattern : null,
                        Chamber1Name = isOther ? names[0] : null, Chamber2Name = isOther ? names[1] : null,
                        Chamber3Name = isOther ? names[2] : null, Chamber4Name = isOther ? names[3] : null,
                        Chamber5Name = names[4], Chamber6Name = names[5],
                        Chamber1Enabled = enabled[0], Chamber2Enabled = enabled[1], Chamber3Enabled = enabled[2],
                        Chamber4Enabled = enabled[3], Chamber5Enabled = enabled[4], Chamber6Enabled = enabled[5],
                        BodValue = bod, RecircEnabled = recirc, RawPumpEnabled = rawPump, OutPumpEnabled = outPump,
                        Chamber3Kind = kinds[0], Chamber4Kind = kinds[1], Chamber5Kind = kinds[2], Chamber6Kind = kinds[3]
                    };

                    if (errors.Count > 0) { pr.Status = "エラー"; result.Rows.Add(pr); continue; }

                    var ex = existing.FirstOrDefault(m => m.Maker == maker && m.ModelName == model);
                    if (ex == null) { pr.Status = "新規"; }
                    else
                    {
                        pr.ExistingId = ex.Id;
                        pr.Request.Id = ex.Id;
                        var rq = pr.Request;
                        void Diff(string label, string a, string b) { if (a != b) pr.Changes.Add($"{label}：{(a.Length == 0 ? "（空）" : a)} → {(b.Length == 0 ? "（空）" : b)}"); }
                        string Mk(bool b) => b ? "○" : "×";
                        Diff("処理方式", ex.TreatmentType, rq.TreatmentType ?? "");
                        if (rq.TreatmentType == "その他") Diff("その他のベース", ex.OtherBasePattern ?? "", rq.OtherBasePattern ?? "");
                        var exNames = new[] { ex.Chamber1Name, ex.Chamber2Name, ex.Chamber3Name, ex.Chamber4Name, ex.Chamber5Name, ex.Chamber6Name };
                        var rqNames = new[] { rq.Chamber1Name, rq.Chamber2Name, rq.Chamber3Name, rq.Chamber4Name, rq.Chamber5Name, rq.Chamber6Name };
                        var exEn = ex.ChamberEnabledFlags;
                        var rqEn = new[] { rq.Chamber1Enabled, rq.Chamber2Enabled, rq.Chamber3Enabled, rq.Chamber4Enabled, rq.Chamber5Enabled, rq.Chamber6Enabled };
                        for (int i = 0; i < 6; i++)
                        {
                            // 槽1〜4の名前は、「その他」のときだけ、使われる値なので、ほかの方式では、比べない
                            if (i >= 4 || rq.TreatmentType == "その他") Diff($"槽{i + 1}の名前", exNames[i] ?? "", rqNames[i] ?? "");
                            Diff($"槽{i + 1}を使う", Mk(exEn[i]), Mk(rqEn[i]));
                        }
                        Diff("BOD", ex.BodValue ?? "", rq.BodValue ?? "");
                        Diff("循環移送量を使う", Mk(ex.RecircEnabled), Mk(rq.RecircEnabled));
                        Diff("原水ポンプを使う", Mk(ex.RawPumpEnabled), Mk(rq.RawPumpEnabled));
                        Diff("放流ポンプを使う", Mk(ex.OutPumpEnabled), Mk(rq.OutPumpEnabled));
                        var rqKinds = new[] { rq.Chamber3Kind, rq.Chamber4Kind, rq.Chamber5Kind, rq.Chamber6Kind };
                        for (int i = 0; i < 4; i++) Diff($"槽{i + 3}の項目", ex.KindOf(i + 3) ?? "自動", rqKinds[i] ?? "自動");
                        pr.Status = pr.Changes.Count == 0 ? "変更なし" : "更新";
                    }
                    result.Rows.Add(pr);
                }
            }
            return result;
        }

        // ------------------------------------------------------------ 取り込み
        public record ExecuteResult(int Created, int Updated, int Skipped, List<string> Failures);

        /// <summary>画面の「保存」と同じ処理で、新規・更新の行だけを、取り込む。エラーのある行は、取り込まない。</summary>
        public async Task<ExecuteResult> ExecuteAsync(Stream stream)
        {
            var preview = await PreviewAsync(stream);
            int created = 0, updated = 0, skipped = 0;
            var failures = new List<string>();
            if (preview.FatalError != null) { failures.Add(preview.FatalError); return new ExecuteResult(0, 0, 0, failures); }

            foreach (var row in preview.Rows)
            {
                if (row.Status == "エラー") { skipped++; continue; }
                if (row.Status == "変更なし") { skipped++; continue; }
                // 1行ずつ、新しい画面（接続）の「保存」と、同じ処理を、使う
                var ctrl = new JokasoModelController(_db);
                var res = await ctrl.Save(row.Request);
                if (res is Microsoft.AspNetCore.Mvc.OkObjectResult)
                {
                    if (row.Status == "新規") created++; else updated++;
                }
                else
                {
                    var msg = (res as Microsoft.AspNetCore.Mvc.ObjectResult)?.Value?.ToString() ?? "保存できませんでした。";
                    failures.Add($"{row.RowNumber}行目（{row.Maker} {row.ModelName}）：{msg}");
                }
            }
            return new ExecuteResult(created, updated, skipped, failures);
        }
    }
}
