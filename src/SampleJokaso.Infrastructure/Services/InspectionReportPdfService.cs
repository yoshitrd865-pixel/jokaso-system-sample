using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;
using SampleJokaso.Core.Entities;
using System.Collections.Generic;
using System.Linq;
using System.IO;

namespace SampleJokaso.Infrastructure.Services
{
    public partial class InspectionReportPdfService
    {
        /// <summary>
        /// 端末(MAUI/Android)のアセットからフォントストリームを返すプロバイダ。未設定なら実行ディレクトリの Fonts を使う。
        /// </summary>
        public static Func<Stream?>? FontStreamProvider { get; set; }

        private static readonly object InitLock = new();
        private static bool _initialized;

        /// <summary>他のPDF（管理簿の一覧など）でも、ライセンス設定と日本語フォントの登録を行うための入口。</summary>
        public static void EnsureReady() => EnsureQuestPdfReady();

        private static void EnsureQuestPdfReady()
        {
            lock (InitLock)
            {
                if (_initialized) return;

                try { QuestPDF.Settings.License = LicenseType.Community; }
                catch (Exception ex) { System.Diagnostics.Debug.WriteLine($"QuestPDF license setup failed: {ex}"); }

                try
                {
                    // 日本語フォント（Noto Sans JP）を埋め込んで文字化けを防ぐ。アセット優先、無ければ実行ディレクトリ
                    using var stream = FontStreamProvider?.Invoke();
                    if (stream != null)
                    {
                        QuestPDF.Drawing.FontManager.RegisterFont(stream);
                    }
                    else
                    {
                        var fontPath = Path.Combine(System.AppDomain.CurrentDomain.BaseDirectory, "Fonts", "NotoSansJP-VariableFont_wght.ttf");
                        if (File.Exists(fontPath))
                        {
                            using var fs = File.OpenRead(fontPath);
                            QuestPDF.Drawing.FontManager.RegisterFont(fs);
                        }
                    }
                }
                catch (Exception ex) { System.Diagnostics.Debug.WriteLine($"QuestPDF font registration failed: {ex}"); }

                _initialized = true;
            }
        }

        public byte[] GenerateReportPdf(InspectionRecord record, JokasoMaster master, InspectionInputViewModel? model = null)
        {
            model ??= MapRecordToViewModel(record);

            EnsureQuestPdfReady();

            // 型式マスターに登録された「その他」ベースパターン・カスタム槽名があれば優先的に反映する
            // 記録作成時点の型式（版）を優先し、型式が後から編集されても過去の報告書の内容が変わらないようにする
            // 保存済みの記録（Id > 0）は型式未記録でも現在の型式へフォールバックしない（後から型式を割り当てても過去の報告書は不変）
            var jokasoModel = record is { Id: > 0 } ? record.JokasoModelMaster : master?.JokasoModelMaster;
            var reportType = GetJokasoReportType(master, jokasoModel);
            var chamberNames = jokasoModel?.EffectiveChamberNames;
            // 型式マスターで「使用する」にした行（1〜6行目）のみ出力する。型式未設定の記録は従来の1〜4行目
            bool[] enabled = jokasoModel?.ChamberEnabledFlags ?? JokasoModelMaster.DefaultChamberEnabled;
            string chamber5Name = jokasoModel?.EffectiveChamber5Name ?? JokasoModelMaster.DefaultChamber5;
            string chamber6Name = jokasoModel?.EffectiveChamber6Name ?? JokasoModelMaster.DefaultChamber6;
            var chambers = GetChamberLabels(master, reportType, model, chamberNames, chamber5Name, chamber6Name)
                .Where((_, i) => i >= enabled.Length || enabled[i])   // 末尾の消毒槽は常に出力
                .ToList();
            string chamber1Name = chamberNames?.Chamber1 ?? JokasoModelMaster.DefaultChamber1;
            string chamber2Name = chamberNames?.Chamber2 ?? JokasoModelMaster.DefaultChamber2;
            string chamber3Name = chamberNames?.Chamber3 ?? (reportType == JokasoReportType.Mcb ? "担体流動槽" : "接触ばっ気槽");
            string chamber4Name = chamberNames?.Chamber4 ?? (reportType == JokasoReportType.Mcb ? "高速固液分離槽" : "沈殿槽");
            // 〔各槽の点検〕の槽1・2見出し（例: 沈殿分離槽1室・2室 → 沈殿分離槽）。既定名・型式未設定の記録は従来どおり「嫌気濾床槽」
            // 槽名に「処理水槽」「沈殿槽」を含む槽3〜6は〔各槽の点検〕を専用項目（沈殿汚泥・スカム返送：無・有）で出力する
            // 槽3〜6の〔各槽の点検〕の項目の種類：型式で選んだ種類 → 槽名（処理水槽・沈殿槽→沈殿、接触ばっ気→接触ばっ気）→ ベースの既定
            bool carrierBase = reportType == JokasoReportType.Mcb;
            string lay3 = ChamberKinds.Resolve(3, chamber3Name, jokasoModel?.Chamber3Kind, carrierBase);
            string lay4 = ChamberKinds.Resolve(4, chamber4Name, jokasoModel?.Chamber4Kind, carrierBase);
            string lay5 = ChamberKinds.Resolve(5, chamber5Name, jokasoModel?.Chamber5Kind, carrierBase);
            string lay6 = ChamberKinds.Resolve(6, chamber6Name, jokasoModel?.Chamber6Kind, carrierBase);
            bool sed3 = lay3 == ChamberKinds.Sediment;
            bool sed4 = lay4 == ChamberKinds.Sediment;
            bool sed5 = lay5 == ChamberKinds.Sediment;
            bool sed6 = lay6 == ChamberKinds.Sediment;
            bool aero3 = lay3 == ChamberKinds.Contact;
            bool aero4 = lay4 == ChamberKinds.Contact;
            string chamber12Header = chamberNames.HasValue
                ? JokasoModelMaster.ResolveChamber12Header(chamberNames.Value.Chamber1, chamberNames.Value.Chamber2)
                : "嫌気濾床槽";

            string inspectorName = !string.IsNullOrWhiteSpace(record?.InspectorName) ? record.InspectorName : model.InspectorName;
            string remarks = !string.IsNullOrWhiteSpace(record?.Remarks) ? record.Remarks : model.Remarks;

            string jokasoName = GetReportJokasoName(master, jokasoModel, record is { Id: > 0 } ? record : null);
            // 処理能力欄の BOD 値（型式マスターの値。未設定・型式未設定は 20）
            string bodText = JokasoModelMaster.BuildBodText(jokasoModel);
            // 循環移送量を「使用しない」型式は、レイアウトを崩さないよう行を残してハイフンで印字する
            bool recircEnabled = JokasoModelMaster.IsRecircEnabled(jokasoModel);
            // 原水・放流ポンプを「使用しない」型式も、レイアウトを崩さないよう行を残してハイフンで印字する
            bool rawPumpEnabled = JokasoModelMaster.IsRawPumpEnabled(jokasoModel);
            bool outPumpEnabled = JokasoModelMaster.IsOutPumpEnabled(jokasoModel);

            // 5行・6行（＋消毒槽）の型式でも A4 1ページに収まるよう、行数が 4 を超える場合は各行の上下余白を詰める
            bool compact = enabled.Count(e => e) > 4;
            float wp = compact ? 2.5f : 4f;     // 〔水質状況〕の行の上下余白
            float ip = compact ? 1.6f : 2.5f;   // 〔各槽の点検〕〔装置の点検〕のセルの上下余白

            var document = Document.Create(container =>
            {
                container.Page(page =>
                {
                    page.Size(PageSizes.A4);
                    page.MarginHorizontal(35);
                    page.MarginVertical(15);
                    page.PageColor(Colors.White);

                    page.DefaultTextStyle(x => x.FontSize(8.5f).FontFamily("Noto Sans JP").Bold().FontColor("#1e293b"));

                    // A4 の上下の真ん中に置く（行の少ない型式でも、上に寄らない）
                    page.Content().AlignMiddle().Column(col =>
                    {
                        col.Spacing(1);

                        // --- 1. ヘッダー (設置者用) ---
                        col.Item().Column(header =>
                        {
                            header.Item().AlignCenter().PaddingBottom(6).Text(text =>
                            {
                                text.Span("合併処理浄化槽維持管理報告書")
                                    .FontSize(14)
                                    .Bold()
                                    .Underline();
                            });
                        });

                        // --- 2. 顧客名 & 年月日 ---
                        col.Item().PaddingBottom(2).Row(row =>
                        {
                            // お客様名は報告書で一番目立つように大きく（お年寄りにも読みやすい大きさ）
                            row.ConstantItem(320).BorderBottom(0.8f).PaddingBottom(2).PaddingLeft(ClientNameLeft).PaddingRight(ClientNameRight).Text($"{master?.ClientName}  様")
                                .FontSize(ClientNameFontSize(master?.ClientName)).Bold();

                            string dateText = record != null ? record.InspectionDate.ToString("yyyy年 M月 d日") : "年    月    日";
                            row.ConstantItem(205).AlignBottom().AlignRight().PaddingBottom(2).Text(dateText).FontSize(12f).Bold();
                        });

                        // --- 3. 浄化槽基本情報 & 会社情報 ---
                        col.Item().Row(row =>
                        {
                            row.ConstantItem(320).Column(infoCol =>
                            {
                                infoCol.Item().BorderBottom(0.5f).PaddingBottom(2).Row(r =>
                                {
                                    r.AutoItem().Text("浄化槽名： ").FontSize(9f).Bold();
                                    r.RelativeItem().Text(jokasoName).FontSize(9f).Bold();
                                });

                                string treatmentText = reportType == JokasoReportType.ContactAeration
                                    ? "■ 接触ばっ気     □ 担体流動生物ろ過     □ その他 (         )"
                                    : "□ 接触ばっ気     ■ 担体流動生物ろ過     □ その他 (         )";

                                infoCol.Item().BorderBottom(0.5f).PaddingTop(2).PaddingBottom(2).Row(r =>
                                {
                                    r.AutoItem().Text("処理方式： ").FontSize(9f).Bold();
                                    r.RelativeItem().Text(treatmentText).FontSize(9f).Bold();
                                });

                                infoCol.Item().BorderBottom(0.5f).PaddingTop(2).PaddingBottom(2).Row(r =>
                                {
                                    r.AutoItem().Text("処理能力： ").FontSize(9f).Bold();
                                    r.RelativeItem().Text(bodText).FontSize(9f).Bold();
                                });
                            });

                            // 会社名のブロックは、〔水質状況〕の「pH」の列の真ん中から、表の右の罫線まで
                            // （左の 70pt ＋ 7等分の列の 4.5列ぶん）。住所の行は、この幅で 8.5pt がいっぱい
                            float coLeft = 70f + (PageSizes.A4.Width - 70f - 70f) / 7f * 4.5f;
                            row.ConstantItem(coLeft - 320f);
                            row.RelativeItem().Column(companyCol =>
                            {
                                companyCol.Item().AlignLeft().Text("サ ン プ ル 環 境 株 式 会 社").FontSize(14f).Bold();
                                companyCol.Item().PaddingTop(2).AlignLeft().Text("〒000-0000 サンプル県サンプル郡サンプル村1-2-3").FontSize(8.5f).Bold();
                                companyCol.Item().PaddingTop(1).AlignLeft().Text("TEL 000-000-0000 FAX 000-000-0000").FontSize(8.5f).Bold();
                                companyCol.Item().PaddingTop(1).AlignLeft().Text("○○県知事登録(00)第000号").FontSize(8.5f).Bold();
                            });
                        });

                        // --- 4. 〔水質状況〕テーブル ---
                        col.Item().PaddingTop(2).PaddingLeft(15).Text("〔水質状況〕").FontSize(9f).Bold();
                        col.Item().Table(table =>
                        {
                            table.ColumnsDefinition(cols =>
                            {
                                cols.ConstantColumn(40);
                                cols.ConstantColumn(30);
                                cols.RelativeColumn();
                                cols.RelativeColumn();
                                cols.RelativeColumn();
                                cols.RelativeColumn();
                                cols.RelativeColumn();
                                cols.RelativeColumn();
                                cols.RelativeColumn();
                            });

                            table.Cell().ColumnSpan(2).Border(0.6f).Background(Colors.Grey.Lighten3).AlignCenter().AlignMiddle().PaddingVertical(2).Text("槽 / 項目").Bold();
                            table.Cell().Border(0.6f).Background(Colors.Grey.Lighten3).AlignCenter().AlignMiddle().PaddingVertical(2).Text("外観").Bold();
                            table.Cell().Border(0.6f).Background(Colors.Grey.Lighten3).AlignCenter().AlignMiddle().PaddingVertical(2).Text("臭気").Bold();
                            table.Cell().Border(0.6f).Background(Colors.Grey.Lighten3).AlignCenter().AlignMiddle().PaddingVertical(2).Text("透視度").Bold();
                            table.Cell().Border(0.6f).Background(Colors.Grey.Lighten3).AlignCenter().AlignMiddle().PaddingVertical(2).Text("水温").Bold();
                            table.Cell().Border(0.6f).Background(Colors.Grey.Lighten3).AlignCenter().AlignMiddle().PaddingVertical(2).Text("pH").Bold();
                            table.Cell().Border(0.6f).Background(Colors.Grey.Lighten3).AlignCenter().AlignMiddle().PaddingVertical(2).Text("Do").Bold();
                            table.Cell().Border(0.6f).Background(Colors.Grey.Lighten3).AlignCenter().AlignMiddle().PaddingVertical(2).Text("残留塩素").Bold();

                            foreach (var chamber in chambers)
                            {
                                RenderChamberRow(table, chamber.MainName, chamber.SubName, chamber.DefaultValues, wp);
                            }
                        });

                        // --- 5. 〔各槽の点検〕 ---
                        col.Item().PaddingTop(2).PaddingLeft(15).Text("〔各槽の点検〕").FontSize(9f).Bold();
                        col.Item().Table(table =>
                        {
                            table.ColumnsDefinition(cols =>
                            {
                                cols.ConstantColumn(70);
                                cols.RelativeColumn();
                            });

                            bool isContact = reportType == JokasoReportType.ContactAeration;

                            // 槽1・槽2：両方使用する場合は従来どおり1つの見出しに第１室・第２室をまとめる。一方のみの場合はその槽だけを出力
                            if (enabled[0] && enabled[1])
                            {
                                table.Cell().Border(0.6f).Background(Colors.Grey.Lighten4).AlignCenter().AlignMiddle().Text(chamber12Header).Bold();
                                table.Cell().Border(0.6f).Table(inner =>
                                {
                                    inner.ColumnsDefinition(icols =>
                                    {
                                        icols.ConstantColumn(30);
                                        icols.RelativeColumn();
                                        icols.RelativeColumn();
                                        icols.RelativeColumn();
                                    });

                                    inner.Cell().Border(0.5f).PaddingVertical(2f).AlignCenter().AlignMiddle().Text("第１室").Bold();
                                    RenderCellWithColon(inner.Cell(), "スカム", Choice("無 ・ 少 ・ 多", model.An1_Scum), 28f, ip);
                                    RenderCellWithColon(inner.Cell(), "沈殿汚泥", Choice("無 ・ 少 ・ 多", model.An1_Sludge), 38f, ip);
                                    RenderCellWithColon(inner.Cell(), "清掃", Choice("不要 ・ 要 ・ 実施", model.An1_Cleaning), 20f, ip);

                                    inner.Cell().Border(0.5f).PaddingVertical(2f).AlignCenter().AlignMiddle().Text("第２室").Bold();
                                    RenderCellWithColon(inner.Cell(), "スカム", Choice("無 ・ 少 ・ 多", model.An2_Scum), 28f, ip);
                                    RenderCellWithColon(inner.Cell(), "沈殿汚泥", Choice("無 ・ 少 ・ 多", model.An2_Sludge), 38f, ip);
                                    RenderCellWithColon(inner.Cell(), "清掃", Choice("不要 ・ 要 ・ 実施", model.An2_Cleaning), 20f, ip);
                                });
                            }
                            else
                            {
                                if (enabled[0]) RenderGeneralChamberRow(table, chamber1Name, model.An1_Scum, model.An1_Sludge, model.An1_Cleaning, ip);
                                if (enabled[1]) RenderGeneralChamberRow(table, chamber2Name, model.An2_Scum, model.An2_Sludge, model.An2_Cleaning, ip);
                            }

                            // 槽3：接触ばっ気槽（ContactAeration）／担体流動槽（Mcb）
                            if (enabled[2])
                            {
                                if (sed3)
                                {
                                    RenderSedimentationChamberRow(table, chamber3Name, model.Aero_SedSludge, model.Aero_ScumReturn, ip);
                                }
                                else if (aero3)
                                {
                                    table.Cell().Border(0.6f).Background(Colors.Grey.Lighten4).AlignCenter().AlignMiddle().Text(chamber3Name).Bold();
                                    table.Cell().Border(0.6f).Table(inner =>
                                    {
                                        inner.ColumnsDefinition(icols =>
                                        {
                                            icols.RelativeColumn();
                                            icols.RelativeColumn();
                                        });

                                        RenderCellWithColon(inner.Cell(), "ろ 材 汚 れ", Choice("良 ・ 逆洗", model.Aero_Filter), 45f, ip);
                                        RenderCellWithColon(inner.Cell().RowSpan(2), "ばっ気状況", Choice("良 ・ 詰り ・ 停止", model.Aero_Status), 45f, ip);

                                        var transferVal = Choice("良 ・ 調整 ・ 停止", model.Aero_Transfer, RateSuffix(model.Aero_TransferRate));
                                        RenderCellWithColon(inner.Cell(), "移 送 水 量", transferVal, 45f, ip);

                                        RenderCellWithColon(inner.Cell().ColumnSpan(2), "計量器内部及びパイプ内部汚れ", Choice("良 ・ 洗浄", model.Aero_Meter), 130f, ip);
                                    });
                                }
                                else
                                {
                                    table.Cell().Border(0.6f).Background(Colors.Grey.Lighten4).AlignCenter().AlignMiddle().Text(chamber3Name).Bold();
                                    table.Cell().Border(0.6f).Table(inner =>
                                    {
                                        inner.ColumnsDefinition(icols =>
                                        {
                                            icols.RelativeColumn();
                                            icols.RelativeColumn();
                                        });

                                        RenderCellWithColon(inner.Cell(), "担体の流出", Choice("無 ・ 有", model.Aero_Outflow), 45f, ip);
                                        RenderCellWithColon(inner.Cell().RowSpan(2), "ばっ気状況", Choice("良 ・ 詰り ・ 停止", model.Aero_Status), 45f, ip);

                                        RenderCellWithColon(inner.Cell(), "ろ 材 汚 泥", Choice("良 ・ 逆洗", model.Aero_Filter), 45f, ip);

                                        var transferVal = Choice("良 ・ 調整 ・ 停止", model.Aero_Transfer, RateSuffix(model.Aero_TransferRate));
                                        RenderCellWithColon(inner.Cell(), "移 送 水 量", transferVal, 45f, ip);
                                        RenderCellWithColon(inner.Cell(), "計量器内部及びパイプ内部汚れ", Choice("良 ・ 洗浄", model.Aero_Meter), 130f, ip);
                                    });
                                }
                            }

                            // 槽4：沈殿槽（ContactAeration）／高速固液分離槽（Mcb）
                            if (enabled[3])
                            {
                                if (aero4)
                                {
                                    // 槽4が「接触ばっ気槽」：接触ばっ気用の項目（Ch4_ の欄）
                                    table.Cell().Border(0.6f).Background(Colors.Grey.Lighten4).AlignCenter().AlignMiddle().Text(chamber4Name).Bold();
                                    table.Cell().Border(0.6f).Table(inner =>
                                    {
                                        inner.ColumnsDefinition(icols =>
                                        {
                                            icols.RelativeColumn();
                                            icols.RelativeColumn();
                                        });

                                        RenderCellWithColon(inner.Cell(), "ろ 材 汚 れ", Choice("良 ・ 逆洗", model.Ch4_Filter), 45f, ip);
                                        RenderCellWithColon(inner.Cell().RowSpan(2), "ばっ気状況", Choice("良 ・ 詰り ・ 停止", model.Ch4_Status), 45f, ip);

                                        var transferVal4 = Choice("良 ・ 調整 ・ 停止", model.Ch4_Transfer, RateSuffix(model.Ch4_TransferRate));
                                        RenderCellWithColon(inner.Cell(), "移 送 水 量", transferVal4, 45f, ip);

                                        RenderCellWithColon(inner.Cell().ColumnSpan(2), "計量器内部及びパイプ内部汚れ", Choice("良 ・ 洗浄", model.Ch4_Meter), 130f, ip);
                                    });
                                }
                                // 接触ばっ気の沈殿槽、または担体流動ベースで槽名が「処理水槽／沈殿槽」の場合
                                else if (sed4)
                                {
                                    RenderSedimentationChamberRow(table, chamber4Name, model.Sed_Sludge, model.Sed_Return, ip);
                                }
                                else
                                {
                                    table.Cell().Border(0.6f).Background(Colors.Grey.Lighten4).AlignCenter().AlignMiddle().Text(chamber4Name).Bold();
                                    table.Cell().Border(0.6f).Table(inner =>
                                    {
                                        inner.ColumnsDefinition(icols =>
                                        {
                                            icols.RelativeColumn();
                                            icols.RelativeColumn();
                                        });

                                        RenderCellWithColon(inner.Cell(), "担体の流出", Choice("無 ・ 有", model.Sed_Sludge), 45f, ip);
                                        RenderCellWithColon(inner.Cell(), "返 送 水 量", Choice("良 ・ 調整 ・ 停止", model.Sed_Return), 45f, ip);

                                        RenderCellWithColon(inner.Cell(), "水位の上昇", Choice("無 ・ 有", model.Sed_Level), 45f, ip);
                                        RenderCellWithText(inner.Cell(), BackwashText(model), ip);
                                    });
                                }
                            }

                            // 槽5・槽6（追加槽）：汎用項目（スカム・沈殿汚泥・清掃）
                            if (enabled[4])
                            {
                                if (sed5) RenderSedimentationChamberRow(table, chamber5Name, model.Ch5_Sludge, model.Ch5_ScumReturn, ip);
                                else RenderGeneralChamberRow(table, chamber5Name, model.Ch5_Scum, model.Ch5_Sludge, model.Ch5_Cleaning, ip);
                            }
                            if (enabled[5])
                            {
                                if (sed6) RenderSedimentationChamberRow(table, chamber6Name, model.Ch6_Sludge, model.Ch6_ScumReturn, ip);
                                else RenderGeneralChamberRow(table, chamber6Name, model.Ch6_Scum, model.Ch6_Sludge, model.Ch6_Cleaning, ip);
                            }

                            table.Cell().Border(0.6f).Background(Colors.Grey.Lighten4).AlignCenter().AlignMiddle().Text("消 毒 槽").Bold();
                            table.Cell().Border(0.6f).Table(inner =>
                            {
                                inner.ColumnsDefinition(icols =>
                                {
                                    icols.RelativeColumn();
                                    icols.RelativeColumn();
                                });

                                var chemicalChoice = Choice("有 ・ 補給", model.Dis_Chemical, string.IsNullOrWhiteSpace(model.Dis_ChemicalAmount) ? "" : $"({model.Dis_ChemicalAmount}kg)");
                                RenderCellWithColon(inner.Cell(), "薬 剤 補 給", chemicalChoice, 45f, ip);
                                RenderCellWithColon(inner.Cell(), "堆 積 汚 泥", Choice("無 ・ 有", model.Dis_Sludge), 45f, ip);

                                RenderCellWithColon(inner.Cell().ColumnSpan(2), "放流管の状況", Choice("良 ・ 水位高い", model.Dis_Pipe), 55f, ip, PipeAlignGap);
                            });
                        });

                        // --- 6. 〔装置の点検〕 ---
                        col.Item().PaddingTop(2).PaddingLeft(15).Text("〔装置の点検〕").FontSize(9f).Bold();
                        col.Item().Table(table =>
                        {
                            table.ColumnsDefinition(cols =>
                            {
                                cols.ConstantColumn(70);
                                cols.RelativeColumn();
                            });

                            table.Cell().Border(0.6f).Background(Colors.Grey.Lighten4).AlignCenter().AlignMiddle().Text("ブ ロ ワ ー").Bold();
                            table.Cell().Border(0.6f).Table(inner =>
                            {
                                inner.ColumnsDefinition(icols =>
                                {
                                    // エレメント・オイル補給を1行目、補修部品（部品名＋良・不良・交換）を全幅の2行目にして、丸囲みを大きく保つ
                                    icols.RelativeColumn();
                                    icols.RelativeColumn();
                                });
                                RenderCellWithColon(inner.Cell(), "エレメント", Choice("良 ・ 清掃 ・ 交換", model.Blower_Element), 45f, ip);
                                RenderCellWithColon(inner.Cell(), "オイル補給", Choice("良 ・ 補給", model.Blower_Oil), 45f, ip);

                                // 補修部品：良・不良・交換を、エレメントの丸と同じ位置に。部品名は、その右の欄
                                RenderPartsCell(inner.Cell().ColumnSpan(2), model.Blower_PartsName, Choice("良 ・ 不良 ・ 交換", model.Blower_Parts), ip);
                            });

                            table.Cell().Border(0.6f).Background(Colors.Grey.Lighten4).AlignCenter().AlignMiddle().Text("循環移送量").Bold();
                            table.Cell().Border(0.6f).Table(inner =>
                            {
                                inner.ColumnsDefinition(icols =>
                                {
                                    icols.RelativeColumn();
                                    icols.RelativeColumn();
                                });
                                if (recircEnabled)
                                {
                                    RenderCellWithColon(inner.Cell(), "移 送 水 量", Choice("良 ・ 調整 ・ 停止", model.Recirc_Transfer, RateSuffix(model.Recirc_TransferRate)), 45f, ip);
                                    RenderCellWithColon(inner.Cell(), "計量器内部及びパイプ内部汚れ", Choice("良 ・ 洗浄", model.Recirc_Meter), 130f, ip);
                                }
                                else
                                {
                                    RenderCellWithColon(inner.Cell(), "移 送 水 量", "－", 45f, ip);
                                    RenderCellWithColon(inner.Cell(), "計量器内部及びパイプ内部汚れ", "－", 130f, ip);
                                }
                            });

                            table.Cell().Border(0.6f).Background(Colors.Grey.Lighten4).AlignCenter().AlignMiddle().Text("原水ポンプ").Bold();
                            table.Cell().Border(0.6f).Table(inner =>
                            {
                                inner.ColumnsDefinition(icols =>
                                {
                                    // 上の表と同じ、半分ずつ（縦罫線が、上から続く）
                                    icols.RelativeColumn();
                                    icols.RelativeColumn();
                                });
                                if (rawPumpEnabled)
                                {
                                    RenderCellWithColon(inner.Cell(), "運 転 状 況", Choice("良 ・ 不良", model.Pump_RawStatus), 45f, ip);
                                    RenderCellWithColon(inner.Cell(), "フロートスイッチの作動", Choice("良 ・ 調整", model.Pump_RawFloat), 100f, ip, FloatAlignGap);
                                }
                                else
                                {
                                    RenderCellWithColon(inner.Cell(), "運 転 状 況", "－", 45f, ip);
                                    RenderCellWithColon(inner.Cell(), "フロートスイッチの作動", "－", 100f, ip);
                                }
                            });

                            table.Cell().Border(0.6f).Background(Colors.Grey.Lighten4).AlignCenter().AlignMiddle().Text("放流ポンプ").Bold();
                            table.Cell().Border(0.6f).Table(inner =>
                            {
                                inner.ColumnsDefinition(icols =>
                                {
                                    // 上の表と同じ、半分ずつ（縦罫線が、上から続く）
                                    icols.RelativeColumn();
                                    icols.RelativeColumn();
                                });
                                if (outPumpEnabled)
                                {
                                    RenderCellWithColon(inner.Cell(), "運 転 状 況", Choice("良 ・ 不良", model.Pump_OutStatus), 45f, ip);
                                    RenderCellWithColon(inner.Cell(), "フロートスイッチの作動", Choice("良 ・ 調整", model.Pump_OutFloat), 100f, ip, FloatAlignGap);
                                }
                                else
                                {
                                    RenderCellWithColon(inner.Cell(), "運 転 状 況", "－", 45f, ip);
                                    RenderCellWithColon(inner.Cell(), "フロートスイッチの作動", "－", 100f, ip);
                                }
                            });
                        });

                        // --- 7. 〔総合判定〕 ---
                        col.Item().PaddingTop(2).PaddingLeft(15).Text("〔総合判定〕").FontSize(9f).Bold();
                        col.Item().Border(0.6f).Padding(6).Column(judgeCol =>
                        {
                            {
                                string overallStatus = model.OverallStatus ?? "";
                                bool blowerBad = overallStatus.Contains("ブロワ不良");
                                bool okOn = overallStatus.Contains("異常なし");
                                // ブロワ不良は「異常有り」の一種として併記する（ブロワ不良のみ選択され「異常有り」が未選択の場合も丸囲みにする）
                                bool ngOn = overallStatus.Contains("異常有り");
                                bool sludgeOn = overallStatus.Contains("汚泥引き抜き");

                                // 選んだ項目を丸で囲む（選択肢の丸囲みと同じ表現）
                                judgeCol.Item().AlignCenter().ScaleToFit().Row(r =>
                                {
                                    r.Spacing(12);
                                    r.AutoItem().Element(e => RenderBubble(e, "異常なし", okOn, 11f, 8f, 2f));
                                    r.AutoItem().Element(e => RenderBubble(e, "要修繕・異常有り", ngOn, 11f, 8f, 2f));
                                    r.AutoItem().Element(e => RenderBubble(e, "汚泥引き抜き必要", sludgeOn, 11f, 8f, 2f));
                                    r.AutoItem().Element(e => RenderBubble(e, "ブロワ不良", blowerBad, 11f, 8f, 2f));
                                });

                            }

                            // 自由記入欄は、全幅（文が、むだに折り返さないように）。担当者名は、その右下に重ねる
                            judgeCol.Item().Layers(layers =>
                            {
                                // 自由記入欄：会社名と同じくらいの大きさで、はっきり読めるように
                                layers.PrimaryLayer().MinHeight(compact ? 62 : 92).PaddingTop(8).Text(remarks ?? "")
                                    .FontSize(11f)
                                    .Bold()
                                    .LineHeight(1.35f);

                                layers.Layer().AlignBottom().AlignRight().PaddingBottom(2).PaddingRight(4).Text($"担当者： {inspectorName}").FontSize(12f).Bold();
                            });
                        });
                    });
                });
            });

            return document.GeneratePdf();
        }

        private static InspectionInputViewModel MapRecordToViewModel(InspectionRecord? r)
        {
            if (r == null) return new InspectionInputViewModel();

            return new InspectionInputViewModel
            {
                InspectorName = r.InspectorName ?? "",
                Remarks = r.Remarks ?? "",
                OverallStatus = r.OverallStatus ?? "",

                An1_Appearance = r.An1_Appearance ?? "",
                An1_Odor = r.An1_Odor ?? "",
                An1_Clarity = r.An1_Clarity ?? "",
                An1_Temp = r.An1_Temp ?? "",
                An1_pH = r.An1_pH ?? "",
                An1_DO = r.An1_DO?.ToString("F1") ?? "",
                An1_Scum = r.An1_Scum ?? "",
                An1_Sludge = r.An1_Sludge ?? "",
                An1_Cleaning = r.An1_Cleaning ?? "",

                An2_Appearance = r.An2_Appearance ?? "",
                An2_Odor = r.An2_Odor ?? "",
                An2_Clarity = r.An2_Clarity ?? "",
                An2_Temp = r.An2_Temp ?? "",
                An2_pH = r.An2_pH ?? "",
                An2_DO = r.An2_DO?.ToString("F1") ?? "",
                An2_Scum = r.An2_Scum ?? "",
                An2_Sludge = r.An2_Sludge ?? "",
                An2_Cleaning = r.An2_Cleaning ?? "",

                Aero_Appearance = r.Aero_Appearance ?? "",
                Aero_Odor = r.Aero_Odor ?? "",
                Aero_Clarity = r.Aero_Clarity ?? "",
                Aero_Temp = r.Aero_Temp ?? "",
                Aero_pH = r.Aero_pH ?? "",
                Aero_DO = r.Aero_DO?.ToString("F1") ?? "",
                Aero_Filter = r.Aero_Filter ?? "",
                Aero_Status = r.Aero_Status ?? "",
                Aero_Transfer = r.Aero_Transfer ?? "",
                Aero_TransferRate = r.Aero_TransferRate ?? "",
                Aero_Meter = r.Aero_Meter ?? "",
                Aero_SedSludge = r.Aero_SedSludge ?? "",
                Aero_ScumReturn = r.Aero_ScumReturn ?? "",

                Sed_Appearance = r.Sed_Appearance ?? "",
                Sed_Odor = r.Sed_Odor ?? "",
                Sed_Clarity = r.Sed_Clarity ?? "",
                Sed_Temp = r.Sed_Temp ?? "",
                Sed_pH = r.Sed_pH ?? "",
                Sed_DO = r.Sed_DO?.ToString("F1") ?? "",
                Sed_Sludge = r.Sed_Sludge ?? "",
                Sed_Return = r.Sed_Return ?? "",
                Sed_Level = r.Sed_Level ?? "",
                Sed_BwCount = r.Sed_BwCount ?? "",
                Sed_BwMinutes = r.Sed_BwMinutes ?? "",
                Aero_Outflow = r.Aero_Outflow ?? "",
                Ch4_Filter = r.Ch4_Filter ?? "",
                Ch4_Transfer = r.Ch4_Transfer ?? "",
                Ch4_TransferRate = r.Ch4_TransferRate ?? "",
                Ch4_Status = r.Ch4_Status ?? "",
                Ch4_Meter = r.Ch4_Meter ?? "",

                Ch5_Appearance = r.Ch5_Appearance ?? "",
                Ch5_Odor = r.Ch5_Odor ?? "",
                Ch5_Clarity = r.Ch5_Clarity ?? "",
                Ch5_Temp = r.Ch5_Temp ?? "",
                Ch5_pH = r.Ch5_pH ?? "",
                Ch5_DO = r.Ch5_DO?.ToString("F1") ?? "",
                Ch5_Scum = r.Ch5_Scum ?? "",
                Ch5_Sludge = r.Ch5_Sludge ?? "",
                Ch5_Cleaning = r.Ch5_Cleaning ?? "",
                Ch5_ScumReturn = r.Ch5_ScumReturn ?? "",

                Ch6_Appearance = r.Ch6_Appearance ?? "",
                Ch6_Odor = r.Ch6_Odor ?? "",
                Ch6_Clarity = r.Ch6_Clarity ?? "",
                Ch6_Temp = r.Ch6_Temp ?? "",
                Ch6_pH = r.Ch6_pH ?? "",
                Ch6_DO = r.Ch6_DO?.ToString("F1") ?? "",
                Ch6_Scum = r.Ch6_Scum ?? "",
                Ch6_Sludge = r.Ch6_Sludge ?? "",
                Ch6_Cleaning = r.Ch6_Cleaning ?? "",
                Ch6_ScumReturn = r.Ch6_ScumReturn ?? "",

                Dis_Appearance = r.Dis_Appearance ?? "",
                Dis_Clarity = r.Dis_Clarity ?? "",
                Dis_Temp = r.Dis_Temp ?? "",
                Dis_Cl = r.Dis_Cl?.ToString("F1") ?? "",
                Dis_Chemical = r.Dis_Chemical ?? "",
                Dis_ChemicalAmount = r.Dis_ChemicalAmount ?? "",
                Dis_Sludge = r.Dis_Sludge ?? "",
                Dis_Pipe = r.Dis_Pipe ?? "",

                Blower_Element = r.Blower_Element ?? "",
                Blower_Parts = r.Blower_Parts ?? "",
                Blower_PartsName = r.Blower_PartsName ?? "",
                Blower_Oil = r.Blower_Oil ?? "",
                Recirc_Transfer = r.Recirc_Transfer ?? "",
                Recirc_TransferRate = r.Recirc_TransferRate ?? "",
                Recirc_Meter = r.Recirc_Meter ?? "",
                Pump_RawStatus = r.Pump_RawStatus ?? "",
                Pump_RawFloat = r.Pump_RawFloat ?? "",
                Pump_OutStatus = r.Pump_OutStatus ?? "",
                Pump_OutFloat = r.Pump_OutFloat ?? ""
            };
        }

        private enum JokasoReportType
        {
            Mcb,
            ContactAeration
        }

        private static JokasoReportType GetJokasoReportType(JokasoMaster master, JokasoModelMaster? jokasoModel = null)
        {
            if (jokasoModel != null)
            {
                return jokasoModel.EffectiveBasePattern == JokasoModelMaster.PatternCarrier
                    ? JokasoReportType.Mcb
                    : JokasoReportType.ContactAeration;
            }

            var targetText = $"{master?.CurrentBlowerModel ?? ""} {master?.Maker ?? ""}".ToUpper();

            if (targetText.Contains("MCB") ||
                targetText.Contains("CNZ") ||
                targetText.Contains("ハイスター"))
            {
                return JokasoReportType.Mcb;
            }

            return JokasoReportType.ContactAeration;
        }

        /// <summary>
        /// 報告書の「浄化槽名」欄（[メーカー名] [型式名]-[人槽]型 [処理能力] m³/日 [人槽]人槽）。
        /// メーカー名・型式名は型式マスター（記録作成時点の版）、型式未設定なら設置浄化槽マスターの値を使う。
        /// 人槽・処理能力は保存済みの記録なら記録作成時点の値、未保存（新規入力）なら顧客データの現在の値を使う。
        /// </summary>
        public static string GetReportJokasoName(JokasoMaster? master, JokasoModelMaster? jokasoModel, InspectionRecord? record = null)
        {
            int capacity = record?.Capacity ?? master?.Capacity ?? 0;
            decimal? volume = record?.Capacity != null ? record.ProcessingVolume : master?.EffectiveProcessingVolume;
            string? maker = jokasoModel != null ? jokasoModel.Maker : master?.Maker;
            string? modelName = jokasoModel != null ? jokasoModel.ModelName : master?.ModelName;
            return JokasoModelMaster.BuildJokasoName(maker, modelName, capacity, volume, ReportNameSeparator);
        }

        /// <summary>お客様名の欄：左の余白と、右の余白（欄の幅は320）</summary>
        private const float ClientNameLeft = 16f, ClientNameRight = 24f;

        /// <summary>お客様名「○○  様」が、1行に収まる文字の大きさ（ふつうは18。長いときだけ、小さくする）</summary>
        internal static float ClientNameFontSize(string? name)
        {
            double em = 0;
            foreach (var c in (name ?? "") + "  様")
                em += c == ' ' ? 0.3 : c < 0x80 ? 0.62 : 1.0;
            double avail = 320 - ClientNameLeft - ClientNameRight;
            return (float)Math.Round(Math.Clamp(avail / Math.Max(em, 1) * 0.96, 8, 18), 1);
        }

        /// <summary>「浄化槽名」欄の項目間の区切り（従来レイアウトと同じ半角スペース3つ）</summary>
        private const string ReportNameSeparator = "   ";

        private static string Opt(string optionsText, string selectedValue)
        {
            return !string.IsNullOrWhiteSpace(selectedValue) ? selectedValue : optionsText;
        }

        /// <summary>選択肢の一覧（「無 ・ 少 ・ 多」形式の文字列を分解したもの）と、選ばれた値・補足（例: 「(10 ℓ/min)」）</summary>
        private sealed record ChoiceSet(List<string> Options, string Selected, string Suffix);

        private static ChoiceSet Choice(string optionsText, string? selected, string suffix = "")
        {
            var options = optionsText.Split('・', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries).ToList();
            var sel = (selected ?? "").Trim();
            // 選択肢に無い値（切替前の項目で記録された過去データ等）は、その値も並べて丸囲みし、記録を隠さない
            if (sel.Length > 0 && !options.Contains(sel)) options.Add(sel);
            return new ChoiceSet(options, sel, suffix);
        }

        private static string RateSuffix(string? rate) =>
            string.IsNullOrWhiteSpace(rate) ? "" : $"( {rate} ℓ/min)";

        /// <summary>丸囲みの1項目。選んだ項目は太い黒丸、選ばなかった項目は細いグレーの丸で薄く表す。</summary>
        private static void RenderBubble(IContainer container, string text, bool selected, float fontSize, float padH = 6f, float padV = 1.5f)
        {
            container
                .Border(selected ? 1.0f : 0.4f)
                .BorderColor(selected ? "#000000" : "#b8bdc6")
                .CornerRadius(fontSize)
                .PaddingHorizontal(padH)
                .PaddingVertical(padV)
                .Text(text)
                .FontSize(fontSize)
                .Bold()
                .FontColor("#000000");
        }

        /// <summary>選択肢を横に並べ、選んだものを丸で囲む（全体は中央寄せ。alignStart のときは左寄せ）。</summary>
        private static void RenderChoiceRow(IContainer container, ChoiceSet choice, float fontSize = 9.5f, float padH = 4.5f, float? spacing = null, bool alignStart = false)
        {
            // 欄の幅に収まらない場合は、ScaleToFit で自動的に縮小して収める（収まるときは原寸のまま）
            var c = container.AlignMiddle();
            c = alignStart ? c.AlignLeft() : c.AlignCenter();
            c.ScaleToFit().Row(items =>
            {
                // 丸と丸の間は、全角1文字ぶん
                items.Spacing(spacing ?? fontSize);
                foreach (var opt in choice.Options)
                {
                    var o = opt;
                    items.AutoItem().Element(e => RenderBubble(e, o, o == choice.Selected, fontSize, padH));
                }
                if (!string.IsNullOrEmpty(choice.Suffix))
                {
                    items.AutoItem().AlignMiddle().PaddingLeft(2).Text(choice.Suffix).FontSize(fontSize - 1f).Bold();
                }
            });
        }

        /// <summary>項目名が長い欄（フロートスイッチの作動）の、丸の左の端を、ふつうの欄（項目名45）の位置にそろえるための、「：」の後ろの空き</summary>
        private const float FloatAlignGap = 3f;

        /// <summary>放流管の状況（全幅の欄。項目名55）の、丸の左の端を、ふつうの欄（項目名45）の位置にそろえるための、「：」の後ろの空き</summary>
        private const float PipeAlignGap = 48f;

        private static void RenderCellWithColon(IContainer cell, string label, ChoiceSet choice, float labelWidth, float padV = 2.5f, float? alignGap = null, bool border = true)
        {
            (border ? cell.Border(0.5f) : cell).PaddingVertical(padV).PaddingHorizontal(4f).AlignMiddle().Row(r =>
            {
                r.ConstantItem(labelWidth).AlignLeft().AlignMiddle().Text(label).FontSize(9f).Bold();
                r.AutoItem().AlignLeft().AlignMiddle().Text("：").FontSize(9f).Bold();
                if (alignGap.HasValue)
                {
                    r.ConstantItem(alignGap.Value);
                    r.RelativeItem().AlignMiddle().Element(e => RenderChoiceRow(e, choice, alignStart: true));
                }
                else if (labelWidth == StdLabelWidth)
                {
                    // 項目名の幅がそろっている欄（担体の流出・ろ材汚泥・薬剤補給・エレメントなど）は、
                    // 丸の左の端を、どの行も同じ位置（「：」の後ろの空き幅の35%）にそろえる
                    r.RelativeItem(35);
                    r.RelativeItem(65).AlignMiddle().Element(e => RenderChoiceRow(e, choice, alignStart: true));
                }
                else
                {
                    r.RelativeItem().AlignMiddle().Element(e => RenderChoiceRow(e, choice));
                }
            });
        }

        /// <summary>〔各槽の点検〕〔装置の点検〕の、ふつうの項目名の幅（この幅の欄は、丸の左の端をそろえる）</summary>
        private const float StdLabelWidth = 45f;

        /// <summary>
        /// ブロワーの補修部品：全幅の1つの欄（間に縦罫線は入れない）。左半分に「補修部品：良・不良・交換」（丸の位置は、エレメントと同じ）、
        /// 右半分に「( 部品名 )」（手書き用に、空でも括弧を出す）。
        /// </summary>
        private static void RenderPartsCell(IContainer cell, string partsName, ChoiceSet choice, float padV)
        {
            string name = string.IsNullOrWhiteSpace(partsName) ? "        " : $" {partsName} ";
            cell.Border(0.5f).Row(r =>
            {
                r.RelativeItem().Element(e => RenderCellWithColon(e, "補修部品", choice, StdLabelWidth, padV, border: false));
                r.RelativeItem().PaddingVertical(padV).PaddingHorizontal(4f).AlignMiddle().AlignLeft().Text($"({name})").FontSize(9f).Bold();
            });
        }

        private static void RenderCellWithColon(IContainer cell, string label, string value, float labelWidth, float padV = 2.5f)
        {
            cell.Border(0.5f).PaddingVertical(padV).PaddingHorizontal(4f).AlignMiddle().Row(r =>
            {
                r.ConstantItem(labelWidth).AlignLeft().AlignMiddle().Text(label).FontSize(9f).Bold();
                r.AutoItem().AlignLeft().AlignMiddle().Text("：").FontSize(9f).Bold();
                r.RelativeItem().AlignCenter().AlignMiddle().Text(value).FontSize(9f).Bold();
            });
        }

        /// <summary>逆洗時間（タイマー）の文。入力がなければ、手書き用の空欄のまま</summary>
        internal static string BackwashText(InspectionInputViewModel m)
        {
            static string V(string? s) => string.IsNullOrWhiteSpace(s) ? "   " : s.Trim();
            return $"逆洗時間(タイマー)1日/({V(m.Sed_BwCount)})回 ({V(m.Sed_BwMinutes)})分運転";
        }

        private static void RenderCellWithText(IContainer cell, string text, float padV = 2.5f)
        {
            cell.Border(0.5f).PaddingVertical(padV).PaddingHorizontal(4f).AlignMiddle().AlignLeft().Text(text).FontSize(8.5f).Bold();
        }

        /// <summary>
        /// 〔各槽の点検〕の「処理水槽／沈殿槽」行：見出し ＋ 沈殿汚泥・スカム返送（無・有）。
        /// 無・有以外の値（切替前の項目で記録された過去データ等）は選択肢表記のまま出力し、誤った値を印字しない。
        /// </summary>
        private static void RenderSedimentationChamberRow(TableDescriptor table, string name, string sludge, string scumReturn, float padV)
        {
            static string YesNo(string v) => v is "無" or "有" ? v : "";

            table.Cell().Border(0.6f).Background(Colors.Grey.Lighten4).AlignCenter().AlignMiddle().Text(name).Bold();
            table.Cell().Border(0.6f).Table(inner =>
            {
                inner.ColumnsDefinition(icols =>
                {
                    icols.RelativeColumn();
                    icols.RelativeColumn();
                });

                RenderCellWithColon(inner.Cell(), "沈 殿 汚 泥", Choice("無 ・ 有", YesNo(sludge)), 45f, padV);
                RenderCellWithColon(inner.Cell(), "スカム返送", Choice("無 ・ 有", YesNo(scumReturn)), 45f, padV);
            });
        }

        /// <summary>
        /// 〔各槽の点検〕の汎用行（槽1・2の単独出力、槽5・6の追加槽）：見出し ＋ スカム・沈殿汚泥・清掃
        /// </summary>
        private static void RenderGeneralChamberRow(TableDescriptor table, string name, string scum, string sludge, string cleaning, float padV)
        {
            table.Cell().Border(0.6f).Background(Colors.Grey.Lighten4).AlignCenter().AlignMiddle().Text(name).Bold();
            table.Cell().Border(0.6f).Table(inner =>
            {
                inner.ColumnsDefinition(icols =>
                {
                    icols.RelativeColumn();
                    icols.RelativeColumn();
                    icols.RelativeColumn();
                });

                RenderCellWithColon(inner.Cell(), "スカム", Choice("無 ・ 少 ・ 多", scum), 28f, padV);
                RenderCellWithColon(inner.Cell(), "沈殿汚泥", Choice("無 ・ 少 ・ 多", sludge), 38f, padV);
                RenderCellWithColon(inner.Cell(), "清掃", Choice("不要 ・ 要 ・ 実施", cleaning), 20f, padV);
            });
        }

        /// <summary>
        /// 〔水質状況〕の行（槽1〜6 ＋ 消毒槽）。呼び出し側で「使用しない」行を除外する（添字 0〜5 = 槽1〜6、末尾 = 消毒槽）。
        /// </summary>
        private static List<ChamberLabelConfig> GetChamberLabels(JokasoMaster master, JokasoReportType reportType, InspectionInputViewModel model,
            (string Chamber1, string Chamber2, string Chamber3, string Chamber4)? customNames = null,
            string c5 = JokasoModelMaster.DefaultChamber5, string c6 = JokasoModelMaster.DefaultChamber6)
        {
            string Val(string input, string defaultUnit) => string.IsNullOrWhiteSpace(input) ? defaultUnit : $"{input} {defaultUnit}";
            string OdorVal(string sel) => Opt("", sel);

            // 型式マスターにカスタム槽名（「その他」時の自由入力）があれば優先。無ければ処理方式の既定名を使用。
            string c1 = customNames?.Chamber1 ?? "嫌気濾床1室";
            string c2 = customNames?.Chamber2 ?? "嫌気濾床2室";
            string c3 = customNames?.Chamber3 ?? (reportType == JokasoReportType.Mcb ? "担体流動槽" : "接触ばっ気槽");
            string c4 = customNames?.Chamber4 ?? (reportType == JokasoReportType.Mcb ? "高速固液分離槽" : "沈殿槽");

            return new List<ChamberLabelConfig>
            {
                new ChamberLabelConfig(c1, "", new[] { model.An1_Appearance, OdorVal(model.An1_Odor), Val(model.An1_Clarity, "cm"), Val(model.An1_Temp, "℃"), model.An1_pH, Val(model.An1_DO, "mg/l"), "-" }),
                new ChamberLabelConfig(c2, "", new[] { model.An2_Appearance, OdorVal(model.An2_Odor), Val(model.An2_Clarity, "cm"), Val(model.An2_Temp, "℃"), model.An2_pH, Val(model.An2_DO, "mg/l"), "-" }),
                new ChamberLabelConfig(c3, "", new[] { model.Aero_Appearance, OdorVal(model.Aero_Odor), Val(model.Aero_Clarity, "cm"), Val(model.Aero_Temp, "℃"), model.Aero_pH, Val(model.Aero_DO, "mg/l"), "-" }),
                new ChamberLabelConfig(c4, "", new[] { model.Sed_Appearance, OdorVal(model.Sed_Odor), Val(model.Sed_Clarity, "cm"), Val(model.Sed_Temp, "℃"), model.Sed_pH, Val(model.Sed_DO, "mg/l"), "-" }),
                new ChamberLabelConfig(c5, "", new[] { model.Ch5_Appearance, OdorVal(model.Ch5_Odor), Val(model.Ch5_Clarity, "cm"), Val(model.Ch5_Temp, "℃"), model.Ch5_pH, Val(model.Ch5_DO, "mg/l"), "-" }),
                new ChamberLabelConfig(c6, "", new[] { model.Ch6_Appearance, OdorVal(model.Ch6_Odor), Val(model.Ch6_Clarity, "cm"), Val(model.Ch6_Temp, "℃"), model.Ch6_pH, Val(model.Ch6_DO, "mg/l"), "-" }),
                new ChamberLabelConfig("消 毒 槽", "", new[] { model.Dis_Appearance, "-", Val(model.Dis_Clarity, "cm"), Val(model.Dis_Temp, "℃"), "-", "-", Val(model.Dis_Cl, "mg/l") })
            };
        }

        private static void RenderChamberRow(TableDescriptor table, string mainName, string subName, string[] values, float padV = 4f)
        {
            if (string.IsNullOrEmpty(subName))
            {
                table.Cell().ColumnSpan(2).Border(0.5f).PaddingVertical(padV).PaddingHorizontal(1.5f).Background(Colors.Grey.Lighten4).AlignCenter().AlignMiddle().Text(mainName).Bold();
            }
            else
            {
                table.Cell().Border(0.5f).PaddingVertical(padV).PaddingHorizontal(1.5f).Background(Colors.Grey.Lighten4).AlignCenter().AlignMiddle().Text(mainName).Bold();
                table.Cell().Border(0.5f).PaddingVertical(padV).PaddingHorizontal(1.5f).Background(Colors.Grey.Lighten4).AlignCenter().AlignMiddle().Text(subName).Bold();
            }

            for (int vi = 0; vi < values.Length; vi++)
            {
                var val = values[vi];
                var cell = table.Cell().Border(0.5f).PaddingVertical(padV).PaddingHorizontal(1.5f).AlignMiddle();

                // 臭気（2番目の列。消毒槽は「-」）：無・微・有 を並べて、選んだものを丸囲み
                if (vi == 1 && val != "-")
                {
                    cell.Element(e => RenderChoiceRow(e, Choice("無 ・ 微 ・ 有", val), 9f, 3.5f, 2f));
                    continue;
                }

                // 未入力時のプレースホルダー単位（"cm", "℃", "mg/l"）
                if (val == "cm" || val == "℃" || val == "mg/l")
                {
                    cell.AlignRight().AlignMiddle().PaddingRight(2).Text(val).FontSize(8.5f).FontColor("#1e293b").Bold();
                }
                else if (val == "-")
                {
                    cell.AlignCenter().AlignMiddle().Text(val).FontSize(9f).Bold();
                }
                else if (val != null && val.Contains(" "))
                {
                    // ★ 入力済み（数値 ＋ 単位）：数値は中央に配置し、単位は未入力欄と同じ右端に固定配置
                    var parts = val.Split(' ', 2);
                    string numberVal = parts[0];
                    string unitVal = parts[1];

                    cell.Row(r =>
                    {
                        r.RelativeItem().AlignCenter().AlignMiddle().Text(numberVal).FontSize(10.5f).Bold();
                        r.AutoItem().AlignRight().AlignMiddle().PaddingRight(2).Text(unitVal).FontSize(8.5f).FontColor("#1e293b").Bold();
                    });
                }
                else
                {
                    // pHなど単位なしの数値（外観の文字もここ）
                    cell.AlignCenter().AlignMiddle().Text(val).FontSize(vi == 0 ? 10f : 11.5f).Bold();
                }
            }
        }

        private class ChamberLabelConfig
        {
            public string MainName { get; }
            public string SubName { get; }
            public string[] DefaultValues { get; }

            public ChamberLabelConfig(string mainName, string subName, string[] defaultValues)
            {
                MainName = mainName;
                SubName = subName;
                DefaultValues = defaultValues;
            }
        }
    }
}