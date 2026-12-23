using System;

namespace WeldKit.Domain.Wpq.Models
{
    /// <summary>
    /// pWPS 焊接工艺参数子表 - 对应 NB/T 47014-2023 表G.1 中"按焊层/焊道的焊接工艺参数"表。
    /// 一行代表一个焊层/焊道所用焊接方法及其填充金属与电气参数，
    /// 从而支持一个 pWPS 使用多种焊接方法、一个方法使用多种填充金属。
    /// </summary>
    public class PwpsProcess
    {
        public int Id { get; set; }
        public int PwpsId { get; set; }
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
        /// <summary>焊材规格 —— 文本（φ4.0 / 50×0.4 …），与 <see cref="PqrProcess.FillerMetalSpec"/> 同口径</summary>
        public string FillerMetalSpec { get; set; }
        public string FluxGrade { get; set; }

        // === 电特性 ===
        public string CurrentType { get; set; }                 // 电源种类及极性
        public double? WeldingCurrentMin { get; set; }
        public double? WeldingCurrentMax { get; set; }
        /// <summary>电流基值范围 (A)，与 <see cref="PqrProcess.WeldingCurrentBaseMin"/> 同口径；
        /// 只记录与打印，不参与判定；非脉冲焊留空。</summary>
        public double? WeldingCurrentBaseMin { get; set; }
        public double? WeldingCurrentBaseMax { get; set; }
        public double? ArcVoltageMin { get; set; }
        public double? ArcVoltageMax { get; set; }
        public double? WeldingSpeedMin { get; set; }
        public double? WeldingSpeedMax { get; set; }
        public double? HeatInput { get; set; }                  // 最大热输入 kJ/cm
        public string TungstenType { get; set; }
        public double? TungstenDiameter { get; set; }
        public double? NozzleDiameter { get; set; }
        public string MetalTransferMode { get; set; }
        public double? ContactTipToWorkDistance { get; set; }
    }
}
