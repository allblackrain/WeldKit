using System.Collections.Generic;
using WeldKit.Domain.Wpq.Models;

namespace WeldKit.Application.Abstractions.Wpq
{
    /// <summary>
    /// 焊接报告生成端口（按 NB/T 47014-2023 实现的 <c>Services\ReportGenerator.cs</c>）。
    ///
    /// 报告均为按 NB/T 47014—2023 附录G（表G.1 pWPS / 表G.2 PQR）与附录E 生成的、
    /// 可在浏览器打开、打印的 HTML，并内嵌接头简图（图片以 base64 data URI 内嵌，报告文件自包含）。
    ///
    /// 职责切分：生成方法只返回 HTML 字符串（不写盘）；写盘/打开浏览器由 <see cref="SaveAndOpen"/> 承担。
    ///
    /// 文件名规则（与原版一致，调用方拼接后传入 <see cref="SaveAndOpen"/>）：
    /// <list type="bullet">
    /// <item>pWPS：<c>pWPS_{PwpsNo}.html</c></item>
    /// <item>PQR（含附录E）：<c>PQR_{PqrNo}.html</c></item>
    /// </list>
    /// 保存目录为部署适配后的用户数据目录 %APPDATA%\WeldKit\Reports（原版写在程序目录 Reports 下）。
    /// </summary>
    public interface IWpqReportService
    {
        /// <summary>生成 pWPS 报告（表G.1）HTML。</summary>
        string GeneratePwpsReport(Pwps pwps);

        /// <summary>
        /// 生成 PQR 报告（表G.2）HTML。
        /// </summary>
        /// <param name="pqr">PQR 记录。</param>
        string GeneratePqrReport(Pqr pqr);

        /// <summary>
        /// 生成附录E（换热管与管板）评定报告 HTML。
        /// **版式与 <see cref="GeneratePqrReport"/> 相同**（附录E 报告就是表G.2 的一个特例），
        /// 只是把母材一节改成管板/换热管分列，并补上管孔与接头尺寸、焊脚检验。
        /// </summary>
        string GenerateTtsReport(TubeToTubeSheetPqr tts);

        /// <summary>
        /// 将 HTML 写盘并用默认浏览器打开（原版各 Form 生成后直接 <c>System.Diagnostics.Process.Start(path)</c>）。
        /// </summary>
        /// <param name="html">报告 HTML 内容。</param>
        /// <param name="suggestedFileName">建议文件名，如 <c>pWPS_{编号}.html</c>。</param>
        /// <returns>已写入文件的完整路径。</returns>
        string SaveAndOpen(string html, string suggestedFileName);
    }
}
