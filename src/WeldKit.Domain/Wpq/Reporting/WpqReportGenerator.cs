using System;
using System.Collections.Generic;
using System.Text;
using WeldKit.Domain.Wpq.Models;
using WeldKit.Domain.Wpq.Rules;

namespace WeldKit.Domain.Wpq.Reporting
{
    /// <summary>
    /// 报告生成器 —— 按 NB/T 47014—2023 附录G（表G.1 pWPS / 表G.2 PQR）与附录A（WPS）生成 HTML 报告，
    /// 可在浏览器打开/打印。逐行移植自原参考实现 的 <c>Services\ReportGenerator.cs</c>（691 行），
    /// HTML 输出内容（表格结构、字段标签、条款标注、样式）与原版一字不差。
    ///
    /// 职责切分（架构铁律：Domain 零外部依赖、不做 IO）：
    /// - 本类只做"纯生成"：输入强类型模型，返回 HTML 字符串；不写文件、不打开浏览器、不读图。
    /// - 写盘 / 打开浏览器 / 读取接头简图并转 base64 由
    ///   WeldKit.Infrastructure.Reporting.WpqReportWriter 承担。
    ///
    /// 接头简图（原名 GetJointSketchHtml）：原版在生成过程中调用 SketchStorage.Resolve + File.ReadAllBytes
    /// （2026-10-23：SketchStorage 已挪到 Infrastructure，本类只收一个转换委托，保持零 IO）
    /// 把图片转成 data URI 内嵌。此处改为经构造入参 <see cref="Func{T,TResult}"/> 注入：
    /// 入参为数据库保存的相对路径（storedPath），返回可直接内嵌的 "data:&lt;mime&gt;;base64,&lt;...&gt;" 字符串；
    /// 无图或读取失败时返回 null/空串（对应原版返回空串、不报错）。
    /// </summary>
    public class WpqReportGenerator
    {
        private readonly Func<string, string> _sketchToDataUri;

        /// <param name="sketchToDataUri">
        /// 相对路径 → base64 data URI 的转换函数（由 Infrastructure 侧注入）。
        /// 传 null 时不内嵌任何接头简图（与"无图"等价）。
        /// </param>
        public WpqReportGenerator(Func<string, string> sketchToDataUri)
        {
            _sketchToDataUri = sketchToDataUri;
        }

        /// <summary>
        /// 生成pWPS报告 (表G.1格式)，返回 HTML 字符串。
        /// </summary>
        public string GeneratePwpsReport(Pwps pwps)
        {
            var sb = new StringBuilder();
            sb.AppendLine("<!DOCTYPE html><html><head><meta charset='utf-8'>");
            sb.AppendLine("<title>预焊接工艺规程 (pWPS)</title>");
            sb.AppendLine(GetReportStyle());
            sb.AppendLine("</head><body>");
            sb.AppendLine("<div class='report'>");

            // 标题
            sb.AppendLine("<div class='header'>");
            sb.AppendLine("<h1>预焊接工艺规程 (pWPS)</h1>");
            sb.AppendLine("<p class='standard'>依据 NB/T 47014—2023</p>");
            sb.AppendLine("</div>");

            // 基本信息
            sb.AppendLine("<div class='info-row'>");
            sb.AppendLine($"<span>单位名称：________________</span>");
            sb.AppendLine($"<span>pWPS编号：<b>{pwps.PwpsNo}</b></span>");
            sb.AppendLine($"<span>日期：{pwps.CreateDate:yyyy-MM-dd}</span>");
            sb.AppendLine("</div>");

            // 焊接方法
            sb.AppendLine("<h2>焊接方法</h2>");
            sb.AppendLine("<table><tr>");
            sb.AppendLine($"<td>焊接方法：{pwps.WeldingMethodName}</td>");
            sb.AppendLine($"<td>机动化程度：{GetMechanizationLevel(pwps)}</td>");
            sb.AppendLine("</tr><tr>");
            sb.AppendLine($"<td>焊接接头：{pwps.JointType}" + (pwps.IsTubeSheet ? "（换热管-管板，附录E）" : "") + "</td>");
            sb.AppendLine($"<td>衬垫：{(pwps.HasBacking ? pwps.BackingMaterial : "无")}</td>");
            sb.AppendLine("</tr></table>");

            // 接头简图
            sb.Append(GetJointSketchHtml(pwps.JointSketchPath));

            // 母材
            // 附录E 的 pWPS 里母材1/母材2 就是换热管/管板（同一批列，只是叫法不同，
            // 2026-11-05 与 PQR 侧统一为"换热管在前"），报告也跟着换表头；
            // 换热管没有"板厚"，规格一栏直接给 外径×壁厚。
            bool tsReport = pwps.IsTubeSheet;
            // 母材1/母材2 字段对称：板给厚度，管给 外径×壁厚，两样都有时以管规格为准（同一炉管的标注习惯）。
            string bm1Spec = SpecText(pwps.BaseMetal1Thickness, pwps.BaseMetal1OuterDiameter, pwps.BaseMetal1WallThickness);
            string bm2Spec = SpecText(pwps.BaseMetal2Thickness, pwps.BaseMetal2OuterDiameter, pwps.BaseMetal2WallThickness);
            sb.AppendLine("<h2>母材</h2>");
            sb.AppendLine("<table class='detail'>");
            sb.AppendLine($"<tr><th>项目</th><th>{(tsReport ? "换热管" : (pwps.IsCladPlate ? "母材1（基层）" : "母材1"))}</th><th>{(tsReport ? "管板" : (pwps.IsCladPlate ? "母材2（覆层）" : "母材2"))}</th></tr>");
            sb.AppendLine($"<tr><td>材料牌号</td><td>{pwps.BaseMetal1Grade}</td><td>{pwps.BaseMetal2Grade ?? "同母材1"}</td></tr>");
            sb.AppendLine($"<tr><td>标准</td><td>{pwps.BaseMetal1Standard}</td><td>{pwps.BaseMetal2Standard ?? ""}</td></tr>");
            sb.AppendLine($"<tr><td>规格(mm)</td><td>{bm1Spec}</td><td>{bm2Spec}</td></tr>");
            sb.AppendLine($"<tr><td>类别号</td><td>{pwps.BaseMetal1Category}</td><td>{pwps.BaseMetal2Category ?? ""}</td></tr>");
            sb.AppendLine($"<tr><td>组别号</td><td>{pwps.BaseMetal1Group}</td><td>{pwps.BaseMetal2Group ?? ""}</td></tr>");
            if (!string.IsNullOrEmpty(pwps.BaseMetal1Other) || !string.IsNullOrEmpty(pwps.BaseMetal2Other))
                sb.AppendLine($"<tr><td>其他</td><td>{pwps.BaseMetal1Other}</td><td>{pwps.BaseMetal2Other ?? ""}</td></tr>");
            sb.AppendLine("</table>");

            // 填充金属
            sb.AppendLine("<h2>填充金属</h2>");
            sb.AppendLine("<table class='detail'>");
            sb.AppendLine($"<tr><td>焊材牌号</td><td>{pwps.FillerMetalGrade}</td></tr>");
            sb.AppendLine($"<tr><td>焊材分组代号</td><td>{pwps.FillerMetalClassification}</td></tr>");
            sb.AppendLine($"<tr><td>焊材标准</td><td>{pwps.FillerMetalStandard}</td></tr>");
            if (!string.IsNullOrEmpty(pwps.FillerMetalStandardModel))
                sb.AppendLine($"<tr><td>焊材型号</td><td>{pwps.FillerMetalStandardModel}</td></tr>");
            if (!string.IsNullOrEmpty(pwps.FillerMetalType))
                sb.AppendLine($"<tr><td>焊材类型</td><td>{pwps.FillerMetalType}</td></tr>");
            sb.AppendLine($"<tr><td>填充金属规格</td><td>{OrDash(pwps.FillerMetalSpec)}</td></tr>");
            if (!string.IsNullOrEmpty(pwps.FluxGrade))
                sb.AppendLine($"<tr><td>焊剂牌号</td><td>{pwps.FluxGrade}</td></tr>");
            if (!string.IsNullOrEmpty(pwps.FillerMetalOther))
                sb.AppendLine($"<tr><td>其他</td><td>{pwps.FillerMetalOther}</td></tr>");
            sb.AppendLine("</table>");

            // 预热及后热
            sb.AppendLine("<h2>预热及后热</h2>");
            sb.AppendLine("<table><tr>");
            sb.AppendLine($"<td>最小预热温度：{pwps.MinPreheatTemp} ℃</td>");
            sb.AppendLine($"<td>最大道间温度：{pwps.MaxInterpassTemp} ℃</td>");
            sb.AppendLine("</tr><tr>");
            sb.AppendLine($"<td>后热温度：{pwps.PostheatTemp} ℃</td>");
            sb.AppendLine($"<td>后热保温时间：{pwps.PostheatHoldTime} h</td>");
            sb.AppendLine("</tr></table>");

            // 焊后热处理
            sb.AppendLine("<h2>焊后热处理</h2>");
            sb.AppendLine($"<p>类别：{GetPwhtCategoryName(pwps.PwhtCategory)}");
            if (pwps.PwhtCategory != PwhtCategory.None)
            {
                sb.AppendLine($"，温度：{pwps.PwhtTemperature} ℃，保温时间：{pwps.PwhtHoldTime} h");
            }
            sb.AppendLine("</p>");

            // 焊接位置
            sb.AppendLine("<h2>焊接位置</h2>");
            sb.AppendLine("<table><tr>");
            sb.AppendLine($"<td>对接焊缝位置：{pwps.ButtWeldPosition}</td>");
            sb.AppendLine($"<td>角焊缝位置：{pwps.FilletWeldPosition}</td>");
            sb.AppendLine($"<td>方向：{pwps.WeldingDirection}</td>");
            sb.AppendLine("</tr></table>");

            // 保护气体
            if (!string.IsNullOrEmpty(pwps.ShieldingGasType))
            {
                sb.AppendLine("<h2>保护气体</h2>");
                sb.AppendLine("<table class='detail'>");
                sb.AppendLine("<tr><th>项目</th><th>气体种类</th><th>混合比</th><th>流量</th></tr>");
                sb.AppendLine($"<tr><td>保护气</td><td>{pwps.ShieldingGasType}</td><td>{pwps.ShieldingGasMixRatio}</td><td>{FlowCell(pwps.ShieldingGasFlow)}</td></tr>");
                if (!string.IsNullOrEmpty(pwps.TailingGasType))
                    sb.AppendLine($"<tr><td>尾部保护气</td><td>{pwps.TailingGasType}</td><td>{pwps.TailingGasMixRatio}</td><td>{FlowCell(pwps.TailingGasFlow)}</td></tr>");
                if (!string.IsNullOrEmpty(pwps.BackingGasType))
                    sb.AppendLine($"<tr><td>背面保护气</td><td>{pwps.BackingGasType}</td><td>{pwps.BackingGasMixRatio}</td><td>{FlowCell(pwps.BackingGasFlow)}</td></tr>");
                sb.AppendLine("</table>");
            }



            // 焊接工艺参数（按焊层/焊道）
            if (pwps.Processes != null && pwps.Processes.Count > 0)
            {
                sb.AppendLine("<h2>焊接工艺参数（按焊层/焊道）</h2>");
                sb.AppendLine("<table class='detail'>");
                sb.AppendLine("<tr><th>焊层</th><th>焊道</th><th>焊接方法</th><th>填充金属</th><th>规格(mm)</th><th>电源种类及极性</th><th>电流(A)</th><th>电流基值(A)</th><th>电压(V)</th><th>速度(mm/min)</th><th>最大热输入(kJ/cm)</th></tr>");
                foreach (var pr in pwps.Processes)
                {
                    string spec = pr.FillerMetalSpec ?? "";
                    string cur = (pr.WeldingCurrentMin.HasValue || pr.WeldingCurrentMax.HasValue) ? $"{(pr.WeldingCurrentMin ?? 0):F0}~{(pr.WeldingCurrentMax ?? 0):F0}" : "";
                    // 2026-11-13：脉冲焊的第二组电流，留空时不打印该格
                    string bcur = (pr.WeldingCurrentBaseMin.HasValue || pr.WeldingCurrentBaseMax.HasValue) ? $"{(pr.WeldingCurrentBaseMin ?? 0):F0}~{(pr.WeldingCurrentBaseMax ?? 0):F0}" : "";
                    string vol = (pr.ArcVoltageMin.HasValue || pr.ArcVoltageMax.HasValue) ? $"{(pr.ArcVoltageMin ?? 0):F0}~{(pr.ArcVoltageMax ?? 0):F0}" : "";
                    string spd = (pr.WeldingSpeedMin.HasValue || pr.WeldingSpeedMax.HasValue) ? $"{(pr.WeldingSpeedMin ?? 0):F0}~{(pr.WeldingSpeedMax ?? 0):F0}" : "";
                    string hi = pr.HeatInput.HasValue ? pr.HeatInput.Value.ToString("F1") : "";
                    sb.AppendLine($"<tr><td>{pr.WeldLayer}</td><td>{pr.WeldPass}</td><td>{pr.WeldingMethodName}</td><td>{pr.FillerMetalGrade}</td><td>{spec}</td><td>{pr.CurrentType}</td><td>{cur}</td><td>{bcur}</td><td>{vol}</td><td>{spd}</td><td>{hi}</td></tr>");
                }
                sb.AppendLine("</table>");
            }

            // 技术措施
            sb.AppendLine("<h2>技术措施</h2>");
            sb.AppendLine("<table class='detail'>");
            sb.AppendLine($"<tr><td>摆动焊/不摆动焊</td><td>{(pwps.IsWeaving ? "摆动焊" : "不摆动焊")}</td></tr>");
            if (!string.IsNullOrEmpty(pwps.WeavingParams))
                sb.AppendLine($"<tr><td>摆动参数</td><td>{pwps.WeavingParams}</td></tr>");
            sb.AppendLine($"<tr><td>焊前清理和层间清理</td><td>{pwps.CleaningMethod}</td></tr>");
            sb.AppendLine($"<tr><td>背面清根方法</td><td>{pwps.BackGougingMethod}</td></tr>");
            sb.AppendLine($"<tr><td>单道焊/多道焊（每面）</td><td>{(pwps.IsSinglePassPerSide.HasValue ? (pwps.IsSinglePassPerSide.Value ? "单道焊" : "多道焊") : "未记录")}</td></tr>");
            sb.AppendLine($"<tr><td>单丝焊/多丝焊</td><td>{OrDash(pwps.SingleWireMode)}</td></tr>");
            if (pwps.ContactTipToWorkDistance.HasValue)
                sb.AppendLine($"<tr><td>导电嘴至工件距离</td><td>{pwps.ContactTipToWorkDistance} mm</td></tr>");
            sb.AppendLine($"<tr><td>锤击</td><td>{(pwps.IsPeening ? "有" : "无")}</td></tr>");
            if (!string.IsNullOrEmpty(pwps.TubeToTubesheetConnection))
                sb.AppendLine($"<tr><td>换热管与管板的连接方式</td><td>{pwps.TubeToTubesheetConnection}</td></tr>");
            if (!string.IsNullOrEmpty(pwps.TubeToTubesheetCleaning))
                sb.AppendLine($"<tr><td>换热管与管板接头的清理方法</td><td>{pwps.TubeToTubesheetCleaning}</td></tr>");
            sb.AppendLine($"<tr><td>预置金属衬套</td><td>{(pwps.HasMetalInsert ? "有" : "无")}</td></tr>");
            if (!string.IsNullOrEmpty(pwps.MetalInsertShapeSize))
                sb.AppendLine($"<tr><td>预置金属衬套的形状与尺寸</td><td>{pwps.MetalInsertShapeSize}</td></tr>");
            if (!string.IsNullOrEmpty(pwps.OtherMeasures))
                sb.AppendLine($"<tr><td>其他</td><td>{pwps.OtherMeasures}</td></tr>");
            sb.AppendLine("</table>");

            // 第7章 耐蚀堆焊（pWPS 侧）：按表15 关键项输出，不适用表G.1 的对接/角接厚度范围
            if (pwps.JointType == "堆焊")
            {
                sb.AppendLine("<h2>耐蚀堆焊（第7章）</h2>");
                sb.AppendLine("<table class='detail'>");
                sb.AppendLine("<tr><td>检验项目（7.3.1）</td><td>渗透检测（不允许有裂纹）+ 弯曲试验（4 个侧弯试样）+ 化学成分分析 + 耐蚀性能</td></tr>");
                sb.AppendLine("<tr><td>弯曲合格指标（7.3.1.2.3）</td><td>耐蚀堆焊层任一开口缺陷 ≤1.5mm；熔合区任一开口缺陷 ≤3mm</td></tr>");
                sb.AppendLine("<tr><td>试件尺寸（7.2.2）</td><td>板状试件长宽、管状试件长度 ≥150mm；堆焊层宽度 ≥40mm</td></tr>");
                sb.AppendLine("<tr><td>焊件基层厚度范围（7.1.4 表16）</td><td>试件基层厚度 &lt;25mm 时 ≥试件基层厚度；≥25mm 时 ≥25mm（上限不限）</td></tr>");
                sb.AppendLine("<tr><td>堆焊层评定最小厚度（7.3.2）</td><td>焊件堆焊层规定厚度低于已评定最小厚度时需重新评定</td></tr>");
                sb.AppendLine("<tr><td>重评因素（表15）</td><td>改变堆焊方法；堆焊层规定厚度低于已评定最小厚度；改变基层材料类别号；改变评定合格的焊接位置；预热温度比评定值降低 55℃以上或超过评定记录的最高层间温度；改变焊后热处理类别（耐蚀面层由热处理态改为焊态除外）或在保温温度下总时间增加超过 25%；气体、电特性、技术措施等按表15</td></tr>");
                sb.AppendLine("<tr><td>焊接位置适用范围（7.1.3）</td><td>管状试件 5G 评定合格适用于平焊、立焊、仰焊；横焊、立焊、仰焊均评定合格或 6G 评定合格适用于所有位置</td></tr>");
                sb.AppendLine("</table>");
            }
            // 每种焊接方法的厚度覆盖范围（表G.1：多种焊接方法分别列出）
            // 2026-11-05 改：一行 = 一种焊接方法 + 一种填充金属类别，范围由该方法的焊缝金属厚度算出。
            // 复合板就是典型场景 —— 基层 Fe-1、覆层 FeT-8 都用 SMAW，必须各占一行才说得清。
            if (pwps.MethodRanges != null && pwps.MethodRanges.Count > 0)
            {
                sb.AppendLine("<h2>每种焊接方法的厚度覆盖范围（表G.1）</h2>");
                sb.AppendLine("<table class='detail'>");
                sb.AppendLine("<tr><th>焊接方法</th><th>填充金属类别</th><th>层别</th><th>焊缝金属厚度(mm)</th>"
                            + "<th>焊件母材厚度范围(mm)</th><th>焊件焊缝金属厚度范围(mm)</th><th>备注</th></tr>");
                foreach (var mr in pwps.MethodRanges)
                {
                    sb.AppendLine($"<tr><td>{mr.WeldingMethodName}</td>" +
                        $"<td>{mr.FillerMetalClassification}</td>" +
                        $"<td>{mr.CladLayerSide}</td>" +
                        $"<td>{Fmt1OrDash(mr.WeldMetalThickness)}</td>" +
                        $"<td>{RangeStr(mr.BaseMetalThicknessMin, mr.BaseMetalThicknessMax)}</td>" +
                        $"<td>{RangeStr(mr.WeldMetalThicknessMin, mr.WeldMetalThicknessMax)}</td>" +
                        $"<td>{mr.Remarks}</td></tr>");
                }
                sb.AppendLine("</table>");
            }

            // 附录E：适用换热管壁厚范围（E.5.1.2）与试件孔桥宽度要求（E.5.1.3）。
            // 附录E 不套表6/表7 那四组对接/角接范围，所以必须单独输出一段，
            // 否则报告上看不到这条规程能覆盖多厚的管子、多宽的孔桥。
            if (pwps.IsTubeSheet && pwps.TubeSheet != null
                && (pwps.TubeSheet.QualifiedTubeWallThicknessMin.HasValue
                    || pwps.TubeSheet.QualifiedBridgeWidthMax.HasValue))
            {
                var ts = pwps.TubeSheet;
                sb.AppendLine("<h2>附录E 适用范围</h2>");
                sb.AppendLine("<table class='detail'>");
                if (ts.QualifiedTubeWallThicknessMin.HasValue)
                {
                    sb.AppendLine($"<tr><td>换热管公称壁厚（E.5.1.2）</td><td>{RangeStr(ts.QualifiedTubeWallThicknessMin, ts.QualifiedTubeWallThicknessMax)} mm</td></tr>");
                }
                // 孔桥方向与 PQR 报告相反：评的是「试件孔桥要做到多窄」，不是焊件的下限
                sb.AppendLine(ts.QualifiedBridgeWidthMax.HasValue
                    ? $"<tr><td>评定试件孔桥宽度上限（E.5.1.3）</td><td>≤ {Fmt1OrDash(ts.QualifiedBridgeWidthMax)} mm（= 1.1 × 设计孔桥 Bn）</td></tr>"
                    : "<tr><td>评定试件孔桥宽度上限（E.5.1.3）</td><td>不限（设计孔桥 ≥ 10mm 且不小于 3 倍管壁厚）</td></tr>");
                sb.AppendLine("</table>");
            }

            // 厚度适用范围（结论）。2026-11-05 删过一段同样的表，理由是"只是上面那张子表的镜像"；
            // 2026-11-06 起母材范围**可以手填**（qualified_range_manual）；2026-11-08 起表单与报告
            // 都只写母材厚度范围 —— 焊缝金属厚度范围仍由各方法行并集写入库（覆盖查询展示、
            // 堆焊 7.3.2 兜底要读），但不再出现在表单和报告里。标题与 PQR 统一。
            // 附录E 不套这两组，走上面那段 E.5.1。
            if (!pwps.IsTubeSheet && (pwps.QualifiedBaseMetalThicknessMin.HasValue
                || pwps.QualifiedBaseMetalThicknessMax.HasValue
                || pwps.QualifiedFilletBaseMetalThicknessMin.HasValue
                || pwps.QualifiedFilletBaseMetalThicknessMax.HasValue))
            {
                sb.AppendLine("<h2>厚度适用范围</h2>");
                sb.AppendLine("<table class='detail'>");
                sb.AppendLine($"<tr><td>对接焊缝 母材厚度范围</td><td>{RangeOrUnlimited(pwps.QualifiedBaseMetalThicknessMin, pwps.QualifiedBaseMetalThicknessMax)}</td></tr>");
                sb.AppendLine($"<tr><td>角焊缝 母材厚度范围（6.1.5.5）</td><td>{RangeOrUnlimited(pwps.QualifiedFilletBaseMetalThicknessMin, pwps.QualifiedFilletBaseMetalThicknessMax)}</td></tr>");
                sb.AppendLine("</table>");
            }

            // 2026-11-09：pWPS 与 PQR 对称补齐附带范围（覆层 / 堆焊 / 隔离层），
            // 由统一适用范围算法算好写入库，报告单独成节；上面「厚度适用范围」仍只印母材两行。
            if (!pwps.IsTubeSheet && (pwps.QualifiedCladThicknessMin.HasValue
                || pwps.QualifiedCladWeldMetalThicknessMin.HasValue
                || pwps.QualifiedSurfacingThicknessMin.HasValue
                || pwps.QualifiedButteringThicknessMin.HasValue))
            {
                sb.AppendLine("<h2>附带适用范围（附录D / 第7章 / 附录C）</h2>");
                sb.AppendLine("<table class='detail'>");
                if (pwps.IsCladPlate)
                {
                    sb.AppendLine($"<tr><td>覆层厚度适用范围（D.2.2）</td><td>{RangeOrUnlimited(pwps.QualifiedCladThicknessMin, pwps.QualifiedCladThicknessMax)}</td></tr>");
                    sb.AppendLine($"<tr><td>覆层焊缝金属厚度适用范围</td><td>{RangeOrUnlimited(pwps.QualifiedCladWeldMetalThicknessMin, pwps.QualifiedCladWeldMetalThicknessMax)}</td></tr>");
                    sb.AppendLine($"<tr><td>覆层焊缝金属评定最小厚度 b（D.2.3 a)）</td><td>≥ {Fmt1OrDash(pwps.QualifiedSurfacingThicknessMin)} mm</td></tr>");
                }
                else if (pwps.JointType == "堆焊")
                {
                    sb.AppendLine($"<tr><td>评定最小堆焊层厚度（7.3.2）</td><td>≥ {Fmt1OrDash(pwps.QualifiedSurfacingThicknessMin)} mm</td></tr>");
                }
                if (pwps.QualifiedButteringThicknessMin.HasValue)
                    sb.AppendLine($"<tr><td>隔离层评定最小厚度 δc（C.7）</td><td>≥ {Fmt1OrDash(pwps.QualifiedButteringThicknessMin)} mm</td></tr>");
                sb.AppendLine("</table>");
            }

            // 检验要求及执行标准（自由文字，可能很长；保留换行）
            if (!string.IsNullOrEmpty(pwps.InspectionRequirements))
            {
                sb.AppendLine("<h2>检验要求及执行标准</h2>");
                sb.AppendLine("<div class='inspection'>" +
                    pwps.InspectionRequirements.Replace("\r\n", "<br/>").Replace("\n", "<br/>") + "</div>");
            }

            // 签字栏
            sb.AppendLine("<div class='signature'>");
            sb.AppendLine("<table><tr>");
            sb.AppendLine($"<td>编制：{pwps.CreatedBy} 日期：{pwps.CreateDate:yyyy-MM-dd}</td>");
            sb.AppendLine($"<td>审核：{pwps.ReviewedBy} 日期：{pwps.ReviewDate:yyyy-MM-dd}</td>");
            sb.AppendLine($"<td>批准：{pwps.ApprovedBy} 日期：{pwps.ApprovalDate:yyyy-MM-dd}</td>");
            sb.AppendLine("</tr></table></div>");

            sb.AppendLine("</div></body></html>");

            return sb.ToString();
        }

        /// <summary>
        /// 生成PQR报告 (表G.2格式)，返回 HTML 字符串。
        /// </summary>
        public string GeneratePqrReport(Pqr pqr)
        {
            var sb = new StringBuilder();
            sb.AppendLine("<!DOCTYPE html><html><head><meta charset='utf-8'>");
            sb.AppendLine("<title>焊接工艺评定报告 (PQR)</title>");
            sb.AppendLine(GetReportStyle());
            sb.AppendLine("</head><body>");
            sb.AppendLine("<div class='report'>");

            sb.AppendLine("<div class='header'>");
            sb.AppendLine("<h1>焊接工艺评定报告 (PQR)</h1>");
            sb.AppendLine("<p class='standard'>依据 NB/T 47014—2023</p>");
            sb.AppendLine("</div>");

            sb.AppendLine("<div class='info-row'>");
            sb.AppendLine($"<span>单位名称：________________</span>");
            sb.AppendLine($"<span>PQR编号：<b>{pqr.PqrNo}</b></span>");
            sb.AppendLine($"<span>pWPS编号：{pqr.PwpsNo}</span>");
            sb.AppendLine("</div>");

            // 焊接方法
            sb.AppendLine("<h2>焊接方法</h2>");
            sb.AppendLine("<table><tr>");
            sb.AppendLine($"<td>焊接方法：{pqr.WeldingMethodName}</td>");
            sb.AppendLine($"<td>机动化程度：{pqr.MechanizationLevel}</td>");
            sb.AppendLine($"<td>焊接接头：{pqr.JointType}</td>");
            sb.AppendLine("</tr></table>");

            // 接头简图
            sb.Append(GetJointSketchHtml(pqr.JointSketchPath));

            // 母材（表G.2 母材栏：牌号/标准/规格/其他，与 pWPS 报告同构）
            // 规格落库是 thickness + outer_diameter + wall_thickness 三列，报告上拼回标准写法（20 或 φ25×2.5）
            string bm1Spec = BaseMetalSpec.Format(pqr.BaseMetal1Thickness, pqr.BaseMetal1OuterDiameter, pqr.BaseMetal1WallThickness);
            string bm2Spec = BaseMetalSpec.Format(pqr.BaseMetal2Thickness, pqr.BaseMetal2OuterDiameter, pqr.BaseMetal2WallThickness);
            // 附录E 下母材1 = 换热管、母材2 = 管板（与 pWPS 报告同一口径）
            bool tsReport = pqr.IsTubeSheet;
            sb.AppendLine("<h2>母材</h2>");
            sb.AppendLine("<table class='detail'>");
            // 复合板时第二块母材就是覆层板（2026-11-13），表头直接写明，免得读者以为还要另找"覆层牌号"
            sb.AppendLine($"<tr><th>项目</th><th>{(tsReport ? "换热管" : (pqr.IsCladPlate ? "母材1（基层）" : "母材1"))}</th><th>{(tsReport ? "管板" : (pqr.IsCladPlate ? "母材2（覆层）" : "母材2"))}</th></tr>");
            sb.AppendLine($"<tr><td>材料牌号</td><td>{pqr.BaseMetal1Grade}</td><td>{pqr.BaseMetal2Grade ?? "同母材1"}</td></tr>");
            sb.AppendLine($"<tr><td>标准</td><td>{pqr.BaseMetal1Standard}</td><td>{pqr.BaseMetal2Standard ?? ""}</td></tr>");
            sb.AppendLine($"<tr><td>规格(mm)</td><td>{bm1Spec}</td><td>{bm2Spec}</td></tr>");
            sb.AppendLine($"<tr><td>类别号</td><td>{pqr.BaseMetal1Category}</td><td>{pqr.BaseMetal2Category ?? ""}</td></tr>");
            sb.AppendLine($"<tr><td>组别号</td><td>{pqr.BaseMetal1Group}</td><td>{pqr.BaseMetal2Group ?? ""}</td></tr>");
            if (!string.IsNullOrEmpty(pqr.BaseMetal1Other) || !string.IsNullOrEmpty(pqr.BaseMetal2Other))
                sb.AppendLine($"<tr><td>其他</td><td>{pqr.BaseMetal1Other}</td><td>{pqr.BaseMetal2Other ?? ""}</td></tr>");
            sb.AppendLine("</table>");

            // 填充金属
            sb.AppendLine("<h2>填充金属</h2>");
            sb.AppendLine("<table class='detail'>");
            sb.AppendLine($"<tr><td>型号/牌号</td><td>{pqr.FillerMetalGrade}</td></tr>");
            sb.AppendLine($"<tr><td>分类代号</td><td>{pqr.FillerMetalClassification}</td></tr>");
            sb.AppendLine($"<tr><td>标准</td><td>{pqr.FillerMetalStandard}</td></tr>");
            if (!string.IsNullOrWhiteSpace(pqr.FillerMetalStandardModel))
                sb.AppendLine($"<tr><td>标准型号</td><td>{pqr.FillerMetalStandardModel}</td></tr>");
            sb.AppendLine($"<tr><td>规格</td><td>{OrDash(pqr.FillerMetalSpec)}</td></tr>");
            if (!string.IsNullOrWhiteSpace(pqr.FillerMetalOther))
            {
                sb.AppendLine($"<tr><td>其他</td><td>{pqr.FillerMetalOther}</td></tr>");
            }
            sb.AppendLine($"<tr><td>{(pqr.JointType == "堆焊" ? "堆焊层厚度(mm)" : "焊缝金属厚度(mm)")}</td><td>{pqr.WeldMetalThickness}</td></tr>");
            sb.AppendLine("</table>");

            // 焊后热处理
            sb.AppendLine("<h2>焊后热处理</h2>");
            sb.AppendLine($"<p>类别：{GetPwhtCategoryName(pqr.PwhtCategory)}");
            if (pqr.PwhtCategory != PwhtCategory.None)
            {
                sb.AppendLine($"，保温温度：{pqr.ActualPwhtTemperature} ℃，保温时间：{pqr.ActualPwhtHoldTime} h");
            }
            sb.AppendLine("</p>");

            // 焊接位置
            sb.AppendLine("<h2>焊接位置</h2>");
            sb.AppendLine("<table class='detail'>");
            sb.AppendLine($"<tr><td>对接焊缝位置</td><td>{pqr.ButtWeldPosition}</td></tr>");
            sb.AppendLine($"<tr><td>角焊缝位置</td><td>{pqr.FilletWeldPosition}</td></tr>");
            sb.AppendLine($"<tr><td>焊接方向</td><td>{pqr.WeldingDirection}</td></tr>");
            sb.AppendLine("</table>");

            // 电特性
            // 保护气体
            if (!string.IsNullOrEmpty(pqr.ShieldingGasType) || !string.IsNullOrEmpty(pqr.TailingGasType) || !string.IsNullOrEmpty(pqr.BackingGasType))
            {
                sb.AppendLine("<h2>保护气体</h2>");
                sb.AppendLine("<table class='detail'>");
                sb.AppendLine("<tr><th>项目</th><th>气体种类</th><th>混合比</th><th>流量</th></tr>");
                if (!string.IsNullOrEmpty(pqr.ShieldingGasType))
                    sb.AppendLine($"<tr><td>保护气</td><td>{pqr.ShieldingGasType}</td><td>{pqr.ShieldingGasMixRatio}</td><td>{FlowCell(pqr.ShieldingGasFlow)}</td></tr>");
                if (!string.IsNullOrEmpty(pqr.TailingGasType))
                    sb.AppendLine($"<tr><td>尾部保护气</td><td>{pqr.TailingGasType}</td><td>{pqr.TailingGasMixRatio}</td><td>{FlowCell(pqr.TailingGasFlow)}</td></tr>");
                if (!string.IsNullOrEmpty(pqr.BackingGasType))
                    sb.AppendLine($"<tr><td>背面保护气</td><td>{pqr.BackingGasType}</td><td>{pqr.BackingGasMixRatio}</td><td>{FlowCell(pqr.BackingGasFlow)}</td></tr>");
                sb.AppendLine("</table>");
            }



            // 技术措施（表G.2 技术措施栏；2026-11-04 起表单会录入，此前这几列永远是默认值）
            sb.AppendLine("<h2>技术措施</h2>");
            sb.AppendLine("<table class='detail'>");
            sb.AppendLine($"<tr><td>摆动焊/不摆动焊</td><td>{(pqr.IsWeaving ? "摆动焊" : "不摆动焊")}</td></tr>");
            if (pqr.IsWeaving && !string.IsNullOrWhiteSpace(pqr.WeavingParams))
            {
                sb.AppendLine($"<tr><td>摆动参数</td><td>{pqr.WeavingParams}</td></tr>");
            }
            sb.AppendLine($"<tr><td>焊前清理和层间清理</td><td>{pqr.CleaningMethod}</td></tr>");
            sb.AppendLine($"<tr><td>背面清根方法</td><td>{pqr.BackGougingMethod}</td></tr>");
            sb.AppendLine($"<tr><td>单道焊/多道焊（每面）</td><td>{(pqr.IsSinglePassPerSide.HasValue ? (pqr.IsSinglePassPerSide.Value ? "单道焊" : "多道焊") : "未记录")}</td></tr>");
            sb.AppendLine($"<tr><td>单丝焊/多丝焊</td><td>{OrDash(pqr.SingleWireMode)}</td></tr>");
            if (pqr.ContactTipToWorkDistance.HasValue)
            {
                sb.AppendLine($"<tr><td>导电嘴至工件距离</td><td>{pqr.ContactTipToWorkDistance} mm</td></tr>");
            }
            sb.AppendLine($"<tr><td>锤击</td><td>{(pqr.IsPeening ? "有" : "无")}</td></tr>");
            // 附录E 专用（表G.2 技术措施栏后四项，2026-11-05 起表单可录）
            if (!string.IsNullOrWhiteSpace(pqr.TubeToTubesheetConnection))
                sb.AppendLine($"<tr><td>换热管与管板的连接方式</td><td>{pqr.TubeToTubesheetConnection}</td></tr>");
            if (!string.IsNullOrWhiteSpace(pqr.TubeToTubesheetCleaning))
                sb.AppendLine($"<tr><td>换热管与管板接头的清理方法</td><td>{pqr.TubeToTubesheetCleaning}</td></tr>");
            sb.AppendLine($"<tr><td>预置金属衬套</td><td>{(pqr.HasMetalInsert ? "有" : "无")}</td></tr>");
            if (pqr.HasMetalInsert && !string.IsNullOrWhiteSpace(pqr.MetalInsertShapeSize))
                sb.AppendLine($"<tr><td>预置金属衬套的形状与尺寸</td><td>{pqr.MetalInsertShapeSize}</td></tr>");
            if (!string.IsNullOrWhiteSpace(pqr.OtherMeasures))
            {
                sb.AppendLine($"<tr><td>其他措施</td><td>{pqr.OtherMeasures}</td></tr>");
            }
            sb.AppendLine("</table>");

            // 焊接工艺参数（按焊层/焊道，实测值）
            if (pqr.Processes != null && pqr.Processes.Count > 0)
            {
                sb.AppendLine("<h2>焊接工艺参数（按焊层/焊道，实测值）</h2>");
                sb.AppendLine("<table class='detail'>");
                sb.AppendLine("<tr><th>焊层</th><th>焊道</th><th>焊接方法</th><th>填充金属</th><th>规格(mm)</th><th>电源种类及极性</th><th>电流(A)</th><th>电流基值(A)</th><th>电压(V)</th><th>速度(mm/min)</th><th>热输入(kJ/cm)</th></tr>");
                foreach (var pr in pqr.Processes)
                {
                    string spec = pr.FillerMetalSpec ?? "";
                    // 2026-11-06 起电流/电压/速度是范围（表G.2 本来就写范围），照原始两侧输出
                    string cur = RangeCell(pr.WeldingCurrentMin, pr.WeldingCurrentMax, "F0");
                    // 2026-11-13：脉冲焊的第二组电流，留空时不打印该格
                    string bcur = RangeCell(pr.WeldingCurrentBaseMin, pr.WeldingCurrentBaseMax, "F0");
                    string vol = RangeCell(pr.ArcVoltageMin, pr.ArcVoltageMax, "F0");
                    string spd = RangeCell(pr.WeldingSpeedMin, pr.WeldingSpeedMax, "F0");
                    string hi = pr.HeatInput.HasValue ? pr.HeatInput.Value.ToString("F1") : "";
                    sb.AppendLine($"<tr><td>{pr.WeldLayer}</td><td>{pr.WeldPass}</td><td>{pr.WeldingMethodName}</td><td>{pr.FillerMetalGrade}</td><td>{spec}</td><td>{pr.CurrentType}</td><td>{cur}</td><td>{bcur}</td><td>{vol}</td><td>{spd}</td><td>{hi}</td></tr>");
                }
                sb.AppendLine("</table>");
            }

            // 评定条件（影响厚度适用范围）
            sb.AppendLine("<h2>评定条件</h2>");
            sb.AppendLine("<table class='detail'>");
            bool isSurfacing = pqr.JointType == "堆焊";
            if (pqr.IsCladPlate)
            {
                // 附录D 不锈钢-钢复合板：覆层参与强度计算→D.2；不参与→D.3（拉伸除掉覆层）
                var ccalc = new QualificationCalculator();
                bool cladParticipates = pqr.CladStrengthParticipates;

                sb.AppendLine($"<tr><td>试件形式（D.2.1）</td><td>{ccalc.GetCladPlateRouteText(cladParticipates)}</td></tr>");
                sb.AppendLine($"<tr><td>基层母材</td><td>{pqr.BaseMetal1Grade}({pqr.BaseMetal1Category}/{pqr.BaseMetal1Group})，厚度 {Fmt1OrDash(pqr.BaseMetal1Thickness)} mm</td></tr>");
                // 2026-11-13：覆层就是母材2（牌号/类别/组别/厚度 T1 全在 base_metal2_*），
                // 不再有单独的 clad_layer_* 列 —— 报告与母材栏读的是同一份数，不会两处打架。
                sb.AppendLine($"<tr><td>覆层母材（母材2）</td><td>{pqr.BaseMetal2Grade}({pqr.BaseMetal2Category}/{pqr.BaseMetal2Group})，厚度 T1 = {Fmt1OrDash(pqr.BaseMetal2Thickness)} mm</td></tr>");
                sb.AppendLine($"<tr><td>焊接顺序（D.2.3）</td><td>{pqr.WeldOrder}</td></tr>");
                sb.AppendLine($"<tr><td>弯曲试验类型</td><td>{pqr.BendTestType}</td></tr>");
                sb.AppendLine($"<tr><td>基层厚度适用范围（D.2.2）</td><td>{CladRangeStr(pqr.QualifiedBaseMetalThicknessMin, pqr.QualifiedBaseMetalThicknessMax)}</td></tr>");
                sb.AppendLine($"<tr><td>基层焊缝金属厚度适用范围</td><td>{CladBaseWeldRange(pqr)}</td></tr>");
                sb.AppendLine($"<tr><td>覆层厚度适用范围（D.2.2）</td><td>{CladRangeStr(pqr.QualifiedCladThicknessMin, pqr.QualifiedCladThicknessMax)}</td></tr>");
                sb.AppendLine($"<tr><td>覆层焊缝金属厚度适用范围</td><td>{CladRangeStr(pqr.QualifiedCladWeldMetalThicknessMin, pqr.QualifiedCladWeldMetalThicknessMax)}</td></tr>");
                sb.AppendLine($"<tr><td>覆层焊缝金属评定最小厚度 b（D.2.3 a)）</td><td>≥ {Fmt1OrDash(pqr.QualifiedSurfacingThicknessMin)} mm</td></tr>");
                sb.AppendLine($"<tr><td>是否进行冲击试验</td><td>{(pqr.HasImpactTest ? "是" : "否")}（{ccalc.GetCladPlateImpactScope()}）</td></tr>");
                sb.AppendLine(ccalc.CladPlateRequiresChemicalAnalysis(pqr.WeldOrder)
                    ? "<tr><td>焊缝金属化学成分分析（D.2.3 a)）</td><td>必需 —— 先焊基层再焊覆层，应按图17 及 7.3.2 b) 测定加工表面至过渡层焊缝与基层焊材施焊焊缝金属交界面的距离 b</td></tr>"
                    : "<tr><td>焊缝金属化学成分分析（D.2.3 b)）</td><td>不需进行 —— 先焊覆层再焊基层，焊缝金属厚度有效范围按正文执行</td></tr>");
                sb.AppendLine($"<tr><td>检验项目（D.2.4 / D.3）</td><td>{ccalc.GetCladPlateInspectionText(cladParticipates)}</td></tr>");
                sb.AppendLine($"<tr><td>拉伸合格指标（D.2.5 a) / D.3）</td><td>{ccalc.GetCladPlateTensileRequirementText(cladParticipates)}</td></tr>");
                sb.AppendLine("<tr><td>弯曲合格指标（D.2.5 b)）</td><td>按正文规定；对轧制复合法、爆炸焊接法和堆焊法生产的复合板对接接头，侧弯试样复合界面未结合缺陷引起的分层、裂纹允许重新取样试验</td></tr>");
            }
            else if (isSurfacing)
            {
                // 第7章 耐蚀堆焊：评定条件为堆焊专属项（7.1.4 表16 / 7.3.2 / 表15）
                sb.AppendLine($"<tr><td>堆焊层评定最小厚度（7.3.2）</td><td>{Fmt1OrDash(pqr.SurfacingMinThickness)} mm</td></tr>");
                sb.AppendLine($"<tr><td>基层厚度适用范围（7.1.4 表16）</td><td>≥ {Fmt1OrDash(pqr.QualifiedBaseMetalThicknessMin)} mm（上限不限）</td></tr>");
                sb.AppendLine($"<tr><td>评定最小堆焊层厚度</td><td>≥ {Fmt1OrDash(pqr.QualifiedSurfacingThicknessMin)} mm</td></tr>");
                sb.AppendLine("<tr><td>说明</td><td>本评定按 NB/T 47014-2023 第7章执行：检验项目为渗透检测、弯曲试验（4 个侧弯试样）、化学成分分析与耐蚀性能，不进行拉伸与冲击试验</td></tr>");
            }
            else
            {
                sb.AppendLine($"<tr><td>弯曲试验类型</td><td>{pqr.BendTestType}</td></tr>");
                string impactText = pqr.HasImpactTest ? "是" : "否";
                if (pqr.HasImpactTest)
                {
                    bool methodApplies = QualificationCalculator.IsImpactThicknessTestMethod(pqr.WeldingMethodName);
                    bool pwhtExempt = pqr.PwhtCategory.IsAboveUpperTransformation();
                    bool duplexExempt = pqr.BaseMetal1Category == "Fe-10H";
                    const string tightenNote = "T≥6mm 时母材厚度下限取 T 与 16mm 的较小值；T&lt;6mm 时取 T/2（6.1.5.2）";

                    string note;
                    if (!methodApplies)
                        note = "本焊接方法不在 6.1.5.2 适用范围（仅限焊条电弧焊、埋弧焊、钨极气体保护焊、熔化极气体保护焊、等离子弧焊、气电立焊），厚度范围仍按表6/表7";
                    else if (pwhtExempt)
                        note = "试件经高于上转变温度的焊后热处理（含固溶处理、正火+回火），仍按表6/表7";
                    else if (duplexExempt)
                        note = "奥氏体-铁素体双相钢焊接接头，仍按表6/表7";
                    else if (pqr.BaseMetal1Category == "Fe-8")
                        note = "母材为奥氏体不锈钢但未经固溶处理，不属豁免情形：" + tightenNote;
                    else
                        note = tightenNote;
                    impactText += "（" + note + "）";
                }
                sb.AppendLine($"<tr><td>是否进行冲击试验</td><td>{impactText}</td></tr>");
            }
            sb.AppendLine("</table>");

            // 力学性能与金相试验报告编号（表G.2 试验结果栏，排在无损检测之上——
            // 报告阅读顺序是"试件做了什么试验"再到"探伤结论"）。
            // 2026-11-12 起只记编号，结论与逐件数据留在原始报告里，靠编号回查。
            sb.AppendLine("<h2>试验报告编号</h2>");
            sb.AppendLine("<table class='detail'>");
            sb.AppendLine($"<tr><td>拉伸试验</td><td>{pqr.TensileTestReportNo}</td></tr>");
            sb.AppendLine($"<tr><td>弯曲试验（{pqr.BendTestType}）</td><td>{pqr.BendTestReportNo}</td></tr>");
            sb.AppendLine($"<tr><td>冲击试验</td><td>{pqr.ImpactTestReportNo}</td></tr>");
            sb.AppendLine($"<tr><td>金相试验（宏观）</td><td>{pqr.MacroTestReportNo}</td></tr>");
            sb.AppendLine($"<tr><td>金相检验（微观）</td><td>{pqr.MicroTestReportNo}</td></tr>");
            sb.AppendLine("</table>");

            // NDT检测结果
            sb.AppendLine("<h2>无损检测结果</h2>");
            sb.AppendLine("<table class='detail'>");
            sb.AppendLine($"<tr><td>VT外观检查</td><td>{pqr.VtResult}</td></tr>");
            sb.AppendLine($"<tr><td>PT渗透检测</td><td>{pqr.PtResult}</td></tr>");
            sb.AppendLine($"<tr><td>MT磁粉检测</td><td>{pqr.MtResult}</td></tr>");
            sb.AppendLine($"<tr><td>UT超声检测</td><td>{pqr.UtResult}</td></tr>");
            sb.AppendLine($"<tr><td>RT射线检测</td><td>{pqr.RtResult}</td></tr>");
            sb.AppendLine("</table>");

            // 第7章 耐蚀堆焊的检验结果（侧弯 / 缺陷值 / 化学成分 / 耐蚀性能）随录入项一并删除（2026-11-13），
            // 渗透检测结果仍在上面「无损检测结果」表里。

            // 厚度适用范围（2026-11-08 与 pWPS 统一；只写母材厚度范围）
            sb.AppendLine("<h2>厚度适用范围</h2>");
            sb.AppendLine("<table class='detail'>");
            if (isSurfacing)
            {
                // 第7章：基层按 7.1.4 表16（仅下限），堆焊层按 7.3.2（仅下限，无上限）
                sb.AppendLine($"<tr><td>基层厚度范围（表16）</td><td>≥ {pqr.QualifiedBaseMetalThicknessMin:F1} mm（上限不限）</td></tr>");
                sb.AppendLine($"<tr><td>堆焊层厚度范围（7.3.2）</td><td>≥ {pqr.WeldMetalThickness:F1} mm（上限不限）</td></tr>");
            }
            else
            {
                // 上限为 null = 不限（NormalizeMax 统一后的写法）。
                // 6.1.5.5：对接试件评定合格的工艺用于焊件角焊缝时，焊件厚度（母材与焊缝金属）
                // 的有效范围不限 —— 所以角焊缝那一行默认就是「不限」，但允许手填收紧。
                sb.AppendLine($"<tr><td>对接焊缝 母材厚度范围</td><td>{RangeOrUnlimited(pqr.QualifiedBaseMetalThicknessMin, pqr.QualifiedBaseMetalThicknessMax)}</td></tr>");
                sb.AppendLine($"<tr><td>角焊缝 母材厚度范围（6.1.5.5）</td><td>{RangeOrUnlimited(pqr.QualifiedFilletBaseMetalThicknessMin, pqr.QualifiedFilletBaseMetalThicknessMax)}</td></tr>");
            }
            sb.AppendLine("</table>");

            // 结论
            sb.AppendLine("<h2>结论</h2>");
            sb.AppendLine("<p>本评定按 NB/T 47014—2023 及技术要求规定焊接试件、无损检测、热处理、测定性能，确认试验记录正确。</p>");
            sb.AppendLine($"<p class='result'><b>评定结果：{pqr.Result}</b></p>");

            // 签字栏
            sb.AppendLine("<div class='signature'>");
            sb.AppendLine("<table><tr>");
            sb.AppendLine($"<td>焊工：{pqr.WelderName} 日期：{pqr.WeldingDate:yyyy-MM-dd}</td>");
            sb.AppendLine($"<td>编制：{pqr.PreparedBy} 日期：{pqr.PreparedDate:yyyy-MM-dd}</td>");
            sb.AppendLine("</tr><tr>");
            sb.AppendLine($"<td>审核：{pqr.ReviewedBy} 日期：{pqr.ReviewDate:yyyy-MM-dd}</td>");
            sb.AppendLine($"<td>批准：{pqr.ApprovedBy} 日期：{pqr.ApprovalDate:yyyy-MM-dd}</td>");
            sb.AppendLine("</tr><tr>");
            sb.AppendLine($"<td colspan='2'>第三方检验：{pqr.ThirdPartyInspector} 日期：{pqr.ThirdPartyInspectionDate:yyyy-MM-dd}</td>");
            sb.AppendLine("</tr></table></div>");

            sb.AppendLine("</div></body></html>");

            return sb.ToString();
        }

        /// <summary>
        /// 生成附录E（换热管与管板）评定报告 HTML。
        ///
        /// **版式与 <see cref="GeneratePqrReport"/> 完全一致**（同一份 <see cref="GetReportStyle"/>、
        /// 同一套分节顺序与表格样式、同样的签字栏）：附录E 的评定报告本来就是表G.2 的一个特例，
        /// 只需把「母材」一节换成分列的管板/换热管，并补上本附录特有的管孔与接头尺寸、焊脚检验。
        /// 不另起一套模板，避免同一份报告两种排法。
        /// </summary>
        public string GenerateTtsReport(TubeToTubeSheetPqr tts)
        {
            var sb = new StringBuilder();
            sb.AppendLine("<!DOCTYPE html><html><head><meta charset='utf-8'>");
            sb.AppendLine("<title>焊接工艺评定报告 (PQR · 附录E 换热管与管板)</title>");
            sb.AppendLine(GetReportStyle());
            sb.AppendLine("</head><body>");
            sb.AppendLine("<div class='report'>");

            sb.AppendLine("<div class='header'>");
            sb.AppendLine("<h1>焊接工艺评定报告 (PQR)</h1>");
            sb.AppendLine("<p class='standard'>依据 NB/T 47014—2023 附录E（换热管与管板）</p>");
            sb.AppendLine("</div>");

            sb.AppendLine("<div class='info-row'>");
            sb.AppendLine("<span>单位名称：________________</span>");
            sb.AppendLine($"<span>PQR编号：<b>{tts.PqrNo}</b></span>");
            sb.AppendLine($"<span>pWPS编号：{tts.PwpsNo}</span>");
            sb.AppendLine("</div>");

            // 焊接方法
            sb.AppendLine("<h2>焊接方法</h2>");
            sb.AppendLine("<table><tr>");
            sb.AppendLine($"<td>焊接方法：{tts.WeldingMethodName}</td>");
            sb.AppendLine($"<td>机动化程度：{tts.MechanizationLevel}</td>");
            sb.AppendLine("<td>焊接接头：角接（换热管与管板）</td>");
            sb.AppendLine("</tr></table>");

            // 母材（管板 / 换热管 分列；对应关系是母材2=管板、母材1=换热管，
            // 报告仍按"管板在前"排，因为评定对象是管板接头）
            sb.AppendLine("<h2>母材</h2>");
            sb.AppendLine("<table class='detail'>");
            sb.AppendLine("<tr><th>项目</th><th>管板</th><th>换热管</th></tr>");
            sb.AppendLine($"<tr><td>材料牌号</td><td>{tts.TubeSheetBaseMetalGrade}</td><td>{tts.TubeBaseMetalGrade}</td></tr>");
            sb.AppendLine($"<tr><td>类别号</td><td>{tts.TubeSheetBaseMetalCategory}</td><td>{tts.TubeBaseMetalCategory}</td></tr>");
            sb.AppendLine($"<tr><td>规格(mm)</td><td>{FmtPos(tts.TubeSheetThickness)}（板厚）</td><td>Ø{FmtPos(tts.TubeOuterDiameter)}×{FmtPos(tts.TubeWallThickness)}（外径×壁厚）</td></tr>");
            if (tts.IsTubeSheetClad)
                sb.AppendLine($"<tr><td>管板堆焊层</td><td>{tts.CladdingMaterial}，厚度 {Fmt1OrDash(tts.CladdingThickness)} mm</td><td>—</td></tr>");
            sb.AppendLine($"<tr><td>试件类别</td><td colspan='2'>{tts.CouponType}</td></tr>");
            sb.AppendLine("</table>");

            // 接头与管孔（附录E 特有；E.5.1.1 c) d) 的比对对象就在这里）
            sb.AppendLine("<h2>接头与管孔</h2>");
            sb.AppendLine("<table class='detail'>");
            sb.AppendLine($"<tr><td>坡口形式</td><td>{tts.GrooveType}</td></tr>");
            sb.AppendLine($"<tr><td>坡口角度(°)</td><td>{Fmt1OrDash(tts.TubeHoleGrooveAngle)}</td></tr>");
            sb.AppendLine($"<tr><td>坡口深度(mm)</td><td>{Fmt1OrDash(tts.TubeHoleGrooveDepth)}</td></tr>");
            sb.AppendLine($"<tr><td>孔桥宽度 B(mm)</td><td>{Fmt1OrDash(tts.BridgeWidth)}</td></tr>");
            sb.AppendLine($"<tr><td>焊脚高度 l（设计文件规定，mm）</td><td>{Fmt1OrDash(tts.MinFilletLegSizeRequired)}</td></tr>");
            sb.AppendLine($"<tr><td>焊前管子胀接</td><td>{(tts.IsTubeExpanded ? "有" : "无")}</td></tr>");
            sb.AppendLine($"<tr><td>焊前/层间清理</td><td>{tts.CleaningMethod}</td></tr>");
            sb.AppendLine("</table>");

            // 填充金属
            sb.AppendLine("<h2>填充金属</h2>");
            sb.AppendLine("<table class='detail'>");
            sb.AppendLine($"<tr><td>型号/牌号</td><td>{tts.FillerMetalGrade}</td></tr>");
            sb.AppendLine($"<tr><td>分类代号</td><td>{tts.FillerMetalClassification}</td></tr>");
            sb.AppendLine($"<tr><td>规格</td><td>{OrDash(tts.FillerMetalSpec)}</td></tr>");
            sb.AppendLine($"<tr><td>预置填充金属 / 根部自熔</td><td>{(tts.HasPresetFillerMetal ? "有预置" : "无预置")} / {(tts.IsRootSelfFusion ? "根部自熔" : "非自熔")}</td></tr>");
            sb.AppendLine("</table>");

            // 焊后热处理
            sb.AppendLine("<h2>焊后热处理</h2>");
            sb.AppendLine($"<p>类别：{GetPwhtCategoryName(tts.PwhtCategory)}");
            if (tts.PwhtCategory != PwhtCategory.None)
                sb.AppendLine($"，保温温度：{tts.PwhtTemperature} ℃，保温时间：{tts.PwhtHoldTime} h");
            sb.AppendLine("</p>");

            // 焊接位置与道数
            sb.AppendLine("<h2>焊接位置</h2>");
            sb.AppendLine($"<p>管子与管板接头：{tts.WeldPosition}，方向：{tts.WeldingDirection}，{(tts.IsSinglePass ? "单道焊" : "多道焊")}</p>");

            // 焊接工艺参数（单组实测值，与 PQR 的子表对应）
            sb.AppendLine("<h2>焊接工艺参数（实测值）</h2>");
            sb.AppendLine("<table class='detail'>");
            sb.AppendLine("<tr><th>电源种类及极性</th><th>电流(A)</th><th>电压(V)</th><th>速度(mm/min)</th><th>预热(℃)</th><th>道间(℃)</th></tr>");
            sb.AppendLine($"<tr><td>{tts.CurrentType}</td><td>{Fmt0OrDash(tts.WeldingCurrent)}</td><td>{Fmt0OrDash(tts.ArcVoltage)}</td>"
                + $"<td>{Fmt0OrDash(tts.WeldingSpeed)}</td><td>{Fmt0OrDash(tts.PreheatTemp)}</td><td>{Fmt0OrDash(tts.InterpassTemp)}</td></tr>");
            sb.AppendLine("</table>");

            // 检验结果（2026-11-12 简化：只留外观与渗透结论 + 焊脚高度 l 的设计值；
            // 焊脚实测/外观缺陷/外观尺寸/金相细项已从库删除，详情见纸质报告）
            sb.AppendLine("<h2>检验结果</h2>");
            sb.AppendLine("<table class='detail'>");
            sb.AppendLine($"<tr><td>外观检查</td><td>{tts.VisualInspectionResult}</td></tr>");
            sb.AppendLine($"<tr><td>渗透检测</td><td>{tts.PtResult}</td></tr>");
            sb.AppendLine($"<tr><td>焊脚高度 l（设计要求）</td><td>{Fmt1OrDash(tts.MinFilletLegSizeRequired)} mm</td></tr>");
            sb.AppendLine("</table>");

            // 评定适用范围（E.5.1：评的是换热管壁厚，不是板厚）
            sb.AppendLine("<h2>评定适用范围</h2>");
            sb.AppendLine("<table class='detail'>");
            sb.AppendLine($"<tr><td>换热管壁厚范围</td><td>{RangeStr(tts.QualifiedTubeWallThicknessMin, tts.QualifiedTubeWallThicknessMax)} mm</td></tr>");
            // E.5.1.3：2026-11-12 按用户口径改为「≤ 1.1 × 试件孔桥 B」
            sb.AppendLine($"<tr><td>适用孔桥宽度</td><td>{(tts.QualifiedBridgeWidthMax.HasValue ? "≤ " + Fmt1OrDash(tts.QualifiedBridgeWidthMax) + " mm（= 1.1 × 试件孔桥 B）" : "—")}</td></tr>");
            sb.AppendLine($"<tr><td>母材覆盖</td><td>管板 {tts.TubeSheetBaseMetalCategory}、换热管 {tts.TubeBaseMetalCategory}（按 6.1.2 类别/组别号覆盖）</td></tr>");
            sb.AppendLine("</table>");

            // 结论
            sb.AppendLine("<h2>结论</h2>");
            sb.AppendLine("<p>本评定按 NB/T 47014—2023 附录E 及技术要求规定焊接试件、无损检测、热处理、测定性能，确认试验记录正确。</p>");
            sb.AppendLine($"<p class='result'><b>评定结果：{tts.Result}</b></p>");

            // 签字栏（与 PQR 报告同一版式）
            sb.AppendLine("<div class='signature'>");
            sb.AppendLine("<table><tr>");
            sb.AppendLine($"<td>焊工：{tts.WelderName} 日期：{tts.WeldingDate:yyyy-MM-dd}</td>");
            sb.AppendLine($"<td>编制：{tts.PreparedBy} 日期：{tts.PreparedDate:yyyy-MM-dd}</td>");
            sb.AppendLine("</tr><tr>");
            sb.AppendLine($"<td>审核：{tts.ReviewedBy} 日期：{tts.ReviewDate:yyyy-MM-dd}</td>");
            sb.AppendLine($"<td>批准：{tts.ApprovedBy} 日期：{tts.ApprovalDate:yyyy-MM-dd}</td>");
            sb.AppendLine("</tr><tr>");
            sb.AppendLine($"<td colspan='2'>第三方检验：{tts.ThirdPartyInspector} 日期：{tts.ThirdPartyInspectionDate:yyyy-MM-dd}</td>");
            sb.AppendLine("</tr></table></div>");

            sb.AppendLine("</div></body></html>");

            return sb.ToString();
        }

        private string GetJointSketchHtml(string storedPath, string caption = "接头简图")
        {
            if (_sketchToDataUri == null) return "";
            string uri;
            try
            {
                uri = _sketchToDataUri(storedPath);
            }
            catch
            {
                return "";
            }
            if (string.IsNullOrEmpty(uri)) return "";
            return $"<h2>{caption}</h2><div class='sketch'><img src='{uri}' alt='{caption}' /></div>";
        }

        #region 辅助方法

        private string GetMechanizationLevel(Pwps p)
        {
            // 2026-11-17：机动化程度由工艺参数子表汇总写进主表，报告直接打印该值
            // （原先是固定打印三个空复选框，等于没写）。
            return string.IsNullOrWhiteSpace(p.MechanizationLevel)
                ? "手工□  机动□  自动□" : p.MechanizationLevel;
        }

        /// <summary>厚度范围文本：上限为空或 0 表示“不限”</summary>
        private static string RangeStr(double? min, double? max)
        {
            if (!min.HasValue && !max.HasValue) return "";
            string lo = min.HasValue ? min.Value.ToString("F1") : "0";
            string hi = max.HasValue && max.Value > 0 ? max.Value.ToString("F1") : "不限";
            return lo + " ~ " + hi;
        }

        /// <summary>
        /// 厚度适用范围的单元格文本：0 与 NULL 都读作「不限」（见 Pqr 上的范围字段约定），
        /// 所以两端都不限时写「不限 mm」。带单位，调用方不再自己拼 " mm"。
        /// </summary>
        private static string RangeOrUnlimited(double? min, double? max)
        {
            bool noMin = !min.HasValue || min.Value <= 0;
            bool noMax = !max.HasValue || max.Value <= 0;
            if (noMin && noMax) return "不限";
            string lo = noMin ? "0" : min.Value.ToString("F1");
            string hi = noMax ? "不限" : max.Value.ToString("F1");
            return lo + " ~ " + hi + " mm";
        }

        /// <summary>复合板厚度范围文本（D.2.2）：上限为空/≤0 表示“上限不限”。</summary>
        /// <summary>工艺参数范围的单元格文本：两侧都有写 "a~b"，只有一侧写 "≥a"/"≤b"，都没有留空。</summary>
        private static string RangeCell(double? min, double? max, string fmt)
        {
            if (min.HasValue && max.HasValue) return min.Value.ToString(fmt) + "~" + max.Value.ToString(fmt);
            if (min.HasValue) return "≥" + min.Value.ToString(fmt);
            if (max.HasValue) return "≤" + max.Value.ToString(fmt);
            return "";
        }

        /// <summary>
        /// 复合板基层焊缝金属范围（D.2.2）—— 2026-11-09 删掉 pqr.qualified_weld_metal_* 后，
        /// 改从逐方法明细的基层行读；没录明细行就显示 "-"，不编造数字。
        /// </summary>
        private static string CladBaseWeldRange(Pqr pqr)
        {
            if (pqr.MethodRanges != null)
                foreach (var mr in pqr.MethodRanges)
                    if (mr.CladLayerSide == "基层" || mr.CladLayerSide == null)
                        return CladRangeStr(mr.WeldMetalThicknessMin, mr.WeldMetalThicknessMax);
            return "-";
        }

        private static string CladRangeStr(double? min, double? max)
        {
            // 下限为空 = 该项没算/没录（例如覆层焊缝金属厚度未填），显示 "-"，
            // 不要输出「≥- mm」这种看起来像有值的假数据。
            if (!min.HasValue) return "-";
            string lo = min.Value.ToString("F1");
            if (!max.HasValue || max.Value <= 0) return $"≥{lo} mm（上限不限）";
            return $"{lo}~{max.Value:F1} mm";
        }

        /// <summary>保留 1 位小数；为空显示 “-”（原版 PQR 报告中的本地函数 L / LS / LC）。</summary>
        /// <summary>
        /// 非空 double 的渲染：≤ 0 视为"没填"打"—"。
        /// 这几列在库里是 NOT NULL DEFAULT 0（板厚、管径、壁厚），新记录没填时就是 0，
        /// 直接打出来会变成"Ø0.0×0.0"，比空着更容易误导。
        /// </summary>
        private static string FmtPos(double v)
        {
            return v > 0 ? v.ToString("F1") : "-";
        }

        /// <summary>整数位渲染（电流/电压/速度/温度，与 PQR 报告同一口径）。</summary>
        private static string Fmt0OrDash(double? v)
        {
            return v.HasValue ? v.Value.ToString("F0") : "-";
        }

        /// <summary>
        /// 三态布尔渲染：NULL = 未记录，**不能**说成"未见"——那是在替检验结果下结论。
        /// </summary>
        private static string TriText(bool? v, string whenTrue, string whenFalse)
        {
            if (!v.HasValue) return "未记录";
            return v.Value ? whenTrue : whenFalse;
        }

        private static string Fmt1OrDash(double? v)
        {
            return v.HasValue ? v.Value.ToString("F1") : "-";
        }

        /// <summary>文本没填就显示「-」：焊条电弧焊不涉及单丝/多丝，报告里留空白看着像漏打。</summary>
        private static string OrDash(string text)
        {
            return string.IsNullOrWhiteSpace(text) ? "-" : text.Trim();
        }

        /// <summary>
        /// 保护气流量单元格（2026-11-27 起流量是文本，可存「11-15」这种范围）：
        /// 有值就原样加单位，没填留空白（不写「- L/min」这种看着像漏打的形态）。
        /// </summary>
        private static string FlowCell(string flow)
        {
            string v = (flow ?? "").Trim();
            return v.Length == 0 ? "" : v + " L/min";
        }

        /// <summary>
        /// 母材规格文字：有外径/壁厚就按管给「Ø外径×壁厚」，否则按板给厚度。
        /// 母材1、母材2 用同一条规则，不按接头类型区分 —— 同一批字段，填什么显示什么。
        /// </summary>
        private static string SpecText(double? thickness, double? outerDiameter, double? wallThickness)
        {
            // 与录入框共用同一套拼法（BaseMetalSpec），报告和界面不会各写一种
            string text = BaseMetalSpec.Format(thickness, outerDiameter, wallThickness);
            return string.IsNullOrEmpty(text) ? "-" : text;
        }

        private string GetPwhtCategoryName(PwhtCategory cat)
        {
            // 显示名统一取 PwhtLabels（2026-11-13 用户定名），不要在报告里另写一套
            return PwhtLabels.ShortName(cat);
        }

        private string GetReportStyle()
        {
            return @"<style>
body { font-family: 'SimSun', '宋体', serif; font-size: 14px; margin: 20px; }
.report { max-width: 800px; margin: 0 auto; border: 2px solid #000; padding: 20px; }
.header { text-align: center; border-bottom: 2px solid #000; padding-bottom: 10px; margin-bottom: 15px; }
.header h1 { font-size: 22px; margin: 5px 0; }
.standard { font-size: 12px; color: #666; }
.info-row { display: flex; justify-content: space-between; margin-bottom: 15px; flex-wrap: wrap; }
.info-row span { margin-right: 20px; }
h2 { font-size: 16px; background: #f0f0f0; padding: 5px 10px; margin: 15px 0 10px 0; border-left: 4px solid #333; }
h3 { font-size: 14px; margin: 12px 0 6px 0; color: #333; }
.sketch { text-align: center; margin: 10px 0; }
.sketch img { max-width: 100%; max-height: 600px; border: 1px solid #999; }
table { width: 100%; border-collapse: collapse; margin-bottom: 10px; }
td, th { border: 1px solid #999; padding: 5px 8px; text-align: left; font-size: 13px; }
th { background: #e8e8e8; font-weight: bold; }
.detail td { padding: 4px 8px; }
.signature { margin-top: 30px; border-top: 1px solid #999; padding-top: 10px; }
.signature table { border: none; }
.signature td { border: none; padding: 5px 15px; }
.result { font-size: 18px; text-align: center; color: #c00; }
.inspection { border: 1px solid #000; padding: 8px 10px; white-space: normal; line-height: 1.7; }
@media print { body { margin: 0; } .report { border: none; } }
</style>";
        }

        #endregion
    }
}
