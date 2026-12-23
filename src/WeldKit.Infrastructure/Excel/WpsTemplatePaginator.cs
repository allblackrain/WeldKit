using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Spreadsheet;
using Xdr = DocumentFormat.OpenXml.Drawing.Spreadsheet;

namespace WeldKit.Infrastructure.Excel
{
    /// <summary>
    /// 把「一页 = 固定行数」的模板工作表按需克隆成多页（**同一 Sheet 内纵向堆叠**）。
    ///
    /// <para>
    /// 做法与受压卡的 <c>PressureCardTemplateExporter.Rebuild</c> 同源：把模板页的行块
    /// （含行高、单元格样式）、合并格、页眉图形锚点整体 Clone，行号统一偏移；
    /// 每页末尾补一个手动分页符，保证打印时正好一页一张。
    /// </para>
    /// <para>
    /// **为什么不复制工作表**：本表单是"一套文件 6 张固定表"，复制 Sheet 会让 Tab 数量随焊缝数增长，
    /// 打印要在对话框里勾一堆表，页码引用还要跨表改；同 Sheet 堆叠后 Tab 恒为 6 个，
    /// 打印自然连页，页码就是一个格子的数字。
    /// </para>
    /// </summary>
    internal static class WpsTemplatePaginator
    {
        /// <summary>
        /// 把 <paramref name="sheetName"/> 的首页行块（第 1..<paramref name="pageRowCount"/> 行）
        /// 克隆到共 <paramref name="pages"/> 页。页数 1 时不做任何事。
        /// </summary>
        public static void Paginate(string workbookPath, string sheetName, int pageRowCount, int pages)
        {
            if (pages <= 1 || pageRowCount <= 0) return;

            using (var doc = SpreadsheetDocument.Open(workbookPath, true))
            {
                var book = doc.WorkbookPart;
                var sheet = book.Workbook.Sheets.Elements<Sheet>()
                    .FirstOrDefault(s => s.Name != null && s.Name.Value == sheetName);
                if (sheet == null) return;   // 模板里没这张表：交给调用方的写入逻辑报错

                var part = (WorksheetPart)book.GetPartById(sheet.Id);
                var ws = part.Worksheet;
                var sheetData = ws.GetFirstChild<SheetData>();
                if (sheetData == null) return;

                var pageRows = sheetData.Elements<Row>()
                    .Where(r => (int)(r.RowIndex?.Value ?? 0) >= 1
                             && (int)(r.RowIndex?.Value ?? 0) <= pageRowCount)
                    .OrderBy(r => r.RowIndex.Value)
                    .ToList();
                if (pageRows.Count == 0) return;

                // 模板已经有多页（重复导出/模板本身带示例页）：只按首页行块克隆，多余行先移除
                foreach (var extra in sheetData.Elements<Row>()
                             .Where(r => (int)(r.RowIndex?.Value ?? 0) > pageRowCount).ToList())
                {
                    extra.Remove();
                }

                var mergeCells = ws.GetFirstChild<MergeCells>();
                var pageMerges = mergeCells == null
                    ? new List<MergeCell>()
                    : mergeCells.Elements<MergeCell>()
                        .Where(m => InPage(m.Reference?.Value, pageRowCount)).ToList();
                if (mergeCells != null)
                {
                    foreach (var m in mergeCells.Elements<MergeCell>().ToList())
                    {
                        if (!pageMerges.Contains(m)) m.Remove();
                    }
                }

                for (int p = 1; p < pages; p++)
                {
                    int delta = p * pageRowCount;
                    foreach (var src in pageRows)
                    {
                        var clone = (Row)src.CloneNode(true);
                        clone.RowIndex = (uint)((int)(src.RowIndex?.Value ?? 0) + delta);
                        foreach (var cell in clone.Elements<Cell>())
                        {
                            cell.CellReference = ShiftRow(cell.CellReference?.Value, delta);
                        }
                        sheetData.Append(clone);
                    }
                    foreach (var m in pageMerges)
                    {
                        var clone = (MergeCell)m.CloneNode(true);
                        clone.Reference = ShiftRange(m.Reference?.Value, delta);
                        mergeCells?.Append(clone);
                    }
                }
                if (mergeCells != null)
                {
                    mergeCells.Count = (uint)mergeCells.Elements<MergeCell>().Count();
                }

                AddPageBreaks(ws, pageRowCount, pages);
                CloneHeaderDrawings(part, pageRowCount, pages);
                ws.Save();
            }
        }

        /// <summary>
        /// 重排每张工作表 drawing 里的图形 id。
        ///
        /// <para>
        /// 模板本身有一处 cNvPr id 重复（「焊接工艺技术要求」的图片形状），ClosedXML 保存后会把
        /// 它再复制一份、id 冲突更明显，Excel 打开可能提示"修复"。这里按 drawing 内唯一重新编号，
        /// 图片关系是走 r:embed，不受 id 影响。
        /// </para>
        /// </summary>
        public static void NormalizeDrawingIds(string workbookPath)
        {
            using (var doc = SpreadsheetDocument.Open(workbookPath, true))
            {
                var book = doc.WorkbookPart;
                if (book == null) return;
                foreach (var part in book.GetPartsOfType<WorksheetPart>())
                {
                    var drawings = part.DrawingsPart;
                    var root = drawings?.WorksheetDrawing;
                    if (root == null) continue;

                    // 按 LocalName 认 cNvPr：xdr:cNvPr 的元素类型由 schema 决定，
                    // 用强类型 Descendants 在部分文件上取不到，这里以名字为准
                    uint id = 1;
                    foreach (var el in root.Descendants())
                    {
                        if (el.LocalName != "cNvPr") continue;
                        el.SetAttribute(new OpenXmlAttribute("", "id", "", id.ToString(CultureInfo.InvariantCulture)));
                        id++;
                    }
                    root.Save();
                }
            }
        }

        /// <summary>每页末尾一个手动分页符（第 20、40… 行之后断页）。</summary>
        private static void AddPageBreaks(Worksheet ws, int pageRowCount, int pages)
        {
            var breaks = ws.GetFirstChild<RowBreaks>();
            if (breaks == null)
            {
                breaks = new RowBreaks();
                // schema 顺序：rowBreaks 在 pageSetup/headerFooter 之后、colBreaks/drawing 之前
                var next = ws.ChildElements.FirstOrDefault(e =>
                    e is ColumnBreaks || e is CustomProperties || e is CellWatches ||
                    e is IgnoredErrors || e is Drawing || e is LegacyDrawing ||
                    e is LegacyDrawingHeaderFooter || e is Picture || e is OleObjects ||
                    e is Controls || e is WebPublishItems || e is TableParts ||
                    e is WorksheetExtensionList);
                if (next != null) ws.InsertBefore(breaks, next);
                else ws.Append(breaks);
            }
            foreach (var old in breaks.Elements<Break>().ToList()) old.Remove();

            for (int p = 1; p < pages; p++)
            {
                breaks.Append(new Break
                {
                    Id = (uint)(p * pageRowCount),
                    Max = (uint)16383,
                    ManualPageBreak = true
                });
            }
            breaks.Count = (uint)breaks.Elements<Break>().Count();
            breaks.ManualBreakCount = (uint)breaks.Elements<Break>().Count();
        }

        /// <summary>
        /// 页眉里的公司 LOGO（模板是"矩形+图片填充"或图片锚点）也要每页一份：
        /// 复制锚点并把 from/to 的行号整体下移一页。只复制**首页行块内**的锚点，
        /// 节点图之类由 ClosedXML 填值时单独插。
        /// </summary>
        private static void CloneHeaderDrawings(WorksheetPart part, int pageRowCount, int pages)
        {
            var drawings = part.DrawingsPart;
            if (drawings == null) return;
            var root = drawings.WorksheetDrawing;
            if (root == null) return;

            var headers = root.ChildElements.Where(e =>
            {
                if (e is Xdr.TwoCellAnchor tc)
                    return RowOf(tc.ToMarker?.RowId?.Text) < pageRowCount;
                if (e is Xdr.OneCellAnchor oc)
                    return RowOf(oc.FromMarker?.RowId?.Text) < pageRowCount;
                return false;
            }).ToList();

            for (int p = 1; p < pages; p++)
            {
                int delta = p * pageRowCount;
                foreach (var src in headers)
                {
                    var clone = src.CloneNode(true);
                    if (clone is Xdr.TwoCellAnchor tc)
                    {
                        ShiftMarker(tc.FromMarker, delta);
                        ShiftMarker(tc.ToMarker, delta);
                    }
                    else if (clone is Xdr.OneCellAnchor oc)
                    {
                        ShiftMarker(oc.FromMarker, delta);
                    }
                    root.Append(clone);
                }
            }
        }

        private static void ShiftMarker(Xdr.MarkerType marker, int delta)
        {
            if (marker?.RowId == null) return;
            int row = int.Parse(marker.RowId.Text, CultureInfo.InvariantCulture);
            marker.RowId.Text = (row + delta).ToString(CultureInfo.InvariantCulture);
        }

        /// <summary>"C12" → "C32"（行号加 delta；$ 绝对引用一并保留）。</summary>
        private static string ShiftRow(string reference, int delta)
        {
            if (string.IsNullOrEmpty(reference)) return reference;
            int i = reference.Length;
            while (i > 0 && char.IsDigit(reference[i - 1])) i--;
            if (i == reference.Length) return reference;   // 没有行号
            int row = int.Parse(reference.Substring(i), CultureInfo.InvariantCulture);
            return reference.Substring(0, i) + (row + delta).ToString(CultureInfo.InvariantCulture);
        }

        /// <summary>"A5:N5" → "A25:N25"。</summary>
        private static string ShiftRange(string reference, int delta)
        {
            if (string.IsNullOrEmpty(reference)) return reference;
            var parts = reference.Split(':');
            if (parts.Length == 2) return ShiftRow(parts[0], delta) + ":" + ShiftRow(parts[1], delta);
            return ShiftRow(reference, delta);
        }

        /// <summary>合并格完全落在首页行块内（跨页合并的不管，模板里没有）。</summary>
        private static bool InPage(string reference, int pageRowCount)
        {
            if (string.IsNullOrEmpty(reference)) return false;
            var parts = reference.Split(':');
            if (parts.Length != 2) return false;
            int start = RowOf(parts[0]), end = RowOf(parts[1]);
            return start >= 1 && end <= pageRowCount;
        }

        private static int RowOf(string text)
        {
            int direct;
            if (int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out direct)) return direct;
            return RowOfReference(text);
        }

        private static int RowOfReference(string reference)
        {
            if (string.IsNullOrEmpty(reference)) return 0;
            int i = reference.Length;
            while (i > 0 && char.IsDigit(reference[i - 1])) i--;
            int row;
            return int.TryParse(reference.Substring(i), NumberStyles.Integer,
                CultureInfo.InvariantCulture, out row) ? row : 0;
        }
    }
}
