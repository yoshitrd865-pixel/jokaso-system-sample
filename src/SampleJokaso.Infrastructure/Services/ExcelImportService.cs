using System;
using System.Collections.Generic;
using System.Data;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using SampleJokaso.Core.Entities;
using SampleJokaso.Infrastructure.Data;
using ExcelDataReader;
using Microsoft.EntityFrameworkCore;

namespace SampleJokaso.Infrastructure.Services
{
    /// <summary>インポートのプレビュー 1 行分（Excel の 1 行に対応）</summary>
    public class CustomerImportRow
    {
        public const string StatusNew = "新規";
        public const string StatusUpdate = "更新";
        public const string StatusUnchanged = "変更なし";
        public const string StatusError = "エラー";

        /// <summary>Excel 上の行番号（1 始まり）</summary>
        public int RowNumber { get; set; }
        public string Status { get; set; } = StatusNew;
        public int ManagementNo { get; set; }
        public string Area { get; set; } = "";
        public string Address { get; set; } = "";
        public string ClientName { get; set; } = "";
        public string ContractLabel { get; set; } = "";
        public string Maker { get; set; } = "";
        public int? Capacity { get; set; }
        /// <summary>登録後の型式（未設定は null）</summary>
        public string? ModelDisplayName { get; set; }
        public List<string> Changes { get; set; } = new();
        public List<string> Warnings { get; set; } = new();
        public List<string> Errors { get; set; } = new();
    }

    public class CustomerImportPreview
    {
        public List<CustomerImportRow> Rows { get; set; } = new();
        /// <summary>ファイル全体のエラー（ヘッダー不足など）。ある場合はインポート不可</summary>
        public List<string> FileErrors { get; set; } = new();
        public int NewCount => Rows.Count(r => r.Status == CustomerImportRow.StatusNew);
        public int UpdateCount => Rows.Count(r => r.Status == CustomerImportRow.StatusUpdate);
        public int UnchangedCount => Rows.Count(r => r.Status == CustomerImportRow.StatusUnchanged);
        public int ErrorCount => Rows.Count(r => r.Status == CustomerImportRow.StatusError);
        public bool CanImport => FileErrors.Count == 0 && NewCount + UpdateCount > 0;
    }

    public class CustomerImportResult
    {
        public CustomerImportPreview Preview { get; set; } = new();
        public int CreatedCount { get; set; }
        public int UpdatedCount { get; set; }
        /// <summary>エラーのため取り込まなかった行数</summary>
        public int SkippedCount { get; set; }
    }

    /// <summary>
    /// Excel 顧客リストの一括インポート（テンプレート出力・プレビュー・登録/更新）。
    ///
    /// - 1 行目（または先頭 10 行以内）の見出し行から列を判定する。列の並び順は問わない。
    /// - 管理ナンバーで既存顧客と照合し、一致すれば更新、無ければ新規登録する。
    /// - 名前は必須。更新時、その他の空欄セルは既存の値を維持する。新規時の契約区分が空欄なら「村」。
    /// - 型式は「メーカ」（任意で「型式」列）から JokasoAssignmentService.FindActiveModelAsync で自動割り当てする。
    ///   型式マスターは人槽を持たないため、「人槽」列は顧客データの人槽としてそのまま保存する（型式の照合には使わない）。
    /// - エラー行は取り込まず、他の行のみ登録する。Excel に無い既存顧客は削除しない。
    /// - 型式の変更は JokasoAssignmentService 経由で行うため、作成済みの点検記録は変更前の型式のまま保持される。
    /// </summary>
    public class ExcelImportService
    {
        public const int MaxRows = 5000;

        /// <summary>テンプレートの見出し（この順で出力）</summary>
        public static readonly string[] TemplateHeaders = { "管理ナンバー", "地区名", "番地", "名前", "契約区分", "メーカ", "人槽" };

        private enum Col { ManagementNo, Area, Address, ClientName, ContractType, Maker, Capacity, ModelName }

        // 見出しの表記ゆれ（空白・記号除去、小文字化した上で照合）
        private static readonly Dictionary<Col, string[]> HeaderAliases = new()
        {
            [Col.ManagementNo] = new[] { "管理ナンバー", "管理番号", "管理no", "管理№", "no", "№" },
            [Col.Area] = new[] { "地区名", "地区" },
            [Col.Address] = new[] { "番地", "住所" },
            [Col.ClientName] = new[] { "名前", "氏名", "使用者名", "顧客名", "施主名" },
            [Col.ContractType] = new[] { "契約区分", "区分", "案件区分" },
            [Col.Maker] = new[] { "メーカ", "メーカー" },
            [Col.Capacity] = new[] { "人槽" },
            [Col.ModelName] = new[] { "型式", "型式名" },
        };

        private readonly JokasoDbContext _context;
        private readonly JokasoAssignmentService _assignmentService;

        public ExcelImportService(JokasoDbContext context, JokasoAssignmentService assignmentService)
        {
            _context = context;
            _assignmentService = assignmentService;
            // ExcelDataReader のエンコーディングプロバイダ登録（.xls 読み込み用）
            Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        }

        /// <summary>取り込み内容の確認（DB は変更しない）</summary>
        public async Task<CustomerImportPreview> PreviewAsync(Stream excelStream)
        {
            var plans = await AnalyzeAsync(excelStream, tracking: false);
            return plans.Preview;
        }

        /// <summary>エラー行以外を登録・更新する（全件を 1 トランザクションで保存）</summary>
        public async Task<CustomerImportResult> ImportAsync(Stream excelStream)
        {
            var analysis = await AnalyzeAsync(excelStream, tracking: true);
            var result = new CustomerImportResult { Preview = analysis.Preview };
            if (analysis.Preview.FileErrors.Count > 0) return result;

            await using var tx = await _context.Database.BeginTransactionAsync();

            foreach (var plan in analysis.Plans)
            {
                var status = plan.Row.Status;
                if (status == CustomerImportRow.StatusError) { result.SkippedCount++; continue; }
                if (status == CustomerImportRow.StatusUnchanged) continue;

                var master = plan.Existing ?? new JokasoMaster { AssignedInspector = JokasoCustomerService.DefaultInspector };
                master.ManagementNo = plan.Row.ManagementNo;
                master.ClientName = plan.Row.ClientName;
                master.Area = plan.Row.Area;
                master.Address = plan.Row.Address;
                master.ContractType = plan.ContractType;
                master.Maker = plan.Model?.Maker ?? plan.Row.Maker;   // 型式が決まっていれば、メーカーも、型式マスターの名前にそろえる（画面で保存するときと同じ）
                master.Capacity = plan.Row.Capacity ?? 0;

                if (plan.Existing == null) _context.JokasoMasters.Add(master);

                if (plan.ModelChanged)
                {
                    var assign = await _assignmentService.ApplyAsync(master, new JokasoAssignment
                    {
                        JokasoModelMasterId = plan.Model?.Id,
                        ClearModel = plan.Model == null
                    });
                    if (!assign.Success)
                    {
                        // 事前チェック後に型式が削除された等。全体をロールバックして理由を返す
                        analysis.Preview.FileErrors.Add($"{plan.Row.RowNumber}行目: {string.Join(" ", assign.Errors)}");
                        return new CustomerImportResult { Preview = analysis.Preview };
                    }
                }

                if (plan.Existing == null) result.CreatedCount++; else result.UpdatedCount++;
            }

            await _context.SaveChangesAsync();
            await tx.CommitAsync();
            return result;
        }

        // ---------------------------------------------------------------------------------
        // 解析
        // ---------------------------------------------------------------------------------

        private class RowPlan
        {
            public CustomerImportRow Row { get; set; } = new();
            public JokasoMaster? Existing { get; set; }
            public ContractType ContractType { get; set; }
            public JokasoModelMaster? Model { get; set; }
            public bool ModelChanged { get; set; }
        }

        private class Analysis
        {
            public CustomerImportPreview Preview { get; } = new();
            public List<RowPlan> Plans { get; } = new();
        }

        private async Task<Analysis> AnalyzeAsync(Stream excelStream, bool tracking)
        {
            var analysis = new Analysis();
            var preview = analysis.Preview;

            DataTable table;
            try
            {
                using var reader = ExcelReaderFactory.CreateReader(excelStream);
                var ds = reader.AsDataSet();
                if (ds.Tables.Count == 0) { preview.FileErrors.Add("シートが見つかりません。"); return analysis; }
                table = ds.Tables[0];
            }
            catch (Exception)
            {
                preview.FileErrors.Add("Excel ファイルを読み込めませんでした。.xlsx / .xls 形式のファイルか、パスワード保護されていないかをご確認ください。");
                return analysis;
            }

            var (headerRow, columns) = FindHeader(table);
            if (headerRow < 0)
            {
                preview.FileErrors.Add("見出し行が見つかりません。1 行目に「管理ナンバー」「名前」を含む見出しを入力してください（テンプレートDL で雛形を取得できます）。");
                return analysis;
            }
            if (table.Rows.Count - headerRow - 1 > MaxRows)
            {
                preview.FileErrors.Add($"一度に取り込めるのは {MaxRows} 行までです。ファイルを分割してください。");
                return analysis;
            }

            var query = _context.JokasoMasters.Include(j => j.JokasoModelMaster).AsQueryable();
            if (!tracking) query = query.AsNoTracking();
            var existingByNo = (await query.Where(j => j.ManagementNo > 0).ToListAsync())
                .GroupBy(j => j.ManagementNo)
                .ToDictionary(g => g.Key, g => g.OrderBy(j => j.Id).First());

            var seenNo = new Dictionary<int, int>(); // 管理ナンバー → 最初に出現した行番号

            for (int r = headerRow + 1; r < table.Rows.Count; r++)
            {
                var dataRow = table.Rows[r];
                string Cell(Col c) => columns.TryGetValue(c, out var idx) && idx < table.Columns.Count
                    ? JokasoCustomerService.NormalizeText(CellText(dataRow[idx]))
                    : "";

                if (columns.Keys.All(c => Cell(c).Length == 0)) continue; // 空行

                var row = new CustomerImportRow { RowNumber = r + 1 };
                var plan = new RowPlan { Row = row };
                analysis.Plans.Add(plan);
                preview.Rows.Add(row);

                // --- 各セルの読み取り ---
                var noText = JokasoCustomerService.ToHalfWidthDigits(Cell(Col.ManagementNo));
                if (noText.Length == 0) row.Errors.Add("管理ナンバーが空欄です。");
                else if (!int.TryParse(noText, NumberStyles.None, CultureInfo.InvariantCulture, out var no) || no < 1 || no > JokasoCustomerService.ManagementNoMax)
                    row.Errors.Add($"管理ナンバー「{noText}」は 1〜{JokasoCustomerService.ManagementNoMax} の数字で入力してください。");
                else row.ManagementNo = no;

                if (row.ManagementNo > 0)
                {
                    if (seenNo.TryGetValue(row.ManagementNo, out var firstRow))
                        row.Errors.Add($"管理ナンバー {row.ManagementNo} がファイル内で重複しています（{firstRow}行目と同じ）。");
                    else seenNo[row.ManagementNo] = row.RowNumber;
                }

                var existing = row.ManagementNo > 0 && existingByNo.TryGetValue(row.ManagementNo, out var ex) ? ex : null;
                plan.Existing = existing;

                string name = Cell(Col.ClientName), area = Cell(Col.Area), address = Cell(Col.Address), maker = Cell(Col.Maker);
                string contractText = Cell(Col.ContractType), capacityText = Cell(Col.Capacity), modelName = Cell(Col.ModelName);

                ContractType? contract = null;
                if (contractText.Length > 0)
                {
                    if (ContractTypeExtensions.TryParse(contractText, out var ct)) contract = ct;
                    else row.Errors.Add($"契約区分「{contractText}」は「村」または「別荘」で入力してください。");
                }

                int? capacity = null;
                if (capacityText.Length > 0)
                {
                    var capDigits = JokasoCustomerService.ToHalfWidthDigits(capacityText).Replace("人槽", "").Replace("人", "").Trim();
                    if (int.TryParse(capDigits, NumberStyles.None, CultureInfo.InvariantCulture, out var cap)) capacity = cap;
                    else
                    {
                        // 人槽の欄に、型式（例：CXN-7）が入っているとき：型式と人槽に、分けて取り込む（型式の欄が空のときだけ）
                        var mm = System.Text.RegularExpressions.Regex.Match(
                            JokasoCustomerService.ToHalfWidthDigits(capacityText).Trim(), @"^(.+?)\s*[-‐－ー]\s*(\d+)\s*型?$");
                        if (mm.Success && int.TryParse(mm.Groups[2].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var cap2))
                        {
                            capacity = cap2;
                            if (modelName.Length == 0)
                            {
                                modelName = JokasoCustomerService.ToHalfWidthDigits(capacityText).Trim();
                                row.Warnings.Add($"人槽の欄に型式らしい「{capacityText}」があったため、型式「{modelName}」・人槽 {cap2} として取り込みます。");
                            }
                            else row.Warnings.Add($"人槽の欄が「{capacityText}」だったため、末尾の数字から、人槽 {cap2} として取り込みます（型式は、型式の欄の「{modelName}」）。");
                        }
                        else row.Errors.Add($"人槽「{capacityText}」を数字として読み取れません。");
                    }
                }

                // --- 登録後の値（更新時は空欄セル・列なしの項目は既存値を維持） ---
                string effMaker = existing?.JokasoModelMaster?.Maker ?? existing?.Maker ?? "";
                int? effCapacity = existing?.Capacity;
                if (effCapacity == 0) effCapacity = null;

                row.ClientName = name;
                row.Area = area.Length > 0 || existing == null ? area : existing.Area;
                row.Address = address.Length > 0 || existing == null ? address : existing.Address;
                row.Maker = maker.Length > 0 || existing == null ? maker : effMaker;
                row.Capacity = capacity ?? (existing == null ? null : effCapacity);
                plan.ContractType = contract ?? existing?.ContractType ?? ContractType.VillageProject;
                row.ContractLabel = plan.ContractType.ToLabel();

                JokasoCustomerService.ValidateCommon(row.Errors, row.ClientName, row.Area, row.Address, row.Maker, row.Capacity);

                if (existing == null && contract == null && row.Errors.Count == 0)
                    row.Warnings.Add("契約区分が空欄のため「村」で登録します。");

                // --- 型式の自動割り当て ---
                if (row.Errors.Count == 0)
                    await ResolveModelAsync(plan, modelName);

                // --- 状態判定 ---
                if (row.Errors.Count > 0) row.Status = CustomerImportRow.StatusError;
                else if (existing == null) row.Status = CustomerImportRow.StatusNew;
                else
                {
                    CollectChanges(plan, effMaker, effCapacity);
                    row.Status = row.Changes.Count > 0 ? CustomerImportRow.StatusUpdate : CustomerImportRow.StatusUnchanged;
                }
            }

            if (preview.Rows.Count == 0) preview.FileErrors.Add("取り込むデータ行がありません（見出し行の下に顧客データを入力してください）。");
            return analysis;
        }

        private async Task ResolveModelAsync(RowPlan plan, string modelName)
        {
            var row = plan.Row;
            var current = plan.Existing?.JokasoModelMaster;

            // 既に割り当て済みの型式がメーカ（・型式）と一致していればそのまま（画面で選んだ型式を尊重）
            if (current != null && current.IsActive && JokasoAssignmentService.SameMaker(current.Maker, row.Maker)
                && (modelName.Length == 0 || current.ModelName == modelName
                    || current.ModelName == JokasoModelMaster.StripCapacitySuffix(modelName, row.Capacity)))
            {
                plan.Model = current;
            }
            else if (row.Maker.Length > 0)
            {
                plan.Model = await _assignmentService.FindActiveModelAsync(row.Maker, modelName, row.Capacity);
                if (plan.Model != null && plan.Model.Maker != row.Maker)
                    row.Warnings.Add($"メーカー「{row.Maker}」を、型式マスターの「{plan.Model.Maker}」として扱います。");
                if (plan.Model == null)
                    row.Warnings.Add(await _assignmentService.ExplainNoModelAsync(row.Maker, modelName));
            }
            else
            {
                row.Warnings.Add("メーカが空欄のため、型式は未設定になります。");
            }

            plan.ModelChanged = plan.Model?.Id != plan.Existing?.JokasoModelMasterId;
            if (plan.ModelChanged && current != null && plan.Model == null)
                row.Warnings.Add($"現在の型式「{current.DisplayName}」の割り当てを解除します（作成済みの点検記録は変更されません）。");
            if (plan.Model != null)
            {
                row.ModelDisplayName = plan.Model.ShortName;
                row.Maker = plan.Model.Maker;
            }
        }

        private static void CollectChanges(RowPlan plan, string effMaker, int? effCapacity)
        {
            var row = plan.Row;
            var m = plan.Existing!;
            void Diff(string label, string before, string after)
            {
                if (before != after) row.Changes.Add($"{label}: {(before.Length == 0 ? "（空欄）" : before)} → {(after.Length == 0 ? "（空欄）" : after)}");
            }

            Diff("名前", m.ClientName, row.ClientName);
            Diff("地区名", m.Area, row.Area);
            Diff("番地", m.Address, row.Address);
            Diff("契約区分", m.ContractType.ToLabel(), row.ContractLabel);
            Diff("メーカ", effMaker, row.Maker);
            Diff("人槽", effCapacity?.ToString() ?? "", row.Capacity?.ToString() ?? "");
            if (plan.ModelChanged)
                Diff("型式", m.JokasoModelMaster?.ShortName ?? "（未設定）", plan.Model?.ShortName ?? "（未設定）");
        }

        private static (int headerRow, Dictionary<Col, int> columns) FindHeader(DataTable table)
        {
            int scan = Math.Min(10, table.Rows.Count);
            for (int r = 0; r < scan; r++)
            {
                var columns = new Dictionary<Col, int>();
                for (int c = 0; c < table.Columns.Count; c++)
                {
                    var key = NormalizeHeader(CellText(table.Rows[r][c]));
                    if (key.Length == 0) continue;
                    foreach (var (col, aliases) in HeaderAliases)
                    {
                        if (!columns.ContainsKey(col) && aliases.Contains(key)) { columns[col] = c; break; }
                    }
                }
                if (columns.ContainsKey(Col.ManagementNo) && columns.ContainsKey(Col.ClientName)) return (r, columns);
            }
            return (-1, new Dictionary<Col, int>());
        }

        private static string NormalizeHeader(string s) =>
            Regex.Replace(JokasoCustomerService.ToHalfWidthDigits(s ?? ""), @"[\s　\.．:：\*＊※（）()]", "").ToLowerInvariant()
                .Replace("ｎｏ", "no");

        private static string CellText(object? value) => value switch
        {
            null or DBNull => "",
            double d when Math.Abs(d % 1) < double.Epsilon && Math.Abs(d) < 1e15 => ((long)d).ToString(CultureInfo.InvariantCulture),
            double d => d.ToString(CultureInfo.InvariantCulture),
            DateTime dt => dt.ToString("yyyy/MM/dd", CultureInfo.InvariantCulture),
            _ => value.ToString() ?? ""
        };

        // ---------------------------------------------------------------------------------
        // テンプレート（.xlsx）出力：外部ライブラリを使わず最小構成の OpenXML を ZIP で生成する
        // ---------------------------------------------------------------------------------

        /// <summary>見出しのみの空テンプレート（契約区分列は「村／別荘」のプルダウン付き）</summary>
        public static byte[] BuildTemplate() => BuildWorkbook(TemplateHeaders, Array.Empty<string[]>());

        /// <summary>見出し＋データ行の .xlsx を生成する（全セル文字列）</summary>
        public static byte[] BuildWorkbook(IReadOnlyList<string> headers, IEnumerable<IReadOnlyList<string>> rows)
        {
            static string ColName(int i) { var s = ""; for (i++; i > 0; i = (i - 1) / 26) s = (char)('A' + (i - 1) % 26) + s; return s; }
            static string Esc(string s) => SecurityElement.Escape(s) ?? "";

            var sheet = new StringBuilder();
            sheet.Append("<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>");
            sheet.Append("<worksheet xmlns=\"http://schemas.openxmlformats.org/spreadsheetml/2006/main\">");
            sheet.Append("<sheetViews><sheetView workbookViewId=\"0\"><pane ySplit=\"1\" topLeftCell=\"A2\" activePane=\"bottomLeft\" state=\"frozen\"/></sheetView></sheetViews>");
            sheet.Append("<cols>");
            for (int c = 0; c < headers.Count; c++)
            {
                double width = headers[c] switch { "番地" => 24, "名前" => 18, "管理ナンバー" => 14, "メーカ" => 16, _ => 12 };
                sheet.Append($"<col min=\"{c + 1}\" max=\"{c + 1}\" width=\"{width}\" customWidth=\"1\"/>");
            }
            sheet.Append("</cols><sheetData>");

            void AppendRow(int rowNo, IReadOnlyList<string> values, int style)
            {
                sheet.Append($"<row r=\"{rowNo}\">");
                for (int c = 0; c < values.Count; c++)
                    sheet.Append($"<c r=\"{ColName(c)}{rowNo}\" t=\"inlineStr\" s=\"{style}\"><is><t>{Esc(values[c] ?? "")}</t></is></c>");
                sheet.Append("</row>");
            }

            AppendRow(1, headers, 1);
            int n = 2;
            foreach (var row in rows) AppendRow(n++, row, 0);
            sheet.Append("</sheetData>");

            int contractCol = headers.ToList().IndexOf("契約区分");
            if (contractCol >= 0)
            {
                var col = ColName(contractCol);
                sheet.Append($"<dataValidations count=\"1\"><dataValidation type=\"list\" allowBlank=\"1\" showErrorMessage=\"1\" errorTitle=\"契約区分\" error=\"「村」または「別荘」を選択してください。\" sqref=\"{col}2:{col}{MaxRows + 1}\"><formula1>\"{ContractTypeExtensions.VillageLabel},{ContractTypeExtensions.VillaLabel}\"</formula1></dataValidation></dataValidations>");
            }
            sheet.Append("</worksheet>");

            var files = new Dictionary<string, string>
            {
                ["[Content_Types].xml"] =
                    "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>" +
                    "<Types xmlns=\"http://schemas.openxmlformats.org/package/2006/content-types\">" +
                    "<Default Extension=\"rels\" ContentType=\"application/vnd.openxmlformats-package.relationships+xml\"/>" +
                    "<Default Extension=\"xml\" ContentType=\"application/xml\"/>" +
                    "<Override PartName=\"/xl/workbook.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml\"/>" +
                    "<Override PartName=\"/xl/worksheets/sheet1.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml\"/>" +
                    "<Override PartName=\"/xl/styles.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.spreadsheetml.styles+xml\"/>" +
                    "</Types>",
                ["_rels/.rels"] =
                    "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>" +
                    "<Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\">" +
                    "<Relationship Id=\"rId1\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument\" Target=\"xl/workbook.xml\"/>" +
                    "</Relationships>",
                ["xl/workbook.xml"] =
                    "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>" +
                    "<workbook xmlns=\"http://schemas.openxmlformats.org/spreadsheetml/2006/main\" xmlns:r=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships\">" +
                    "<sheets><sheet name=\"顧客リスト\" sheetId=\"1\" r:id=\"rId1\"/></sheets></workbook>",
                ["xl/_rels/workbook.xml.rels"] =
                    "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>" +
                    "<Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\">" +
                    "<Relationship Id=\"rId1\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/worksheet\" Target=\"worksheets/sheet1.xml\"/>" +
                    "<Relationship Id=\"rId2\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/styles\" Target=\"styles.xml\"/>" +
                    "</Relationships>",
                ["xl/styles.xml"] =
                    "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>" +
                    "<styleSheet xmlns=\"http://schemas.openxmlformats.org/spreadsheetml/2006/main\">" +
                    "<fonts count=\"2\"><font><sz val=\"11\"/><name val=\"Yu Gothic\"/></font><font><b/><sz val=\"11\"/><name val=\"Yu Gothic\"/></font></fonts>" +
                    "<fills count=\"3\"><fill><patternFill patternType=\"none\"/></fill><fill><patternFill patternType=\"gray125\"/></fill>" +
                    "<fill><patternFill patternType=\"solid\"><fgColor rgb=\"FFDBEAFE\"/><bgColor indexed=\"64\"/></patternFill></fill></fills>" +
                    "<borders count=\"2\"><border><left/><right/><top/><bottom/><diagonal/></border>" +
                    "<border><left style=\"thin\"/><right style=\"thin\"/><top style=\"thin\"/><bottom style=\"thin\"/><diagonal/></border></borders>" +
                    "<cellStyleXfs count=\"1\"><xf numFmtId=\"0\" fontId=\"0\" fillId=\"0\" borderId=\"0\"/></cellStyleXfs>" +
                    "<cellXfs count=\"2\"><xf numFmtId=\"49\" fontId=\"0\" fillId=\"0\" borderId=\"0\" xfId=\"0\" applyNumberFormat=\"1\"/>" +
                    "<xf numFmtId=\"49\" fontId=\"1\" fillId=\"2\" borderId=\"1\" xfId=\"0\" applyFont=\"1\" applyFill=\"1\" applyBorder=\"1\" applyNumberFormat=\"1\"/></cellXfs>" +
                    "<cellStyles count=\"1\"><cellStyle name=\"Normal\" xfId=\"0\" builtinId=\"0\"/></cellStyles>" +
                    "</styleSheet>",
                ["xl/worksheets/sheet1.xml"] = sheet.ToString()
            };

            using var ms = new MemoryStream();
            using (var zip = new ZipArchive(ms, ZipArchiveMode.Create, true))
            {
                foreach (var (path, xml) in files)
                {
                    var entry = zip.CreateEntry(path, CompressionLevel.Optimal);
                    using var w = new StreamWriter(entry.Open(), new UTF8Encoding(false));
                    w.Write(xml);
                }
            }
            return ms.ToArray();
        }
    }
}
