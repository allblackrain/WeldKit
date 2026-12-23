namespace WeldKit.Domain.Wpq.Models
{
    /// <summary>
    /// 母材牌号（NB/T 47014-2023 表1 的「牌号 + 标准 + UNS + σb下限」这一层），对应表 <c>base_metal_grades</c>。
    ///
    /// <para>2026-11-06 起类别/组别不再存在本行里，改为 <see cref="GroupId"/> 指向
    /// <see cref="BaseMetalGroup"/>。模型上仍保留 <see cref="CategoryCode"/> / <see cref="GroupCode"/>，
    /// 但它们是**查询时 JOIN 出来的只读投影**（仓储负责填），不是本表的列 ——
    /// 保留是因为判定、界面提示、覆盖查询有二十来处要读这两个码，没必要让每处都去 join。</para>
    ///
    /// <para>同一牌号可以出现在两个组别（如 SF310 既在 Fe-8-1 又在 Fe-8-2，取决于交货状态），
    /// 那是两条独立的牌号行、各自指向自己的组，不是重复数据。</para>
    /// </summary>
    public class BaseMetal
    {
        public int Id { get; set; }
        /// <summary>材料牌号/钢号</summary>
        public string Grade { get; set; }

        /// <summary>所属分类分组（base_metal_class_groups.id）。插入/更新时由 CategoryCode+GroupCode 解析出来。</summary>
        public int GroupId { get; set; }

        /// <summary>类别号 (如 Fe-1, Fe-8, Al-1) —— **JOIN 投影，不是本表列**</summary>
        public string CategoryCode { get; set; }
        /// <summary>组别号 (如 Fe-1-1, Fe-1-2, Fe-8-1；无细分记「—」) —— **JOIN 投影，不是本表列**</summary>
        public string GroupCode { get; set; }

        /// <summary>材料标准</summary>
        public string Standard { get; set; }
        /// <summary>UNS代号（部分牌号有，如 S30400）</summary>
        public string Uns { get; set; }
        /// <summary>抗拉强度下限值 MPa（用于表13 冲击试验合格指标计算）</summary>
        public double? TensileStrengthMin { get; set; }
        /// <summary>备注</summary>
        public string Remarks { get; set; }
        /// <summary>是否启用</summary>
        public bool IsActive { get; set; } = true;

        public override string ToString()
        {
            return $"{Grade} ({CategoryCode})";
        }
    }
}
