using System;

namespace WeldKit.Domain.Wpq.Models
{
    /// <summary>
    /// pWPS 每种焊接方法的适用厚度范围 —— 对应 NB/T 47014-2023 表G.1 的
    /// 「焊件母材厚度范围 / 焊件焊缝金属厚度范围」栏。
    ///
    /// **一行 = 一种焊接方法 + 一种填充金属类别**（2026-11-05 改）。
    /// 为什么带上填充金属类别：表5「改变填充金属类别」是重要因素，覆盖范围按类别分别成立。
    /// 典型场景是不锈钢-钢复合板 —— 基层 Fe-1、覆层 FeT-8 可能都用 SMAW，
    /// 只按方法记一行就说不清哪一段覆盖多厚，合成一个范围又等于把两条评定揉成一条。
    ///
    /// **范围是算出来的，不是手填的**：给 <see cref="WeldMetalThickness"/>（该方法的焊缝金属厚度）
    /// 与主表母材厚度，按表6/表7 得出 <see cref="BaseMetalThicknessMin"/> 等四列。
    /// 多方法时每种方法分到的厚度不同（打底 3mm + 填充 20mm），所以厚度按行存，
    /// 不能用 pWPS 主表那个"总焊缝金属厚度"。
    /// </summary>
    public class PwpsMethodRange
    {
        public int Id { get; set; }
        public int PwpsId { get; set; }
        public int Seq { get; set; }

        /// <summary>焊接方法</summary>
        public int? WeldingMethodId { get; set; }
        public string WeldingMethodName { get; set; }

        /// <summary>
        /// 填充金属类别号（如 Fe-1 / FeT-8）。同一种方法用两种类别填充金属时，
        /// 各占一行、各算各的范围。留空 = 该 pWPS 只用一种填充金属，按主表的填。
        /// </summary>
        public string FillerMetalClassification { get; set; }

        /// <summary>
        /// 层别：基层 / 覆层 / null（不分层）。
        /// 复合板的基层与覆层是两条焊缝、两种母材厚度（基层 T2、覆层 T1），范围必须各按
        /// 自己的厚度算，所以这一行要知道自己属于哪一层。**只决定用主表哪个厚度**，
        /// 厚度本身仍只存一处（<see cref="Pwps.BaseMetal1Thickness"/> / <see cref="Pwps.BaseMetal2Thickness"/>（母材2 = 覆层板））。
        /// 非复合板留 null，行为与以前一致。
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
        /// 手改过范围 = true（2026-11-12 加）。
        /// <para>
        /// 默认范围由表6/表7 算出，保存时每次重算；但工程师按产品情况调整范围是常态
        /// （例如试件只有一种厚度、实际要覆盖更宽）。一旦手改过就置 true，
        /// 保存与「按评定条件重算」都跳过这一行 —— 与结论区 <see cref="Pwps.QualifiedRangeManual"/>
        /// 同一条约定：手填优先，改任何输入都不会把它冲掉。
        /// </para>
        /// </summary>
        public bool RangeManual { get; set; }

        public string Remarks { get; set; }
    }
}
