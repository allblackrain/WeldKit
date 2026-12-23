using System.Collections.Generic;
using WeldKit.Domain.Wpq.Models;

namespace WeldKit.Application.Wpq
{
    /// <summary>
    /// 焊接工艺评定适用范围查询的条件（NB/T 47014-2023）。
    /// 这是「焊接评定管理 → 评定查询」与「焊接数据 → 推荐焊接评定」**共用的唯一条件契约**：
    /// 两个界面各自把自己的字段映射进来，判定只有一套（见 <see cref="PqrApplicabilityService"/>）。
    /// </summary>
    public sealed class PqrApplicabilityCriteria
    {
        /// <summary>焊接方法名称（如 SMAW / SAW）；null/空 = 不限。</summary>
        public string WeldingMethod { get; set; }

        /// <summary>
        /// 评定类型：0=不限 1=对接 3=角接 4=耐蚀堆焊 5=换热管与管板焊接 6=螺柱电弧焊 7=带堆焊隔离层(对接)。
        /// （编号沿用原参考实现 的取值，界面下拉直接对应）
        /// </summary>
        public int EvalType { get; set; }

        /// <summary>母材1 牌号（服务内部按母材库解析类别号/组别号）。</summary>
        public string BaseMetal1Grade { get; set; }

        /// <summary>母材2 牌号（空 = 单母材）。</summary>
        public string BaseMetal2Grade { get; set; }

        /// <summary>焊件厚度 mm（0 = 不限）。</summary>
        public double Thickness { get; set; }

        /// <summary>换热管外径 mm（0 = 不限）。</summary>
        public double TubeOuterDiameter { get; set; }

        /// <summary>换热管壁厚 mm（0 = 不限；未填时判定退化为用焊件厚度）。</summary>
        public double TubeWallThickness { get; set; }

        /// <summary>
        /// 孔桥宽度 mm（0 = 不限）。目前没有任何调用方赋值 —— 焊接数据侧没有孔桥这一栏，
        /// 所以 E.5.1.3 的孔桥判定实际处于待接状态（补上数据源后才生效）。
        /// </summary>
        public double BridgeWidth { get; set; }

        /// <summary>螺柱直径 mm（0 = 不限）。</summary>
        public double StudDiameter { get; set; }

        /// <summary>焊件堆焊层厚度 mm（0 = 不限，仅对耐蚀堆焊记录参与 7.3.2 判定）。</summary>
        public double SurfacingThickness { get; set; }

        /// <summary>填充金属分类目录（null = 不限；6.1.3 判定需要分类号/药皮/焊剂/强度等属性）。</summary>
        public FillerMetal FillerMetal { get; set; }

        /// <summary>
        /// 焊件用的填充金属牌号/型号**原文**（如 J507、ER50-6），只用于 6.1.3.1 的"牌号相同即覆盖"比较。
        /// 单独立这个字段是因为 `filler_metal_categories` 是纯分类目录、没有牌号列（2026-11-06 删了空列 grade），
        /// 牌号只在用户输入里存在。
        /// </summary>
        public string FillerMetalGrade { get; set; }

        /// <summary>热处理状态（PwhtCategory 取值 0~5；null = 不限）。</summary>
        public int? HeatTreatmentCategory { get; set; }

        /// <summary>焊件是否要求冲击试验（null = 不限；false 时按 6.1.5.2 放宽母材厚度下限）。</summary>
        public bool? ImpactRequired { get; set; }

        /// <summary>焊件是否不锈钢-钢复合板（附录D：覆层/基层分别判定）。</summary>
        public bool IsCladPlate { get; set; }

        /// <summary>覆层牌号（仅复合板时使用）。</summary>
        public string CladGrade { get; set; }

        /// <summary>覆层母材厚度 mm（D.2.2，0 = 不限）；覆层焊缝金属厚度也取这个值，不再单列。</summary>
        public double CladThickness { get; set; }
    }

    /// <summary>一条命中的评定记录（= 界面结果表的一行）。</summary>
    public sealed class PqrApplicabilityRow
    {
        /// <summary>评定类型标签，如「第6章 对接」「附录E 换热管与管板」「第7章 耐蚀堆焊·复合板(D.2)」。</summary>
        public string TypeLabel { get; set; }

        /// <summary>评定编号（pqr.pqr_no，附录E/F 亦为各自编号）。</summary>
        public string RecordNo { get; set; }

        /// <summary>焊接方法集合（多方法用「、」连接）。</summary>
        public string Methods { get; set; }

        public string MethodCount { get; set; }

        public string FillerCount { get; set; }

        /// <summary>母材信息：牌号(类别/组别) [+ 第二种]。附录E/F 为各自专用格式。</summary>
        public string MetalInfo { get; set; }

        public string Filler { get; set; }

        public string PwhtName { get; set; }

        /// <summary>母材厚度评定范围。</summary>
        public string BaseRange { get; set; }

        /// <summary>其他评定范围（焊缝/堆焊层/覆层/管径/孔桥…）。</summary>
        public string OtherRange { get; set; }

        /// <summary>覆盖依据（怎么判定的）。</summary>
        public string CoverText { get; set; }

        /// <summary>
        /// 行着色类别：OK（完全适用）/ IMPACT（覆盖成立但需补加冲击）/ PENDING（结论待人工确认）/
        /// REQUAL（需重新评定，当前架构无产生源，保留以兼容既有 XAML 触发器）/ NONE（不着色）。
        /// 由覆盖判定过程直接产出，见 <c>PqrApplicabilityService.VerdictKey</c>。
        /// </summary>
        public string Verdict { get; set; }

        /// <summary>数据来源表：pqr / tts / stud。</summary>
        public string Source { get; set; }

        /// <summary>来源表主键。</summary>
        public int RecordId { get; set; }

        /// <summary>来源为 pqr 时的 pWPS 编号（焊接数据模块据此触发 pWPS 级联带出方法/参数）。</summary>
        public string PwpsNo { get; set; }

        /// <summary>母材1 牌号（焊接数据模块用于「评定」下拉的显示文案）。</summary>
        public string BaseMetal1Grade { get; set; }

        /// <summary>母材2 牌号。</summary>
        public string BaseMetal2Grade { get; set; }
    }

    /// <summary>查询结果。</summary>
    public sealed class PqrApplicabilityResult
    {
        public PqrApplicabilityResult()
        {
            Rows = new List<PqrApplicabilityRow>();
            UnresolvedGrades = new List<string>();
        }

        /// <summary>命中的评定记录（每条一行）。</summary>
        public List<PqrApplicabilityRow> Rows { get; private set; }

        /// <summary>扫描的合格评定条数。</summary>
        public int ScannedCount { get; set; }

        /// <summary>命中条数（= Rows.Count）。</summary>
        public int MatchedCount { get { return Rows.Count; } }

        /// <summary>母材库里查不到的牌号（界面据此提示"该牌号未建档"）。</summary>
        public List<string> UnresolvedGrades { get; private set; }

        /// <summary>条件摘要，用于状态栏/结果说明。</summary>
        public string ConditionSummary { get; set; }

        /// <summary>
        /// 是否存在**覆盖成立**的行（verdict 为 OK「完全适用」或 IMPACT「覆盖成立但需补加冲击」）。
        ///
        /// <para>界面据此决定要不要给「复合板 D.3.2.2 拆分路径」提示：只有一条都没成立
        /// （或全都还待人工确认）时，才需要告诉用户还有「基层普通对接 + 覆层第7章堆焊」
        /// 这条现成评定的拼合路径。</para>
        ///
        /// <para>放在服务层是为了让「评定查询」页与「焊接数据 → 推荐焊接评定」用同一口径，
        /// 不各自在界面里判，避免两边提示不一致。</para>
        /// </summary>
        public bool HasCoveredRow { get; set; }
    }
}
