namespace WeldKit.Domain.Wpq.Models
{
    /// <summary>
    /// 焊接方法 - 按NB/T 47014-2023 5.1.1
    /// </summary>
    public class WeldingMethod
    {
        public int Id { get; set; }
        /// <summary>焊接方法中文名称</summary>
        public string Name { get; set; }
        /// <summary>英文缩写代号</summary>
        public string Abbreviation { get; set; }
        /// <summary>分类说明</summary>
        public string Description { get; set; }
        /// <summary>是否适用于对接焊缝</summary>
        public bool ApplicableToButtWeld { get; set; } = true;
        /// <summary>是否适用于角焊缝</summary>
        public bool ApplicableToFilletWeld { get; set; } = true;
        /// <summary>是否适用于堆焊</summary>
        public bool ApplicableToSurfacing { get; set; } = true;
        /// <summary>是否适用于螺柱焊</summary>
        public bool ApplicableToStudWeld { get; set; }
        public bool IsActive { get; set; } = true;

        public override string ToString()
        {
            return $"{Name} ({Abbreviation})";
        }
    }
}
