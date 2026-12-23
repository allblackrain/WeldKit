namespace WeldKit.Domain.Wpq.Models
{
    /// <summary>
    /// 填充金属**分类目录**的一行（对应标准表2~表4），不是具体牌号。
    /// 具体商业牌号/型号在 <c>filler_metal_grades</c> 维护（牌号 → 分类代号），
    /// 所以本类**没有 Grade**：`filler_metal_categories.grade` 那一列从建库起就是空串，2026-11-06 已删。
    /// 需要"用户填的牌号原文"时，那串文字在 PQR/pWPS 的 <c>filler_metal_grade</c> 列与界面输入框里，
    /// 不要指望从这里拿。
    /// </summary>
    public class FillerMetal
    {
        public int Id { get; set; }
        /// <summary>分类代号 (如 FeT-1-1, FeS-1-2, FeMSG-1-1, CuT-1, NiS-3 等)</summary>
        public string ClassificationCode { get; set; }
        /// <summary>填充金属类型 (焊条/焊丝/焊丝-焊剂组合/填充丝)</summary>
        public string FillerType { get; set; }
        /// <summary>适用标准（一个牌号有多条标准时按录入顺序用「、」拼接，2026-11-17）。</summary>
        public string Standard { get; set; }
        /// <summary>
        /// 标准型号（E5015 / E7015…，与 <see cref="Standard"/> 同序同分隔，2026-11-17 新增）。
        /// 与 <see cref="FillerType"/>（焊条/焊丝）是两件事，不要混用。
        /// </summary>
        public string StandardModel { get; set; }
        /// <summary>熔敷金属抗拉强度下限值 MPa</summary>
        public double? TensileStrengthMin { get; set; }
        /// <summary>药皮类型 (碱性/非碱性等；仅焊条)。来源 filler_metal_grades，供 6.1.3.3 判断"碱性药皮焊条"</summary>
        public string CoatingType { get; set; }
        /// <summary>焊剂制造方法 (熔炼焊剂/烧结焊剂；仅埋弧焊焊丝-焊剂组合)。来源 filler_metal_grades，供 6.1.3.4</summary>
        public string FluxMethod { get; set; }
        /// <summary>冲击吸收能量合格指标 J。**只来自 filler_metal_grades**（牌号级属性），供 6.1.3.3 低冲击指标替代判定。
        /// 2026-11-06 起 filler_metal_categories 不再有这一列 —— 分类目录里它 85 行全是空值。</summary>
        public double? ImpactEnergyJ { get; set; }
        /// <summary>适用母材类别号</summary>
        public string ApplicableBaseMetalCategory { get; set; }
        /// <summary>分类依据 (NB/T 47014-2023 表2~表4 分类说明)</summary>
        public string ClassificationBasis { get; set; }
        public bool IsActive { get; set; } = true;

        public override string ToString()
        {
            return string.IsNullOrWhiteSpace(FillerType)
                ? ClassificationCode
                : $"{ClassificationCode} ({FillerType})";
        }
    }
}
