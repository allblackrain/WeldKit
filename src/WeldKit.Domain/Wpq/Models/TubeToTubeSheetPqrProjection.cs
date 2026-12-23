using System.Linq;

namespace WeldKit.Domain.Wpq.Models
{
    /// <summary>
    /// 把「一条 pqr 记录（<see cref="Pqr"/> + <see cref="PqrTubeSheet"/>）」投影成附录E 的读模型
    /// <see cref="TubeToTubeSheetPqr"/>。
    ///
    /// **为什么保留这个类型**：E.5.1.1 十七项判定（<see cref="Rules.TtsRequalificationValidator"/>）、
    /// 附录E 报告、以及两套测试都按"管板/换热管"这套字段名写。存储已经并进 pqr（同一张表、
    /// 同一批列），但**判定与报告读的是语义，不是列名** —— 让它们改叫 `BaseMetal1*` 只会
    /// 把"管板=母材1"这条映射搬到 429 行判定代码里，反而更难读。
    ///
    /// 所以这里只做一件事：**一处**集中做字段映射。存储侧永远只写 <see cref="Pqr"/>，
    /// 投影是只读的；不要拿投影对象去 Insert/Update（仓储没有这个方法，是有意的）。
    ///
    /// 与 pWPS / PQR 同一条口径的三条映射（2026-11-05 定：**母材1 = 换热管、母材2 = 管板**）：
    /// <list type="bullet">
    /// <item>换热管 = 母材1（外径/壁厚取 <see cref="Pqr.BaseMetal1OuterDiameter"/> /
    ///       <see cref="Pqr.BaseMetal1WallThickness"/>，壁厚未填时退回 <see cref="Pqr.BaseMetal1Thickness"/>）</item>
    /// <item>管板 = 母材2（厚度取 <see cref="Pqr.BaseMetal2Thickness"/>）</item>
    /// <item>电流电压速度取 <see cref="Pqr.Processes"/> 第一行（附录E 为单道焊，就一行）</item>
    /// </list>
    ///
    /// 为什么换热管在前：录入时先想到的是「用多大管子」，φ×δ 本来就是表G.2 母材栏最常见的内容；
    /// pWPS 侧同口径，两侧表单的母材栏可以直接对照。
    ///
    /// 本厂不涉及的项（预置填充金属 / 根部自熔 / 焊前胀接）恒为 false；
    /// 试件类别 2026-11-27 起读 `pqr_tube_sheet.coupon_type`，**空值才兜底为
    /// <see cref="FixedCouponType"/>** —— 存量数据都是模拟组件，兜底保证它们显示不变。
    /// </summary>
    public static class TubeToTubeSheetPqrProjection
    {
        /// <summary>本厂按 GB/T 151 设计，附录E 试件固定为模拟组件。</summary>
        public const string FixedCouponType = "模拟组件";

        /// <summary>把 PQR 投影成附录E 读模型；<paramref name="pqr"/> 为 null 时返回 null。</summary>
        public static TubeToTubeSheetPqr From(Pqr pqr)
        {
            if (pqr == null) return null;

            var t = pqr.TubeSheet ?? new PqrTubeSheet();
            var firstProcess = pqr.Processes != null ? pqr.Processes.FirstOrDefault() : null;

            return new TubeToTubeSheetPqr
            {
                Id = pqr.Id,
                PqrNo = pqr.PqrNo,
                PwpsId = pqr.PwpsId,
                PwpsNo = pqr.PwpsNo,
                CouponType = string.IsNullOrWhiteSpace(t.CouponType) ? FixedCouponType : t.CouponType,

                WeldingMethodId = pqr.WeldingMethodId,
                WeldingMethodName = pqr.WeldingMethodName,
                MechanizationLevel = pqr.MechanizationLevel,

                // 管板 = 母材2
                TubeSheetBaseMetalId = pqr.BaseMetal2Id ?? 0,
                TubeSheetBaseMetalGrade = pqr.BaseMetal2Grade,
                TubeSheetBaseMetalCategory = pqr.BaseMetal2Category,
                TubeSheetThickness = pqr.BaseMetal2Thickness ?? 0,
                IsTubeSheetClad = pqr.IsCladPlate,
                // 覆层 = 母材2（2026-11-13 删了 clad_layer_* 三列）
                CladdingMaterial = pqr.BaseMetal2Grade,
                CladdingThickness = pqr.BaseMetal2Thickness,

                // 换热管 = 母材1：外径在一列，壁厚优先取 wall_thickness，未填时退回 thickness
                // （管件的 thickness 本来就是壁厚，界面两个框是为了照标准表格逐格录）
                TubeBaseMetalId = pqr.BaseMetal1Id,
                TubeBaseMetalGrade = pqr.BaseMetal1Grade,
                TubeBaseMetalCategory = pqr.BaseMetal1Category,
                TubeOuterDiameter = pqr.BaseMetal1OuterDiameter ?? 0,
                TubeWallThickness = pqr.BaseMetal1WallThickness ?? pqr.BaseMetal1Thickness,

                // 接头尺寸（子表）：2026-11-06 起只投影孔桥；
                // 零件几何（管孔/伸出内缩）两侧都已删除
                BridgeWidth = t.BridgeWidth,

                GrooveType = pqr.GrooveType,
                CleaningMethod = pqr.CleaningMethod,
                IsTubeExpanded = false,

                FillerMetalId = pqr.FillerMetalId,
                FillerMetalGrade = pqr.FillerMetalGrade,
                FillerMetalClassification = pqr.FillerMetalClassification,
                FillerMetalSpec = pqr.FillerMetalSpec,
                HasPresetFillerMetal = false,
                IsRootSelfFusion = false,

                CurrentType = firstProcess != null ? firstProcess.CurrentType : null,
                WeldingCurrent = firstProcess != null ? firstProcess.RepresentativeCurrent : null,
                ArcVoltage = firstProcess != null ? firstProcess.RepresentativeVoltage : null,
                WeldingSpeed = firstProcess != null ? firstProcess.RepresentativeSpeed : null,
                PreheatTemp = pqr.ActualPreheatTemp,
                InterpassTemp = pqr.ActualMaxInterpassTemp,

                PwhtCategory = pqr.PwhtCategory,
                PwhtTemperature = pqr.ActualPwhtTemperature,
                PwhtHoldTime = pqr.ActualPwhtHoldTime,

                // 附录E 是角接，位置取角接位置；角接位置没填时退回对接位置
                WeldPosition = pqr.FilletWeldPosition ?? pqr.ButtWeldPosition,
                WeldingDirection = pqr.WeldingDirection,
                IsSinglePass = pqr.IsSinglePassPerSide ?? false,

                WeldingDate = pqr.WeldingDate,
                WelderName = pqr.WelderName,
                WelderIdNo = pqr.WelderIdNo,

                VisualInspectionResult = pqr.VtResult,
                PtResult = pqr.PtResult,
                // 2026-11-12：检验细项（金相/焊脚实测/外观缺陷/外观尺寸）已从库与模型删除，不再投影
                MinFilletLegSizeRequired = t.MinFilletLegSizeRequired,
                Result = pqr.Result,
                Remarks = pqr.Remarks,
                PreparedBy = pqr.PreparedBy,
                PreparedDate = pqr.PreparedDate,
                ReviewDate = pqr.ReviewDate,
                ReviewedBy = pqr.ReviewedBy,
                ApprovalDate = pqr.ApprovalDate,
                ApprovedBy = pqr.ApprovedBy,
                ThirdPartyInspector = pqr.ThirdPartyInspector,
                ThirdPartyInspectionDate = pqr.ThirdPartyInspectionDate,

                QualifiedTubeWallThicknessMin = t.QualifiedTubeWallThicknessMin,
                QualifiedTubeWallThicknessMax = t.QualifiedTubeWallThicknessMax,
                QualifiedBridgeWidthMax = t.QualifiedBridgeWidthMax
            };
        }
    }
}
