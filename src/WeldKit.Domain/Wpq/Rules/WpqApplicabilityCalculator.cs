using WeldKit.Domain.Wpq.Models;

namespace WeldKit.Domain.Wpq.Rules
{
    /// <summary>
    /// 适用范围计算的**公共输入**（2026-11-09）。PQR 与 pWPS 的字段已对齐，
    /// 两侧表单与 PQR 台账「评定为合格」都把模型映射成这一份，再调
    /// <see cref="WpqApplicabilityCalculator"/>，避免同一条工艺在三处算出不同范围。
    ///
    /// 口径（用户 2026-11-09 核准）：母材厚度范围只由 T 与评定条件决定，
    /// 焊缝金属范围由每种方法各自的 t 决定；下方汇总行就是母材厚度范围。
    /// **母材1 厚度即基层厚度**，复合板不再减覆层 T1。
    /// </summary>
    public sealed class WpqRangeInput
    {
        public double BaseMetal1Thickness;
        public string JointType;
        public string JointVariant;
        public string BendTestType;
        public string WeldingMethodName;
        public bool HasImpactTest;
        public bool HasPassOver13mm;
        public bool IsTubeSheet;
        public bool IsCladPlate;
        public PwhtCategory PwhtCategory;
        public int Table8Case;
        public string BaseMetal1Category;
        /// <summary>覆层金属类别号 —— 复合板时就是母材2 的类别（2026-11-13：母材2 = 覆层板）。</summary>
        public string CladLayerCategory;
        /// <summary>覆层厚度 T1 —— 复合板时就是母材2 的厚度；覆层焊缝金属厚度也取它（2026-11-17）。</summary>
        public double CladLayerThickness;
        public double ButteringThickness;
        public double SubsequentWeldMetalThickness;
        public double? SurfacingMinThickness;

        public static WpqRangeInput FromPqr(Pqr p) => new WpqRangeInput
        {
            BaseMetal1Thickness = p.BaseMetal1Thickness,
            JointType = p.JointType,
            JointVariant = p.JointVariant,
            BendTestType = p.BendTestType,
            WeldingMethodName = p.WeldingMethodName,
            HasImpactTest = p.HasImpactTest,
            HasPassOver13mm = p.HasPassOver13mm,
            IsTubeSheet = p.IsTubeSheet,
            IsCladPlate = p.IsCladPlate,
            PwhtCategory = p.PwhtCategory,
            Table8Case = p.Table8Case,
            BaseMetal1Category = p.BaseMetal1Category,
            // 覆层的牌号/类别/厚度不再单独存（2026-11-13）：复合板勾上后母材2 就是覆层板，
            // 覆层厚度 T1 = 母材2 厚度。原先两套字段并存，只填一处时这里拿到 0 → 覆层范围算成 0。
            CladLayerCategory = p.BaseMetal2Category,
            CladLayerThickness = p.BaseMetal2Thickness ?? 0,
            ButteringThickness = p.ButteringThickness,
            SubsequentWeldMetalThickness = p.SubsequentWeldMetalThickness,
            SurfacingMinThickness = p.SurfacingMinThickness
        };

        public static WpqRangeInput FromPwps(Pwps p) => new WpqRangeInput
        {
            BaseMetal1Thickness = p.BaseMetal1Thickness ?? 0,
            JointType = p.JointType,
            JointVariant = p.JointVariant,
            BendTestType = p.BendTestType,
            WeldingMethodName = p.WeldingMethodName,
            HasImpactTest = p.HasImpactTest,
            HasPassOver13mm = p.HasPassOver13mm,
            IsTubeSheet = p.IsTubeSheet,
            IsCladPlate = p.IsCladPlate,
            PwhtCategory = p.PwhtCategory,
            Table8Case = p.Table8Case,
            BaseMetal1Category = p.BaseMetal1Category,
            CladLayerCategory = p.BaseMetal2Category,
            CladLayerThickness = p.BaseMetal2Thickness ?? 0,
            ButteringThickness = p.ButteringThickness,
            SubsequentWeldMetalThickness = 0,
            SurfacingMinThickness = p.SurfacingMinThickness
        };
    }

    /// <summary>主表四格之外、由算法顺带算出的附带范围（覆层四格 / 堆焊层 / 隔离层）。</summary>
    public sealed class WpqAttachmentRanges
    {
        public double? CladThicknessMin;
        public double? CladThicknessMax;
        public double? CladWeldThicknessMin;
        public double? CladWeldThicknessMax;
        public double? SurfacingThicknessMin;
        public double? ButteringThicknessMin;
    }

    /// <summary>
    /// 适用范围的**唯一入口**：汇总母材范围、方法明细、附带范围都从这里出。
    /// PQR 表单 / pWPS 表单 / PQR 台账三处共用，不再各写一份。
    /// </summary>
    public static class WpqApplicabilityCalculator
    {
        /// <summary>下方汇总行的母材厚度范围 = f(T, 评定条件)；t 不参与（表6/表7 的 BaseMetal 分支只吃 T）。</summary>
        public static QualificationRange Overall(WpqRangeInput i)
        {
            if (i == null || i.IsTubeSheet) return null;   // 附录E 走 E.5.1.2
            var calc = new QualificationCalculator();
            double t = i.BaseMetal1Thickness;
            if (t <= 0) return null;

            if (i.JointType == "堆焊")
                return calc.CalculateSurfacingThicknessRange(t);

            if (i.IsCladPlate)
            {
                // 基层母材范围：母材1 厚度即基层厚度，覆层范围走 Attachments。
                var pair = calc.CalculateCladPlateThicknessRange(
                    i.CladLayerThickness, t,
                    i.HasImpactTest, i.BendTestType == "纵向弯曲",
                    i.CladLayerThickness, i.BaseMetal1Thickness,
                    weldingMethodName: i.WeldingMethodName,
                    pwhtAboveUpperTransformation: i.PwhtCategory.IsAboveUpperTransformation(),
                    hasAnyPassAbove13mm: i.HasPassOver13mm,
                    table8Case: i.Table8Case,
                    baseMetalCategory: i.BaseMetal1Category,
                    cladMetalCategory: i.CladLayerCategory);
                return pair.Base;
            }

            if (i.JointVariant == "带堆焊隔离层")
            {
                // 评定条件全套透传（2026-11-30）：原先只传 T/t/弯曲类型，
                // 勾了冲击不收紧、13mm 焊道不收上限、表8 与双相豁免也不生效。
                var b = calc.CalculateButteringQualificationRange(
                    i.ButteringThickness, t, i.SubsequentWeldMetalThickness,
                    i.BendTestType == "纵向弯曲",
                    i.HasImpactTest,
                    i.PwhtCategory.IsAboveUpperTransformation(),
                    i.BaseMetal1Category == "Fe-10H",
                    i.WeldingMethodName,
                    i.HasPassOver13mm,
                    i.Table8Case,
                    QualificationCalculator.IsLowThresholdCategoryForTable8(i.BaseMetal1Category));
                return new QualificationRange
                {
                    BaseMetalMin = b.BaseMetalThicknessMin,
                    BaseMetalMax = b.BaseMetalThicknessMax
                };
            }

            if (i.JointType == "角接")
                return calc.CalculateFilletWeldThicknessRange(t, i.HasImpactTest,
                    i.BaseMetal1Category == "Fe-10H", 0);

            // 对接：weldMetalThickness 传 0 —— BaseMetal 分支不读它，
            // 避免主表总厚或某一行的 t 混进汇总（这是本次统一的关键）。
            return calc.CalculateQualificationRange(
                t, i.JointType, i.JointVariant, 0,
                bendTestType: i.BendTestType,
                hasImpactTest: i.HasImpactTest,
                isDuplexSteel: i.BaseMetal1Category == "Fe-10H",
                pwhtAboveUpperTransformation: i.PwhtCategory.IsAboveUpperTransformation(),
                butteringThickness: i.ButteringThickness,
                subsequentWeldMetalThickness: i.SubsequentWeldMetalThickness,
                weldingMethodName: i.WeldingMethodName,
                hasAnyPassAbove13mm: i.HasPassOver13mm,
                table8Case: i.Table8Case,
                hasLowCategoryBaseMetal: QualificationCalculator.IsLowThresholdCategoryForTable8(i.BaseMetal1Category));
        }

        /// <summary>
        /// 每种方法行的范围：母材范围取 Overall（与汇总同一个值），
        /// 焊缝金属范围按该行自己的 t 算。复合板按层别选用基层/覆层那一组。
        /// </summary>
        public static QualificationRange ForMethod(WpqRangeInput i, double weldMetalThickness,
            string weldingMethodName, string cladLayerSide)
        {
            if (i == null || i.IsTubeSheet || weldMetalThickness <= 0) return null;
            var calc = new QualificationCalculator();
            double t = i.BaseMetal1Thickness;
            if (t <= 0) return null;

            string method = string.IsNullOrWhiteSpace(weldingMethodName)
                ? i.WeldingMethodName : weldingMethodName.Trim();

            if (i.JointType == "堆焊")
                return calc.CalculateSurfacingQualificationRange(t, weldMetalThickness);

            if (i.IsCladPlate)
            {
                bool isClad = cladLayerSide == "覆层";
                // 两层各用自己的行厚度；另一侧传同一厚度不影响本行结果（内部两层独立）。
                var pair = calc.CalculateCladPlateThicknessRange(
                    i.CladLayerThickness, t,
                    i.HasImpactTest, i.BendTestType == "纵向弯曲",
                    weldMetalThickness, weldMetalThickness,
                    weldingMethodName: method,
                    pwhtAboveUpperTransformation: i.PwhtCategory.IsAboveUpperTransformation(),
                    hasAnyPassAbove13mm: i.HasPassOver13mm,
                    table8Case: i.Table8Case,
                    baseMetalCategory: i.BaseMetal1Category,
                    cladMetalCategory: i.CladLayerCategory);
                return isClad ? pair.Clad : pair.Base;
            }

            if (i.JointVariant == "带堆焊隔离层")
            {
                // 与方法行同一套评定条件（2026-11-30 补齐，见 Overall 同分支）。
                var b = calc.CalculateButteringQualificationRange(
                    i.ButteringThickness, t, weldMetalThickness,
                    i.BendTestType == "纵向弯曲",
                    i.HasImpactTest,
                    i.PwhtCategory.IsAboveUpperTransformation(),
                    i.BaseMetal1Category == "Fe-10H",
                    method,
                    i.HasPassOver13mm,
                    i.Table8Case,
                    QualificationCalculator.IsLowThresholdCategoryForTable8(i.BaseMetal1Category));
                return new QualificationRange
                {
                    BaseMetalMin = b.BaseMetalThicknessMin,
                    BaseMetalMax = b.BaseMetalThicknessMax,
                    WeldMetalMin = b.WeldMetalThicknessMin,
                    WeldMetalMax = b.WeldMetalThicknessMax,
                    ButteringThicknessMin = b.ButteringThicknessMin
                };
            }

            return calc.CalculateQualificationRange(
                t, i.JointType, i.JointVariant, weldMetalThickness,
                bendTestType: i.BendTestType,
                hasImpactTest: i.HasImpactTest,
                isDuplexSteel: i.BaseMetal1Category == "Fe-10H",
                pwhtAboveUpperTransformation: i.PwhtCategory.IsAboveUpperTransformation(),
                butteringThickness: i.ButteringThickness,
                subsequentWeldMetalThickness: i.SubsequentWeldMetalThickness,
                weldingMethodName: method,
                hasAnyPassAbove13mm: i.HasPassOver13mm,
                table8Case: i.Table8Case,
                hasLowCategoryBaseMetal: QualificationCalculator.IsLowThresholdCategoryForTable8(i.BaseMetal1Category));
        }

        /// <summary>覆层四格 / 堆焊层最小厚度 / 隔离层最小厚度：主表四格之外、报告要打印的附带范围。</summary>
        public static WpqAttachmentRanges Attachments(WpqRangeInput i)
        {
            var a = new WpqAttachmentRanges();
            if (i == null || i.IsTubeSheet) return a;
            var calc = new QualificationCalculator();
            double t = i.BaseMetal1Thickness;
            if (t <= 0) return a;

            if (i.IsCladPlate)
            {
                var pair = calc.CalculateCladPlateThicknessRange(
                    i.CladLayerThickness, t,
                    i.HasImpactTest, i.BendTestType == "纵向弯曲",
                    i.CladLayerThickness, t,
                    weldingMethodName: i.WeldingMethodName,
                    pwhtAboveUpperTransformation: i.PwhtCategory.IsAboveUpperTransformation(),
                    hasAnyPassAbove13mm: i.HasPassOver13mm,
                    table8Case: i.Table8Case,
                    baseMetalCategory: i.BaseMetal1Category,
                    cladMetalCategory: i.CladLayerCategory);
                a.CladThicknessMin = pair.Clad.BaseMetalMin;
                a.CladThicknessMax = QualificationRange.NormalizeMax(pair.Clad.BaseMetalMax);
                a.CladWeldThicknessMin = pair.Clad.WeldMetalMin;
                a.CladWeldThicknessMax = QualificationRange.NormalizeMax(pair.Clad.WeldMetalMax);
                // D.2.3 a)：b 值，未填则退化为试件覆层厚度
                a.SurfacingThicknessMin = i.SurfacingMinThickness ?? i.CladLayerThickness;
            }
            else if (i.JointType == "堆焊")
            {
                a.SurfacingThicknessMin = i.SurfacingMinThickness ?? 0;   // 2026-11-13：试件堆焊层厚度列已删，只认手填的评定最小厚度
            }
            else if (i.JointVariant == "带堆焊隔离层")
            {
                a.ButteringThicknessMin = i.ButteringThickness < 5 ? i.ButteringThickness : 0;
            }
            return a;
        }
    }
}
