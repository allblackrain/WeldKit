namespace WeldKit.Domain.Models
{
    /// <summary>
    /// 接管过程卡的一行：管口 / 焊缝编号 / 工作名称 / 工序内容。
    /// 四类接头（法兰自动焊、法兰手工焊、接管与筒体、接管与管箱）共用这一行结构，
    /// 每类在界面上是独立的一个标签页/数据表。当前只做界面骨架，不落库、不写 Excel。
    /// </summary>
    public sealed class NozzleCardRow
    {
        /// <summary>管口，如 T2 / S1 / TV。</summary>
        public string Nozzle { get; set; }

        /// <summary>焊缝编号（WL No.），如 B7 / D1。</summary>
        public string WeldNo { get; set; }

        /// <summary>工作名称（工序名称），如 组对 / 焊接 / RT检测。</summary>
        public string StepName { get; set; }

        /// <summary>工序内容（工艺内容及偏差）。</summary>
        public string StepText { get; set; }
    }
}
