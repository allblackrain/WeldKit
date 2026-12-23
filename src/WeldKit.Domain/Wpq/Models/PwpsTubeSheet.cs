using System;

namespace WeldKit.Domain.Wpq.Models
{
    /// <summary>
    /// 附录E 换热管-管板 pWPS 的**专属**参数（与 <see cref="Pwps"/> 1:1，存 `pwps_tube_sheet`）。
    ///
    /// 为什么单独成表而不是并进 pwps 主表：主表是表G.1 的通用栏目，一张表要同时容纳
    /// 对接/角接/堆焊/复合板/管对接；若把附录E 的"管孔、孔桥、坡口深度、焊脚高度 l"
    /// 也塞进去，这几列对其余接头形式永远是 NULL —— 而本系统的判定靠 **NULL = 未记录**
    /// 转「待确认」，"不适用"和"漏录"一旦都变成 NULL，判定器就再也分不开。
    ///
    /// 但也**只放表G.1 里没有对应栏目的东西**。下面这些事实在附录E 与第6章 是同一件事，
    /// 一律复用主表，本类不再存第二份（2026-11-03 修正，此前重复存了 17 列）：
    /// <list type="bullet">
    /// <item>换热管 = <see cref="Pwps.BaseMetal1Grade"/> 等；管板 = <see cref="Pwps.BaseMetal2Grade"/> 等（2026-11-05 反转）</item>
    /// <item>换热管外径/壁厚 = <see cref="Pwps.BaseMetal1OuterDiameter"/> / <see cref="Pwps.BaseMetal1WallThickness"/></item>
    /// <item>坡口形式/角度 = <see cref="Pwps.GrooveType"/> / <see cref="Pwps.GrooveAngle"/></item>
    /// <item>预热/道间 = <see cref="Pwps.MinPreheatTemp"/> / <see cref="Pwps.MaxInterpassTemp"/></item>
    /// <item>清理方法 = <see cref="Pwps.CleaningMethod"/>；焊接方向 = <see cref="Pwps.WeldingDirection"/></item>
    /// <item>焊接位置 = <see cref="Pwps.FilletWeldPosition"/>（附录E 是角接）</item>
    /// <item>单道焊/多道焊 = <see cref="Pwps.IsSinglePassPerSide"/></item>
    /// <item>电流种类与电流值 = <see cref="Pwps.Processes"/> 第一行（附录E 单道焊，就一行）</item>
    /// </list>
    ///
    /// 2026-11-04 又删了四项（`coupon_type` 与三个三态标记 预置填充金属/根部自熔/焊前胀接）：
    /// 本厂按 GB/T 151 设计，试件固定为**模拟组件**，不必选；预置填充/根部自熔/胀接本厂工艺
    /// 不涉及，留着空字段只会让人猜该填什么。对应判定见
    /// <see cref="Rules.TtsRequalificationValidator"/> 的 j/o/p 三条（标"本厂不涉及"）。
    ///
    /// <para>**`coupon_type` 2026-11-27 加回来**（用户要求留余地，将来未必只用模拟组件）：
    /// 默认「模拟组件」，与 pqr_tube_sheet.coupon_type 同列名同口径 —— pWPS 侧记"拟用哪种试件"，
    /// PQR 侧记"实际做的哪种"。三项三态标记仍不恢复。</para>
    ///
    /// **2026-11-05 再删五项**（管子伸出、管子内缩/平齐、管孔直径、孔中心距、管孔排列）：
    /// 这些是管子与管板的**零件几何**，不是表G.1 的工艺栏目，E.5.1.1 的 16 条重新评定因素
    /// 也不含它们 —— 编制规程的人不该被迫先去量零件。试件的实测值仍记在
    /// `pqr_tube_sheet`，那是评定记录该有的内容；两侧本来就不是同一件事。
    ///
    /// 数值一律可空：**NULL = 未记录**，判定时转「待确认」，不能当 0 处理
    /// （比如焊脚高度 l 记成 0，会被误判成「小于设计要求」直接要求重评）。
    /// </summary>
    public sealed class PwpsTubeSheet
    {
        /// <summary>
        /// 试件类别 (E.2)：角焊缝试件 / 对接焊缝试件 / 模拟组件。
        /// 空 = 未记录（投影时按「模拟组件」兜底）。取值清单见
        /// <see cref="Rules.QualificationCalculator.GetAvailableCouponTypes"/>。
        /// </summary>
        public string CouponType { get; set; }

        /// <summary>坡口深度 (mm) —— 表G.1 只有坡口角度与钝边，没有深度这一栏</summary>
        public double? GrooveDepth { get; set; }

        /// <summary>孔桥宽度 B (mm)，E.5.3</summary>
        public double? BridgeWidth { get; set; }

        /// <summary>设计要求的焊脚高度 l (mm)，E.5.1.1 c)</summary>
        public double? WeldHeightL { get; set; }

        /// <summary>
        /// 适用换热管壁厚范围下限 (mm)，E.5.1.2：试件壁厚 b≤2.5 时为 0.5b，b>2.5 时为 2.5。
        /// pWPS 侧存"设计拟采用的范围"，由换热管（母材1）壁厚自动算，与 pqr_tube_sheet 同口径。
        /// </summary>
        public double? QualifiedTubeWallThicknessMin { get; set; }

        /// <summary>适用换热管壁厚范围上限 (mm)：b≤2.5 时为 2b；b>2.5 时 NULL = 不限</summary>
        public double? QualifiedTubeWallThicknessMax { get; set; }

        /// <summary>
        /// 评定试件的孔桥宽度**上限** (mm)，E.5.1.3：试件 B 必须 ≤ 1.1 × 设计孔桥 Bn。
        /// 注意方向与 PQR 侧相反 —— 两侧是同一条不等式的两端：PQR 的试件 B 已知，结论是产品
        /// Bn 的下限；pWPS 的设计 Bn 已知，结论是试件 B 的上限。NULL = 未算（缺设计孔桥）。
        /// </summary>
        public double? QualifiedBridgeWidthMax { get; set; }
    }
}
