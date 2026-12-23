using System;

namespace WeldKit.Domain.Wpq.Models
{
    /// <summary>
    /// PQR 焊接工艺参数子表 - 对应 NB/T 47014-2023 表G.2 中"按焊层/焊道的焊接工艺参数"表（实测值）。
    /// 一行代表一个焊层/焊道所用焊接方法及其填充金属与实测电气参数，
    /// 从而支持一个 PQR 使用多种焊接方法、一个方法使用多种填充金属。
    /// </summary>
    public class PqrProcess
    {
        public int Id { get; set; }
        public int PqrId { get; set; }
        public int Seq { get; set; }

        /// <summary>焊层</summary>
        public string WeldLayer { get; set; }
        /// <summary>焊道</summary>
        public string WeldPass { get; set; }

        // === 焊接方法 ===
        public int? WeldingMethodId { get; set; }
        public string WeldingMethodName { get; set; }
        public string MechanizationLevel { get; set; }

        // === 填充金属 ===
        public int? FillerMetalId { get; set; }
        public string FillerMetalGrade { get; set; }
        public string FillerMetalClassification { get; set; }
        public string FillerMetalStandard { get; set; }
        /// <summary>标准型号（E5015 / E7015…，多个用「、」；2026-11-17 新增）</summary>
        public string FillerMetalStandardModel { get; set; }
        public string FillerMetalType { get; set; }
        /// <summary>
        /// 焊材规格 —— 文本，不是数值（2026-11-12 由 double? 改）。
        /// 焊条写「φ4.0」，焊带写「50×0.4」，实心焊丝写「φ1.2」；
        /// 原先存数值列，这类写法存不进去，空值还会被格式化成 0.0 显示。
        /// </summary>
        public string FillerMetalSpec { get; set; }
        public string FluxGrade { get; set; }

        // === 电特性 ===
        // 2026-11-06：电流/电压/速度由单值改为**范围**（对齐 pWPS 的同一组字段）。
        // 表G.2 的"焊接电流"栏本来就习惯写范围（如 110~140），一次评定跨多道时
        // 单值根本记不住实际波动；而判定要用哪一头是明确的 —— 一律取**上限**（更保守）。
        public string CurrentType { get; set; }                 // 电源种类及极性
        /// <summary>焊接电流范围 (A)</summary>
        public double? WeldingCurrentMin { get; set; }
        public double? WeldingCurrentMax { get; set; }
        /// <summary>
        /// 电流基值范围 (A) —— 脉冲焊（换热管-管板自动焊常用）除主电流 min/max 外的第二组电流。
        /// 2026-11-13 用户要求，**只作记录与报告输出，不参与任何覆盖/重评判定**：
        /// 附录E E.5.1.1 l) 说的「电流值」仍取 <see cref="RepresentativeCurrent"/>。
        /// 非脉冲焊两侧留空 = 不涉及。
        /// </summary>
        public double? WeldingCurrentBaseMin { get; set; }
        public double? WeldingCurrentBaseMax { get; set; }
        /// <summary>电弧电压范围 (V)</summary>
        public double? ArcVoltageMin { get; set; }
        public double? ArcVoltageMax { get; set; }
        /// <summary>焊接速度范围 (mm/min)</summary>
        public double? WeldingSpeedMin { get; set; }
        public double? WeldingSpeedMax { get; set; }
        /// <summary>最大热输入 (kJ/cm) —— 热输入只记上限：判定看的就是不得超过多少</summary>
        public double? HeatInput { get; set; }
        public string TungstenType { get; set; }
        public double? TungstenDiameter { get; set; }
        public double? NozzleDiameter { get; set; }
        public string MetalTransferMode { get; set; }
        public double? ContactTipToWorkDistance { get; set; }

        /// <summary>判定与报告用的电流代表值：取上限（未填上限时退回下限）。</summary>
        public double? RepresentativeCurrent => WeldingCurrentMax ?? WeldingCurrentMin;
        /// <summary>判定与报告用的电压代表值：取上限。</summary>
        public double? RepresentativeVoltage => ArcVoltageMax ?? ArcVoltageMin;
        /// <summary>判定与报告用的速度代表值：取上限。</summary>
        public double? RepresentativeSpeed => WeldingSpeedMax ?? WeldingSpeedMin;
    }
}
