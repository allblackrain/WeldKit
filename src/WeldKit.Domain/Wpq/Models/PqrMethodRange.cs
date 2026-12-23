namespace WeldKit.Domain.Wpq.Models
{
    /// <summary>
    /// PQR 每种焊接方法的适用厚度范围（`pqr_method_range`）—— 2026-11-06 新增，
    /// 结构与 <see cref="PwpsMethodRange"/> 完全一致，算法也共用同一套。
    ///
    /// **一行 = 一种焊接方法 + 一种填充金属类别 + 层别**。
    /// 为什么 PQR 也要按方法分行：一个试件常用多种方法（打底 SMAW + 填充 SAW），
    /// 各自的焊缝金属厚度不同，覆盖范围自然不同（表6/表7 的上限就取决于这个厚度）。
    /// 塞进 pqr 主表那一组 <c>qualified_*</c> 里，只能表达"整体"，
    /// 报告上读者分不清是哪种方法覆盖到多厚。
    ///
    /// 与主表那一组的关系：主表仍写"整体评定范围"（评定合格时的汇总结果，兼容旧逻辑与列表展示），
    /// 本子表写"逐方法"的明细；两者由同一入口算出，不存在第二套算法。
    /// </summary>
    public class PqrMethodRange
    {
        public int Id { get; set; }
        public int PqrId { get; set; }
        public int Seq { get; set; }

        /// <summary>焊接方法</summary>
        public int? WeldingMethodId { get; set; }
        public string WeldingMethodName { get; set; }

        /// <summary>填充金属类别号（如 Fe-1 / FeT-8）。同方法用两种类别时各占一行。</summary>
        public string FillerMetalClassification { get; set; }

        /// <summary>
        /// 层别：基层 / 覆层 / null（不分层）。复合板基层与覆层的母材厚度不同
        /// （基层 T2、覆层 T1），范围必须各按自己的厚度算。只决定用主表哪个厚度。
        /// </summary>
        public string CladLayerSide { get; set; }

        /// <summary>该方法的焊缝金属厚度 (mm) —— 表6/表7 的输入</summary>
        public double? WeldMetalThickness { get; set; }

        /// <summary>算出的：焊件母材厚度范围下限 (mm)</summary>
        public double? BaseMetalThicknessMin { get; set; }
        /// <summary>算出的：焊件母材厚度范围上限 (mm)，null = 不限</summary>
        public double? BaseMetalThicknessMax { get; set; }
        /// <summary>算出的：焊件焊缝金属厚度范围下限 (mm)</summary>
        public double? WeldMetalThicknessMin { get; set; }
        /// <summary>算出的：焊件焊缝金属厚度范围上限 (mm)，null = 不限</summary>
        public double? WeldMetalThicknessMax { get; set; }

        /// <summary>
        /// 这四格范围是人手填的（2026-11-13）。true 时保存与「按评定条件重算」都跳过这一行 ——
        /// 与 <see cref="PwpsMethodRange.RangeManual"/> 同名同义，两个表单行为一致。
        /// 改该行的「焊缝金属厚度」或「层别」= 换了计算输入，会退回自动值。
        /// </summary>
        public bool RangeManual { get; set; }

        public string Remarks { get; set; }
    }
}
