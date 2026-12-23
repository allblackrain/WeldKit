namespace WeldKit.Domain.Wpq.Models
{
    /// <summary>
    /// 附录E 换热管-管板评定的**专属**参数（与 <see cref="Pqr"/> 1:1，存 `pqr_tube_sheet`）。
    ///
    /// 附录E 评定就是表G.2 的一种，只是接头是「换热管插进管板孔再焊」：
    /// **换热管 = 母材1**（外径/壁厚就是母材1 的规格：<see cref="Pqr.BaseMetal1OuterDiameter"/> /
    /// <see cref="Pqr.BaseMetal1WallThickness"/>）、**管板 = 母材2**（厚度取
    /// <see cref="Pqr.BaseMetal2Thickness"/>）、
    /// 接头形式仍是角接（<see cref="Pqr.JointType"/>），靠 <see cref="Pqr.IsTubeSheet"/> 标识。
    /// 所以本类**只放表G.2 没有的栏目**，其余一律复用主表，与 pWPS 侧
    /// <see cref="PwpsTubeSheet"/> 同一条口径：
    /// <list type="bullet">
    /// <item>母材、管子规格、坡口角度/钝边/间隙、预热道间、PWHT、位置方向道数、焊工日期、结果与审批 —— 主表</item>
    /// <item>电流种类/电流/电压/速度 —— <see cref="Pqr.Processes"/> 子表（按焊道，支持多方法）</item>
    /// <item>外观/渗透结论 —— <see cref="Pqr.VtResult"/> / <see cref="Pqr.PtResult"/></item>
    /// </list>
    ///
    /// 不放「预置填充金属 / 根部自熔 / 焊前胀接」：本厂工艺上不涉及
    /// （判定器 j) o) p) 三条标"本厂不涉及"）。
    /// <para>
    /// **试件类别（E.2）2026-11-27 补上**：原先按"本厂固定用模拟组件"不落库，
    /// 台账那一列是查询时用 `is_tube_sheet` 硬造出来的常量。用户要求留出余地 ——
    /// 将来若改用角焊缝试件/对接焊缝试件，得有地方存。默认值仍是「模拟组件」，
    /// 存量数据 ADD COLUMN 时按默认值回填，行为与以前一致。
    /// </para>
    ///
    /// 数值一律可空：**NULL = 未记录**，判定时转「待确认」，不能当 0
    /// （焊脚尺寸 l 记成 0 会被误判成「小于设计要求」，直接要求重评）。
    /// </summary>
    public sealed class PqrTubeSheet
    {
        /// <summary>
        /// 试件类别 (E.2)：角焊缝试件 / 对接焊缝试件 / 模拟组件。
        /// 空 = 未记录（读模型投影时按「模拟组件」兜底，与 2026-11-27 之前的行为一致）。
        /// 取值清单见 <see cref="Rules.QualificationCalculator.GetAvailableCouponTypes"/>。
        /// </summary>
        public string CouponType { get; set; }

        /// <summary>坡口深度 (mm)，E.5.1.1 d) —— 表G.2 只有坡口角度与钝边，没有深度这一栏</summary>
        public double? GrooveDepth { get; set; }

        /// <summary>评定试件孔桥宽度 B (mm)，E.5.3</summary>
        public double? BridgeWidth { get; set; }

        // 2026-11-06 删除零件几何七项（管子伸出/内缩、管孔直径/中心距/排列、
        // 模拟焊缝数量、管孔布置简图）—— 用户定：这些描述的是**管板这个零件**，
        // 不是焊接工艺；评定报告真正要判的是坡口深度、孔桥、焊脚这些接头尺寸。

        // === 焊脚尺寸 l (E.5.1.1 c) / E.5.4.5) ===
        /// <summary>
        /// 设计要求的焊脚尺寸 l (mm)，E.5.1.1 c)。
        /// **不另立 `WeldHeightL`**：E.5.1.1 c) 的 l 就是 E.5.4.5 的判定基准，是同一个量；
        /// 分两列会让 E.5.1.1 的 l 比对读到空值、判定恒为「待确认」。
        /// </summary>
        public double? MinFilletLegSizeRequired { get; set; }

        // 2026-11-12 删除「焊脚尺寸检验 / 外观检验(缺陷) / 外观尺寸 / 金相检验」四组字段
        // （实测焊脚尺寸、裂纹/气孔/管内壁熔化/管端烧穿、焊瘤/咬边、金相结论/根部焊透/未熔合/接弧面编号）。
        // 理由与「检验结果只存报告编号」同一条：公司入库的评定都是合格评定，逐项检验数据没有入库价值，
        // 判定真正要用的只有坡口深度、孔桥 B、焊脚高度 l 三项接头尺寸。详情留在纸质/PDF 报告里。

        // === 评定适用范围 (E.5.1) ===
        /// <summary>适用于焊件的换热管壁厚下限 (mm)</summary>
        public double? QualifiedTubeWallThicknessMin { get; set; }
        /// <summary>适用于焊件的换热管壁厚上限 (mm)</summary>
        public double? QualifiedTubeWallThicknessMax { get; set; }
        /// <summary>
        /// 适用于焊件的孔桥宽度**上限** (mm) = 1.1 × 试件孔桥宽度 B（2026-11-12 由下限改上限）。
        /// 语义：本条评定覆盖孔桥宽度不超过 1.1B 的焊件。null = 未记录试件 B。
        /// </summary>
        public double? QualifiedBridgeWidthMax { get; set; }
    }
}
