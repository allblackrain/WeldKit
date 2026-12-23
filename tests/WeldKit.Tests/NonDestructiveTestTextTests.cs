using WeldKit.Domain.Rules;
using Xunit;

namespace WeldKit.Tests
{
    /// <summary>
    /// 无损检测「比例 + 等级」的拆分/拼接（2026-11-30 界面拆成两格、库里仍存一个串）。
    /// 边界值来自旧下拉的 5 个固定组合 + 只填一半的情况。
    /// </summary>
    public class NonDestructiveTestTextTests
    {
        [Theory]
        [InlineData("100% II级", "100%", "II级")]
        [InlineData("20% III级", "20%", "III级")]
        [InlineData("100% I级", "100%", "I级")]
        [InlineData("100%", "100%", "")]        // 只填比例
        [InlineData("II级", "", "II级")]        // 只填等级
        [InlineData("", "", "")]
        [InlineData("无", "", "")]
        [InlineData("无 无", "", "")]
        public void Split_SeparatesRatioAndLevel(string raw, string expectRatio, string expectLevel)
        {
            string ratio, level;
            NonDestructiveTestText.Split(raw, out ratio, out level);
            Assert.Equal(expectRatio, ratio);
            Assert.Equal(expectLevel, level);
        }

        [Theory]
        [InlineData("100%", "II级", "100% II级")]
        [InlineData("", "II级", "II级")]
        [InlineData("100%", "", "100%")]
        [InlineData("", "", "")]
        [InlineData("无", "无", "")]            // 两格都选「无」= 没有这项检测
        [InlineData("100%", "无", "100%")]      // 只选比例
        public void Compose_JoinsWithSingleSpace(string ratio, string level, string expect)
        {
            Assert.Equal(expect, NonDestructiveTestText.Compose(ratio, level));
        }

        [Theory]
        [InlineData("100% II级")]
        [InlineData("20% III级")]
        [InlineData("100%")]
        [InlineData("II级")]
        [InlineData("")]
        public void SplitThenCompose_RoundTrips(string raw)
        {
            string ratio, level;
            NonDestructiveTestText.Split(raw, out ratio, out level);
            Assert.Equal(raw, NonDestructiveTestText.Compose(ratio, level));
        }
    }
}
