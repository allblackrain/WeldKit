using WeldKit.Domain.Wpq.Rules;
using Xunit;

namespace WeldKit.Tests
{
    /// <summary>
    /// 表6（横向弯曲）/ 表7（纵向弯曲）厚度覆盖的固定用例。
    ///
    /// <para>表7 的 T&lt;1.5 档曾照抄表6 写成 [T, T]（母材上限少一倍）、焊缝上限误写成 t，
    /// 而这两处错误都不会报错、只会在查询时少覆盖一批薄板焊件 —— 所以把三档的边界钉成用例。</para>
    /// </summary>
    public class ThicknessRangeTable6Table7Tests
    {
        private static QualificationRange Calc(double t, bool vertical, double weldMetal = 3)
            => new QualificationCalculator().CalculateButtWeldThicknessRange(
                t, weldMetalThickness: weldMetal, isVerticalBend: vertical);

        // ---- 表7：母材上限恒为 2T，焊缝金属一律 2t ----

        [Theory]
        [InlineData(1.0, 1.0, 2.0)]    // T<1.5：下限 = T，上限 2T（不是 T）
        [InlineData(1.4, 1.4, 2.8)]
        [InlineData(1.5, 1.5, 3.0)]    // 下限跳到 1.5
        [InlineData(10.0, 1.5, 20.0)]
        [InlineData(10.5, 5.0, 21.0)]  // T>10：下限跳到 5
        [InlineData(60.0, 5.0, 120.0)]
        public void Table7_BaseMetalRange(double t, double min, double max)
        {
            var r = Calc(t, vertical: true);
            Assert.Equal(min, r.BaseMetalMin, 3);
            Assert.Equal(max, r.BaseMetalMax, 3);
        }

        [Theory]
        [InlineData(1.0)]
        [InlineData(10.0)]
        [InlineData(60.0)]
        public void Table7_WeldMetalAlwaysDoubleT(double t)
        {
            var r = Calc(t, vertical: true, weldMetal: 3);
            Assert.Equal(0, r.WeldMetalMin, 3);
            Assert.Equal(6, r.WeldMetalMax, 3);   // 2t，T<1.5 档也不例外
        }

        // ---- 表6：T<1.5 是 [T, T]，焊缝上限取母材厚度 T ----

        [Fact]
        public void Table6_ThinCoupon_GivesSingleThickness()
        {
            var r = Calc(1.0, vertical: false, weldMetal: 0.8);
            Assert.Equal(1.0, r.BaseMetalMin, 3);
            Assert.Equal(1.0, r.BaseMetalMax, 3);
            Assert.Equal(1.0, r.WeldMetalMax, 3);   // 表6 的特例：上限是 T，不是 2t
        }

        [Fact]
        public void Table7_ThinCoupon_IsWiderThanTable6()
        {
            var transverse = Calc(1.0, vertical: false);
            var vertical = Calc(1.0, vertical: true);
            Assert.True(vertical.BaseMetalMax > transverse.BaseMetalMax);
        }
    }
}
