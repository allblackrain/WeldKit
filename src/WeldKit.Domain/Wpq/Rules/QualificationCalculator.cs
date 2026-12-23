using System;
using WeldKit.Domain.Wpq.Models;

namespace WeldKit.Domain.Wpq.Rules
{
    /// <summary>
    /// 焊接工艺评定计算器 - 按NB/T 47014-2023标准实现
    /// 包含: 试件厚度与焊件厚度评定规则(表6~表9)、母材评定规则、填充金属评定规则等
    /// </summary>
    public class QualificationCalculator
    {
        /// <summary>
        /// 计算对接焊缝评定厚度范围 (按表6 - 试件进行拉伸试验和横向弯曲试验)
        /// NB/T 47014-2023 6.1.5.1
        /// </summary>
        /// <param name="testCouponThickness">试件母材厚度 T (mm)</param>
        /// <param name="hasImpactTest">是否进行冲击试验</param>
        /// <param name="pwhtAboveUpperTransformation">是否经高于上转变温度的PWHT（含固溶处理；
        /// 调用方统一用 <see cref="PwhtCategoryExtensions.IsAboveUpperTransformation"/> 判定，不要直接比 == AboveUpperTransformation）</param>
        /// <param name="isDuplexSteel">母材是否为奥氏体-铁素体双相钢(Fe-10H)。
        /// 注意：奥氏体不锈钢(Fe-8)不在无条件豁免之列——原文豁免的是“奥氏体焊接接头经固溶处理”，
        /// 该情形由 pwhtAboveUpperTransformation 承担（固溶处理 = 高于上转变温度）。</param>
        /// <param name="weldMetalThickness">每种焊接方法焊接的焊缝金属厚度 t (mm)</param>
        /// <param name="isVerticalBend">是否进行纵向弯曲试验(否则为横向弯曲)</param>
        public QualificationRange CalculateButtWeldThicknessRange(
            double testCouponThickness,
            bool hasImpactTest = false,
            bool pwhtAboveUpperTransformation = false,
            bool isDuplexSteel = false,
            double weldMetalThickness = 0,
            bool isVerticalBend = false,
            string weldingMethodName = null,
            bool hasAnyPassAbove13mm = false)
        {
            var range = new QualificationRange();

            if (isVerticalBend)
            {
                // 表7 - 纵向弯曲试验。规律比表6 简单：**母材上限恒为 2T，下限按 T 分档；焊缝金属一律 2t**。
                // （2026-11-29 修正：T<1.5 档原来抄成表6 的 [T, T]，母材上限少算一倍。）
                range.WeldMetalMin = 0;
                range.WeldMetalMax = 2 * weldMetalThickness;

                if (testCouponThickness < 1.5)
                {
                    range.BaseMetalMin = testCouponThickness;
                }
                else if (testCouponThickness <= 10)
                {
                    range.BaseMetalMin = 1.5;
                }
                else // > 10
                {
                    range.BaseMetalMin = 5;
                }
                range.BaseMetalMax = 2 * testCouponThickness;
            }
            else
            {
                // 表6 - 横向弯曲试验
                if (testCouponThickness < 1.5)
                {
                    range.BaseMetalMin = testCouponThickness;
                    range.BaseMetalMax = testCouponThickness;
                    range.WeldMetalMin = 0;
                    range.WeldMetalMax = testCouponThickness;
                }
                else if (testCouponThickness >= 1.5 && testCouponThickness <= 10)
                {
                    range.BaseMetalMin = 1.5;
                    range.BaseMetalMax = 2 * testCouponThickness;
                    range.WeldMetalMin = 0;
                    range.WeldMetalMax = 2 * weldMetalThickness;
                }
                else if (testCouponThickness > 10 && testCouponThickness < 20)
                {
                    range.BaseMetalMin = 5;
                    range.BaseMetalMax = 2 * testCouponThickness;
                    range.WeldMetalMin = 0;
                    range.WeldMetalMax = 2 * weldMetalThickness;
                }
                else if (testCouponThickness >= 20 && testCouponThickness < 38)
                {
                    range.BaseMetalMin = 5;
                    range.BaseMetalMax = 2 * testCouponThickness;
                    range.WeldMetalMin = 0;
                    if (weldMetalThickness < 20)
                        range.WeldMetalMax = 2 * weldMetalThickness;
                    else
                        range.WeldMetalMax = 2 * testCouponThickness;
                }
                else if (testCouponThickness >= 38 && testCouponThickness <= 150)
                {
                    range.BaseMetalMin = 5;
                    range.BaseMetalMax = 200;
                    range.WeldMetalMin = 0;
                    if (weldMetalThickness < 20)
                        range.WeldMetalMax = 2 * weldMetalThickness;
                    else
                        range.WeldMetalMax = 200;
                }
                else // > 150
                {
                    range.BaseMetalMin = 5;
                    range.BaseMetalMax = 1.33 * testCouponThickness;
                    range.WeldMetalMin = 0;
                    if (weldMetalThickness < 20)
                        range.WeldMetalMax = 2 * weldMetalThickness;
                    else
                        range.WeldMetalMax = 1.33 * testCouponThickness;
                }
            }

            // 6.1.5.2 当规定进行冲击试验时，母材厚度最小值限制：
            // 仅适用于 焊条电弧焊、埋弧焊、钨极气体保护焊、熔化极气体保护焊、等离子弧焊、气电立焊。
            // 下列情形不收紧，仍按表6/表7：
            //   ① 试件经高于上转变温度的PWHT——奥氏体接头的“经固溶处理”在 PQR 中即记于本档；
            //   ② 奥氏体-铁素体双相钢焊接接头（Fe-10H）。
            // 注意：母材为奥氏体不锈钢(Fe-8)但未经固溶处理（如 PWHT=不进行）时，不属豁免情形，照常收紧。
            if (hasImpactTest && IsImpactThicknessTestMethod(weldingMethodName)
                && !pwhtAboveUpperTransformation && !isDuplexSteel)
            {
                if (testCouponThickness >= 6)
                {
                    double minVal = Math.Min(testCouponThickness, 16);
                    if (minVal > range.BaseMetalMin)
                        range.BaseMetalMin = minVal;
                }
                else if (testCouponThickness < 6)
                {
                    range.BaseMetalMin = testCouponThickness / 2.0;
                }
            }

            // 6.1.5.4 表9：试件符合所列焊接条件时，焊件母材厚度的最大值按表9 收窄
            ApplyTable9MaxThickness(range, testCouponThickness, hasAnyPassAbove13mm, weldingMethodName);

            return range;
        }

        /// <summary>
        /// 6.1.5.4 表9：试件在所列焊接条件时，评定合格的焊接工艺适用于焊件的最大厚度按表9 的规定。
        /// 序号1：试件为单道焊或多道焊时，若其中任一焊道的厚度大于 13mm → 焊件母材厚度最大值 1.1T；
        /// 序号2：气焊 → 焊件母材厚度最大值 T。
        /// 两种情形下焊件<b>焊缝金属</b>厚度的最大值仍按表6/表7（表9 只约束母材）。
        ///
        /// 表9 给出的是上限，故与表6/表7 的结果取较小值；表6/表7 结果为“不限”(≤0) 时直接采用表9 的值。
        /// 两条同时成立时按更严的气焊（T）执行。
        /// </summary>
        /// <param name="range">表6/表7（含 6.1.5.2 修正）已算出的厚度范围，原地收窄</param>
        /// <param name="testCouponThickness">试件母材厚度 T (mm)</param>
        /// <param name="hasAnyPassAbove13mm">试件是否存在厚度大于13mm的焊道（表9 序号1）</param>
        /// <param name="weldingMethodName">焊接方法名称/代号（用于识别气焊，表9 序号2）</param>
        public void ApplyTable9MaxThickness(
            QualificationRange range, double testCouponThickness,
            bool hasAnyPassAbove13mm, string weldingMethodName)
        {
            if (range == null || testCouponThickness <= 0) return;

            // 表9 序号2 气焊上限最严，优先判定；否则按序号1
            double limit = IsGasWelding(weldingMethodName)
                ? testCouponThickness                                    // 序号2：母材最大 = T
                : (hasAnyPassAbove13mm ? 1.1 * testCouponThickness : 0);  // 序号1：母材最大 = 1.1T

            if (limit <= 0) return;   // 两条均不适用，按表6/表7 不作修正

            // 0 或负值表示“不限”，此时按表9 收窄；否则取较小值
            if (range.BaseMetalMax <= 0 || limit < range.BaseMetalMax)
                range.BaseMetalMax = limit;
        }

        // ==================== 表8（6.1.5.3 厚度较大母材焊件）====================

        /// <summary>表8 所列的焊件条件</summary>
        public enum Table8Case
        {
            /// <summary>不属于表8 所列情形</summary>
            None = 0,
            /// <summary>序号1：SMAW/SAW/GTAW/GMAW/PAW 用于打底焊，且单独评定</summary>
            RootPassSeparatelyQualified = 1,
            /// <summary>序号2：部分焊透的对接焊缝焊件</summary>
            PartialPenetration = 2,
            /// <summary>序号3：返修焊、补焊</summary>
            RepairOrPatchWeld = 3,
            /// <summary>序号4：不等厚对接焊缝焊件（用等厚的对接焊缝试件评定）</summary>
            UnequalThickness = 4
        }

        /// <summary>表8 的适用结论</summary>
        public enum Table8Applicability
        {
            /// <summary>不适用（试件厚度未达到表8 要求的门槛，仍按表6/表7）</summary>
            NotApplicable = 0,
            /// <summary>适用，且焊件母材厚度最大值“不限”</summary>
            Unlimited = 1,
            /// <summary>适用，但上限由“继续填充焊缝的其余焊接方法”的评定结果确定（序号1）</summary>
            DeterminedByOtherMethods = 2
        }

        /// <summary>
        /// 6.1.5.3 表8：当厚度较大的母材焊件属于表8 所列情况时，评定合格的焊接工艺适用于焊件母材
        /// 厚度有效范围的<b>最大值</b>按表8 规定（最小值仍按表6/表7 或 6.1.5.2）。
        ///
        /// 各序号对“试件母材厚度 T”的门槛：
        /// · 序号1（打底焊单独评定）T≥13mm；
        /// · 序号2（部分焊透对接焊缝）、序号3（返修焊、补焊）T≥38mm；
        /// · 序号4（不等厚对接，用等厚试件评定）T≥6mm（试件母材含 Fe-8、Ti、Zr、Ni、Cu、Al 类）或 T≥38mm（其余）。
        ///
        /// 达到门槛后：序号2/3/4 的母材厚度最大值为“不限”；序号1 的上限取决于
        /// “继续填充焊缝的其余焊接方法”的评定结果，本方法只报出该结论，不做数值放开。
        /// </summary>
        /// <param name="table8Case">表8 情形</param>
        /// <param name="testCouponThickness">试件母材厚度 T (mm)</param>
        /// <param name="hasLowCategoryBaseMetal">序号4 专用：试件母材是否含 Fe-8/Ti/Zr/Ni/Cu/Al 类</param>
        public Table8Applicability EvaluateTable8(Table8Case table8Case, double testCouponThickness,
            bool hasLowCategoryBaseMetal = false)
        {
            switch (table8Case)
            {
                case Table8Case.PartialPenetration:
                case Table8Case.RepairOrPatchWeld:
                    return testCouponThickness >= 38
                        ? Table8Applicability.Unlimited : Table8Applicability.NotApplicable;

                case Table8Case.UnequalThickness:
                    return testCouponThickness >= (hasLowCategoryBaseMetal ? 6 : 38)
                        ? Table8Applicability.Unlimited : Table8Applicability.NotApplicable;

                case Table8Case.RootPassSeparatelyQualified:
                    return testCouponThickness >= 13
                        ? Table8Applicability.DeterminedByOtherMethods : Table8Applicability.NotApplicable;

                default:
                    return Table8Applicability.NotApplicable;
            }
        }

        /// <summary>
        /// 按表8 放开母材厚度上限（置 0 表示“不限”）。
        /// 注意：序号1（打底焊单独评定）<b>不</b>在此放开——它的上限取决于“继续填充焊缝的其余焊接方法”，
        /// 需由调用方按那些方法的评定结果另行约束，故保持原上限不动。
        /// </summary>
        public QualificationRange ApplyTable8MaxThickness(
            QualificationRange range, Table8Case table8Case, double testCouponThickness,
            bool hasLowCategoryBaseMetal = false)
        {
            if (range == null) return range;
            if (EvaluateTable8(table8Case, testCouponThickness, hasLowCategoryBaseMetal) == Table8Applicability.Unlimited)
                range.BaseMetalMax = 0;   // 0 = 不限
            return range;
        }

        /// <summary>
        /// 判断母材类别是否属于表8 序号4 中门槛放宽到 T≥6mm 的低类别号
        /// （Fe-8、Ti、Zr、Ni、Cu、Al）。
        /// </summary>
        public static bool IsLowThresholdCategoryForTable8(string category)
        {
            if (string.IsNullOrWhiteSpace(category)) return false;
            string c = category.Trim();
            return c.StartsWith("Fe-8", StringComparison.OrdinalIgnoreCase)
                || c.StartsWith("Ti", StringComparison.OrdinalIgnoreCase)
                || c.StartsWith("Zr", StringComparison.OrdinalIgnoreCase)
                || c.StartsWith("Ni", StringComparison.OrdinalIgnoreCase)
                || c.StartsWith("Cu", StringComparison.OrdinalIgnoreCase)
                || c.StartsWith("Al", StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>
        /// 6.1.5.2 适用的焊接方法：焊条电弧焊(SMAW)、埋弧焊(SAW)、钨极气体保护焊(GTAW)、
        /// 熔化极气体保护焊(GMAW，含药芯焊丝电弧焊FCAW)、等离子弧焊(PAW)、气电立焊(EGW)。
        /// 电渣焊、气焊、摩擦焊、螺柱焊等不适用本条（仍按表6/表7）。
        /// </summary>
        public static bool IsImpactThicknessTestMethod(string methodName)
        {
            if (string.IsNullOrWhiteSpace(methodName)) return false;
            string m = methodName.ToUpperInvariant();
            string[] abbr = { "SMAW", "SAW", "GTAW", "GMAW", "FCAW", "PAW", "EGW" };
            foreach (var a in abbr)
                if (m.Contains(a)) return true;
            string[] cn = { "焊条电弧焊", "埋弧焊", "钨极气体保护焊", "熔化极气体保护焊", "药芯焊丝电弧焊", "等离子弧焊", "气电立焊" };
            foreach (var c in cn)
                if (m.Contains(c)) return true;
            return false;
        }

        /// <summary>
        /// 按接头类型(对接/角接)计算评定厚度范围；角接按 6.1.5.5（焊件厚度范围不限），其余按表6 对接规则。
        /// 注意：新代码请统一使用 CalculateQualificationRange（含 堆焊/带堆焊隔离层/角接 的完整分流）。
        /// </summary>
        public QualificationRange CalculateThicknessRange(
            double testCouponThickness,
            string jointType,
            bool hasImpactTest = false,
            bool isDuplexSteel = false,
            double weldMetalThickness = 0,
            bool isVerticalBend = false,
            string weldingMethodName = null,
            bool hasAnyPassAbove13mm = false)
        {
            if (jointType == "角接")
                return CalculateFilletWeldThicknessRange(testCouponThickness, hasImpactTest, isDuplexSteel, weldMetalThickness);
            return CalculateButtWeldThicknessRange(testCouponThickness, hasImpactTest, false, isDuplexSteel, weldMetalThickness, isVerticalBend, weldingMethodName, hasAnyPassAbove13mm);
        }

        /// <summary>
        /// 评定厚度范围的【统一计算入口】—— PQR「编辑保存」与「评定合格」两条路径都必须调用本方法，
        /// 以保证同一记录两种操作得到完全一致的结果。
        ///
        /// 分流规则：
        /// · 接头类型 = 堆焊          → 第7章 表16（基层，仅下限）；堆焊层厚度以试件堆焊层厚度为最小厚度
        /// · 接头变体 = 带堆焊隔离层  → 附录C（额外给出隔离层最小厚度 δc，C.7）
        /// · 接头类型 = 角接          → 6.1.5.5 焊件厚度有效范围不限；焊脚尺寸按角焊缝规则
        /// · 其余（对接）             → 表6（横向弯曲）/ 表7（纵向弯曲），含 6.1.5.2 冲击试验修正
        /// </summary>
        /// <param name="testCouponThickness">试件母材厚度 t</param>
        /// <param name="jointType">接头类型：对接/角接/堆焊</param>
        /// <param name="jointVariant">接头变体：普通/带堆焊隔离层</param>
        /// <param name="weldMetalThickness">试件焊缝金属厚度（角接时近似焊脚尺寸 K）</param>
        /// <param name="bendTestType">弯曲试验类型：横向弯曲/纵向弯曲</param>
        /// <param name="hasImpactTest">是否规定进行冲击试验（6.1.5.2）</param>
        /// <param name="isDuplexSteel">母材是否为奥氏体-铁素体双相钢（Fe-10H）；
        /// 注意：奥氏体不锈钢(Fe-8)不自动豁免，须“经固溶处理”（PWHT 高于上转变温度）方可豁免</param>
        /// <param name="pwhtAboveUpperTransformation">PWHT 是否高于上转变温度</param>
        /// <param name="butteringThickness">隔离层厚度 δc（附录C）</param>
        /// <param name="subsequentWeldMetalThickness">后续焊缝金属厚度（附录C）</param>
        public QualificationRange CalculateQualificationRange(
            double testCouponThickness,
            string jointType,
            string jointVariant,
            double weldMetalThickness,
            string bendTestType = null,
            bool hasImpactTest = false,
            bool isDuplexSteel = false,
            bool pwhtAboveUpperTransformation = false,
            double butteringThickness = 0,
            double subsequentWeldMetalThickness = 0,
            string weldingMethodName = null,
            bool hasAnyPassAbove13mm = false,
            int table8Case = 0,
            bool hasLowCategoryBaseMetal = false)
        {
            bool isVerticalBend = bendTestType == "纵向弯曲";

            // ① 耐蚀堆焊（第7章 / 表16）
            if (jointType == "堆焊")
            {
                var r = CalculateSurfacingThicknessRange(testCouponThickness);
                r.WeldMetalMin = weldMetalThickness;
                r.WeldMetalMax = 0;   // 0 = 无上限
                return r;
            }

            // ② 带堆焊隔离层的对接（附录C）
            if (jointVariant == "带堆焊隔离层")
            {
                // 附录C 只规定 δc 与"按正文规定"计算厚度范围，评定条件必须一并透传（2026-11-30）。
                var b = CalculateButteringQualificationRange(
                    butteringThickness, testCouponThickness, subsequentWeldMetalThickness, isVerticalBend,
                    hasImpactTest, pwhtAboveUpperTransformation, isDuplexSteel,
                    weldingMethodName, hasAnyPassAbove13mm, table8Case, hasLowCategoryBaseMetal);
                return new QualificationRange
                {
                    BaseMetalMin = b.BaseMetalThicknessMin,
                    BaseMetalMax = b.BaseMetalThicknessMax,
                    WeldMetalMin = b.WeldMetalThicknessMin,
                    WeldMetalMax = b.WeldMetalThicknessMax,
                    ButteringThicknessMin = b.ButteringThicknessMin
                };
            }

            // ③ 角焊缝（6.1.5.5：焊件厚度范围不限；焊脚尺寸按角焊缝规则）
            if (jointType == "角接")
                return CalculateFilletWeldThicknessRange(testCouponThickness, hasImpactTest, isDuplexSteel, weldMetalThickness);

            // ④ 对接焊缝（表6 / 表7；含 6.1.5.2 冲击修正与 6.1.5.4 表9）
            var butt = CalculateButtWeldThicknessRange(
                testCouponThickness, hasImpactTest, pwhtAboveUpperTransformation,
                isDuplexSteel, weldMetalThickness, isVerticalBend, weldingMethodName, hasAnyPassAbove13mm);

            // 6.1.5.3 表8：厚度较大的母材焊件属于表8 情形时，母材厚度最大值按表8 规定
            // （序号2/3/4 → 不限；序号1 的上限由继续填充焊缝的其余焊接方法评定结果确定，此处不放开）
            ApplyTable8MaxThickness(butt, (Table8Case)table8Case, testCouponThickness, hasLowCategoryBaseMetal);
            return butt;
        }

        /// <summary>
        /// 计算角焊缝评定厚度范围。
        /// 6.1.5.5：角焊缝的焊件厚度有效范围“不限”——对接焊缝试件评定合格的焊接工艺用于焊件角焊缝时，
        /// 焊件厚度的有效范围不限；角焊缝试件评定合格的焊接工艺用于非受压焊件角焊缝时，同样不限。
        /// 故母材厚度范围不做限制（0/0 表示不限）；焊脚尺寸范围按焊缝金属厚度(近似焊脚尺寸)K 给出。
        /// </summary>
        public QualificationRange CalculateFilletWeldThicknessRange(
            double testCouponThickness,
            bool hasImpactTest = false,
            bool isDuplexSteel = false,
            double weldMetalThickness = 0)
        {
            var range = new QualificationRange();

            // 6.1.5.5 角焊缝的焊件厚度有效范围“不限”：
            //   · 对接焊缝试件评定合格的焊接工艺用于焊件角焊缝时，焊件厚度的有效范围不限；
            //   · 角焊缝试件评定合格的焊接工艺用于非受压焊件角焊缝时，焊件厚度的有效范围不限。
            // 故母材厚度范围不做限制（0/0 表示“不限”），不再套用表8。
            range.BaseMetalMin = 0;
            range.BaseMetalMax = 0;

            // 焊脚尺寸范围同样不做限制（与焊件厚度口径一致，0/0 表示“不限”）。
            range.WeldMetalMin = 0;
            range.WeldMetalMax = 0;

            // 说明：6.1.5.2 的冲击试验修正针对“对接焊缝试件”。角焊缝试件的焊件厚度范围本就不限
            //（6.1.5.5），且按 6.3.2，评定非受压角焊缝 pWPS 当规定进行冲击试验时须改用对接焊缝试件，
            //因此角焊缝这里不做 6.1.5.2 的下限修正。

            return range;
        }

        /// <summary>
        /// 计算电子束焊缝评定厚度范围 (6.1.5.6)
        /// </summary>
        public QualificationRange CalculateElectronBeamWeldRange(double testCouponThickness, bool canMeasurePenetration, bool singleSideNoBacking)
        {
            var range = new QualificationRange();

            if (singleSideNoBacking && canMeasurePenetration)
            {
                if (testCouponThickness <= 25)
                {
                    range.BaseMetalMax = 1.2 * testCouponThickness;
                }
                else
                {
                    range.BaseMetalMax = 1.1 * testCouponThickness;
                }
            }
            else
            {
                if (testCouponThickness <= 25)
                {
                    range.BaseMetalMax = 1.1 * testCouponThickness;
                }
                else
                {
                    range.BaseMetalMax = 1.05 * testCouponThickness;
                }
            }

            range.BaseMetalMin = testCouponThickness;
            range.WeldMetalMin = 0;
            range.WeldMetalMax = testCouponThickness;

            return range;
        }

        /// <summary>
        /// 计算堆焊评定基层厚度范围 (表16)
        /// </summary>
        public QualificationRange CalculateSurfacingThicknessRange(double testCouponBaseThickness)
        {
            var range = new QualificationRange();

            if (testCouponBaseThickness < 25)
            {
                range.BaseMetalMin = testCouponBaseThickness;
                range.BaseMetalMax = double.MaxValue;
            }
            else
            {
                range.BaseMetalMin = 25;
                range.BaseMetalMax = double.MaxValue;
            }

            return range;
        }

        /// <summary>
        /// 验证母材评定规则 (6.1.2)
        /// 6.1.2.1 / 6.1.2.2 螺柱焊、摩擦焊除外；摩擦焊按 6.1.2.3 单独评定。
        /// </summary>
        /// <param name="weldingMethod">焊接方法代号或名称 (SMAW/SAW/GMAW/GTAW/PAW/FRW 或中文)</param>
        /// <param name="requiresImpactTest">热影响区是否规定冲击试验 (6.1.2.1 d)</param>
        /// <param name="pwpsMatchesIndividuallyQualified">规定冲击时，产品 pWPS 是否与各母材单独评定合格工艺相同 (6.1.2.1 d)</param>
        public bool ValidateBaseMetalQualification(
            string pqrBaseMetal1Category, string pqrBaseMetal1Group,
            string pqrBaseMetal2Category, string pqrBaseMetal2Group,
            string targetBaseMetal1Category, string targetBaseMetal1Group,
            string targetBaseMetal2Category, string targetBaseMetal2Group,
            string weldingMethod,
            bool requiresImpactTest = false,
            bool pwpsMatchesIndividuallyQualified = false,
            bool pawWithFillerWire = false)
        {
            // 摩擦焊按 6.1.2.3 单独评定 (螺柱焊、摩擦焊除外适用于 6.1.2.1/6.1.2.2)
            if (IsFrictionWelding(weldingMethod))
            {
                return IsFrictionWeldBaseMetalCovered(
                    pqrBaseMetal1Category, pqrBaseMetal1Group,
                    pqrBaseMetal2Category, pqrBaseMetal2Group,
                    targetBaseMetal1Category, targetBaseMetal1Group,
                    targetBaseMetal2Category, targetBaseMetal2Group);
            }

            // 6.1.2.1 / 6.1.2.2: 产品接头两侧母材均需被 PQR 评定的母材(任一侧)覆盖
            if (!IsBaseMetalSideCovered(
                    pqrBaseMetal1Category, pqrBaseMetal1Group,
                    pqrBaseMetal2Category, pqrBaseMetal2Group,
                    targetBaseMetal1Category, targetBaseMetal1Group,
                    weldingMethod, requiresImpactTest, pwpsMatchesIndividuallyQualified, pawWithFillerWire))
                return false;
            if (!IsBaseMetalSideCovered(
                    pqrBaseMetal1Category, pqrBaseMetal1Group,
                    pqrBaseMetal2Category, pqrBaseMetal2Group,
                    targetBaseMetal2Category, targetBaseMetal2Group,
                    weldingMethod, requiresImpactTest, pwpsMatchesIndividuallyQualified, pawWithFillerWire))
                return false;
            return true;
        }

        /// <summary>
        /// 计算冲击试验合格指标 (6.4.1.7.3 表13)
        /// </summary>
        public double GetRequiredImpactValue(double tensileStrengthLowerLimit)
        {
            if (tensileStrengthLowerLimit <= 450) return 20;
            if (tensileStrengthLowerLimit <= 510) return 24;
            if (tensileStrengthLowerLimit <= 570) return 31;
            if (tensileStrengthLowerLimit <= 630) return 34;
            if (tensileStrengthLowerLimit <= 690) return 38;
            return 47;
        }

        /// <summary>
        /// 计算弯曲试验参数 (表12)
        /// </summary>
        public BendTestParams CalculateBendTestParams(
            string baseMetal1Category, string baseMetal2Category,
            double sampleThickness, string fillerClassification = null)
        {
            var p = new BendTestParams();

            // 表12序号1: Al-3与Al-1/2/3/5相焊; 用AlS-3焊丝; Cu-5; CuT-3/CuT-6/CuT-7/CuS-3/CuS-6/CuS-7
            if (IsInTable12Group1(baseMetal1Category, baseMetal2Category, fillerClassification))
            {
                p.SampleThickness = Math.Min(sampleThickness, 3);
                p.MandrelDiameter = 16.5 * p.SampleThickness;
                p.SupportRollerDistance = 18.5 * p.SampleThickness + 1.5;
                p.BendAngle = 180;
                return p;
            }

            // 表12序号2: Al-5与Al-1/2/5相焊
            if (IsInTable12Group2(baseMetal1Category, baseMetal2Category))
            {
                if (sampleThickness >= 10)
                {
                    p.SampleThickness = 10;
                    p.MandrelDiameter = 66;
                    p.SupportRollerDistance = 89;
                }
                else
                {
                    p.SampleThickness = sampleThickness;
                    p.MandrelDiameter = 6.6 * sampleThickness;
                    p.SupportRollerDistance = 8.6 * sampleThickness + 3;
                }
                p.BendAngle = 180;
                return p;
            }

            // 表12序号3: Ti-1
            if (baseMetal1Category == "Ti-1" || baseMetal2Category == "Ti-1")
            {
                if (sampleThickness >= 10)
                {
                    p.SampleThickness = 10;
                    p.MandrelDiameter = 80;
                    p.SupportRollerDistance = 103;
                }
                else
                {
                    p.SampleThickness = sampleThickness;
                    p.MandrelDiameter = 8 * sampleThickness;
                    p.SupportRollerDistance = 10 * sampleThickness + 3;
                }
                p.BendAngle = 180;
                return p;
            }

            // 表12序号4: Ti-2
            if (baseMetal1Category == "Ti-2" || baseMetal2Category == "Ti-2")
            {
                if (sampleThickness >= 10)
                {
                    p.SampleThickness = 10;
                    p.MandrelDiameter = 100;
                    p.SupportRollerDistance = 123;
                }
                else
                {
                    p.SampleThickness = sampleThickness;
                    p.MandrelDiameter = 10 * sampleThickness;
                    p.SupportRollerDistance = 12 * sampleThickness + 3;
                }
                p.BendAngle = 180;
                return p;
            }

            // 表12序号5: Zr-3, Zr-5
            if (baseMetal1Category == "Zr-3" || baseMetal1Category == "Zr-5" ||
                baseMetal2Category == "Zr-3" || baseMetal2Category == "Zr-5")
            {
                if (sampleThickness >= 10)
                {
                    p.SampleThickness = 10;
                    p.MandrelDiameter = 100;
                    p.SupportRollerDistance = 122;
                }
                else
                {
                    p.SampleThickness = sampleThickness;
                    p.MandrelDiameter = 10 * sampleThickness;
                    p.SupportRollerDistance = 12.2 * sampleThickness;
                }
                p.BendAngle = 180;
                return p;
            }

            // 表12序号6: 其他 (断后伸长率>=20%的母材)
            if (sampleThickness >= 10)
            {
                p.SampleThickness = 10;
                p.MandrelDiameter = 40;
                p.SupportRollerDistance = 63;
            }
            else
            {
                p.SampleThickness = sampleThickness;
                p.MandrelDiameter = 4 * sampleThickness;
                p.SupportRollerDistance = 6 * sampleThickness + 3;
            }
            p.BendAngle = 180;
            return p;
        }

        /// <summary>
        /// 确定取样数量 (表10)
        /// </summary>
        public TestSampleCount GetTestSampleCount(double testCouponThickness, bool requiresImpactTest)
        {
            var count = new TestSampleCount();

            if (testCouponThickness < 1.5)
            {
                count.Tensile = 2;
                count.FaceBend = 2;
                count.BackBend = 2;
                count.SideBend = 0;
                count.ImpactWeld = 0;
                count.ImpactHAZ = 0;
            }
            else if (testCouponThickness >= 1.5 && testCouponThickness <= 10)
            {
                count.Tensile = 2;
                count.FaceBend = 2;
                count.BackBend = 2;
                count.SideBend = 0;
                if (requiresImpactTest)
                {
                    count.ImpactWeld = 3;
                    count.ImpactHAZ = 3;
                }
            }
            else if (testCouponThickness > 10 && testCouponThickness < 20)
            {
                count.Tensile = 2;
                count.FaceBend = 2;
                count.BackBend = 2;
                count.SideBend = 0;
                if (requiresImpactTest)
                {
                    count.ImpactWeld = 3;
                    count.ImpactHAZ = 3;
                }
            }
            else // >= 20
            {
                count.Tensile = 2;
                count.FaceBend = 0;
                count.BackBend = 0;
                count.SideBend = 4;
                if (requiresImpactTest)
                {
                    count.ImpactWeld = 3;
                    count.ImpactHAZ = 3;
                }
            }

            return count;
        }

        #region 辅助方法

        /// <summary>
        /// 判断目标母材(产品)是否被某PQR评定的母材(类别号/组别号)覆盖 (6.1.2)
        /// 同类别号: 高组别号评定适用于低组别号; Fe-1~Fe-5A 内: 高类别号适用于低类别号(限五种方法)
        /// </summary>
        /// <param name="weldingMethod">焊接方法代号或名称 (可选；用于 6.1.2.1 b 方法限定及 6.1.2.3 摩擦焊判定)</param>
        /// <param name="requiresImpactTest">热影响区是否规定冲击试验 (6.1.2.1 d)</param>
        /// <param name="pwpsMatchesQualified">规定冲击时，产品 pWPS 是否与各母材单独评定合格工艺相同 (6.1.2.1 d)</param>
        public bool IsBaseMetalCovered(string pqrCategory, string pqrGroup, string targetCategory, string targetGroup,
            string weldingMethod = null, bool requiresImpactTest = false, bool pwpsMatchesQualified = false,
            bool pawWithFillerWire = false)
        {
            if (string.IsNullOrEmpty(pqrCategory) || string.IsNullOrEmpty(targetCategory)) return false;

            // 摩擦焊 (6.1.2.3): 公称成分/抗拉强度等级改变即需重新评定 → 单侧仅当完全一致才覆盖
            if (IsFrictionWelding(weldingMethod))
                return PairEquals(pqrCategory, pqrGroup, targetCategory, targetGroup);

            // 6.1.2.2 组别评定规则
            if (pqrCategory == targetCategory)
            {
                if (CompareGroup(pqrGroup, targetGroup) >= 0) return true;          // b) 同组别 / c) 高组别→低组别
                if (pqrCategory == "Fe-1" && pqrGroup == "Fe-1-2" && targetGroup == "Fe-1-1") return true; // d) Fe-1-2→Fe-1-1
            }

            // 6.1.2.1 b) Fe-1~Fe-5A 高类别号→低类别号 (仅限 SMAW/SAW/GMAW/GTAW/填丝PAW)
            if (IsFe1ToFe5A(pqrCategory) && IsFe1ToFe5A(targetCategory))
            {
                if (CompareFeCategory(pqrCategory, targetCategory) >= 0 && IsFe15ACategoryMethod(weldingMethod, pawWithFillerWire))
                    return true;
            }

            // 6.1.2.1 d) 规定冲击且 pWPS 与各自合格工艺相同 → 两类(组)别号相焊不需重新评定
            if (requiresImpactTest && pwpsMatchesQualified) return true;

            return false;
        }

        private bool IsFe1ToFe5A(string category)
        {
            return category == "Fe-1" || category == "Fe-3" || category == "Fe-4" || category == "Fe-5A";
        }

        private int CompareFeCategory(string cat1, string cat2)
        {
            string[] order = { "Fe-1", "Fe-3", "Fe-4", "Fe-5A", "Fe-5B", "Fe-5C", "Fe-6", "Fe-7", "Fe-8", "Fe-9B", "Fe-10I", "Fe-10H", "Fe-11A" };
            int idx1 = Array.IndexOf(order, cat1);
            int idx2 = Array.IndexOf(order, cat2);
            return idx1.CompareTo(idx2);
        }

        /// <summary>
        /// 组别号比较（用于 6.1.2.2 b)/c)：返回 &gt;=0 表示“PQR 组别号 ≥ 目标组别号”。
        /// 组别号形如 X-Y-Z（如 Fe-1-1），比较最后一段数字。
        ///
        /// 处理规则：
        /// · 任一侧未记录组别号 → 返回 0（不因组别号设限，避免把本可覆盖的记录误判为不覆盖；
        ///   覆层母材等只关心类别号的场景由调用方显式传空组别号）；
        /// · 两侧组别号相同 → 0；
        /// · 双方都记录了组别号，但格式不是 X-Y-Z、或末段非数字 → 返回 int.MinValue，
        ///   即“不能证明高组别覆盖低组别”，从严判为不覆盖。
        ///   旧实现在这两种情况下返回 0，会被调用方的 <c>&gt;= 0</c> 误判为“已覆盖”。
        /// </summary>
        private int CompareGroup(string group1, string group2)
        {
            string g1 = (group1 ?? string.Empty).Trim();
            string g2 = (group2 ?? string.Empty).Trim();

            if (g1.Length == 0 || g2.Length == 0) return 0;
            if (string.Equals(g1, g2, StringComparison.OrdinalIgnoreCase)) return 0;

            var parts1 = g1.Split('-');
            var parts2 = g2.Split('-');
            if (parts1.Length < 3 || parts2.Length < 3) return int.MinValue;

            if (int.TryParse(parts1[parts1.Length - 1], out int z1) &&
                int.TryParse(parts2[parts2.Length - 1], out int z2))
            {
                return z1.CompareTo(z2);
            }
            return int.MinValue;
        }

        /// <summary>是否为摩擦焊 (6.1.2.3 适用)</summary>
        private bool IsFrictionWelding(string weldingMethod)
        {
            if (string.IsNullOrEmpty(weldingMethod)) return false;
            var m = weldingMethod.Trim();
            return m.Equals("FRW", StringComparison.OrdinalIgnoreCase) || m.Contains("摩擦焊");
        }

        /// <summary>
        /// 6.1.2.1 b) 限定焊接方法: 焊条电弧焊 / 埋弧焊 / 熔化极气体保护焊 / 钨极气体保护焊 / <b>填丝</b>等离子弧焊。
        /// 注意：标准对等离子弧焊加了“填丝”限定——不填丝的等离子弧焊（小孔焊）不享受该类别号放宽。
        /// 调用方应通过 pawWithFillerWire 传入实际情形；缺省按“不填丝”从严处理
        /// （旧实现把任意 PAW 都当作填丝 PAW，会过宽放行）。
        /// </summary>
        /// <param name="pawWithFillerWire">等离子弧焊是否填丝（仅 PAW 生效；一般“有填充金属”即为填丝）</param>
        /// <remarks>
        /// 2026-11-15 由 private 改 public：评定查询侧要自己挑出「命中白名单的试件工艺方法」再传进
        /// <see cref="IsBaseMetalCovered"/>，需要复用本判定。
        /// </remarks>
        public bool IsFe15ACategoryMethod(string weldingMethod, bool pawWithFillerWire = false)
        {
            if (string.IsNullOrEmpty(weldingMethod)) return false;
            var m = weldingMethod.Trim();
            if (m.Equals("SMAW", StringComparison.OrdinalIgnoreCase) ||
                m.Equals("SAW", StringComparison.OrdinalIgnoreCase) ||
                m.Equals("GMAW", StringComparison.OrdinalIgnoreCase) ||
                m.Equals("GTAW", StringComparison.OrdinalIgnoreCase))
                return true;
            if (m.Equals("PAW", StringComparison.OrdinalIgnoreCase) || m.Contains("等离子弧焊"))
                return pawWithFillerWire;
            return m.Contains("焊条电弧焊") || m.Contains("埋弧焊") ||
                   m.Contains("熔化极气体保护焊") || m.Contains("钨极气体保护焊");
        }

        /// <summary>
        /// 产品接头某一侧母材是否被 PQR 评定的母材(任一侧)覆盖 (6.1.2)
        /// </summary>
        private bool IsBaseMetalSideCovered(
            string pqrCat1, string pqrGrp1, string pqrCat2, string pqrGrp2,
            string targetCat, string targetGrp, string weldingMethod,
            bool requiresImpactTest, bool pwpsMatched, bool pawWithFillerWire = false)
        {
            if (IsSideMatch(pqrCat1, pqrGrp1, targetCat, targetGrp, weldingMethod, requiresImpactTest, pwpsMatched, pawWithFillerWire)) return true;
            if (IsSideMatch(pqrCat2, pqrGrp2, targetCat, targetGrp, weldingMethod, requiresImpactTest, pwpsMatched, pawWithFillerWire)) return true;
            return false;
        }

        /// <summary>
        /// 单条 PQR 母材 → 产品母材 的覆盖判定 (6.1.2.2 组别 + 6.1.2.1 类别 + d 冲击例外)
        /// </summary>
        private bool IsSideMatch(string pqrCat, string pqrGrp, string targetCat, string targetGrp,
            string weldingMethod, bool requiresImpactTest, bool pwpsMatched, bool pawWithFillerWire = false)
        {
            if (string.IsNullOrEmpty(pqrCat) || string.IsNullOrEmpty(targetCat)) return false;

            // 6.1.2.2 组别评定规则
            if (pqrCat == targetCat)
            {
                if (CompareGroup(pqrGrp, targetGrp) >= 0) return true;                                  // b) 同组别 / c) 高组别→低组别
                if (pqrCat == "Fe-1" && pqrGrp == "Fe-1-2" && targetGrp == "Fe-1-1") return true;       // d) Fe-1-2→Fe-1-1
            }

            // 6.1.2.1 b) Fe-1~Fe-5A 内高类别号适用于低类别号 (仅限五种方法，PAW 须填丝)
            if (IsFe1ToFe5A(pqrCat) && IsFe1ToFe5A(targetCat))
            {
                if (CompareFeCategory(pqrCat, targetCat) >= 0 && IsFe15ACategoryMethod(weldingMethod, pawWithFillerWire))
                    return true;
            }

            // 6.1.2.1 d) 规定冲击且 pWPS 与各自合格工艺相同 → 两类(组)别号相焊不需重新评定
            if (requiresImpactTest && pwpsMatched) return true;

            return false;
        }

        /// <summary>
        /// 摩擦焊母材覆盖判定 (6.1.2.3): 公称成分或抗拉强度等级改变/不同 → 需重新评定。
        /// 以 (类别号, 组别号) 作为"公称成分/抗拉强度等级"的代理，要求接头两侧材料完全一致(不计顺序)。
        /// </summary>
        private bool IsFrictionWeldBaseMetalCovered(
            string pqrCat1, string pqrGrp1, string pqrCat2, string pqrGrp2,
            string targetCat1, string targetGrp1, string targetCat2, string targetGrp2)
        {
            if (string.IsNullOrEmpty(pqrCat1) || string.IsNullOrEmpty(pqrCat2) ||
                string.IsNullOrEmpty(targetCat1) || string.IsNullOrEmpty(targetCat2)) return false;

            bool forward = PairEquals(pqrCat1, pqrGrp1, targetCat1, targetGrp1) &&
                           PairEquals(pqrCat2, pqrGrp2, targetCat2, targetGrp2);
            bool swapped = PairEquals(pqrCat1, pqrGrp1, targetCat2, targetGrp2) &&
                           PairEquals(pqrCat2, pqrGrp2, targetCat1, targetGrp1);
            return forward || swapped;
        }

        private bool PairEquals(string catA, string grpA, string catB, string grpB)
        {
            return catA == catB && grpA == grpB;
        }

        private bool IsInTable12Group1(string cat1, string cat2, string fillerClass)
        {
            // Al-3与Al-1/2/3/5相焊
            if ((cat1 == "Al-3" && (cat2 == "Al-1" || cat2 == "Al-2" || cat2 == "Al-3" || cat2 == "Al-5")) ||
                (cat2 == "Al-3" && (cat1 == "Al-1" || cat1 == "Al-2" || cat1 == "Al-3" || cat1 == "Al-5")))
                return true;
            // Cu-5
            if (cat1 == "Cu-5" || cat2 == "Cu-5") return true;
            return false;
        }

        private bool IsInTable12Group2(string cat1, string cat2)
        {
            return (cat1 == "Al-5" && (cat2 == "Al-1" || cat2 == "Al-2" || cat2 == "Al-5")) ||
                   (cat2 == "Al-5" && (cat1 == "Al-1" || cat1 == "Al-2" || cat1 == "Al-5"));
        }

        #endregion

        #region 第7章 耐蚀堆焊工艺评定 (7.1~7.3)

        /// <summary>7.2.2.1 板状试件长/宽、管状试件长度要求：不小于 150mm</summary>
        public const double SurfacingCouponMinLength = 150.0;
        /// <summary>7.2.2.2 堆焊层宽度要求：不小于 40mm</summary>
        public const double SurfacingLayerMinWidth = 40.0;
        /// <summary>7.3.1.2.3 弯曲合格指标：耐蚀堆焊层内任一开口缺陷不得大于 1.5mm</summary>
        public const double SurfacingBendMaxDefectInLayer = 1.5;
        /// <summary>7.3.1.2.3 弯曲合格指标：熔合区任一开口缺陷不得大于 3mm</summary>
        public const double SurfacingBendMaxDefectInFusionZone = 3.0;

        /// <summary>7.3.1.2.1 侧弯试样数量：4 个</summary>
        public int GetSurfacingBendSampleCount() => 4;

        /// <summary>7.3.1 耐蚀堆焊检验项目：渗透检测、弯曲试验、化学成分和耐蚀性能</summary>
        public string[] GetSurfacingTestItems()
        {
            return new[] { "渗透检测(PT)", "弯曲试验(4个侧弯试样)", "化学成分分析", "耐蚀性能试验" };
        }

        // ==================== 附录D 不锈钢-钢复合板 ====================

        /// <summary>
        /// D.2.2 复合板母材厚度有效范围：按试件的覆层厚度与基层厚度<b>分别</b>套用正文规定
        /// （横向弯曲→表6 / 纵向弯曲→表7），因此返回两组范围。
        /// 说明：D.2.4 c) 规定冲击试验只检验基层，故冲击对厚度下限的收紧体现在基层范围上。
        /// </summary>
        /// <param name="cladThickness">试件覆层厚度 T1 (mm)</param>
        /// <param name="baseThickness">试件基层厚度 T2 (mm)</param>
        /// <param name="hasImpactTest">是否规定进行冲击试验</param>
        /// <param name="isVerticalBend">是否纵向弯曲试验（表7）</param>
        /// <param name="cladWeldThickness">覆层焊缝金属厚度（覆层那条焊缝，不是基层的）</param>
        /// <param name="baseWeldThickness">基层焊缝金属厚度</param>
        /// <param name="weldingMethodName">焊接方法（表6/表7 有按方法区分的规定，如 SAW 的 1.1T）</param>
        /// <param name="baseMetalCategory">基层类别号：决定双相钢（Fe-10H）与表6 低门槛类别</param>
        /// <param name="cladMetalCategory">覆层类别号：同上，按覆层自己的类别</param>
        /// <remarks>
        /// 2026-11-05 升级：原先内部只调 <see cref="CalculateButtWeldThicknessRange"/>，漏掉了
        /// 焊接方法特殊规定、焊后热处理、13mm 焊道、表8 这几项 —— 与普通对接走的
        /// <see cref="CalculateQualificationRange"/> 不是同一套参数，同一条工艺在复合板与
        /// 普通对接上会算出不同范围。现在两层各自按自己的类别走完整入口。
        /// </remarks>
        public (QualificationRange Base, QualificationRange Clad) CalculateCladPlateThicknessRange(
            double cladThickness, double baseThickness,
            bool hasImpactTest = false, bool isVerticalBend = false,
            double cladWeldThickness = 0, double baseWeldThickness = 0,
            string weldingMethodName = null,
            bool pwhtAboveUpperTransformation = false,
            bool hasAnyPassAbove13mm = false,
            int table8Case = 0,
            string baseMetalCategory = null,
            string cladMetalCategory = null)
        {
            QualificationRange Layer(double thickness, double weldThickness, string category)
                => CalculateQualificationRange(
                    thickness, "对接", "普通", weldThickness,
                    bendTestType: isVerticalBend ? "纵向弯曲" : null,
                    hasImpactTest: hasImpactTest,
                    isDuplexSteel: category == "Fe-10H",
                    pwhtAboveUpperTransformation: pwhtAboveUpperTransformation,
                    weldingMethodName: weldingMethodName,
                    hasAnyPassAbove13mm: hasAnyPassAbove13mm,
                    table8Case: table8Case,
                    hasLowCategoryBaseMetal: IsLowThresholdCategoryForTable8(category));

            return (Layer(baseThickness, baseWeldThickness, baseMetalCategory),
                    Layer(cladThickness, cladWeldThickness, cladMetalCategory));
        }

        /// <summary>拉伸合格指标的表述（D.2.5 a) 或 D.3）。</summary>
        public string GetCladPlateTensileRequirementText(bool cladParticipates)
            => cladParticipates
                ? "Rm ≥ (Rm1·T1 + Rm2·T2)/(T1 + T2)，其中 Rm1/Rm2 为覆层/基层材料规定的抗拉强度最低值，T1/T2 为覆层/基层材料厚度（D.2.5 a)）"
                : "拉伸试样应除掉覆层，焊接接头抗拉强度应符合正文对钢质焊接接头的规定（D.3）";

        /// <summary>检验项目的一条摘要（界面详情与报告共用，避免两处各写一份文字）。</summary>
        public string GetCladPlateInspectionText(bool cladParticipates)
            => cladParticipates
                ? "拉伸：应包括覆层和基层的全厚度（D.2.4 a)）；弯曲：应包括覆层和基层的全厚度，取 4 个侧弯试样（D.2.4 b)）；冲击：只对基层焊缝区（不含过渡层焊缝）及热影响区分别制取试样（D.2.4 c)）"
                : "拉伸：应除掉覆层，抗拉强度按正文规定验收（D.3）；弯曲：按 D.2 进行时仍取 4 个侧弯试样（D.2.4 b)）；冲击：只检验基层（D.2.4 c)）；覆层连接焊缝可按第7章单独进行耐蚀堆焊评定（D.3.2.2）";

        /// <summary>试件形式与评定依据的一句话说明（D.2 或 D.3）。</summary>
        public string GetCladPlateRouteText(bool cladParticipates)
            => cladParticipates
                ? "不锈钢-钢复合板，覆层厚度参与设计强度计算（D.2）"
                : "不锈钢-钢复合板，覆层厚度不参与设计强度计算（D.3：拉伸除掉覆层）";

        /// <summary>
        /// D.3 的第二条路（界面提示用，不是判定逻辑）：
        /// 复合板接头不一定要为它新做评定 —— 基层可按正文做普通对接评定、覆层连接焊缝可按第7章做耐蚀堆焊评定，
        /// 两条现成评定组合起来即可覆盖（D.3.2.2）。查询界面在「勾选复合板却查不到覆盖」时把这句提示给用户，
        /// 免得他以为必须新做一条复合板评定。
        /// </summary>
        public const string CladPlateSplitRouteHint =
            "复合板接头不必为它新做评定：按 D.3.2.2 可拆成两条现成评定组合覆盖 —— " +
            "① 基层按正文普通对接评定：取消勾选「复合板」，用基层牌号 + 基层厚度查；" +
            "② 覆层连接焊缝按第7章耐蚀堆焊评定：评定类型选「堆焊」，用覆层牌号 + 堆焊层厚度查。";

        /// <summary>D.2.4 b)：复合板对接接头弯曲试验应取 4 个侧弯试样</summary>
        public int GetCladPlateSideBendSampleCount() => 4;

        /// <summary>
        /// D.2.3：先焊基层再焊覆层时，须按图17 及 7.3.2 b) 测定焊缝金属化学成分（a)）；
        /// 先焊覆层再焊基层时不做化学成分分析（b)）。
        /// </summary>
        public bool CladPlateRequiresChemicalAnalysis(string weldOrder)
            => string.IsNullOrWhiteSpace(weldOrder) || !weldOrder.Contains("先焊覆层");

        /// <summary>D.2.4 c)：复合板冲击试验只检验基层，返回取样部位说明</summary>
        public string GetCladPlateImpactScope()
            => "只对基层焊缝区（不含过渡层焊缝）及热影响区分别制取冲击试样（D.2.4 c)）";

        /// <summary>
        /// 第7章 耐蚀堆焊评定范围：
        /// · 基层厚度按 7.1.4 表16（试件基层厚度 &lt;25 → 焊件基层厚度 ≥T；≥25 → ≥25，上限不限）；
        /// · 堆焊层按 7.3.2 以试件堆焊层厚度作为“评定最小堆焊层厚度”（表15 只限制下限，不设上限）。
        /// </summary>
        /// <param name="testCouponBaseThickness">试件基层厚度 T (mm)</param>
        /// <param name="couponSurfacingThickness">试件堆焊层厚度 (mm)，即评定最小堆焊层厚度</param>
        public QualificationRange CalculateSurfacingQualificationRange(
            double testCouponBaseThickness, double couponSurfacingThickness)
        {
            var range = CalculateSurfacingThicknessRange(testCouponBaseThickness);
            range.WeldMetalMin = couponSurfacingThickness;
            range.WeldMetalMax = 0;   // 0 = 无上限
            return range;
        }

        /// <summary>7.1.4 表16：堆焊试件基层厚度 T 对应的焊件基层厚度下限（上限不限）</summary>
        public double GetSurfacingQualifiedBaseMetalMin(double testCouponBaseThickness)
            => testCouponBaseThickness < 25 ? testCouponBaseThickness : 25;

        /// <summary>
        /// 7.3.1.2.1 c)：侧弯试样基层部分宽度。试件 T≥25 时取 25mm；T&lt;25 时取 T。
        /// </summary>
        public double GetSurfacingBendSampleWidth(double testCouponBaseThickness)
            => testCouponBaseThickness >= 25 ? 25 : testCouponBaseThickness;

        /// <summary>7.3.1.1 渗透检测合格指标：不允许有裂纹</summary>
        public bool ValidateSurfacingPenetrantTest(bool hasCrack) => !hasCrack;

        /// <summary>7.3.1.2.3 弯曲合格判定：堆焊层 ≤1.5mm 且熔合区 ≤3mm</summary>
        public bool ValidateSurfacingBendResult(double maxDefectInLayer, double maxDefectInFusionZone)
            => maxDefectInLayer <= SurfacingBendMaxDefectInLayer
               && maxDefectInFusionZone <= SurfacingBendMaxDefectInFusionZone;

        /// <summary>
        /// 7.3.1.3.1 化学成分分析取样位置数量：
        /// 板状试件每个焊接位置各取 1 处；管状试件 1G/2G 取 1 处、5G 取 2 处、6G 取 3 处。
        /// </summary>
        public int GetSurfacingChemicalAnalysisSampleCount(string couponType, string weldPosition)
        {
            if (couponType == "管状")
            {
                if (weldPosition == "5G") return 2;
                if (weldPosition == "6G") return 3;
                return 1;
            }
            return 1;
        }

        /// <summary>
        /// 7.2.2 试件尺寸校验；返回不符合项的说明，全部通过时返回 null。
        /// </summary>
        /// <param name="couponLength">板状试件长度 / 管状试件长度</param>
        /// <param name="couponWidth">板状试件宽度；管状试件传 null</param>
        /// <param name="surfacingWidth">堆焊层宽度</param>
        public string ValidateSurfacingCouponSize(double couponLength, double? couponWidth, double surfacingWidth)
        {
            var issues = new System.Collections.Generic.List<string>();
            if (couponLength < SurfacingCouponMinLength)
                issues.Add($"试件长度应不小于 {SurfacingCouponMinLength:F0}mm（当前 {couponLength:F0}mm）");
            if (couponWidth.HasValue && couponWidth.Value < SurfacingCouponMinLength)
                issues.Add($"试件宽度应不小于 {SurfacingCouponMinLength:F0}mm（当前 {couponWidth.Value:F0}mm）");
            if (surfacingWidth < SurfacingLayerMinWidth)
                issues.Add($"堆焊层宽度应不小于 {SurfacingLayerMinWidth:F0}mm（当前 {surfacingWidth:F0}mm）");
            return issues.Count == 0 ? null : string.Join("；", issues);
        }

        /// <summary>7.1.1 改变堆焊方法需重新评定堆焊工艺</summary>
        public bool SurfacingMethodChanged(string qualifiedMethod, string targetMethod)
            => !string.Equals(NormalizeSurfacingMethod(qualifiedMethod),
                              NormalizeSurfacingMethod(targetMethod), StringComparison.OrdinalIgnoreCase);

        /// <summary>
        /// 表15「堆焊层厚度」：焊件堆焊层规定厚度低于已评定最小厚度时需重新评定（气焊不在该因素之列）。
        /// </summary>
        public bool SurfacingThicknessRequiresRequalification(
            string surfacingMethod, double qualifiedMinThickness, double targetRequiredThickness)
        {
            if (IsGasWelding(surfacingMethod)) return false;
            return targetRequiredThickness < qualifiedMinThickness;
        }

        /// <summary>
        /// 表15「母材」：改变基层材料的类别号需重新评定（气焊不在该因素之列）。
        /// </summary>
        public bool SurfacingBaseMetalChanged(string surfacingMethod, string qualifiedCategory, string targetCategory)
        {
            if (IsGasWelding(surfacingMethod)) return false;
            return !string.Equals(qualifiedCategory ?? string.Empty, targetCategory ?? string.Empty, StringComparison.Ordinal);
        }

        /// <summary>
        /// 堆焊方法归一化：表15 注2 规定药芯焊丝电弧焊(FCAW)的堆焊评定因素与熔化极气体保护焊(GMAW)相同。
        /// </summary>
        private static string NormalizeSurfacingMethod(string method)
        {
            if (string.IsNullOrWhiteSpace(method)) return string.Empty;
            string m = method.Trim();
            if (m.Equals("FCAW", StringComparison.OrdinalIgnoreCase) || m.Contains("药芯焊丝电弧焊"))
                return "GMAW";
            return m.ToUpperInvariant();
        }

        /// <summary>表15 中气焊(OFW)列全部为“—”，即不列入需重新评定的堆焊工艺因素</summary>
        private static bool IsGasWelding(string method)
        {
            if (string.IsNullOrWhiteSpace(method)) return false;
            string m = method.Trim();
            return m.Equals("OFW", StringComparison.OrdinalIgnoreCase) || m.Contains("气焊");
        }

        #endregion

        #region 附录C - 带堆焊隔离层的对接焊缝 (C.1~C.8)

        /// <summary>
        /// 附录C - 计算带堆焊隔离层对接焊缝的评定厚度范围
        /// C.7: 隔离层堆焊评定厚度
        /// </summary>
        /// <param name="butteringThickness">隔离层厚度 δc (机加工后保留厚度, mm)</param>
        /// <param name="baseMetal1Thickness">第一焊件母材厚度 (mm)</param>
        /// <param name="subsequentWeldMetalThickness">后续焊缝焊缝金属厚度 (mm)</param>
        /// <param name="isVerticalBend">是否纵向弯曲</param>
        /// <param name="hasImpactTest">是否规定进行冲击试验（6.1.5.2 收紧母材下限）</param>
        /// <param name="pwhtAboveUpperTransformation">PWHT 是否高于上转变温度（豁免收紧）</param>
        /// <param name="isDuplexSteel">母材是否 Fe-10H 双相钢（豁免收紧）</param>
        /// <param name="weldingMethodName">焊接方法（表8 序号1 等按方法区分的规定）</param>
        /// <param name="hasAnyPassAbove13mm">是否有 >13mm 焊道（表9 收上限）</param>
        /// <param name="table8Case">表8 情形序号（0 = 不适用）</param>
        /// <param name="hasLowCategoryBaseMetal">母材是否属表8 序号4 的低门槛类别</param>
        /// <remarks>
        /// 2026-11-30：原先只把 T / t / 弯曲类型传给表6/表7，其余评定条件全按默认值算 ——
        /// 勾了冲击不收紧下限、有 >13mm 焊道不收上限、表8 与双相豁免也不生效，母材范围一律偏宽。
        /// 这与复合板 2026-11-05 修过的是同一个毛病（当时只修了复合板这条支路）。
        /// </remarks>
        public ButteringQualificationRange CalculateButteringQualificationRange(
            double butteringThickness,
            double baseMetal1Thickness,
            double subsequentWeldMetalThickness,
            bool isVerticalBend = false,
            bool hasImpactTest = false,
            bool pwhtAboveUpperTransformation = false,
            bool isDuplexSteel = false,
            string weldingMethodName = null,
            bool hasAnyPassAbove13mm = false,
            int table8Case = 0,
            bool hasLowCategoryBaseMetal = false)
        {
            var range = new ButteringQualificationRange();

            // C.7: 隔离层厚度
            // 如试件上隔离层堆焊厚度小于5mm，需测量并记录δc具体值，该值为隔离层堆焊评定最小厚度；
            // δc≥5mm 时无最小厚度限制（置 0 表示不限）
            range.ButteringThicknessMin = butteringThickness < 5 ? butteringThickness : 0;

            // 母材厚度和焊缝金属厚度按正文规定计算 —— 评定条件必须一路透传，
            // 否则同一条工艺勾了隔离层后范围会无声变宽（见 remarks）。
            var baseRange = CalculateButtWeldThicknessRange(
                baseMetal1Thickness, hasImpactTest, pwhtAboveUpperTransformation,
                isDuplexSteel, subsequentWeldMetalThickness, isVerticalBend,
                weldingMethodName, hasAnyPassAbove13mm);
            ApplyTable8MaxThickness(baseRange, (Table8Case)table8Case, baseMetal1Thickness, hasLowCategoryBaseMetal);

            range.BaseMetalThicknessMin = baseRange.BaseMetalMin;
            range.BaseMetalThicknessMax = baseRange.BaseMetalMax;
            range.WeldMetalThicknessMin = baseRange.WeldMetalMin;
            range.WeldMetalThicknessMax = baseRange.WeldMetalMax;

            return range;
        }

        /// <summary>
        /// 附录C - 判断是否需要重新评定 (C.8)
        /// 当隔离层堆焊后，后续焊缝一个重要因素改变或由另外一个单位完成时，需重新评定
        /// </summary>
        public bool RequiresButteringRequalification(
            double originalButteringThickness,
            double newButteringThickness,
            double newButteringHeatInput,
            double originalButteringHeatInput,
            bool subsequentImportantFactorChanged,
            bool differentManufacturer)
        {
            // C.8: 后续焊缝一个重要因素改变或由另外一个单位完成 → 需重新评定
            bool requal = subsequentImportantFactorChanged || differentManufacturer;

            // C.8 a): 原评定试件隔离层评定厚度<5mm时，新的隔离层堆焊厚度及焊接热输入不允许超过原PQR上的数值
            if (originalButteringThickness < 5)
            {
                if (newButteringThickness > originalButteringThickness ||
                    newButteringHeatInput > originalButteringHeatInput)
                    requal = true;
            }

            return requal;
        }

        /// <summary>
        /// 附录C - 验证隔离层厚度是否满足要求
        /// C.5 a): 第一焊件需焊后热处理时，试件一堆焊隔离层后也需相应的焊后热处理
        /// </summary>
        public bool ValidateButteringSetup(
            double butteringThickness,
            bool firstWeldPwhtRequired,
            bool butteringPwhtDone,
            bool butteringFillerSameAsSubsequent)
        {
            // C.5 a): 如第一焊件需PWHT，则隔离层堆焊后也需相应PWHT
            if (firstWeldPwhtRequired && !butteringPwhtDone)
                return false;

            // C.5 b): 如隔离层填充金属与后续焊缝填充金属公称成分相同，
            // 可按两类别号母材直接对接（不需要隔离层评定）
            if (butteringFillerSameAsSubsequent)
                return true; // 可简化处理

            return true;
        }

        /// <summary>
        /// 附录C - 确定冲击试验取样规则
        /// C.6: 隔离层焊缝与后续焊缝应分别取样进行冲击试验
        /// 但采用奥氏体不锈钢或镍基焊材堆焊隔离层除外
        /// </summary>
        public bool RequiresSeparateImpactTest(string butteringFillerClassification)
        {
            // 奥氏体不锈钢焊材 (FeT-8, FeS-8) 或镍基焊材 (NiT-*, NiS-*) 不需要分别取样
            if (butteringFillerClassification.StartsWith("FeT-8") ||
                butteringFillerClassification.StartsWith("FeS-8") ||
                butteringFillerClassification.StartsWith("NiT") ||
                butteringFillerClassification.StartsWith("NiS"))
                return false;
            return true;
        }

        #endregion

        #region 附录E - 换热管与管板焊接工艺评定 (E.1~E.5)

        /// <summary>
        /// 附录E - 计算换热管与管板评定适用范围 (E.5.1.2)
        /// 当试件中换热管公称壁厚b≤2.5mm时，适用于焊件中换热管公称壁厚为0.5b~2b
        /// 当b>2.5mm时，适用于所有b>2.5mm的换热管
        /// </summary>
        public QualificationRange CalculateTtsTubeWallThicknessRange(double couponTubeWallThickness)
        {
            var range = new QualificationRange();

            if (couponTubeWallThickness <= 2.5)
            {
                range.BaseMetalMin = 0.5 * couponTubeWallThickness;
                range.BaseMetalMax = 2.0 * couponTubeWallThickness;
            }
            else
            {
                range.BaseMetalMin = 2.5;
                range.BaseMetalMax = double.MaxValue; // 不限
            }

            return range;
        }

        /// <summary>
        /// 附录E - 评定试件孔桥宽度 B 已知时，给出**适用范围上限** = 1.1 × B (E.5.1.3)。
        /// <para>
        /// 2026-11-12 按用户口径改：报告与查询里「适用孔桥宽度」一律写成「≤ 1.1B」，
        /// 与 pWPS 侧 <see cref="CalculateTtsCouponBridgeWidthMax"/> 同一种表达方向。
        /// 旧实现按「Bn ≥ B/1.1 的下限」存储与比较，已删除 —— 两者不是同一个量，是方向反转。
        /// </para>
        /// 试件 B 未记录（≤0）返回 null：不写 0 冒充「已评定、不限」。
        /// </summary>
        public double? CalculateTtsBridgeWidthMax(double couponBridgeWidth)
        {
            if (couponBridgeWidth <= 0) return null;
            return 1.1 * couponBridgeWidth;
        }

        /// <summary>
        /// 附录E - 设计孔桥宽度已知时，给出**试件孔桥宽度上限** (E.5.1.3 的反向表达)。
        /// 产品 Bn&lt;10mm，或 Bn≥10mm 但小于 3b 时才受限，结果为 1.1Bn；其余情况不限，返回 null。
        /// <para>
        /// 与 <see cref="CalculateTtsBridgeWidthRange"/> 是同一条不等式的两端，别把方向弄反：
        /// PQR 算的是「产品孔桥至少多宽」，pWPS 算的是「试件孔桥最多多宽」。
        /// </para>
        /// </summary>
        public double? CalculateTtsCouponBridgeWidthMax(
            double productBridgeWidth, double productTubeWallThickness)
        {
            if (productBridgeWidth <= 0) return null;

            bool narrowBridge = productBridgeWidth < 10
                                || productBridgeWidth < 3 * productTubeWallThickness;
            return narrowBridge ? 1.1 * productBridgeWidth : (double?)null;
        }

        /// <summary>
        /// 附录E - 验证焊脚尺寸 (E.5.4.5)
        /// 每个焊脚高度l都应大于或等于设计文件的规定，且不小于换热管公称壁厚b
        /// </summary>
        public bool ValidateFilletLegSize(double measuredLegSize, double designRequiredLegSize, double tubeWallThickness)
        {
            double minRequired = Math.Max(designRequiredLegSize, tubeWallThickness);
            return measuredLegSize >= minRequired;
        }

        /// <summary>
        /// 附录E - 验证外观检验合格指标 (E.5.4.2)
        /// </summary>
        public TtsVisualInspectionResult ValidateTtsVisualInspection(
            bool hasCrack, bool hasPorosity, bool hasTubeInnerMelting, bool hasTubeEndBurnThrough,
            double? weldOverlap, double? undercutDepth, double tubeWallThickness,
            double tubeOuterDiameter, bool isFilletWeld)
        {
            var result = new TtsVisualInspectionResult();
            result.IsQualified = true;
            result.Details = new System.Collections.Generic.List<string>();

            // 裂纹、气孔、管内壁熔化 → 不合格
            if (hasCrack) { result.IsQualified = false; result.Details.Add("表面有裂纹"); }
            if (hasPorosity) { result.IsQualified = false; result.Details.Add("表面有气孔"); }
            if (hasTubeInnerMelting) { result.IsQualified = false; result.Details.Add("管内壁熔化"); }

            // 管端头烧穿(仅角焊缝) → 不合格
            if (isFilletWeld && hasTubeEndBurnThrough)
            {
                result.IsQualified = false;
                result.Details.Add("管端头烧穿(角焊缝)");
            }

            // 焊瘤限制: OD≤25mm → 焊瘤≤0.5mm; OD>25mm → 焊瘤≤1mm
            if (weldOverlap.HasValue)
            {
                double maxOverlap = tubeOuterDiameter <= 25 ? 0.5 : 1.0;
                if (weldOverlap.Value > maxOverlap)
                {
                    result.IsQualified = false;
                    result.Details.Add($"焊瘤{weldOverlap.Value}mm超过限值{maxOverlap}mm");
                }
            }

            // 咬边: 深度不得超过0.1b
            if (undercutDepth.HasValue)
            {
                double maxUndercut = 0.1 * tubeWallThickness;
                if (undercutDepth.Value > maxUndercut)
                {
                    result.IsQualified = false;
                    result.Details.Add($"咬边深度{undercutDepth.Value}mm超过0.1b={maxUndercut:F2}mm");
                }
            }

            return result;
        }

        /// <summary>
        /// 附录E - 验证金相检验合格指标 (E.5.4.4)
        /// </summary>
        public bool ValidateTtsMacroInspection(bool isRootPenetrated, bool hasCrack, bool hasLackOfFusion)
        {
            // E.5.4.4: 焊缝根部应焊透，不允许有裂纹、未熔合
            return isRootPenetrated && !hasCrack && !hasLackOfFusion;
        }

        /// <summary>
        /// 附录E - 验证模拟组件最少焊缝数量 (E.5.3.1)
        /// 至少焊接10个模拟焊缝
        /// </summary>
        public bool ValidateSimulatedWeldCount(int weldCount)
        {
            return weldCount >= 10;
        }

        /// <summary>
        /// 附录E - 判断是否需要重新评定 (E.5.1.1)
        /// </summary>
        public bool RequiresTtsRequalification(TtsRequalificationReason reason)
        {
            // E.5.1.1 列出了15种需要重新评定的情况
            // 所有情况都需要重新评定
            return true;
        }

        /// <summary>
        /// 附录E - 确定试件类别 (E.2)
        /// 当相应标准或设计文件没有规定时，可采用角焊缝试件、对接焊缝试件或模拟组件
        /// 当标准或设计规定采用模拟组件时，不得变更
        /// </summary>
        public string[] GetAvailableCouponTypes()
        {
            return new[] { "角焊缝试件", "对接焊缝试件", "模拟组件" };
        }

        /// <summary>
        /// 附录E - 确定金相检验取样规则 (E.5.4.4)
        /// 任取呈对角线位置的2个管接头切开，两切口互相垂直
        /// 切口一侧面应通过换热管中心线，该侧面即为金相检验面，共有8个
        /// 其中应包括1个取自接弧处
        /// </summary>
        public int GetTtsMacroSampleCount()
        {
            return 8; // 2个管接头 × 4个面 = 8个检验面
        }

        #endregion

        #region 附录F - 螺柱电弧焊工艺评定 (F.1~F.4)

        /// <summary>
        /// 附录F - 确定螺柱焊接数量 (F.3)
        /// 用自动化方式焊接10个螺柱
        /// 当不用于保温层且底板母材不是Fe-1类时，焊接15个（其中5个供宏观检验）
        /// </summary>
        public StudWeldCouponInfo DetermineStudWeldCouponCount(string basePlateCategory, bool isForInsulation)
        {
            var info = new StudWeldCouponInfo();

            if (!isForInsulation && basePlateCategory != "Fe-1")
            {
                info.TotalStudCount = 15;
                info.BendTestCount = 5;       // 锤击/折弯
                info.TorqueOrTensileCount = 5; // 扭转或拉伸
                info.MacroCount = 5;           // 宏观检验
                info.MacroRequired = true;
            }
            else
            {
                info.TotalStudCount = 10;
                info.BendTestCount = 5;
                info.TorqueOrTensileCount = 5;
                info.MacroCount = 0;
                info.MacroRequired = false;
            }

            return info;
        }

        /// <summary>
        /// 附录F - 验证锤击/折弯试验 (F.4.1)
        /// 锤击螺柱上部，使螺柱上部至少1/4长度贴合到底板，再恢复原状
        /// 或用套管将螺柱弯曲≥15°，再恢复原状
        /// 5个螺柱的焊缝和热影响区都无肉眼可见开裂 → 合格
        /// </summary>
        public bool ValidateStudBendTest(int passCount, int totalTested)
        {
            return passCount >= totalTested; // 5个全部合格
        }

        /// <summary>
        /// 附录F - 获取扭转试验规定最低扭矩 (表F.1/F.2)
        /// </summary>
        /// <param name="threadSpec">螺纹代号 (如 "M6×1", "M10×1.5")</param>
        /// <param name="studMaterial">螺柱材料类型: 碳钢/奥氏体不锈钢</param>
        public double GetRequiredTorque(string threadSpec, string studMaterial)
        {
            // 表F.1 碳钢螺柱 / 表F.2 奥氏体不锈钢螺柱
            bool isCarbon = studMaterial.Contains("碳钢") || studMaterial.Contains("Fe-1");

            switch (threadSpec)
            {
                case "M6×0.5": return isCarbon ? 6.1 : 5.4;
                case "M6×1":   return isCarbon ? 5.1 : 4.8;
                case "M8×1":   return isCarbon ? 13.2 : 12.6;
                case "M8×1.25": return isCarbon ? 12.0 : 11.2;
                case "M10×1":  return isCarbon ? 26.9 : 26.0;
                case "M10×1.5": return isCarbon ? 23.8 : 22.9;
                case "M12×1.5": return isCarbon ? 47.6 : 45.6;
                case "M12×1.75": return isCarbon ? 42.1 : 40.4;
                case "M16×1.5": return isCarbon ? 117.0 : 111.3;
                case "M16×2":  return isCarbon ? 103.2 : 98.8;
                case "M20×2":  return isCarbon ? 232.7 : 221.7;
                case "M20×2.5": return isCarbon ? 209.7 : 199.0;
                case "M24×2":  return isCarbon ? 401.1 : 387.7;
                case "M24×3":  return isCarbon ? 365.4 : 348.2;
                default: return 0;
            }
        }

        /// <summary>
        /// 附录F - 获取拉伸试验规定最低断裂强度 (F.4.2 c)
        /// </summary>
        /// <param name="studMaterialCategory">螺柱材料类别</param>
        public double GetRequiredFractureStrength(string studMaterialCategory)
        {
            // 碳钢螺柱: ≥240 MPa
            if (studMaterialCategory == "Fe-1") return 240;
            // 奥氏体不锈钢螺柱: ≥210 MPa
            if (studMaterialCategory == "Fe-8") return 210;
            // 其他材料: ≥螺柱材料规定最小抗拉强度的一半
            return 0; // 需要查表
        }

        /// <summary>
        /// 附录F - 验证扭转试验 (F.4.2 c) 1)
        /// 每个螺柱破坏前的扭矩不低于表F.1/F.2规定值
        /// </summary>
        public bool ValidateTorqueTest(double[] measuredTorques, double requiredTorque)
        {
            foreach (var t in measuredTorques)
            {
                if (t < requiredTorque) return false;
            }
            return true;
        }

        /// <summary>
        /// 附录F - 验证拉伸试验 (F.4.2 c) 2)
        /// 断裂强度不低于规定值
        /// </summary>
        public bool ValidateTensileTest(double measuredStrength, double requiredStrength)
        {
            return measuredStrength >= requiredStrength;
        }

        /// <summary>
        /// 附录F - 验证宏观检验 (F.4.3)
        /// 底板非Fe-1时，5个螺柱剖面都不得有裂纹
        /// 用10倍放大镜检验
        /// </summary>
        public bool ValidateStudMacroTest(int passCount, int totalTested)
        {
            return passCount >= totalTested; // 5个全部合格
        }

        /// <summary>
        /// 附录F - 母材类别组合评定规则 (F.2.2)
        /// 当底板母材类别号与螺柱材料类别号的组合改变后，要重新评定
        /// </summary>
        public bool ValidateStudMaterialCombination(
            string pqrBasePlateCategory, string pqrStudCategory,
            string targetBasePlateCategory, string targetStudCategory)
        {
            return pqrBasePlateCategory == targetBasePlateCategory &&
                   pqrStudCategory == targetStudCategory;
        }

        #endregion

        #region 附录F 辅助类型

        /// <summary>
        /// 螺柱焊接试件信息
        /// </summary>
        public class StudWeldCouponInfo
        {
            public int TotalStudCount { get; set; }
            public int BendTestCount { get; set; }
            public int TorqueOrTensileCount { get; set; }
            public int MacroCount { get; set; }
            public bool MacroRequired { get; set; }
        }

        #endregion
    }

    /// <summary>
    /// 评定厚度范围
    /// </summary>
    public class QualificationRange
    {
        public double BaseMetalMin { get; set; }
        public double BaseMetalMax { get; set; }
        public double WeldMetalMin { get; set; }
        public double WeldMetalMax { get; set; }

        /// <summary>隔离层评定最小厚度 δc（仅附录C 带堆焊隔离层的对接焊缝，C.7）；null 表示不适用</summary>
        public double? ButteringThicknessMin { get; set; }

        /// <summary>
        /// 把计算器内部的「无上限」写法归一化成**入库值**：0 / +∞ / double.MaxValue → null，其余原样。
        ///
        /// 计算器内部对「无上限」有两种写法：多数分支用 0（注释「0 = 无上限」），
        /// CalculateSurfacingThicknessRange 与 CalculateTtsTubeWallThicknessRange 用 double.MaxValue。
        /// 若原样落库，同一个语义会在库里存成 0 和 1.79E+308 两种值，SQL 直接查、导数据、
        /// 写新报表时都要各写一套兜底。落库统一用 NULL 表示「上限不限」，
        /// 「未评定」则靠对应的 min 为 NULL 区分（合格必有下限，见 PqrApplicabilityService 的判定）。
        /// </summary>
        public static double? NormalizeMax(double max)
        {
            return (double.IsInfinity(max) || max <= 0 || max >= double.MaxValue) ? (double?)null : max;
        }

        public override string ToString()
        {
            return $"母材: {BaseMetalMin:F1}~{BaseMetalMax:F1}mm, 焊缝: {WeldMetalMin:F1}~{WeldMetalMax:F1}mm";
        }
    }

    /// <summary>
    /// 弯曲试验参数
    /// </summary>
    public class BendTestParams
    {
        public double SampleThickness { get; set; }
        public double MandrelDiameter { get; set; }
        public double SupportRollerDistance { get; set; }
        public double BendAngle { get; set; }
    }

    /// <summary>
    /// 试样数量
    /// </summary>
    public class TestSampleCount
    {
        public int Tensile { get; set; }
        public int FaceBend { get; set; }
        public int BackBend { get; set; }
        public int SideBend { get; set; }
        public int ImpactWeld { get; set; }
        public int ImpactHAZ { get; set; }
    }

    /// <summary>
    /// 附录C - 带堆焊隔离层评定厚度范围
    /// </summary>
    public class ButteringQualificationRange
    {
        /// <summary>隔离层评定最小厚度 (mm)</summary>
        public double ButteringThicknessMin { get; set; }
        /// <summary>母材厚度下限 (mm)</summary>
        public double BaseMetalThicknessMin { get; set; }
        /// <summary>母材厚度上限 (mm)</summary>
        public double BaseMetalThicknessMax { get; set; }
        /// <summary>焊缝金属厚度下限 (mm)</summary>
        public double WeldMetalThicknessMin { get; set; }
        /// <summary>焊缝金属厚度上限 (mm)</summary>
        public double WeldMetalThicknessMax { get; set; }

        public override string ToString()
        {
            return $"隔离层≥{ButteringThicknessMin:F1}mm, 母材:{BaseMetalThicknessMin:F1}~{BaseMetalThicknessMax:F1}mm, 焊缝:{WeldMetalThicknessMin:F1}~{WeldMetalThicknessMax:F1}mm";
        }
    }

    /// <summary>
    /// 附录E - 换热管与管板外观检验结果
    /// </summary>
    public class TtsVisualInspectionResult
    {
        public bool IsQualified { get; set; }
        public System.Collections.Generic.List<string> Details { get; set; } = new System.Collections.Generic.List<string>();

        public string GetSummary()
        {
            if (IsQualified) return "合格";
            return "不合格: " + string.Join("; ", Details);
        }
    }
}
