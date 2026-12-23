namespace WeldKit.Domain.Wpq.Models
{
    /// <summary>
    /// 填充金属牌号的一组**冲击试验条件**（对应表 <c>filler_metal_grade_impacts</c>）：
    /// 试验温度 + 冲击吸收能量，同一条记录上的两列。
    ///
    /// <para><b>为什么挂在牌号上、而不挂在某个标准型号下</b>：冲击条件是**熔敷金属本身的属性** ——
    /// J507 的低氢钠型熔敷金属既能过「-20℃/47J」也能过「-46℃/27J」，
    /// 这跟它按 GB/T 5117 叫 E5015、还是按 AWS A5.1 叫 E7015 **没有对应关系**。
    /// 标准型号只是"一串字 → 分类代号"的翻译入口（见 <see cref="FillerMetalGradeStandard"/>），
    /// 两组信息是牌号的两个**平级**属性清单，互不隶属。</para>
    ///
    /// <para>多组条件时，6.1.3.3 的比较值取全部条件里的**最低冲击功**
    /// （<see cref="FillerMetalGrade.LowestImpactEnergyJ"/>）。</para>
    /// </summary>
    public class FillerMetalGradeImpact
    {
        public int Id { get; set; }

        /// <summary>所属牌号 <c>filler_metal_grades.id</c>。</summary>
        public int GradeId { get; set; }

        /// <summary>冲击试验温度 ℃（如 -20、-46；**0 是有效值**，不能当"未填"）。</summary>
        public double? TestTemperature { get; set; }

        /// <summary>冲击吸收能量 KV2（J，如 27、47）。</summary>
        public double? ImpactEnergyJ { get; set; }

        /// <summary>展示顺序（按录入顺序，0 起）。</summary>
        public int SortOrder { get; set; }
    }
}
