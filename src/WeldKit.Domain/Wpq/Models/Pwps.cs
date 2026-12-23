using System;

namespace WeldKit.Domain.Wpq.Models
{
    /// <summary>
    /// 预焊接工艺规程(pWPS) - 按NB/T 47014-2023 表G.1
    /// </summary>
    public class Pwps
    {
        public int Id { get; set; }
        /// <summary>pWPS编号</summary>
        public string PwpsNo { get; set; }
        /// <summary>编制日期</summary>
        public DateTime CreateDate { get; set; }
        /// <summary>编制人</summary>
        public string CreatedBy { get; set; }
        /// <summary>审核人</summary>
        public string ReviewedBy { get; set; }
        /// <summary>审核日期（表G.1 签字栏；2026-11-09 补录入入口）</summary>
        public DateTime? ReviewDate { get; set; }
        /// <summary>批准人</summary>
        public string ApprovedBy { get; set; }
        /// <summary>批准日期（表G.1 签字栏；2026-11-09 补录入入口）</summary>
        public DateTime? ApprovalDate { get; set; }

        // === 焊接方法 ===
        /// <summary>焊接方法ID</summary>
        public int WeldingMethodId { get; set; }
        /// <summary>焊接方法名称(冗余)</summary>
        public string WeldingMethodName { get; set; }
        /// <summary>机动化程度: 手工/机动/自动</summary>
        public string MechanizationLevel { get; set; }

        // === 焊接接头 ===
        /// <summary>焊接接头类型: 对接/角接/堆焊。
        /// <para>
        /// **不含「换热管-管板」**：那是评定对象（附录E），不是接头形式 —— 换热管-管板的接头
        /// 本身就是角接。标识另用 <see cref="IsTubeSheet"/>。
        /// </para>
        /// </summary>
        public string JointType { get; set; }

        /// <summary>
        /// 这条规程用于附录E 换热管-管板（接头形式仍记「角接」）。
        /// <para>
        /// 判定与关联都靠它：评定查询决定要不要跑 E.5.1.1、附录E 评定的「关联pWPS」下拉
        /// 只列这一类。为 true 时 <see cref="TubeSheet"/> 才有意义。
        /// </para>
        /// </summary>
        public bool IsTubeSheet { get; set; }

        /// <summary>
        /// 这条规程用于附录F 螺柱电弧焊（接头形式仍记「角接」）。
        /// <para>
        /// 2026-11-27 与 <see cref="IsTubeSheet"/> 同构：为 true 时 <see cref="StudWeld"/> 才有意义。
        /// </para>
        /// </summary>
        public bool IsStudWeld { get; set; }
        /// <summary>坡口形式</summary>
        public string GrooveType { get; set; }
        /// <summary>坡口角度</summary>
        public double? GrooveAngle { get; set; }
        /// <summary>根部间隙</summary>
        public double? RootGap { get; set; }
        /// <summary>钝边尺寸</summary>
        public double? RootFace { get; set; }
        /// <summary>是否有衬垫</summary>
        public bool HasBacking { get; set; }
        /// <summary>衬垫材料</summary>
        public string BackingMaterial { get; set; }
        /// <summary>接头简图路径</summary>
        public string JointSketchPath { get; set; }

        /// <summary>接头变体：普通 / 带堆焊隔离层。
        /// 带堆焊隔离层的对接焊缝（附录C）本质是对接焊缝的一种特殊情况，统一归入第6章对接评定。</summary>
        public string JointVariant { get; set; } = "普通";

        // === 带堆焊隔离层的对接焊缝（附录C，作为第6章对接焊缝的特殊情况）===
        // 2026-11-13 用户要求：删掉「隔离层焊接方法 / 隔离层填充金属 / 隔离层热输入 / 后续焊缝热输入」
        // 四个录入项（与 PQR 同步）。隔离层只保留厚度 δc 与焊后热处理；后续焊缝沿用主表方法/填充金属。
        /// <summary>隔离层厚度 δc (机加工后保留厚度, mm)</summary>
        public double ButteringThickness { get; set; }
        public bool ButteringPwhtRequired { get; set; }
        /// <summary>隔离层焊后热处理温度原文（如 <c>620±20</c>），2026-11-13 由 double? 改文本。</summary>
        public string ButteringPwhtTemperature { get; set; }
        public double? ButteringPwhtHoldTime { get; set; }

        // 后续焊缝（即对接焊缝本体，C.4）
        public string SubsequentWeldPosition { get; set; }

        /// <summary>隔离层评定最小厚度（C.7）</summary>
        public double? QualifiedButteringThicknessMin { get; set; }

        // === 厚度适用范围（结论，2026-11-06 加回；2026-11-08 与 PQR 统一命名） ===
        // 与 PQR 的不是同一件事：PQR 那边是"试件评定出来的结论"，这里是"这份工艺打算用在多厚的件上"。
        // 母材范围：自动值 = 各方法行并集，但**可手改**（`QualifiedRangeManual` 记住"人改过"）。
        // 焊缝金属范围：2026-11-08 起界面与报告都不再写，仍由各方法行并集自动入库
        // （覆盖查询展示、堆焊 7.3.2 兜底要读），是系统产物而非录入项。
        // 判定用的仍是逐方法明细（pwps_method_range），母材四格是给人看、给报告印的结论。
        // 约定：**0 或 NULL 都表示「不限」**。
        public double? QualifiedBaseMetalThicknessMin { get; set; }
        public double? QualifiedBaseMetalThicknessMax { get; set; }

        // === 角焊缝那一组（6.1.5.5：对接试件评定合格的工艺用于焊件角焊缝，焊件厚度不限）===
        // 默认全 NULL；只有需要写明限制时才填。
        public double? QualifiedFilletBaseMetalThicknessMin { get; set; }
        public double? QualifiedFilletBaseMetalThicknessMax { get; set; }

        /// <summary>母材四格是手工填的（true）还是按各方法行并集自动算的（false）。手填的不被重算覆盖。</summary>
        public bool QualifiedRangeManual { get; set; }

        // === 母材1 ===
        // 表G.1 母材栏：牌号 / 标准 / 规格（板厚 或 管外径×管壁厚）/ 其他。
        // 母材1、母材2 **两栏字段完全对称** —— 板、管、管板、换热管都用同一批列，
        // 填板就填厚度，填管就填外径+壁厚，用不到的留空（NULL = 未记录，不写 0）。
        public int BaseMetal1Id { get; set; }
        public string BaseMetal1Grade { get; set; }
        public string BaseMetal1Category { get; set; }
        public string BaseMetal1Group { get; set; }
        public string BaseMetal1Standard { get; set; }
        public double? BaseMetal1Thickness { get; set; }
        public double? BaseMetal1OuterDiameter { get; set; }
        public double? BaseMetal1WallThickness { get; set; }
        public string BaseMetal1Other { get; set; }

        // === 母材2 ===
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
        /// <summary>对上的 filler_metal_categories 行（0 = 没对上；别名命中也只能是 0，见 <see cref="UsesFillerMetal"/>）。</summary>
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
        /// <summary>填充金属「其他」（表G.1 填充金属栏末项，自由文字）</summary>
        public string FillerMetalOther { get; set; }

        /// <summary>
        /// 是否使用填充金属（表5 F-03 / 表15 S-05 的判定依据）。
        /// **不能只看 FillerMetalId**：填充金属主表 grade 为空串、牌号维护在别名表，
        /// 别名表又没有指向 filler_metal_categories 的列，所以牌号是手填的工艺 id 恒为 0。
        /// 牌号或类别号任一有值即算"使用"；自熔焊两栏都空。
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

        // === 预热及后热 ===
        public double? MinPreheatTemp { get; set; }
        public double? MaxInterpassTemp { get; set; }
        public double? PostheatTemp { get; set; }
        public double? PostheatHoldTime { get; set; }

        // === 焊后热处理 ===
        public PwhtCategory PwhtCategory { get; set; }
        /// <summary>保温温度原文（如 <c>620±20</c>），2026-11-13 由 double? 改文本。</summary>
        public string PwhtTemperature { get; set; }
        public double? PwhtHoldTime { get; set; }

        // === 焊接位置 ===
        /// <summary>对接焊缝焊接位置 (1G/2G/3G/4G/5G/6G)</summary>
        public string ButtWeldPosition { get; set; }
        /// <summary>角焊缝焊接位置 (1F/2F/3F/4F/5F)</summary>
        public string FilletWeldPosition { get; set; }
        /// <summary>焊接方向 (向上/向下)</summary>
        public string WeldingDirection { get; set; }
        /// <summary>
        /// 焊件焊缝金属厚度 (mm)——表6/表7 厚度范围的**上限基数**，不算它就得不到正确的上限。
        /// 表G.1 本就有这一栏；2026-11-05 之前 pWPS 侧缺这一列，所以 pWPS 的适用范围只能手填。
        /// </summary>
        /// <summary>
        /// 弯曲试验类型: 横向弯曲/纵向弯曲。决定表6 还是表7 算厚度范围。
        /// 2026-11-05 曾按"它描述试件事实"从 pWPS 删除，当天又按用户要求加回：
        /// pWPS 上的这四项含义是**目标焊件的要求**（打算焊的件要不要做冲击、有没有>13mm 焊道），
        /// PQR 上是**试件的实测事实**。两者各存一份不是重复 —— pWPS 的适用厚度范围要能自己算出来，
        /// 否则就只能手填（原状），而手填的值没有任何依据可查。
        /// </summary>
        public string BendTestType { get; set; } = "横向弯曲";
        /// <summary>是否规定进行冲击试验（6.1.5.2 母材厚度下限修正）。pWPS 侧是产品要求，故用勾选框，不像 PQR 那样由试验结果推导</summary>
        public bool HasImpactTest { get; set; }
        /// <summary>是否有焊道厚度>13mm（表9 序号1：母材厚度上限收紧为 1.1T）</summary>
        public bool HasPassOver13mm { get; set; }
        /// <summary>表8 情形（6.1.5.3: 0不适用 / 1打底单评 / 2部分焊透 / 3返修补焊 / 4不等厚对接）</summary>
        public int Table8Case { get; set; }

        // === 耐蚀堆焊（第7章）===
        // 2026-11-13 用户要求：堆焊录入项只保留「堆焊层评定最小厚度」，其余（层数 / 厚度 /
        // 附加填充金属 / 送粉与等离子参数等）全部删除，与 PQR 同步；堆焊层厚度改在
        // 「每种焊接方法的厚度覆盖范围」里按方法填（pwps_method_range）。

        // === 不锈钢-钢复合板（附录D）===
        /// <summary>是否不锈钢-钢复合板（D.2）</summary>
        public bool IsCladPlate { get; set; }
        /// <summary>
        /// 覆层是否参与强度计算：true = D.2（参与），false = D.3（不参与，拉伸除掉覆层）。
        /// **默认 false**。
        /// </summary>
        public bool CladStrengthParticipates { get; set; }
        // 2026-11-13 删 CladLayerGrade / CladLayerCategory / CladLayerThickness：
        // 复合板勾上后母材2 就是覆层板，覆层牌号/类别/厚度 T1 一律读 BaseMetal2*。

        // 2026-11-09 与 PQR 对称补齐：覆层 / 堆焊的附带范围
        public double? SurfacingMinThickness { get; set; }
        public double? QualifiedCladThicknessMin { get; set; }
        public double? QualifiedCladThicknessMax { get; set; }
        public double? QualifiedCladWeldMetalThicknessMin { get; set; }
        public double? QualifiedCladWeldMetalThicknessMax { get; set; }
        public double? QualifiedSurfacingThicknessMin { get; set; }
        /// <summary>焊接顺序：先焊基层 / 先焊覆层（D.2.3）</summary>
        public string WeldOrder { get; set; }   // 仅复合板（D.2.3）有意义，非复合板保存时置 NULL（2026-11-13）

        // === 保护气体 ===
        // 流量由 double? 改 string（2026-11-27，与 Pqr 同一口径）：现场记的是
        // 「11-15」这种范围，数值型存不下；该值只打印、不参与判定。
        public string ShieldingGasType { get; set; }
        public string ShieldingGasMixRatio { get; set; }
        public string ShieldingGasFlow { get; set; }
        public string TailingGasType { get; set; }
        public string TailingGasFlow { get; set; }
        public string BackingGasType { get; set; }
        public string BackingGasFlow { get; set; }
        public string TailingGasMixRatio { get; set; }
        public string BackingGasMixRatio { get; set; }

        // === 技术措施（顺序与表G.1 技术措施栏一致）===
        public bool IsWeaving { get; set; }
        public string WeavingParams { get; set; }
        public string CleaningMethod { get; set; }
        public string BackGougingMethod { get; set; }
        /// <summary>
        /// 每面单道焊 = true / 多道焊 = false / **NULL = 未记录**。
        /// 三态是必需的：表5 的 T-08 因素与附录E 的 E.5.1.1 k) 都判"单道↔多道是否改变"，
        /// 若把未记录默认成 false（多道），PQR 未填时会被判成"单道改多道"而误报需重评。
        /// </summary>
        public bool? IsSinglePassPerSide { get; set; }
        /// <summary>
        /// 单丝焊 / 多丝焊（2026-11-12 由 bool 改文本）。
        /// 焊条电弧焊既非单丝也非多丝，勾选框式二选一会把焊条焊记成「单丝焊」；
        /// 留空 = 不涉及，表5 T-09 判定转「待确认」。与 <see cref="Pqr.SingleWireMode"/> 同一条口径。
        /// </summary>
        public string SingleWireMode { get; set; }
        public double? ContactTipToWorkDistance { get; set; }
        public bool IsPeening { get; set; }
        /// <summary>换热管与管板的连接方式（焊接/胀接/胀焊并用；表G.1 技术措施栏）</summary>
        public string TubeToTubesheetConnection { get; set; }
        /// <summary>换热管与管板接头的清理方法（表G.1 技术措施栏）</summary>
        public string TubeToTubesheetCleaning { get; set; }
        /// <summary>预置金属衬套：有/无（表G.1 技术措施栏）</summary>
        public bool HasMetalInsert { get; set; }
        /// <summary>预置金属衬套的形状与尺寸（表G.1 技术措施栏）</summary>
        public string MetalInsertShapeSize { get; set; }
        public string OtherMeasures { get; set; }

        // 这里原有 4 个「适用于焊件的厚度范围」字段（母材/焊缝金属各一组），2026-11-05 删除。
        // 表G.1 已改为按对接/角接分别列出适用厚度范围（见下方 8 个字段 + MethodRanges 子表），
        // 旧的单一组范围既没有录入界面、也没有任何计算写入，只被报告的「历史数据兜底」分支读取。

        // 表G.1 的「适用厚度范围」8 个字段（对接/角接各 4 个）2026-11-05 删除。
        // 它们只是下方 MethodRanges 子表的汇总镜像：接头类型在主表是单选，两套里只有一套会被填，
        // 而汇总值就是把子表抄一遍。现在以子表为准 —— 那里的范围是**算出来的**，不是手填的。

        // === 状态 ===
        public string Status { get; set; } = "草稿"; // 草稿/待评定/已评定/已作废
        public string Remarks { get; set; }
        /// <summary>检验要求及执行标准（表尾大段文字，长度不定，用多行文本存）</summary>
        public string InspectionRequirements { get; set; }

        // === 焊接工艺参数子表（按焊层/焊道，支持多方法、每方法多焊材）===
        public System.Collections.Generic.List<PwpsProcess> Processes { get; set; } = new System.Collections.Generic.List<PwpsProcess>();

        // === 每种焊接方法的厚度覆盖范围子表（表G.1：多种焊接方法分别列出）===
        public System.Collections.Generic.List<PwpsMethodRange> MethodRanges { get; set; } = new System.Collections.Generic.List<PwpsMethodRange>();

        /// <summary>
        /// 附录E 换热管-管板专属参数（1:1，存 `pwps_tube_sheet`）。
        /// 仅当 <see cref="IsTubeSheet"/> 为 true 时有意义；其余接头类型为 null。
        /// </summary>
        public PwpsTubeSheet TubeSheet { get; set; }

        /// <summary>
        /// 附录F 螺柱电弧焊专属参数（1:1，存 `pwps_stud_weld`）。
        /// 仅当 <see cref="IsStudWeld"/> 为 true 时有意义；其余接头类型为 null。
        /// </summary>
        public PwpsStudWeld StudWeld { get; set; }
    }
}
