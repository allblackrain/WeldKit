using WeldKit.Domain.Wpq.Rules;
using Xunit;

namespace WeldKit.Tests
{
    /// <summary>
    /// 附录C「带堆焊隔离层的对接」的厚度范围：δc 之外，母材/焊缝金属按正文算，
    /// **必须带齐评定条件**（冲击收紧、13mm 表9、表8、双相豁免）。
    ///
    /// <para>2026-11-30 前这条支路只传了 T/t/弯曲类型，其余全按默认值 —— 勾了冲击不收紧、
    /// 有厚焊道不收上限、表8 不生效，范围一律偏宽。用例把这几条钉住，防止再退化。</para>
    /// </summary>
    public class ButteringRangeTests
    {
        private static ButteringQualificationRange Calc(
            double t, double buttering = 3, double subsequent = 8,
            bool impact = false, bool over13 = false, int table8 = 0,
            string method = "SMAW", bool pwhtAbove = false, bool duplex = false)
            => new QualificationCalculator().CalculateButteringQualificationRange(
                buttering, t, subsequent,
                isVerticalBend: false,
                hasImpactTest: impact,
                pwhtAboveUpperTransformation: pwhtAbove,
                isDuplexSteel: duplex,
                weldingMethodName: method,
                hasAnyPassAbove13mm: over13,
                table8Case: table8);

        [Fact]
        public void ImpactTest_TightensLowerLimit()
        {
            // 表6 本身 T=20 → 下限 5；6.1.5.2 + SMAW + 冲击 → min(20,16) = 16
            Assert.Equal(5, Calc(20).BaseMetalThicknessMin, 3);
            Assert.Equal(16, Calc(20, impact: true).BaseMetalThicknessMin, 3);
        }

        [Fact]
        public void ImpactTest_PwhtAboveUpperTransformation_Exempts()
        {
            var r = Calc(20, impact: true, pwhtAbove: true);
            Assert.Equal(5, r.BaseMetalThicknessMin, 3);
        }

        [Fact]
        public void ImpactTest_DuplexSteel_Exempts()
        {
            var r = Calc(20, impact: true, duplex: true);
            Assert.Equal(5, r.BaseMetalThicknessMin, 3);
        }

        [Fact]
        public void PassOver13mm_Table9_CapsUpperAt11T()
        {
            // 表6 T=20 → 上限 40；表9 序号1 → 22（取较小值）
            Assert.Equal(40, Calc(20).BaseMetalThicknessMax, 3);
            Assert.Equal(22, Calc(20, over13: true).BaseMetalThicknessMax, 3);
        }

        [Fact]
        public void Table8_Case2_UnlimitsUpper()
        {
            // 部分焊透、T=40（≥38）→ 母材上限"不限"（0）。
            // T=40 在表6 的 38≤T≤150 档，本身上限是 200，不是 2T。
            Assert.Equal(200, Calc(40).BaseMetalThicknessMax, 3);
            Assert.Equal(0, Calc(40, table8: 2).BaseMetalThicknessMax, 3);
        }

        [Theory]
        [InlineData(3, 3)]   // δc<5：记录 δc 作为隔离层评定最小厚度
        [InlineData(5, 0)]   // δc≥5：不限（0）
        [InlineData(8, 0)]
        public void ButteringThickness_FollowsC7(double buttering, double expectedMin)
        {
            Assert.Equal(expectedMin, Calc(20, buttering: buttering).ButteringThicknessMin, 3);
        }

        [Fact]
        public void WeldMetalRange_UsesSubsequentThickness()
        {
            var r = Calc(20, subsequent: 6);
            Assert.Equal(0, r.WeldMetalThicknessMin, 3);
            Assert.Equal(12, r.WeldMetalThicknessMax, 3);   // 表6 上限 2t
        }
    }
}
