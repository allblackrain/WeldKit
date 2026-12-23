namespace WeldKit.Domain.Models
{
    /// <summary>
    /// 受压卡生成结果的一行（本地库 <c>pressure_card_row</c>，按 <c>product_no</c> 分区）。
    /// <para>
    /// 一行 = 一个零件的一道工序：零件级字段（件号/名称/材质/规格…）在同一零件的每行重复，
    /// 导出时按 <c>Kind</c> + <c>PartOrder</c> 分组还原成"零件表头 + 工序表"。
    /// </para>
    /// <para>
    /// 2026-11-25 从 <c>ProcessCardRow.cs</c> 拆出来单独成文件——那个文件把工序库、话术库、
    /// 受压卡的模型堆在一起，删旧模块时容易误伤（已发生过一次）。
    /// </para>
    /// </summary>
    public sealed class PressureCardRow
    {
        public int Id { get; set; }

        /// <summary>产品编号（分区键，落库时去掉首尾空格）。</summary>
        public string ProductNo { get; set; }

        /// <summary>卡类别，存枚举名的字符串：Pressure / Purchased / Nozzle / ReinforcingRing。</summary>
        public string Kind { get; set; }

        /// <summary>零件在卡内的顺序，同 Kind 内从 1 递增（决定导出时的行序）。</summary>
        public int PartOrder { get; set; }

        public string PartNo { get; set; }
        public string Standard { get; set; }
        public string Name { get; set; }
        public string Material { get; set; }

        /// <summary>写进模板的规格（受压件的筒节/接管已做 DN、φ 换算，其余原样）。</summary>
        public string Spec { get; set; }

        /// <summary>
        /// 焊缝编号（主要受压件表头填，零件级）。导出时换行拼在「零件名称」后面，写进同一个格。
        /// </summary>
        public string WeldNo { get; set; }

        public double Quantity { get; set; }

        /// <summary>规格里解析出的壁厚（错边量/棱角度动态替换用），解析不到为 null。</summary>
        public double? WallThickness { get; set; }

        /// <summary>工序序号，1 起；0 表示该零件没匹配到工序（占位行，导出时只出零件表头）。</summary>
        public int StepNo { get; set; }

        public string StepName { get; set; }
        public string StepText { get; set; }

        /// <summary>操作者·日期（模板里手填，程序不写）。</summary>
        public string Operator { get; set; }

        /// <summary>检验结果（模板里手填，程序不写）。</summary>
        public string ExamResult { get; set; }

        /// <summary>检验员·日期（模板里手填，程序不写）。</summary>
        public string Inspector { get; set; }
    }
}
