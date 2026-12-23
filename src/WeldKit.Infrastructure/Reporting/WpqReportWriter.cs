using System;
using System.Collections.Generic;
using System.Data;
using System.Diagnostics;
using System.IO;
using System.Text;
using WeldKit.Application.Abstractions.Wpq;
using WeldKit.Domain.Wpq.Models;
using WeldKit.Domain.Wpq.Reporting;
using WeldKit.Infrastructure.Wpq;

namespace WeldKit.Infrastructure.Reporting
{
    /// <summary>
    /// 焊接报告写入器 —— 实现 <see cref="IWpqReportService"/> 端口。
    ///
    /// 端口职责拆成两半的"IO 侧"：纯 HTML 生成在
    /// WeldKit.Domain.Wpq.Reporting.WpqReportGenerator（无 IO），
    /// 本类负责：① 读接头简图并转 base64 data URI 注入给生成器；② 写盘；③ 用默认浏览器打开。
    ///
    /// 保存目录（部署适配，非业务逻辑变更）：原版 ReportGenerator 写在程序基目录
    /// （<c>AppDomain.CurrentDomain.BaseDirectory\Reports</c>）。WeldKit 以 ClickOnce 发布，
    /// 程序目录随版本号变化、升级即被替换，故改到用户数据目录 %APPDATA%\WeldKit\Reports。
    /// 文件名规则与原版保持一致（pWPS_{编号}.html / PQR_{编号}.html / WPS_{编号}.html，由调用方传入）。
    ///
    /// 接头简图根目录由 <see cref="ISketchStorage"/> 决定（2026-11-13 起 = WeldKit_Wpq.db 所在目录，
    /// 即共享盘上库旁边的 <c>Sketches\</c>），数据库中保存的相对路径格式（Sketches/xx/文件名）
    /// 与原版完全一致。
    ///
    /// <para>
    /// <b>报告目录不跟简图走</b>：报告是本机产物（打开给当前用户看），仍在 %APPDATA%\WeldKit\Reports。
    /// 早先这里用 <c>Path.Combine(sketches.Root, "Reports")</c>，简图根目录一迁到共享盘，
    /// 报告就会跟着写到共享盘 —— 那是没人清、也不该由全组共用的目录。
    /// </para>
    /// </summary>
    public sealed class WpqReportWriter : IWpqReportService
    {
        private readonly string _outputPath;
        private readonly WpqReportGenerator _generator;
        private readonly ISketchStorage _sketches;

        /// <summary>报告默认目录（本机）。</summary>
        public static string DefaultReportDir
        {
            get
            {
                return Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                    "WeldKit", "Reports");
            }
        }

        public WpqReportWriter(ISketchStorage sketches) : this(sketches, null) { }

        /// <param name="sketches">简图存储（读图转 base64 用）。</param>
        /// <param name="outputPath">报告输出目录；传 null/空则用 %APPDATA%\WeldKit\Reports。</param>
        public WpqReportWriter(ISketchStorage sketches, string outputPath)
        {
            if (sketches == null) throw new ArgumentNullException("sketches");
            _sketches = sketches;
            _outputPath = string.IsNullOrEmpty(outputPath) ? DefaultReportDir : outputPath;
            if (!Directory.Exists(_outputPath))
                Directory.CreateDirectory(_outputPath);
            // 注意：这句必须在构造里 —— 原先无参构造漏了它，_generator 为 null，
            // 只要从 DI 取（DI 只会选无参构造）生成报告就 NullReference。
            _generator = new WpqReportGenerator(SketchToDataUri);
        }

        /// <inheritdoc />
        public string GeneratePwpsReport(Pwps pwps)
        {
            return _generator.GeneratePwpsReport(pwps);
        }

        /// <inheritdoc />
        public string GeneratePqrReport(Pqr pqr)
        {
            return _generator.GeneratePqrReport(pqr);
        }

        /// <inheritdoc />
        public string GenerateTtsReport(TubeToTubeSheetPqr tts)
        {
            return _generator.GenerateTtsReport(tts);
        }

        /// <inheritdoc />
        public string SaveAndOpen(string html, string suggestedFileName)
        {
            if (string.IsNullOrEmpty(suggestedFileName)) suggestedFileName = "report.html";
            if (!Directory.Exists(_outputPath))
                Directory.CreateDirectory(_outputPath);

            string filePath = Path.Combine(_outputPath, suggestedFileName);
            // 与原版一致：Encoding.UTF8（带 BOM）+ 覆盖写入。
            File.WriteAllText(filePath, html, Encoding.UTF8);

            // 原版各 Form 生成后直接 System.Diagnostics.Process.Start(path) 用默认程序（浏览器）打开。
            // .NET Core/.NET 5+ 打开文档需 UseShellExecute = true（默认 false，直接传路径会抛 Win32Exception），
            // 因此这里显式设置；行为与原版一致（打开默认浏览器）。
            Process.Start(new ProcessStartInfo { FileName = filePath, UseShellExecute = true });

            return filePath;
        }

        /// <summary>
        /// 接头简图相对路径 → base64 data URI（原版 GetJointSketchHtml 的读图部分）。
        /// 无图/文件不存在返回 null；读取失败吞掉异常返回 null（对应原版返回空串、不报错）。
        /// </summary>
        private string SketchToDataUri(string storedPath)
        {
            string full = _sketches.Resolve(storedPath);
            if (full == null) return null;
            try
            {
                string ext = Path.GetExtension(full).ToLowerInvariant();
                string mime = ext == ".png" ? "image/png" : "image/jpeg";
                string base64 = Convert.ToBase64String(File.ReadAllBytes(full));
                return "data:" + mime + ";base64," + base64;
            }
            catch
            {
                return null;
            }
        }

        private static string GetString(object o)
        {
            return (o == null || o == DBNull.Value) ? "" : o.ToString();
        }
    }
}
