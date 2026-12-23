using System;
using ClosedXML.Excel;

namespace WeldKit.Infrastructure.Excel
{
    /// <summary>
    /// 代码内置生成标准 WPS 工作簿（6 张表），坐标与 <see cref="ClosedXmlWpsExporter"/> 严格一致。
    ///
    /// <para>
    /// 开源版不附带企业受控表单：导出时由本类即时生成一份干净的标准版式，
    /// 使 WPS 导出开箱可用；需要套用企业受控表单时，仍可在界面选择自有模板，
    /// 导出器会按同一套坐标写值（坐标常量集中在 ClosedXmlWpsExporter 顶部）。
    /// </para>
    /// </summary>
    internal static class WpsTemplateBuilder
    {
        private const int PageRowCount = 20;
        private const string SheetCover = "封面";
        private const string SheetSketch = "接头编号示意图";
        private const string SheetJoint = "接头编号表";
        private const string SheetMaterial = "焊接材料汇总表";
        private const string SheetRequirement = "焊接工艺技术要求";
        private const string SheetCard = "焊接工艺卡";

        public static void Create(string path)
        {
            using (var wb = new XLWorkbook())
            {
                BuildCover(wb.AddWorksheet(SheetCover));
                BuildSimplePage(wb.AddWorksheet(SheetSketch), "接头编号示意图", "O2", "M2",
                    "本页引用封面产品信息；企业受控表单可在此附接头示意图。", 15, 12);
                BuildJointList(wb.AddWorksheet(SheetJoint));
                BuildMaterialSummary(wb.AddWorksheet(SheetMaterial));
                BuildSimplePage(wb.AddWorksheet(SheetRequirement), "焊接工艺技术要求", "O2", "M2",
                    "焊接工艺技术要求按企业质量体系填写。", 20, 14);
                BuildWpsCard(wb.AddWorksheet(SheetCard));

                foreach (var ws in wb.Worksheets)
                {
                    ws.PageSetup.PageOrientation = XLPageOrientation.Landscape;
                    ws.PageSetup.PaperSize = XLPaperSize.A4Paper;
                    ws.PageSetup.FitToPages(1, 0);
                }
                wb.SaveAs(path);
            }
        }

        private static void Title(IXLWorksheet sht, string text, int lastCol = 15)
        {
            sht.Range(1, 1, 1, lastCol).Merge();
            var c = sht.Cell(1, 1);
            c.Value = text;
            c.Style.Font.Bold = true;
            c.Style.Font.FontSize = 16;
            c.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
            c.Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;
            sht.Row(1).Height = 34;
        }

        private static void Box(IXLWorksheet sht, int r1, int c1, int r2, int c2)
        {
            var range = sht.Range(r1, c1, r2, c2);
            range.Style.Border.OutsideBorder = XLBorderStyleValues.Thin;
            range.Style.Border.InsideBorder = XLBorderStyleValues.Thin;
            range.Style.Font.FontName = "微软雅黑";
            range.Style.Font.FontSize = 10;
        }

        private static void BuildCover(IXLWorksheet sht)
        {
            Title(sht, "焊接工艺规程  WPS", 10);
            sht.Range(3, 1, 3, 10).Merge().Value = "WELDING PROCEDURE SPECIFICATION";
            sht.Cell(3, 1).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
            sht.Cell(3, 1).Style.Font.FontColor = XLColor.Gray;

            var items = new (string Label, string Cell)[]
            {
                ("规程编号 WPS No.", "G20"),
                ("产品编号 Job No.", "G23"),
                ("图号 Drawing No.", "G26"),
                ("名称 Name", "G29"),
                ("容器类别 Category", "G32")
            };
            foreach (var (label, cell) in items)
            {
                int row = sht.Cell(cell).Address.RowNumber;
                sht.Cell(row, 2).Value = label;
                sht.Cell(row, 2).Style.Font.Bold = true;
                sht.Range(row, 2, row, 7).Style.Border.BottomBorder = XLBorderStyleValues.Thin;
                sht.Row(row).Height = 26;
            }
            sht.Columns("B").Width = 22;
            sht.Columns("G").Width = 28;
            sht.Columns("H:J").Width = 12;

            sht.Range(37, 2, 37, 10).Merge().Value = "编制 / 审核 / 批准：________________   日期：________________";
            sht.Cell(37, 2).Style.Font.FontSize = 10;
        }

        private static void BuildSimplePage(IXLWorksheet sht, string title, string pageCell, string totalCell,
            string note, int contentRows, int contentCols)
        {
            Title(sht, title);
            sht.Cell(totalCell).Value = "共1页";
            sht.Cell(pageCell).Value = "第1页";
            sht.Range(4, 2, 4 + contentRows, 1 + contentCols).Merge().Value = note;
            Box(sht, 4, 2, 4 + contentRows, 1 + contentCols);
            for (int c = 2; c <= 1 + contentCols; c++) sht.Column(c).Width = 12;
        }

        private static void BuildJointList(IXLWorksheet sht)
        {
            Title(sht, "接头编号表", 15);
            sht.Cell("M2").Value = "共1页";
            sht.Cell("O2").Value = "第1页";

            var headers = new (string Col, string Text)[]
            {
                ("A", "接头编号"), ("B", "部件"), ("C", "页数"), ("D", "评定编号"),
                ("E", "焊接方法"), ("F", "材质"), ("G", "焊工代号"),
                ("H", "规格"), ("I", "数量"), ("J", "无损检测"), ("K", "备注")
            };
            foreach (var (col, text) in headers)
            {
                sht.Cell(col + "4").Value = text;
                sht.Cell(col + "4").Style.Font.Bold = true;
                sht.Cell(col + "4").Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
            }
            sht.Row(4).Height = 30;

            Box(sht, 4, 1, 19, 11);
            sht.Range("G5:G19").Style.Alignment.WrapText = true;
            for (int r = 5; r <= 19; r++) sht.Row(r).Height = 24;
            sht.Row(20).Height = 26;
            sht.Range("B20:K20").Merge().Value = "编制：________    审核：________    批准：________";

            sht.Columns("A").Width = 12;
            sht.Columns("B").Width = 10;
            sht.Columns("C").Width = 10;
            sht.Columns("D").Width = 16;
            sht.Columns("E").Width = 12;
            sht.Columns("F").Width = 14;
            sht.Columns("G").Width = 24;
            sht.Columns("H").Width = 12;
            sht.Columns("I").Width = 9;
            sht.Columns("J").Width = 22;
            sht.Columns("K").Width = 12;
        }

        private static void BuildMaterialSummary(IXLWorksheet sht)
        {
            Title(sht, "焊接材料汇总表", 24);
            sht.Cell("T2").Value = "共1页";
            sht.Cell("W2").Value = "第1页";

            sht.Cell("A5").Value = "焊缝编号";
            sht.Cell("A5").Style.Font.Bold = true;
            sht.Range("A5:A7").Merge();
            Box(sht, 5, 1, 30, 24);
            for (int r = 5; r <= 7; r++) sht.Row(r).Height = 22;
            for (int r = 8; r <= 30; r++) sht.Row(r).Height = 20;
            for (int c = 3; c <= 24; c++)
            {
                string col = sht.Cell(31, c).Address.ColumnLetter;
                sht.Cell(31, c).FormulaA1 = "SUM(" + col + "8:" + col + "30)";
            }
            Box(sht, 31, 1, 31, 24);
            sht.Cell(31, 1).Value = "合计";
            sht.Cell(31, 1).Style.Font.Bold = true;
            sht.Row(31).Height = 22;
            sht.Range("A32:X32").Merge().Value = "编制：________    审核：________    批准：________";
            sht.Row(32).Height = 24;

            sht.Columns("A").Width = 14;
            for (int c = 3; c <= 24; c++) sht.Column(c).Width = 10;
        }

        private static void BuildWpsCard(IXLWorksheet sht)
        {
            Title(sht, "焊接工艺卡", 14);
            sht.Cell("L2").Value = "共1页";
            sht.Cell("N2").Value = "第1页";

            // 页内第 4 行：表头（导出器写 C/E/G/K/M）
            // 标签写在值列的左侧一格：导出器写 C/E/G/K/M
            var hdr = new (string Col, string Text)[]
            {
                ("B", "产品编号"), ("D", "接头编号"), ("F", "焊工代号"),
                ("J", "材质"), ("L", "评定编号")
            };
            foreach (var (col, text) in hdr)
                if (!string.IsNullOrEmpty(text)) sht.Cell(col + "4").Value = text;
            sht.Row(4).Height = 24;
            Box(sht, 4, 1, 4, 14);

            // 节点图区 A5:E10（合并格），右侧 F 列标签 + H 列元数据值（导出器写 H5..H10）
            sht.Range("A5:E10").Merge();
            var labels = new[] { "焊接位置", "无损检测", "预热温度", "层间温度", "焊后热处理", "其他" };
            for (int i = 0; i < labels.Length; i++)
            {
                sht.Cell(5 + i, 6).Value = labels[i];
                sht.Row(5 + i).Height = 24;
            }
            Box(sht, 5, 6, 10, 14);

            // 第 11 行：参数表头（G11:H11 保持合并，导出器按需要拆分数据行）
            var param = new (string Col, string Text)[]
            {
                ("A", "层"), ("B", "道"), ("C", "焊接方法"), ("D", "焊材牌号"),
                ("E", "规格"), ("F", "电源极性"), ("G", "焊接电流 Amps.(A)"),
                ("I", "电弧电压 (V)"), ("J", "焊接速度"), ("K", "钨极直径"),
                ("L", "保护气体 (L/min)"), ("M", "极性/备注"), ("N", "保护气体")
            };
            foreach (var (col, text) in param) sht.Cell(col + "11").Value = text;
            sht.Range("G11:H11").Merge();
            foreach (var col in new[] { "A", "B", "C", "D", "E", "F", "G", "I", "J", "K", "L", "M", "N" })
                sht.Cell(col + "11").Style.Alignment.WrapText = true;
            sht.Row(11).Height = 34;
            Box(sht, 11, 1, 11, 14);

            // 第 12..19 行：8 道焊道数据区，G:H 每行合并（有基值电流时由导出器拆开）
            Box(sht, 12, 1, 19, 14);
            for (int r = 12; r <= 19; r++)
            {
                sht.Range(r, 7, r, 8).Merge();
                sht.Row(r).Height = 22;
            }
            sht.Row(20).Height = 24;
            sht.Range("A20:N20").Merge().Value = "施焊：________    记录：________    检验：________";

            var widths = new[] { 7, 7, 12, 12, 10, 10, 7, 7, 10, 10, 10, 12, 10, 12 };
            for (int c = 1; c <= widths.Length; c++) sht.Column(c).Width = widths[c - 1];
        }
    }
}
