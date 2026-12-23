namespace WeldKit.Domain.Wpq.Models
{
    /// <summary>
    /// 填充金属牌号的一条**标准型号**（对应表 <c>filler_metal_grade_standards</c>）：
    /// 一个牌号在不同标准体系下的叫法，例如 J507 = 「GB/T 5117 E5015」= 「AWS A5.1 E7015」。
    ///
    /// <para><b>这张表只回答一个问题：这串字是谁。</b> 录入 PQR/pWPS 时敲 <c>E5015</c> 或 <c>J507</c>
    /// 都能解析到同一个牌号、拿到同一个分类代号。</para>
    ///
    /// <para><b>冲击条件不在这里</b>（2026-11-16 用户明确）：试验温度-冲击吸收能量是**熔敷金属本身的属性**，
    /// 与按哪个标准叫它无关 —— J507 的熔敷金属既能过 -20℃/47J 也能过 -46℃/27J，
    /// 不管按 GB/T 5117 还是 AWS A5.1 称呼它。所以冲击条件是牌号下**另一张平级清单**
    /// （<see cref="FillerMetalGradeImpact"/>，表 <c>filler_metal_grade_impacts</c>）。
    /// 早先把「标准/型号」与「温度/冲击功」塞在同一行，隐含了"一个型号对一组条件"的错误前提 ——
    /// 一个型号有三组冲击条件时就得重复录三遍型号，改一次漏两次。</para>
    ///
    /// <para><b>类名与表名都叫 Standards 而不是 Specs</b>（2026-11-16 用户确认）：
    /// 「规格」在本项目里已经是**焊材尺寸**的专名 —— <c>pqr/pwps.filler_metal_spec</c> 存 <c>φ4.0</c>、
    /// 界面写「焊材规格(mm)」。叫 Specs 会被读成「这个牌号有哪些直径」。</para>
    /// </summary>
    public class FillerMetalGradeStandard
    {
        public int Id { get; set; }

        /// <summary>所属牌号 <c>filler_metal_grades.id</c>。</summary>
        public int GradeId { get; set; }

        /// <summary>适用标准（如 GB/T 5117、AWS A5.1）。</summary>
        public string Standard { get; set; }

        /// <summary>
        /// 标准型号（如 E5015、E7015）。解析牌号时与商业牌号一起作为匹配键 ——
        /// 商业牌号留空的记录**只能**靠它被解析到，所以「牌号空、型号也空」的明细没有意义。
        /// </summary>
        public string StandardModel { get; set; }

        /// <summary>展示顺序（按录入顺序，0 起）。</summary>
        public int SortOrder { get; set; }
    }
}
