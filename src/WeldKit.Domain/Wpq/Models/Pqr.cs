using System;
using System.Collections.Generic;

namespace WeldKit.Domain.Wpq.Models
{
    /// <summary>
    /// 焊接工艺评定报告(PQR) - 按NB/T 47014-2023 表G.2
    /// </summary>
    public class Pqr
    {
        public int Id { get; set; }
        /// <summary>PQR编号</summary>
        public string PqrNo { get; set; }
        /// <summary>关联pWPS编号</summary>
        public int? PwpsId { get; set; }
        public string PwpsNo { get; set; }
        /// <summary>焊接日期</summary>
        public DateTime WeldingDate { get; set; }
        /// <summary>焊工姓名</summary>
        public string WelderName { get; set; }
        /// <summary>焊工编号</summary>
        public string WelderIdNo { get; set; }
        /// <summary>焊接方法ID</summary>
        public int WeldingMethodId { get; set; }
        public string WeldingMethodName { get; set; }
        /// <summary>机动化程度</summary>
        public string MechanizationLevel { get; set; }
        /// <summary>焊接接头类型：对接 / 角接 / 堆焊。
        /// <para>
        /// **不含「换热管-管板」**：附录E 评定是表G.2 的一种，接头形式本身就是角接，
        /// 标识另用 <see cref="IsTubeSheet"/>（与 <see cref="Pwps.JointType"/> 同一口径）。
        /// </para>
        /// </summary>
        public string JointType { get; set; }

        /// <summary>
        /// 这条评定是附录E 换热管-管板（接头形式仍记「角接」）。
        /// <para>
        /// 判定走 E.5.1.1 十七项而不是表5/表15；附录E 专属栏目在 <see cref="TubeSheet"/>（存 `pqr_tube_sheet`）。
        /// 与 pWPS 侧 <see cref="Pwps.IsTubeSheet"/> 完全对称 —— 两侧都只有一张主表 +
        /// 一张 1:1 子表，不再各造一张 85 列的表。
        /// </para>
        /// </summary>
        public bool IsTubeSheet { get; set; }

        /// <summary>
        /// 这条评定是附录F 螺柱电弧焊（接头形式仍记「角接」，焊接方法是螺柱焊）。
        /// <para>
        /// 2026-11-27 与 <see cref="IsTubeSheet"/> 同构：原先附录F 自建 `stud_weld_pqr`
        /// 主表（50 列，与 pqr 主表大段重复），厂里没有这项业务、也没有录入入口，
        /// 实际是一张空表。改为「主表 + 1:1 子表 <see cref="StudWeld"/>」后，
        /// 底板母材/螺柱材料/日期/结果等复用主表，只有表G.2 没有的栏目进子表。
        /// </para>
        /// <para>与 <see cref="IsTubeSheet"/> 互斥，两者都不勾 = 普通第6/7章评定。</para>
        /// </summary>
        public bool IsStudWeld { get; set; }

        /// <summary>附录F 专属栏目（存 `pqr_stud_weld`），非附录F 时为 null。</summary>
        public PqrStudWeld StudWeld { get; set; }

        /// <summary>坡口形式（表G.2；表5 J-01「改变坡口形式」判定用）</summary>
        public string GrooveType { get; set; }
        /// <summary>坡口角度 °（表G.2）</summary>
        public double? GrooveAngle { get; set; }
        /// <summary>钝边 mm（表G.2）</summary>
        public double? RootFace { get; set; }
        /// <summary>是否有衬垫（表5 SMAW 重要因素：增加/取消衬垫）</summary>
        public bool HasBacking { get; set; }
        /// <summary>衬垫材料（表G.2 接头栏；与 pWPS 侧同列名）</summary>
        public string BackingMaterial { get; set; }
        /// <summary>坡口根部间隙 mm（表5 SMAW 重要因素：增大坡口根部间隙）</summary>
        public double? RootGap { get; set; }
        /// <summary>接头简图(图片)路径</summary>
        public string JointSketchPath { get; set; }

        // === 母材1 / 母材2 ===
        // 与 pWPS 侧完全对称：表G.2 母材栏是 牌号 / 标准 / 厚度 / 管外径 / 管壁厚 / 其他。
        // **Thickness 是评定厚度**（表6/表7 的唯一输入）；管件时与 WallThickness 同值，
        // 由界面在壁厚框填写时一并写入 —— 判定永远只读 Thickness，
        // WallThickness 只作记录，避免"库里两个厚度、判定只认一个"。
        //
        // 附录E（<see cref="IsTubeSheet"/>）下语义固定为：**母材1 = 换热管，母材2 = 管板**，
        // 与 pWPS 侧同一口径（用户 2026-11-05 明确）。投影层做这一步映射，判定器仍按
        // "管板/换热管"读，见 <see cref="TubeToTubeSheetPqrProjection"/>。
        public int BaseMetal1Id { get; set; }
        public string BaseMetal1Grade { get; set; }
        public string BaseMetal1Category { get; set; }
        public string BaseMetal1Group { get; set; }
        public string BaseMetal1Standard { get; set; }
        public double BaseMetal1Thickness { get; set; }
        public double? BaseMetal1OuterDiameter { get; set; }
        public double? BaseMetal1WallThickness { get; set; }
        public string BaseMetal1Other { get; set; }

        public int? BaseMetal2Id { get; set; }
        public string BaseMetal2Grade { get; set; }
        public string BaseMetal2Category { get; set; }
        public string BaseMetal2Group { get; set; }
        public string BaseMetal2Standard { get; set; }
        public double? BaseMetal2Thickness { get; set; }
        public double? BaseMetal2OuterDiameter { get; set; }
        public double? BaseMetal2WallThickness { get; set; }
        public string BaseMetal2Other { get; set; }

        // === 填充金属 ===
        /// <summary>
        /// 对上的 filler_metal_categories 行（0 / NULL = 没对上）。**0 不是"没有填充金属"**：
        /// 填充金属主表 `grade` 播种为空串（它是纯分类目录），具体牌号走 `filler_metal_grades`，
        /// 而别名表没有指向 filler_metal_categories 的列，命中别名时 <c>MaterialRepository</c> 只能给 Id=0。
        /// 所以判断"有没有用填充金属"必须看 <see cref="UsesFillerMetal"/>，不能看这个 id。
        /// </summary>
        public int FillerMetalId { get; set; }
        public string FillerMetalGrade { get; set; }
        public string FillerMetalClassification { get; set; }
        public string FillerMetalStandard { get; set; }
        /// <summary>标准型号（E5015 / E7015…，多个用「、」；2026-11-17 新增）</summary>
        public string FillerMetalStandardModel { get; set; }
        public string FillerMetalType { get; set; }
        /// <summary>填充金属规格（文本：φ4.0 / 50×0.4 …，2026-11-12 由 double? 改）</summary>
        public string FillerMetalSpec { get; set; }
        public string FluxGrade { get; set; }
        /// <summary>填充金属「其他」（表G.2 填充金属栏末项）</summary>
        public string FillerMetalOther { get; set; }
        /// <summary>
        /// 是否使用填充金属（表5 F-03 / 表15 S-05「增加或取消填充金属」的判定依据）。
        /// 牌号或类别号任一有值即算"使用"—— 自熔焊（GTAW 不加丝）这两栏都是空的。
        /// </summary>
        public bool UsesFillerMetal
        {
            get
            {
                return FillerMetalId > 0
                    || !string.IsNullOrWhiteSpace(FillerMetalGrade)
                    || !string.IsNullOrWhiteSpace(FillerMetalClassification);
            }
        }
        /// <summary>焊缝金属厚度 mm</summary>
        public double WeldMetalThickness { get; set; }

        // === 预热及后热(实测值) ===
        public double? ActualPreheatTemp { get; set; }
        public double? ActualMaxInterpassTemp { get; set; }
        public double? ActualPostheatTemp { get; set; }
        public double? ActualPostheatHoldTime { get; set; }

        // === 焊后热处理(实测值) ===
        public PwhtCategory PwhtCategory { get; set; }
        /// <summary>保温温度原文（如 <c>620±20</c>、<c>620</c>）。2026-11-13 由 double? 改文本：
        /// 现场热处理规范写的就是「620±20」，实数存不下公差写法。</summary>
        public string ActualPwhtTemperature { get; set; }
        public double? ActualPwhtHoldTime { get; set; }

        // === 焊接位置 ===
        public string ButtWeldPosition { get; set; }
        public string FilletWeldPosition { get; set; }
        public string WeldingDirection { get; set; }
        /// <summary>弯曲试验类型: 横向弯曲/纵向弯曲 (决定表6/表7 厚度覆盖范围)。
        /// 界面并入「试验结果」分组的弯曲试验一行（左类型、右结果），不再单独占一行。</summary>
        public string BendTestType { get; set; } = "横向弯曲";

        /// <summary>是否规定进行冲击试验（6.1.5.2：影响评定合格的母材厚度下限）。
        /// 界面不单独给勾选框：由「冲击试验结果」是否有内容推导（填了就是规定做了）。</summary>
        public bool HasImpactTest { get; set; }

        /// <summary>试件是否存在厚度大于13mm的焊道（表9 序号1，6.1.5.4）：
        /// 为 true 时评定适用的焊件母材厚度最大值收紧为 1.1 倍试件厚度</summary>
        public bool HasPassOver13mm { get; set; }

        /// <summary>表8 情形（6.1.5.3，厚度较大母材焊件）：
        /// 0=不适用；1=打底焊单独评定；2=部分焊透对接焊缝；3=返修焊/补焊；4=不等厚对接焊件。
        /// 达到表8 规定的试件厚度门槛时，焊件母材厚度最大值按表8 处理（2/3/4 为“不限”）。</summary>
        public int Table8Case { get; set; }

        /// <summary>接头变体：普通 / 带堆焊隔离层。
        /// 带堆焊隔离层的对接焊缝（附录C）本质是对接焊缝的一种特殊情况，统一归入第6章对接评定。</summary>
        public string JointVariant { get; set; } = "普通";

        // === 带堆焊隔离层的对接焊缝（附录C，作为第6章对接焊缝的特殊情况）===
        // 2026-11-13 用户要求：删掉「隔离层焊接方法 / 隔离层填充金属 / 隔离层热输入 / 后续焊缝热输入」
        // 四个录入项（pWPS 同步）。隔离层只保留厚度 δc 与焊后热处理；后续焊缝沿用主表的
        // 焊接方法 / 填充金属 / 焊缝金属厚度，不再单独录一遍。
        /// <summary>隔离层厚度 δc (机加工后保留厚度, mm)</summary>
        public double ButteringThickness { get; set; }
        public bool ButteringPwhtRequired { get; set; }
        /// <summary>隔离层焊后热处理温度原文（如 <c>620±20</c>），2026-11-13 由 double? 改文本。</summary>
        public string ButteringPwhtTemperature { get; set; }
        public double? ButteringPwhtHoldTime { get; set; }

        // 后续焊缝（即对接焊缝本体，C.4）—— 与上方焊接方法/填充金属/焊缝金属厚度一致
        public int SubsequentWeldMethodId { get; set; }
        public string SubsequentWeldMethodName { get; set; }
        public int SubsequentFillerMetalId { get; set; }
        public string SubsequentFillerMetalGrade { get; set; }
        public string SubsequentFillerMetalClassification { get; set; }
        public double SubsequentWeldMetalThickness { get; set; }
        public string SubsequentWeldPosition { get; set; }

        // 隔离层评定最小厚度（C.7）
        public double? QualifiedButteringThicknessMin { get; set; }

        // === 耐蚀堆焊（第7章）===
        // 2026-11-13 用户要求：只留「堆焊层评定最小厚度」，其余堆焊录入项全部删除
        // （试件形式 / 层数 / 宽度 / 试件堆焊层厚度 / 附加填充金属 / 侧弯与缺陷值 / 化学成分报告 /
        //  耐蚀性能 / 送粉与等离子等 22 项，pWPS 同步）。
        // 堆焊的焊缝金属厚度改在「每种焊接方法的厚度覆盖范围」里按方法填（pqr_method_range）。
        /// <summary>堆焊层评定最小厚度 mm（7.3.2：熔合线至焊态表面a／加工表面b／钻孔孔壁上沿c 的距离）</summary>
        public double? SurfacingMinThickness { get; set; }
        /// <summary>评定最小堆焊层厚度（7.3.2 结论值，覆盖查询按它判）</summary>
        public double? QualifiedSurfacingThicknessMin { get; set; }

        // === 不锈钢-钢复合板（附录D）===
        /// <summary>是否以不锈钢-钢复合板制备试件（D.2.1）。为 false 时按 D.3 处理（基层按正文、覆层按第7章）</summary>
        public bool IsCladPlate { get; set; }
        /// <summary>
        /// 覆层是否参与强度计算：true = D.2（覆层厚度参与设计强度计算），
        /// false = D.3（覆层不参与，拉伸试样应除掉覆层、按正文指标验收）。
        /// **默认 false**：复合板通常按基层承担强度，覆层只作耐蚀层。
        /// </summary>
        public bool CladStrengthParticipates { get; set; }
        // 2026-11-13 删 CladLayerGrade / CladLayerCategory / CladLayerThickness：
        // 复合板勾上后**母材2 就是覆层板**，牌号/标准/类别/组别/厚度 T1 一律读 BaseMetal2*。
        // 原先两套字段并存（母材2 + 覆层专区），工程师只填一处时判定读到空值 —— 假"不覆盖"。
        /// <summary>
        /// <summary>覆层厚度适用范围下限（D.2.2 覆层、基层厚度分别计算）</summary>
        public double? QualifiedCladThicknessMin { get; set; }
        /// <summary>覆层厚度适用范围上限（D.2.2）</summary>
        public double? QualifiedCladThicknessMax { get; set; }
        /// <summary>覆层焊缝金属厚度适用范围下限（表6/表7，由覆层焊缝金属厚度算）</summary>
        public double? QualifiedCladWeldMetalThicknessMin { get; set; }
        /// <summary>覆层焊缝金属厚度适用范围上限（null = 不限）</summary>
        public double? QualifiedCladWeldMetalThicknessMax { get; set; }
        /// <summary>焊接顺序：先焊基层 / 先焊覆层（D.2.3 a)、b) 决定是否需焊缝金属化学成分分析）</summary>
        public string WeldOrder { get; set; }   // 仅复合板（D.2.3）有意义，非复合板保存时置 NULL（2026-11-13）

        // === 保护气体(实测值) ===
        // 流量 2026-11-27 由 double? 改 string：现场按「11-15」这样的**范围**记录，
        // 数值型会解析失败被静默丢成未填写（用户报「无法存储」）。该字段不参与任何
        // 判定计算（G-07 只进表5 清单给人工看），只原样打印，所以存文本最贴合。
        // 旧库里该列声明仍是 REAL，SQLite 弱类型能直接放文本，读侧 GetString 用
        // Convert.ToString 兼容旧数据 —— 与 2026-11-13 热处理温度 REAL→TEXT 同一手法。
        public string ShieldingGasType { get; set; }
        public string ShieldingGasMixRatio { get; set; }
        public string ShieldingGasFlow { get; set; }
        public string TailingGasType { get; set; }
        public string TailingGasFlow { get; set; }
        public string BackingGasType { get; set; }
        public string BackingGasFlow { get; set; }
        public string TailingGasMixRatio { get; set; }
        public string BackingGasMixRatio { get; set; }

        // === 技术措施(实测值) ===
        public bool IsWeaving { get; set; }
        public string WeavingParams { get; set; }
        public string CleaningMethod { get; set; }
        public string BackGougingMethod { get; set; }
        /// <summary>每面单道焊 = true / 多道焊 = false / **NULL = 未记录**（理由见 <see cref="Pwps.IsSinglePassPerSide"/>）</summary>
        public bool? IsSinglePassPerSide { get; set; }
        /// <summary>
        /// 单丝焊 / 多丝焊（2026-11-12 由 bool 改文本）。
        /// <para>
        /// 为什么不再是布尔：焊条电弧焊（SMAW）既不是单丝也不是多丝 —— 一根焊条不是一个"丝"，
        /// 用勾选框就必须二选一，等于逼用户把焊条焊记成"单丝焊"，表5 T-09 便会在本不该判的场合误判。
        /// 改文本后留空 = 该条不涉及（焊条焊/SMAW 默认留空），判定转「待确认」。
        /// </para>
        /// </summary>
        public string SingleWireMode { get; set; }
        public double? ContactTipToWorkDistance { get; set; }
        public bool IsPeening { get; set; }
        /// <summary>换热管与管板的连接方式（焊接/胀接/胀焊并用；表G.2 技术措施栏）</summary>
        public string TubeToTubesheetConnection { get; set; }
        /// <summary>换热管与管板接头的清理方法（表G.2 技术措施栏）</summary>
        public string TubeToTubesheetCleaning { get; set; }
        /// <summary>预置金属衬套：有/无（表G.2 技术措施栏）</summary>
        public bool HasMetalInsert { get; set; }
        /// <summary>预置金属衬套的形状与尺寸（表G.2 技术措施栏）</summary>
        public string MetalInsertShapeSize { get; set; }
        public string OtherMeasures { get; set; }

        // === 评定结果 ===
        public string Result { get; set; } = "合格"; // 合格/不合格/待定
        public string Remarks { get; set; }
        public string PreparedBy { get; set; }
        public DateTime? PreparedDate { get; set; }
        public DateTime? ReviewDate { get; set; }
        public string ReviewedBy { get; set; }
        public DateTime? ApprovalDate { get; set; }
        public string ApprovedBy { get; set; }
        /// <summary>第三方检验（监检）单位/人员，表G.2 签字栏</summary>
        public string ThirdPartyInspector { get; set; }
        /// <summary>第三方检验日期（2026-11-09 与人名一起补）</summary>
        public DateTime? ThirdPartyInspectionDate { get; set; }

        // === 厚度适用范围（适用于焊件的厚度范围；2026-11-08 与 pWPS 统一命名） ===
        // 以前全额由系统按表6/表7 算、界面只读；2026-11-06 起母材范围改为可手填
        // （`QualifiedRangeManual` 记住"人改过"），因为实际评定里工程师会按产品情况调整。
        // 2026-11-08 起界面与报告只写母材范围；焊缝金属范围仍由表6/表7 自动入库
        // （覆盖查询展示、堆焊 7.3.2 兜底要读），不再提供录入入口。
        // 约定：**0 或 NULL 都表示「不限」**（表6/表7 的"不限"、角焊缝的不限都这么记）。
        public double? QualifiedBaseMetalThicknessMin { get; set; }
        public double? QualifiedBaseMetalThicknessMax { get; set; }

        // === 角焊缝的厚度范围（6.1.5.5）===
        // 「对接焊缝试件评定合格的焊接工艺用于焊件角焊缝时，焊件厚度（母材厚度和焊缝金属厚度）
        // 的有效范围不限」——所以它默认全是 NULL（不限），只在需要写明限制时才填。
        public double? QualifiedFilletBaseMetalThicknessMin { get; set; }
        public double? QualifiedFilletBaseMetalThicknessMax { get; set; }

        /// <summary>
        /// 母材四格是**手工填写**的（true）还是系统按表6/表7 算的（false）。
        /// 手工填的不在「评定合格」时被重算覆盖 —— 否则用户改多少次都会被冲掉。
        /// </summary>
        public bool QualifiedRangeManual { get; set; }

        // === 力学性能与金相试验：只记试验报告编号（2026-11-12 简化）===
        // 公司入库的评定都是合格评定，结论不必存；逐件试样的数值/日期也不入库，
        // 详情留在纸质/PDF 报告里，靠编号回查。堆焊层复层熔敷金属化学成分复用
        // <see cref="SurfacingChemicalAnalysisReportNo"/>，不另立字段。
        public string TensileTestReportNo { get; set; }
        public string BendTestReportNo { get; set; }
        /// <summary>冲击试验报告编号；非空即视为"规定进行冲击试验"（6.1.5.2 母材厚度下限修正）</summary>
        public string ImpactTestReportNo { get; set; }
        /// <summary>金相试验（宏观金相）报告编号</summary>
        public string MacroTestReportNo { get; set; }
        /// <summary>金相检验（微观/其他）报告编号</summary>
        public string MicroTestReportNo { get; set; }

        // === NDT检测结果 ===
        public string VtResult { get; set; } // 外观检查
        public string PtResult { get; set; } // 渗透检测
        public string MtResult { get; set; } // 磁粉检测
        public string UtResult { get; set; } // 超声检测
        public string RtResult { get; set; } // 射线检测

        // === 焊接工艺参数子表（按焊层/焊道，支持多方法、每方法多焊材）===
        public List<PqrProcess> Processes { get; set; } = new List<PqrProcess>();

        /// <summary>
        /// 每种焊接方法的厚度覆盖范围（`pqr_method_range`，2026-11-06 新增）。
        /// 与 pWPS 的 <see cref="Pwps.MethodRanges"/> 同一套结构与算法 —— 一个试件用了多种方法时，
        /// 不同方法的覆盖范围本就不同，揉成 pqr 主表那一组数字说不清哪一段覆盖多厚。
        /// </summary>
        public List<PqrMethodRange> MethodRanges { get; set; } = new List<PqrMethodRange>();

        /// <summary>
        /// 附录E 换热管-管板专属参数（1:1，存 `pqr_tube_sheet`）。
        /// 仅当 <see cref="IsTubeSheet"/> 为 true 时有意义；其余接头类型为 null。
        /// </summary>
        public PqrTubeSheet TubeSheet { get; set; }
    }
}
