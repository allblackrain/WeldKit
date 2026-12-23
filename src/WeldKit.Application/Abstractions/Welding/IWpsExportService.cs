using System;
using System.Collections.Generic;
using System.Linq;

namespace WeldKit.Application.Abstractions.Welding
{
    /// <summary>
    /// 焊接工艺规程(WPS) 导出端口（替代原 WpsExcelExporter 的 Interop 直写当前工作簿）。
    /// 实现：Infrastructure/Excel/ClosedXmlWpsExporter（ClosedXML 写值 + OpenXML 分页）。
    /// </summary>
    public interface IWpsExportService
    {
        /// <summary>
        /// 将 WPS 数据写入工作簿。
        /// <para>2026-11-27 起允许 <paramref name="templatePath"/> 与 <paramref name="outputPath"/> 相同：
        /// 用户选哪个工作簿就直接写进去，不再"先选模板、再另存到别处"。</para>
        /// 写入内容：封面、接头编号表、焊接材料汇总表、焊接工艺卡（示意图与技术要求只改页码）。
        /// 接头编号表 15 条/页、工艺卡 8 道/页，超出自动续页（同 Sheet 内整块克隆模板页）。
        /// </summary>
        /// <param name="templatePath">WPS 模板工作簿（含 封面/接头编号表/焊接材料汇总表/焊接工艺卡 表）；
        /// 为空或文件不存在时自动使用代码内置的标准模板（开箱可用，无需自备表单）</param>
        /// <param name="outputPath">输出 .xlsx 路径</param>
        /// <param name="product">产品信息（产品编号/名称/图号/容器类别）</param>
        /// <param name="welds">焊缝列表（含各自焊接数据明细，工艺卡参数全部取自明细）</param>
        /// <param name="pictureDir">节点图根目录（可空；查找顺序见 NodePictureNaming.GetCandidates）</param>
        /// <param name="nodeTypes">
        /// 节点图型式码表（可空）。给了才走 v2「族\型式码\参数」目录；
        /// 为空或该焊缝没填型式码时自动退回 v1 老文件名。
        /// </param>
        void Export(string templatePath, string outputPath,
            WeldKit.Domain.Models.ProductInfoModel product,
            System.Collections.Generic.List<WeldKit.Domain.Models.WeldDataModel> welds,
            string pictureDir,
            System.Collections.Generic.IList<WeldKit.Domain.Models.NodePictureType> nodeTypes = null);
    }
}
