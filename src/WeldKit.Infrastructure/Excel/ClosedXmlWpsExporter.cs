using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ClosedXML.Excel;
using WeldKit.Application.Abstractions;
using WeldKit.Application.Abstractions.Welding;
using WeldKit.Domain.Models;
using WeldKit.Domain.Rules;

namespace WeldKit.Infrastructure.Excel
{
    /// <summary>
    /// WPS 导出（ClosedXML 文件级写值版）——IWpsExportService 实现，
    /// 替代原 WpsExcelExporter 的 Interop 直写当前工作簿。
    ///
    /// <para>
    /// 内置标准模板（WpsTemplateBuilder 生成，或用户自选受控表单）共 6 张表：封面 / 接头编号示意图 / 接头编号表 /
    /// 焊接材料汇总表 / 焊接工艺技术要求 / 焊接工艺卡。其中示意图与技术要求是纯引用页
    /// （公式取封面），程序只改页码；实际写值的是另外四张。
    /// </para>
    /// <para>
    /// **分页**：接头编号表每页 15 条、工艺卡每页 8 道焊道。页数超过 1 时先由
    /// <see cref="WpsTemplatePaginator"/> 在同一个 Sheet 内整块克隆模板页（行高、合并格、
    /// 页眉 LOGO 一并复制）并插入手动分页符，再按页偏移写值 —— 不复制工作表。
    /// </para>
    /// <para>
    /// **坐标集中在这里的常量区**：模板一改先核对常量。行内坐标是"页内相对行"，
    /// 实际行号 = <c>(页序号 × 页行数) + 相对行</c>。
    /// </para>
    /// </summary>
    public sealed class ClosedXmlWpsExporter : IWpsExportService
    {
        // ===== 页面容量（与模板一致，改模板先改这里） =====
        /// <summary>接头编号表 / 工艺卡 每页的模板行数（印刷版式一页 20 行）。</summary>
        private const int PageRowCount = 20;
        /// <summary>接头编号表：数据行 5..19，每页 15 条焊缝。</summary>
        private const int JointFirstRow = 5;
        private const int JointRowsPerPage = 15;
        /// <summary>工艺卡：数据行 12..19，每页 8 道焊道（超出续页，续页重复表头）。</summary>
        private const int CardDataFirstRow = 12;
        private const int CardRowsPerPage = 8;
        /// <summary>工艺卡页内表头行（产品编号/接头编号/焊工/材质/评定编号）。</summary>
        private const int CardHeaderRow = 4;
        /// <summary>工艺卡页内参数表头行（层/道/方法/电流…），也是「焊接电流」G:H 合并的那一行。</summary>
        private const int CardParamHeaderRow = 11;
        /// <summary>工艺卡页内左侧标签值区起始行（焊接位置…其他，共 6 行）。</summary>
        private const int CardMetaFirstRow = 5;
        /// <summary>工艺卡页内节点图区：A5:E10 一整块合并格（6 行 × 5 列）。</summary>
        private const int CardPictureFirstRow = 5;
        private const int CardPictureRowCount = 6;
        private const int CardPictureColumnCount = 5;

        // ===== 单元格坐标（页内相对；实际行 = 页首 + 相对行 - 1） =====
        private const string CoverWpsNo = "G20";       // 规程编号 WPS No.
        private const string CoverProduct = "G23";     // 产品编号 Job No.（示意图/技术要求引用此格）
        private const string CoverDrawing = "G26";     // 图号
        private const string CoverName = "G29";        // 名称
        private const string CoverCategory = "G32";    // 容器类别

        /// <summary>单页工作表的「第 N 页 / 共 M 页」格。多页表（接头编号表、工艺卡）逐页写在各自方法里。</summary>
        private static readonly (string Sheet, string PageCell, string TotalCell)[] PageCells =
        {
            ("接头编号示意图", "O2", "M2"),
            ("焊接材料汇总表", "W2", "T2"),
            ("焊接工艺技术要求", "O2", "M2")
        };

        /// <summary>将下限/上限拼成范围文本（如 "100~150"；只有一端则只显示该端）。</summary>
        private static string RangeText(string min, string max)
        {
            bool hasMin = !string.IsNullOrWhiteSpace(min);
            bool hasMax = !string.IsNullOrWhiteSpace(max);
            if (hasMin && hasMax) return min.Trim() + "~" + max.Trim();
            if (hasMin) return min.Trim();
            if (hasMax) return max.Trim();
            return "";
        }

        public void Export(string templatePath, string outputPath,
            ProductInfoModel product, List<WeldDataModel> welds, string pictureDir,
            IList<NodePictureType> nodeTypes = null)
        {
            if (product == null) product = new ProductInfoModel();
            if (welds == null) welds = new List<WeldDataModel>();

            // 没有指定模板（或模板不存在）时，用代码内置生成标准 WPS 工作簿 —— 开源版零外部模板依赖。
            // 指定了企业受控表单时走原路径，坐标常量与内置模板一致。
            string tempTemplate = null;
            if (string.IsNullOrWhiteSpace(templatePath) || !File.Exists(templatePath))
            {
                tempTemplate = Path.Combine(Path.GetTempPath(),
                    "WeldKit_WpsTemplate_" + Guid.NewGuid().ToString("N") + ".xlsx");
                WpsTemplateBuilder.Create(tempTemplate);
                templatePath = tempTemplate;
            }

            try
            {
                ExportCore(templatePath, outputPath, product, welds, pictureDir, nodeTypes);
            }
            finally
            {
                if (tempTemplate != null && File.Exists(tempTemplate))
                {
                    try { File.Delete(tempTemplate); } catch { }
                }
            }
        }

        private void ExportCore(string templatePath, string outputPath,
            ProductInfoModel product, List<WeldDataModel> welds, string pictureDir,
            IList<NodePictureType> nodeTypes)
        {
            // 允许 templatePath == outputPath —— 用户选一个工作簿，内容直接写进去。
            // 同路径时不能 Copy（源和目标是同一个文件会抛）。
            bool inPlace = string.Equals(Path.GetFullPath(templatePath), Path.GetFullPath(outputPath),
                StringComparison.OrdinalIgnoreCase);
            if (!inPlace)
            {
                File.Copy(templatePath, outputPath, true);
            }

            // 分页：接头编号表 15 条/页，工艺卡 8 道/页（焊缝焊道多则续页）
            int jointPages = Math.Max(1, (welds.Count + JointRowsPerPage - 1) / JointRowsPerPage);
            var cardPages = BuildCardPages(welds);
            int cardPageCount = Math.Max(1, cardPages.Count);
            WpsTemplatePaginator.Paginate(outputPath, "接头编号表", PageRowCount, jointPages);
            WpsTemplatePaginator.Paginate(outputPath, "焊接工艺卡", PageRowCount, cardPageCount);

            // 页码账本：封面1 + 示意图1 + 接头编号表j + 材料汇总1 + 技术要求1 + 工艺卡k
            int totalPages = 4 + jointPages + cardPageCount;
            var pageOf = new WpsPageNumbers(totalPages)
            {
                JointFirstPage = 3,
                JointPages = jointPages,
                MaterialPage = 3 + jointPages,
                RequirementPage = 4 + jointPages,
                CardFirstPage = 5 + jointPages
            };

            using (var workbook = new XLWorkbook(outputPath))
            {
                string wpsNo = "WPS" + (product.ProductNumber ?? "");

                WriteCover(workbook.Worksheet("封面"), product, wpsNo);
                WriteJointList(workbook.Worksheet("接头编号表"), welds, jointPages, pageOf);
                WriteMaterialSummary(workbook.Worksheet("焊接材料汇总表"), welds);
                WriteWpsCards(workbook.Worksheet("焊接工艺卡"), product, cardPages, wpsNo, pageOf);
                InsertNodePictures(workbook.Worksheet("焊接工艺卡"), cardPages, pictureDir, nodeTypes);
                WritePageNumbers(workbook, pageOf);

                workbook.Save();
            }

            // 图形 id 去重（模板自身有一处重复，ClosedXML 保存后会放大成"修复"提示）
            WpsTemplatePaginator.NormalizeDrawingIds(outputPath);
        }

        #region 页码
        /// <summary>页码账本：所有「第 N 页 / 共 M 页」都由这里算，避免各写一套加减。</summary>
        private sealed class WpsPageNumbers
        {
            public int Total;
            public int JointFirstPage;
            public int JointPages;
            public int MaterialPage;
            public int RequirementPage;
            public int CardFirstPage;

            public WpsPageNumbers(int total) { Total = total; }
        }

        private static void WritePageNumbers(XLWorkbook workbook, WpsPageNumbers pageOf)
        {
            foreach (var cell in PageCells)
            {
                var sht = workbook.Worksheets.FirstOrDefault(w => w.Name == cell.Sheet);
                if (sht == null) continue;

                int page = cell.Sheet == "接头编号示意图" ? 2
                    : cell.Sheet == "焊接材料汇总表" ? pageOf.MaterialPage
                    : pageOf.RequirementPage;

                sht.Cell(cell.PageCell).Value = "第" + page + "页";
                sht.Cell(cell.TotalCell).Value = "共" + pageOf.Total + "页";
            }
        }

        /// <summary>每条焊缝在工艺卡里的起始页（1-based，供接头编号表「页数」列）。</summary>
        private static int[] FirstCardPageByWeld(List<WeldDataModel> welds)
        {
            var first = new int[welds.Count];
            int page = 1;
            for (int i = 0; i < welds.Count; i++)
            {
                first[i] = page;
                int rows = welds[i].WeldingDataList?.Count ?? 0;
                page += Math.Max(1, (rows + CardRowsPerPage - 1) / CardRowsPerPage);
            }
            return first;
        }
        #endregion

        #region 封面
        /// <summary>
        /// 封面：只写产品信息与规程编号（G20）。
        ///
        /// <para>文件编号 G17 自 2026-11-27 起**不再写**：模板封面已把受控表单号印好，
        /// 程序再写一遍只会覆盖成 H2 里那个号（如 `XXXX-JL-HJ-013`），既无意义又容易和
        /// 实际用的表单不一致。</para>
        /// </summary>
        private static void WriteCover(IXLWorksheet sht, ProductInfoModel product, string wpsNo)
        {
            sht.Cell(CoverProduct).Value = product.ProductNumber ?? "";
            sht.Cell(CoverDrawing).Value = product.DrawingNumber ?? "";
            sht.Cell(CoverName).Value = product.ProductName ?? "";
            sht.Cell(CoverCategory).Value = product.VesselCategory ?? "";
            sht.Cell(CoverWpsNo).Value = wpsNo;
        }
        #endregion

        #region 接头编号表
        /// <summary>
        /// 接头编号表：表头第 4 行，数据 5..19（15 条/页），第 20 行是签署栏。
        /// 分页后第 p 页的数据行 = p*20 + 5 .. p*20 + 19。
        /// 「页数」列写该接头在工艺卡里的页码。
        /// </summary>
        private static void WriteJointList(IXLWorksheet sht, List<WeldDataModel> welds,
            int jointPages, WpsPageNumbers pageOf)
        {
            try { sht.Columns("G").Style.Alignment.WrapText = true; } catch { }
            var firstCardPage = FirstCardPageByWeld(welds);

            // 每页的「第 N 页 / 共 M 页」（页码格在页内第 2 行）
            for (int p = 0; p < jointPages; p++)
            {
                int pageRow = p * PageRowCount + 2;
                sht.Cell(pageRow, "O").Value = "第" + (pageOf.JointFirstPage + p) + "页";
                sht.Cell(pageRow, "M").Value = "共" + pageOf.Total + "页";
            }

            for (int i = 0; i < welds.Count; i++)
            {
                var w = welds[i];
                int page = i / JointRowsPerPage;
                int row = page * PageRowCount + JointFirstRow + (i % JointRowsPerPage);

                var pqrs = w.WeldingDataList
                    .Select(x => x.PQRNo).Where(s => !string.IsNullOrEmpty(s)).Distinct().ToList();
                var welders = w.WeldingDataList
                    .Select(x => x.WelderCode).Where(s => !string.IsNullOrEmpty(s)).Distinct().ToList();

                var ndt = new List<string>();
                if (!string.IsNullOrEmpty(w.RTText)) ndt.Add("RT:" + w.RTText);
                if (!string.IsNullOrEmpty(w.UTText)) ndt.Add("UT:" + w.UTText);
                if (!string.IsNullOrEmpty(w.MTText)) ndt.Add("MT:" + w.MTText);
                if (!string.IsNullOrEmpty(w.PTText)) ndt.Add("PT:" + w.PTText);

                sht.Cell(row, "A").Value = w.WeldNo ?? "";
                // 页数 = 该接头对应的工艺卡页（工艺卡首页 + 已排在前面的焊缝占页数）
                sht.Cell(row, "C").Value = "第" + (pageOf.CardFirstPage + firstCardPage[i] - 1) + "页";
                sht.Cell(row, "D").Value = string.Join("/", pqrs);
                sht.Cell(row, "G").Value = string.Join("\n", welders);
                sht.Cell(row, "J").Value = string.Join("；", ndt);
            }
        }
        #endregion

        #region 焊接材料汇总表
        /// <summary>
        /// 焊接材料汇总表：第 5 行分类、第 6 行牌号、第 7 行规格，A8 起焊缝编号，C8 起累加用量。
        ///
        /// <para>
        /// 模板把「焊剂（Kg）」「保护气(瓶)」预置在 U..X 列，其余留白。为了让焊剂/保护气
        /// 与焊条/焊丝同一套逻辑（牌号多则多列、无则不占位），这里先把 C5:X7 的预置值和合并
        /// 全部清掉，再按 焊条 → 焊丝 → 焊剂 → 保护气 的顺序从左到右重建表头，
        /// 并把「分类/牌号/规格 → 列号」记在字典里，累加时直接查表定位。
        /// </para>
        /// </summary>
        private static void WriteMaterialSummary(IXLWorksheet sht, List<WeldDataModel> welds)
        {
            const int firstCol = 3;   // C
            const int lastCol = 24;   // X（模板印刷区边界，再往右没有边框与求和公式）
            const int firstRow = 8;   // 数据首行
            const int lastRow = 30;   // 模板的数据末行（第 31 行是 SUM，第 32 行是签署）

            // 焊缝多于模板 23 行时向下插行（继承边框与行高），SUM 行和签署栏随之下移，
            // 再把 SUM 的范围改到新的末行 —— 不能截断，否则后面的焊缝用量会静默丢失。
            int capacity = lastRow - firstRow + 1;
            if (welds.Count > capacity)
            {
                int extra = welds.Count - capacity;
                int sumRow = lastRow + 1;
                sht.Row(sumRow).InsertRowsAbove(extra);
                int newSumRow = sumRow + extra;
                for (int c = firstCol; c <= lastCol; c++)
                {
                    string col = sht.Cell(newSumRow, c).Address.ColumnLetter;
                    sht.Cell(newSumRow, c).FormulaA1 =
                        "SUM(" + col + firstRow + ":" + col + (lastRow + extra) + ")";
                }
            }

            // 分类顺序 = 模板从左到右的版式：焊条、焊丝、焊剂、保护气
            var categories = new List<MaterialCategory>
            {
                new MaterialCategory("焊条(Kg)"),
                new MaterialCategory("焊丝(Kg)"),
                new MaterialCategory("焊剂(Kg)"),
                new MaterialCategory("保护气(瓶)")
            };
            var rode = categories[0];
            var wire = categories[1];
            var flux = categories[2];
            var gas = categories[3];

            foreach (var w in welds)
            {
                foreach (var wd in w.WeldingDataList)
                {
                    string brand = (wd.FillerBrand ?? "").Trim();
                    if (!string.IsNullOrEmpty(brand))
                    {
                        bool isRode = WeldingMaterialCounter.GetMaterialType(brand) == "Rode";
                        (isRode ? rode : wire).Add(brand, wd.FillerSpec);
                    }
                    string fluxBrand = (wd.FluxBrand ?? "").Trim();
                    if (!string.IsNullOrEmpty(fluxBrand)) flux.Add(fluxBrand, "/");
                    string gasBrand = (wd.ShieldingGas ?? "").Trim();
                    if (!string.IsNullOrEmpty(gasBrand)) gas.Add(gasBrand, "/");
                }
            }

            // 清空模板预置的表头（值 + 合并），由下面重建
            foreach (var range in sht.MergedRanges
                         .Where(m => m.RangeAddress.FirstAddress.RowNumber >= 5
                                  && m.RangeAddress.LastAddress.RowNumber <= 7
                                  && m.RangeAddress.FirstAddress.ColumnNumber >= firstCol).ToList())
            {
                range.Unmerge();
            }
            for (int r = 5; r <= 7; r++)
            {
                for (int c = firstCol; c <= lastCol; c++)
                {
                    sht.Cell(r, c).Clear(XLClearOptions.Contents);
                }
            }

            // 重建表头，同时记下每个「牌号+规格」落在哪一列
            int currentCol = firstCol;
            foreach (var cat in categories)
            {
                if (cat.Columns == 0) continue;
                if (currentCol + cat.Columns - 1 > lastCol) break;   // 印刷区放不下，整类不写

                var catRange = sht.Range(5, currentCol, 5, currentCol + cat.Columns - 1);
                catRange.Merge();
                catRange.Value = cat.Name;
                catRange.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
                catRange.Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;

                foreach (var brand in cat.Brands)
                {
                    var gradeRange = sht.Range(6, currentCol, 6, currentCol + brand.Specs.Count - 1);
                    gradeRange.Merge();
                    gradeRange.Value = brand.Name;
                    gradeRange.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
                    gradeRange.Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;

                    for (int i = 0; i < brand.Specs.Count; i++)
                    {
                        sht.Cell(7, currentCol + i).Value = brand.Specs[i];
                        cat.ColOf[brand.Name + "\u0001" + brand.Specs[i]] = currentCol + i;
                    }
                    currentCol += brand.Specs.Count;
                }
            }

            // 焊缝编号 + 按列累加用量（行已按焊缝数扩够，不再截断）
            for (int i = 0; i < welds.Count; i++)
            {
                int row = firstRow + i;

                var w = welds[i];
                sht.Cell(row, "A").Value = w.WeldNo ?? "";
                foreach (var wd in w.WeldingDataList)
                {
                    string brand = (wd.FillerBrand ?? "").Trim();
                    if (!string.IsNullOrEmpty(brand))
                    {
                        bool isRode = WeldingMaterialCounter.GetMaterialType(brand) == "Rode";
                        Accumulate(sht, row, isRode ? rode : wire, brand, wd.FillerSpec,
                            ComputeWeightFor(w, wd, isRode ? "rode" : "wire"));
                    }
                    string fluxBrand = (wd.FluxBrand ?? "").Trim();
                    if (!string.IsNullOrEmpty(fluxBrand))
                    {
                        Accumulate(sht, row, flux, fluxBrand, "/", ComputeWeightFor(w, wd, "flux"));
                    }
                    // 保护气用量无数据来源（GasFlow 是流量，不是瓶数）→ 只占列不填数
                }
            }
        }

        /// <summary>一类焊材：分类名 + 牌号（各自带规格集合）。</summary>
        private sealed class MaterialCategory
        {
            public readonly string Name;
            private readonly List<MaterialBrand> _brands = new List<MaterialBrand>();
            /// <summary>「牌号\u0001规格」→ 列的绝对列号（1-based）。</summary>
            public readonly Dictionary<string, int> ColOf = new Dictionary<string, int>();

            public MaterialCategory(string name) { Name = name; }

            public List<MaterialBrand> Brands { get { return _brands; } }

            public int Columns { get { return _brands.Sum(b => b.Specs.Count); } }

            public void Add(string brand, string spec)
            {
                var b = _brands.FirstOrDefault(x => x.Name == brand);
                if (b == null) { b = new MaterialBrand(brand); _brands.Add(b); }
                b.AddSpec(spec);
            }
        }

        private sealed class MaterialBrand
        {
            public readonly string Name;
            private readonly List<string> _specs = new List<string>();

            public MaterialBrand(string name) { Name = name; }

            public List<string> Specs { get { return _specs; } }

            public void AddSpec(string spec)
            {
                string s = (spec ?? "").Trim();
                if (string.IsNullOrEmpty(s)) s = "/";   // 无规格（焊剂/保护气）也占一列
                if (!_specs.Contains(s)) _specs.Add(s);
            }
        }

        /// <summary>按「牌号+规格」定位列并累加；找不到说明该列没排进印刷区，静默跳过。</summary>
        private static void Accumulate(IXLWorksheet sht, int row, MaterialCategory cat,
            string brand, string spec, double amount)
        {
            if (amount <= 0) return;
            string s = (spec ?? "").Trim();
            if (string.IsNullOrEmpty(s)) s = "/";

            int col;
            if (!cat.ColOf.TryGetValue(brand + "\u0001" + s, out col))
            {
                // 规格写法与登记时不一致（如 φ4.0 / 4.0）时退回该牌号的第一列
                var kv = cat.ColOf.FirstOrDefault(x => x.Key.StartsWith(brand + "\u0001"));
                if (kv.Key == null) return;
                col = kv.Value;
            }

            double oldVal;
            double.TryParse(sht.Cell(row, col).GetString(), out oldVal);
            sht.Cell(row, col).Value = oldVal + Math.Round(amount, 3);
        }

        /// <summary>按焊材类型计算金属重量(Kg)，再转实际用量。</summary>
        private static double ComputeWeightFor(WeldDataModel w, WeldingDataModel wd, string type)
        {
            double metal;
            // 忽略大小写判定 Ct（兼容 ct-/CT-/Ct- 写法）
            if (!string.IsNullOrEmpty(w.WeldNo) && w.WeldNo.IndexOf("Ct", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                metal = WeldingMaterialCounter.ComputeMetalWeight(
                    ToStr(w.Diameter), ToStr(w.TubeCount));
            }
            else
            {
                metal = WeldingMaterialCounter.ComputeMetalWeight(
                    // 复合板按总厚（覆层+基层）算金属量
                    w.WeldNo, wd.Method, ToStr(w.GetTotalThickness()), ToStr(w.Diameter), ToStr(w.Length));
            }

            return WeldingMaterialCounter.ComputeConsumption(
                type == "rode" ? "Rode" : type == "flux" ? "Flux" : "Wire", metal);
        }

        private static string ToStr(double? v)
        {
            return v.HasValue ? v.Value.ToString() : "";
        }
        #endregion

        #region 焊接工艺卡

        /// <summary>一页工艺卡：一条焊缝的一段焊道（焊道超过 8 道时该焊缝续页）。</summary>
        private sealed class CardPage
        {
            public WeldDataModel Weld;
            public List<WeldingDataModel> Rows;
        }

        private static List<CardPage> BuildCardPages(List<WeldDataModel> welds)
        {
            var pages = new List<CardPage>();
            foreach (var w in welds)
            {
                var rows = w.WeldingDataList ?? new List<WeldingDataModel>();
                if (rows.Count == 0)
                {
                    pages.Add(new CardPage { Weld = w, Rows = new List<WeldingDataModel>() });
                    continue;
                }
                for (int i = 0; i < rows.Count; i += CardRowsPerPage)
                {
                    pages.Add(new CardPage
                    {
                        Weld = w,
                        Rows = rows.Skip(i).Take(CardRowsPerPage).ToList()
                    });
                }
            }
            return pages;
        }

        /// <summary>
        /// 该焊道有没有电流基值（脉冲焊 / 换热管-管板）。有基值才需要把「焊接电流」
        /// 拆成基值与峰值两列 —— 与焊缝编号里是否含 Ct 无关，看数据本身。
        /// </summary>
        private static bool HasBaseCurrent(WeldingDataModel wd)
            => !string.IsNullOrWhiteSpace(wd.CurrentBaseMin) || !string.IsNullOrWhiteSpace(wd.CurrentBaseMax);

        /// <summary>
        /// 有基值的页：只把 **G:H 的数据行**拆成两列（G=基值、H=峰值）。
        ///
        /// <para>表头第 11 行的 <c>G11:H11</c> **保持合并**（2026-11-27 用户口径）——
        /// 合并格里仍是「焊接电流 Amps.(A)」，由 <see cref="AppendBasePeakHeader"/> 在格内
        /// 另起一行写「基值  峰值」，这样左右两个数据列与表头文字顺序一一对应。
        /// 之前是连表头一起拆，表头被切成两个窄格，反而看不出是一栏。</para>
        /// </summary>
        private static void SplitPageCurrentColumns(IXLWorksheet sht, int top, int rowCount)
        {
            for (int k = 0; k < rowCount; k++)
            {
                int r = top + CardDataFirstRow + k;
                foreach (var m in sht.MergedRanges
                             .Where(x => x.RangeAddress.FirstAddress.RowNumber == r
                                         && x.RangeAddress.FirstAddress.ColumnNumber == 7
                                         && x.RangeAddress.LastAddress.ColumnNumber == 8)
                             .ToList())
                {
                    sht.Range(m.RangeAddress.ToString()).Unmerge();
                }
            }
        }

        /// <summary>G/H 各给 7 个字符宽 —— 模板默认 4.9，装不下「165~175」。</summary>
        private static void WidenCurrentColumns(IXLWorksheet sht)
        {
            sht.Columns("G:H").Width = 7;
        }

        /// <summary>在「焊接电流」表头格内追加一行「基值  峰值」（格仍合并，只是多一行文字）。</summary>
        private static void AppendBasePeakHeader(IXLWorksheet sht, int headerRow)
        {
            var cell = sht.Cell(headerRow, 7);
            string text = cell.GetString();
            if (text.IndexOf("基值", StringComparison.Ordinal) >= 0) return;
            cell.Value = text + "\n基值  峰值";
        }

        /// <summary>
        /// 钨极直径按图样写法输出「φ2.4」。
        /// 库里存数值文本（2.4），φ 是显示格式，只在导出时拼 —— 否则回读、比较、
        /// 报告其它位置都要先剥掉这个符号。已经带 φ/Φ/Ø 的不重复加。
        /// </summary>
        private static string PhiText(string value)
        {
            string s = (value ?? "").Trim();
            if (s.Length == 0) return "";
            char c0 = s[0];
            if (c0 == 'φ' || c0 == 'Φ' || c0 == 'Ø' || c0 == 'ø') return s;
            if ((c0 >= '0' && c0 <= '9') || c0 == '.') return "φ" + s;
            return s;
        }

        /// <summary>
        /// 写工艺卡：一页 20 行，页首 = <c>页序号×20 + 1</c>；表头 4..10，数据 12..19。
        /// 每页都重复产品编号/接头编号/焊工/材质/评定编号与页码，续页只换焊道。
        /// </summary>
        private static void WriteWpsCards(IXLWorksheet sht, ProductInfoModel product,
            List<CardPage> pages, string wpsNo, WpsPageNumbers pageOf)
        {
            // 只要整份工艺卡里出现基值，就把 G/H 列宽放大（列宽是全表属性，不能逐页设）
            bool anyBase = pages.Any(p => p.Rows.Any(HasBaseCurrent));
            if (anyBase) WidenCurrentColumns(sht);

            for (int p = 0; p < pages.Count; p++)
            {
                var page = pages[p];
                var w = page.Weld;
                int top = p * PageRowCount;              // 页首之上已排的行数
                int headerRow = top + CardHeaderRow;     // 页内第 4 行

                // 每页自己的页码（页内第 2 行：L2 共 M 页、N2 第 N 页）
                sht.Cell(top + 2, "L").Value = "共" + pageOf.Total + "页";
                sht.Cell(top + 2, "N").Value = "第" + (pageOf.CardFirstPage + p) + "页";

                sht.Cell(headerRow, "C").Value = product.ProductNumber ?? "";
                sht.Cell(headerRow, "E").Value = w.WeldNo ?? "";
                var welder = w.WeldingDataList.FirstOrDefault(x => !string.IsNullOrEmpty(x.WelderCode));
                sht.Cell(headerRow, "G").Value = welder != null ? welder.WelderCode ?? "" : "";
                // 复合板写「覆层+基层」（如 S30408+16MnIII）；普通板仍是材质1/材质2 两行
                sht.Cell(headerRow, "K").Value = w.GetMaterialText();
                sht.Cell(headerRow, "M").Value = string.Join("/", w.WeldingDataList
                    .Select(x => x.PQRNo).Where(s => !string.IsNullOrEmpty(s)).Distinct());

                sht.Cell(top + CardMetaFirstRow, "H").Value = w.Part ?? "";
                var ndt = new List<string>();
                if (!string.IsNullOrEmpty(w.RTText)) ndt.Add("RT:" + w.RTText);
                if (!string.IsNullOrEmpty(w.UTText)) ndt.Add("UT:" + w.UTText);
                if (!string.IsNullOrEmpty(w.MTText)) ndt.Add("MT:" + w.MTText);
                if (!string.IsNullOrEmpty(w.PTText)) ndt.Add("PT:" + w.PTText);
                sht.Cell(top + CardMetaFirstRow + 1, "H").Value = string.Join("；", ndt);
                sht.Cell(top + CardMetaFirstRow + 2, "H").Value = "/";
                sht.Cell(top + CardMetaFirstRow + 3, "H").Value = "<150℃";
                sht.Cell(top + CardMetaFirstRow + 4, "H").Value = w.NeedHeatTreatment() ? "进行消应力热处理" : "/";
                sht.Cell(top + CardMetaFirstRow + 5, "H").Value = "/";

                // 「基值 / 峰值」只在有基值的页出现；没有基值的页保持原样（一列电流）
                bool pageHasBase = page.Rows.Any(HasBaseCurrent);
                if (pageHasBase)
                {
                    SplitPageCurrentColumns(sht, top, page.Rows.Count);
                    AppendBasePeakHeader(sht, top + CardParamHeaderRow);
                }

                for (int k = 0; k < page.Rows.Count; k++)
                {
                    var wd = page.Rows[k];
                    int r = top + CardDataFirstRow + k;
                    sht.Cell(r, "A").Value = wd.Layer ?? "";
                    sht.Cell(r, "B").Value = wd.Pass ?? "";
                    sht.Cell(r, "C").Value = wd.Method ?? "";
                    sht.Cell(r, "D").Value = wd.FillerBrand ?? "";
                    sht.Cell(r, "E").Value = wd.FillerSpec ?? "";

                    // F 列：电源种类及极性（界面录入值，随焊道落 wps_process.current_type）
                    sht.Cell(r, "F").Value = (wd.PowerPolarity ?? "").Trim();

                    // 焊接电流：有基值时 G=基值、H=峰值（与表头「基值  峰值」左右一致）；
                    // 没有基值就一列电流（G:H 仍合并）。数据源：pqr_process.welding_current_*
                    if (pageHasBase)
                    {
                        sht.Cell(r, "G").Value = HasBaseCurrent(wd)
                            ? RangeText(wd.CurrentBaseMin, wd.CurrentBaseMax)
                            : "";
                        sht.Cell(r, "H").Value = RangeText(wd.CurrentMin, wd.CurrentMax);
                    }
                    else
                    {
                        sht.Cell(r, "G").Value = RangeText(wd.CurrentMin, wd.CurrentMax);
                    }
                    sht.Cell(r, "I").Value = RangeText(wd.VoltageMin, wd.VoltageMax);
                    sht.Cell(r, "J").Value = RangeText(wd.SpeedMin, wd.SpeedMax);
                    sht.Cell(r, "K").Value = PhiText(wd.TungstenDiameter);
                    // L 表头是「保护气体 (L/min)」→ 只放流量；气体**种类**进备注 N（2026-11-27 用户口径）
                    sht.Cell(r, "L").Value = (wd.GasFlow ?? "").Trim();
                    sht.Cell(r, "N").Value = (wd.ShieldingGas ?? "").Trim();
                }
            }
        }
        #endregion

        #region 节点图插入
        /// <summary>
        /// 按候选路径顺序找图并插入对应工艺卡页的节点图区（A5:E10）。
        ///
        /// <para>
        /// **等比缩放进图片区**（2026-11-27 补回）：此前直接按原始像素尺寸贴图，扫描件动辄
        /// 2000px 宽，会压到右侧参数栏和下一页。现在按该页 A5:E10 的实际宽高（列宽换算成像素、
        /// 行高由磅换算成像素）等比缩放并居中 —— 与旧 Interop 版"设高宽"的效果一致，
        /// ClosedXML 本身支持 <c>IXLPicture.Width/Height</c>，不是能力不够。
        /// </para>
        ///
        /// <para>
        /// **同一条焊缝只插一次**：工艺参数控制在 8 行内、现实中不会续页；万一焊道多了要续页，
        /// 续页也不再重复贴同一张图（按 <see cref="CardPage.Weld"/> 的引用去重）。
        /// </para>
        /// </summary>
        private static void InsertNodePictures(IXLWorksheet sht, List<CardPage> pages,
            string pictureDir, IList<NodePictureType> nodeTypes)
        {
            if (string.IsNullOrEmpty(pictureDir) || !Directory.Exists(pictureDir)) return;

            var insertedWelds = new HashSet<WeldDataModel>();
            for (int p = 0; p < pages.Count; p++)
            {
                var weld = pages[p].Weld;
                if (weld != null && !insertedWelds.Add(weld)) continue;   // 续页：跳过

                string picPath = FindPicture(pictureDir, weld, nodeTypes);
                if (string.IsNullOrEmpty(picPath) || !File.Exists(picPath)) continue;
                try
                {
                    var pic = sht.AddPicture(picPath);
                    int firstRow = p * PageRowCount + CardPictureFirstRow;

                    // 图片区像素尺寸：列宽是"字符宽"，按 Calibri 11 的 7px/字符 + 5px 边距换算；
                    // 行高单位是磅（1pt = 96/72 px）。
                    int boxW = 0;
                    for (int c = 1; c <= CardPictureColumnCount; c++)
                    {
                        boxW += (int)Math.Round(sht.Column(c).Width * 7 + 5);
                    }
                    int boxH = 0;
                    for (int r = firstRow; r < firstRow + CardPictureRowCount; r++)
                    {
                        boxH += (int)Math.Round(sht.Row(r).Height * 96.0 / 72.0);
                    }

                    var anchor = sht.Cell(firstRow, 1);

                    // **必须先 MoveTo 再设尺寸**：ClosedXML 在图片尚无锚点（Placement=MoveAndSize）时，
                    // 设 Width/Height 会抛「To set the width, the placement should be FreeFloating or Move」。
                    // 先定位到 A5 建立锚点，再缩放到图片区，最后带偏移量重新定位做居中。
                    pic.MoveTo(anchor);
                    if (boxW > 0 && boxH > 0 && pic.OriginalWidth > 0 && pic.OriginalHeight > 0)
                    {
                        double scale = Math.Min(
                            (double)boxW / pic.OriginalWidth,
                            (double)boxH / pic.OriginalHeight);
                        int w = Math.Max(1, (int)Math.Round(pic.OriginalWidth * scale));
                        int h = Math.Max(1, (int)Math.Round(pic.OriginalHeight * scale));
                        pic.Width = w;
                        pic.Height = h;
                        // 居中放置在图片区内（MoveTo 的偏移单位是像素）
                        pic.MoveTo(anchor, Math.Max(0, (boxW - w) / 2), Math.Max(0, (boxH - h) / 2));
                    }
                }
                catch
                {
                    // 图片插入失败不影响主流程
                }
            }
        }

        /// <summary>
        /// 按候选顺序找图：人工指定 → v2 精确图 → v2 通用图 _any → v1 老图 → _legacy 老图。
        /// 每个候选先试原扩展名，再换 png/jpeg/bmp（图库实际存 png 也能命中）。
        /// </summary>
        private static string FindPicture(string dir, WeldDataModel w, IList<NodePictureType> nodeTypes)
        {
            var candidates = NodePictureNaming.GetCandidates(w, NodePictureNaming.ResolveCode(w, nodeTypes), nodeTypes);
            foreach (var candidate in candidates)
            {
                if (string.IsNullOrEmpty(candidate)) continue;

                string full = Path.Combine(dir, candidate);
                if (File.Exists(full)) return full;

                string baseName = candidate;
                if (baseName.EndsWith(".jpg", StringComparison.OrdinalIgnoreCase))
                {
                    baseName = baseName.Substring(0, baseName.Length - 4);
                }
                foreach (var ext in new[] { ".png", ".jpg", ".jpeg", ".bmp" })
                {
                    string p = Path.Combine(dir, baseName + ext);
                    if (File.Exists(p)) return p;
                }
            }
            return null;
        }
        #endregion
    }
}
