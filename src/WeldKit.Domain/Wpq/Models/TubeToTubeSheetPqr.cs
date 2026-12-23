using System;

namespace WeldKit.Domain.Wpq.Models
{
    /// <summary>
    /// 换热管与管板焊接工艺评定 —— 按NB/T 47014-2023 附录E
    /// 支持三种试件类别：角焊缝试件、对接焊缝试件、模拟组件
    /// </summary>
    public class TubeToTubeSheetPqr
    {
        public int Id { get; set; }
        /// <summary>评定编号</summary>
        public string PqrNo { get; set; }
        public int? PwpsId { get; set; }
        public string PwpsNo { get; set; }

        // === 试件类别 (E.2) ===
        /// <summary>试件类别: 角焊缝试件/对接焊缝试件/模拟组件</summary>
        public string CouponType { get; set; }

        // === 焊接方法 ===
        public int WeldingMethodId { get; set; }
        public string WeldingMethodName { get; set; }
        /// <summary>机动化程度: 手工/半机动/机动/自动</summary>
        public string MechanizationLevel { get; set; }

        // === 管板信息 ===
        /// <summary>管板母材ID</summary>
        public int TubeSheetBaseMetalId { get; set; }
        public string TubeSheetBaseMetalGrade { get; set; }
        public string TubeSheetBaseMetalCategory { get; set; }
        /// <summary>管板厚度 (mm)</summary>
        public double TubeSheetThickness { get; set; }
        /// <summary>管板是否堆焊</summary>
        public bool IsTubeSheetClad { get; set; }
        /// <summary>堆焊层材质</summary>
        public string CladdingMaterial { get; set; }
        /// <summary>堆焊层厚度</summary>
        public double? CladdingThickness { get; set; }

        // === 换热管信息 ===
        /// <summary>换热管母材ID</summary>
        public int TubeBaseMetalId { get; set; }
        public string TubeBaseMetalGrade { get; set; }
        public string TubeBaseMetalCategory { get; set; }
        /// <summary>换热管外径 (mm)</summary>
        public double TubeOuterDiameter { get; set; }
        /// <summary>换热管公称壁厚 b (mm)</summary>
        public double TubeWallThickness { get; set; }
        /// <summary>换热管长度 (mm)</summary>
        public double? TubeLength { get; set; }

        // === 管孔信息 ===
        /// <summary>管板孔直径 (mm)</summary>
        public double? TubeHoleDiameter { get; set; }
        /// <summary>管板孔直径允许偏差 (mm)</summary>
        public double? TubeHoleDiameterTolerance { get; set; }
        /// <summary>管板孔中心距 K (mm)</summary>
        public double? TubeHolePitch { get; set; }
        /// <summary>管孔排列方式: 三角形/正方形</summary>
        public string TubeHolePattern { get; set; }
        /// <summary>管板孔坡口深度 (mm)</summary>
        public double? TubeHoleGrooveDepth { get; set; }
        /// <summary>管板孔坡口角度 (°)</summary>
        public double? TubeHoleGrooveAngle { get; set; }
        /// <summary>坡口形式（换热管-管板接头为角接，坡口默认单V）</summary>
        public string GrooveType { get; set; } = "单V";
        /// <summary>焊前/层间清理方法（E.5.1.1 f)）</summary>
        public string CleaningMethod { get; set; }
        /// <summary>焊前管子胀接（E.5.1.1 j)）</summary>
        public bool IsTubeExpanded { get; set; }

        // === 管子伸出/内缩 ===
        /// <summary>换热管伸出管板长度 (mm)</summary>
        public double? TubeProjection { get; set; }
        /// <summary>换热管平齐或内缩长度 (mm)</summary>
        public double? TubeRecess { get; set; }

        // === 孔桥宽度 (E.5.3) ===
        /// <summary>评定试件孔桥宽度 B (mm)</summary>
        public double? BridgeWidth { get; set; }

        // === 填充金属 ===
        public int FillerMetalId { get; set; }
        public string FillerMetalGrade { get; set; }
        public string FillerMetalClassification { get; set; }
        /// <summary>填充金属规格（文本）。E.5.1「增加填充金属公称直径」判定时解析成数值，解析不出则跳过该项。</summary>
        public string FillerMetalSpec { get; set; }
        /// <summary>是否使用预置填充金属</summary>
        public bool HasPresetFillerMetal { get; set; }
        /// <summary>是否根部自熔焊</summary>
        public bool IsRootSelfFusion { get; set; }

        // === 焊接参数 ===
        public string CurrentType { get; set; }
        public double? WeldingCurrent { get; set; }
        public double? ArcVoltage { get; set; }
        public double? WeldingSpeed { get; set; }
        /// <summary>预热温度</summary>
        public double? PreheatTemp { get; set; }
        /// <summary>道间温度</summary>
        public double? InterpassTemp { get; set; }

        // === 焊后热处理 ===
        public PwhtCategory PwhtCategory { get; set; }
        /// <summary>保温温度原文（如 <c>620±20</c>），2026-11-13 由 double? 改文本。</summary>
        public string PwhtTemperature { get; set; }
        public double? PwhtHoldTime { get; set; }

        // === 焊接位置 ===
        /// <summary>焊接位置</summary>
        public string WeldPosition { get; set; }
        /// <summary>焊接方向 (向上/向下)</summary>
        public string WeldingDirection { get; set; }

        // === 焊接道数 ===
        /// <summary>单道焊/多道焊</summary>
        public bool IsSinglePass { get; set; }

        // === 模拟组件专用 (E.5.3) ===
        /// <summary>模拟焊缝数量 (至少10个)</summary>
        public int? SimulatedWeldCount { get; set; }
        /// <summary>管孔排列图路径</summary>
        public string TubeLayoutSketchPath { get; set; }

        // === 焊工/日期 ===
        public DateTime WeldingDate { get; set; }
        public string WelderName { get; set; }
        public string WelderIdNo { get; set; }

        // === 检验结果 (E.5.4) ===
        // 2026-11-12：焊脚尺寸检验 / 外观检验(缺陷) / 外观尺寸 / 金相检验四组字段已删除
        // （与 PqrTubeSheet 同步）：公司入库的评定都是合格评定，逐项检验数据不入库，
        // 判定只用坡口深度、孔桥 B、焊脚高度 l。详情留在纸质/PDF 报告里。
        /// <summary>外观检验结果</summary>
        public string VisualInspectionResult { get; set; }
        /// <summary>渗透检验结果 (E.5.4.3)</summary>
        public string PtResult { get; set; }

        // === 焊脚高度 l (E.5.1.1 c) / E.5.4.5) ===
        /// <summary>设计文件规定的最小焊脚尺寸 (mm)</summary>
        public double? MinFilletLegSizeRequired { get; set; }

        // === 评定结果 ===
        public string Result { get; set; } = "待定";
        public string Remarks { get; set; }
        public string PreparedBy { get; set; }
        public DateTime? PreparedDate { get; set; }
        public DateTime? ReviewDate { get; set; }
        public string ReviewedBy { get; set; }
        public DateTime? ApprovalDate { get; set; }
        public string ApprovedBy { get; set; }
        public string ThirdPartyInspector { get; set; }
        public DateTime? ThirdPartyInspectionDate { get; set; }

        // === 评定适用范围 (E.5.1) ===
        /// <summary>适用于焊件换热管壁厚最小值</summary>
        public double? QualifiedTubeWallThicknessMin { get; set; }
        /// <summary>适用于焊件换热管壁厚最大值</summary>
        public double? QualifiedTubeWallThicknessMax { get; set; }
        /// <summary>适用于焊件孔桥宽度上限 (mm)，E.5.1.3（2026-11-12 由下限改上限 = 1.1 × 试件 B）</summary>
        public double? QualifiedBridgeWidthMax { get; set; }
    }

    /// <summary>
    /// 换热管与管板重新评定规则 (E.5.1.1)
    /// </summary>
    public enum TtsRequalificationReason
    {
        /// <summary>改变焊接方法及机动化程度</summary>
        WeldingMethodChanged,
        /// <summary>改变母材类别号及填充金属类别号</summary>
        MaterialChanged,
        /// <summary>小于设计要求的焊脚尺寸 l 值</summary>
        FilletLegSizeBelowDesign,
        /// <summary>焊接接头结构改变(坡口深度增加超10%, 坡口角度改变超5°, 改变坡口类型)</summary>
        JointDesignChanged,
        /// <summary>增加或取消焊后热处理</summary>
        PwhtChanged,
        /// <summary>改变焊前清理或层间清理方法</summary>
        CleaningMethodChanged,
        /// <summary>改变电流种类或极性</summary>
        CurrentTypeChanged,
        /// <summary>预热温度降低55℃以上或道间温度升高55℃以上</summary>
        PreheatTempChanged,
        /// <summary>增加填充金属公称直径</summary>
        FillerDiameterIncreased,
        /// <summary>焊前增加管子胀接</summary>
        TubeExpandingAdded,
        /// <summary>单道焊改为多道焊或反之</summary>
        PassTypeChanged,
        /// <summary>电流值改变超过10%</summary>
        CurrentChangedOver10Percent,
        /// <summary>手工焊时由向上立焊改为向下立焊或反之(盖面焊道除外)</summary>
        WeldingDirectionChanged,
        /// <summary>变更管子与管板接头焊接位置</summary>
        WeldPositionChanged,
        /// <summary>增加或取消预置填充金属</summary>
        PresetFillerChanged,
        /// <summary>增加或取消根部自熔焊</summary>
        RootSelfFusionChanged
    }
}
