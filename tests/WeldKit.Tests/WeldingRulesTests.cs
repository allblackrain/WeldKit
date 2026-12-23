using System;
using System.Collections.Generic;
using System.Linq;
using WeldKit.Domain.Models;
using WeldKit.Domain.Rules;
using Xunit;

namespace WeldKit.Tests
{
    /// <summary>焊接模块规则抽测（阶段 3）。</summary>
    public class WeldingRulesTests
    {
        private static WeldDataModel MakeWeld(string no, string heatTreatment = null)
        {
            return new WeldDataModel
            {
                WeldNo = no,
                Part = "筒体",
                Diameter = 1000,
                PlateThickness1 = 14,
                HeatTreatment = heatTreatment
            };
        }

        // ---- 焊接方法判定 ----

        [Theory]
        [InlineData("A1", 1000, "筒体", "SAW")]     // A 类筒体 >900 → SAW
        [InlineData("B2", 800, "筒体", "SMAW")]     // B 类筒体 ≤900 → SMAW
        [InlineData("C1", 0, "", "SMAW")]           // C 类 → SMAW
        [InlineData("D3", 0, "", "SMAW")]           // D 类 → SMAW
        [InlineData("Ct1", 0, "", "GTAW")]          // 换热管-管板 → GTAW
        public void DetermineMethod_ByCategoryAndDiameter(string no, double dia, string pos, string expected)
        {
            var weld = MakeWeld(no);
            weld.Diameter = dia;
            weld.Part = pos;
            Assert.Equal(expected, WeldingLogicService.DetermineMethod(weld));
        }

        // ---- 焊工代号解析 ----

        [Theory]
        [InlineData("SMAW-FeII-1G(K)-12-Fef3J", "SMAW", false, "FeII", "1G", true)]
        [InlineData("GTAW-FeII-1G-12-FefS-02/11/12", "GTAW", false, "FeII", "1G", false)]
        [InlineData("SAW-1G(K)-07/09/19", "SAW", true, null, "1G", true)]
        [InlineData("GTAW-5FG(K)-05/07/09/19", "GTAW", true, null, "5FG", true)]
        [InlineData("SMAW(N6)-FeII-1G-Fef4J", "SMAW", false, "FeII", "1G", false)]
        public void WelderCodeMatcher_Parse_Segments(string raw, string method, bool mechanized,
            string matCat, string position, bool hasBacking)
        {
            var wc = WelderCodeMatcher.Parse(raw);
            Assert.NotNull(wc);
            Assert.Equal(method, wc.Method);
            Assert.Equal(mechanized, wc.IsMechanized);
            Assert.Equal(matCat, wc.MaterialCategory);
            Assert.Equal(position, wc.Position);
            Assert.Equal(hasBacking, wc.HasBacking);
        }

        [Fact]
        public void WelderCodeMatcher_Parse_NormalizesTII()
        {
            var wc = WelderCodeMatcher.Parse("GTAW-TII-1G-12-FefS");
            Assert.NotNull(wc);
            Assert.Equal("TiII", wc.MaterialCategory); // 库中录入错误自动修正
        }

        // ---- 焊材 ----

        [Theory]
        [InlineData("E4303", "Rode")]
        [InlineData("J507", "Rode")]
        [InlineData("H08A", "Wire")]
        [InlineData("ER50-6", "Wire")]
        public void WeldingMaterialCounter_GetMaterialType(string grade, string expected)
        {
            Assert.Equal(expected, WeldingMaterialCounter.GetMaterialType(grade));
        }

        [Fact]
        public void WeldingMaterialCounter_Consumption_ByUtilization()
        {
            // 金属 1kg：焊条利用率 0.5 → 2kg；焊丝 0.9 → 1.111kg
            Assert.Equal(2.0, WeldingMaterialCounter.ComputeConsumption("Rode", 1.0), 6);
            Assert.Equal(1.0 / 0.9, WeldingMaterialCounter.ComputeConsumption("Wire", 1.0), 6);
        }

        [Fact]
        public void WeldingMaterialCounter_MetalWeight_AWeld()
        {
            // A 类：thic=10（10-14 → tan35°），leng=1000
            double expected = 10 * 10 * Math.Tan(Math.PI * 35 / 180) * 1000 * 0.00787 / 1000;
            double actual = WeldingMaterialCounter.ComputeMetalWeight("A1", "SAW", "10", "", "1000");
            Assert.InRange(actual, expected - 1e-9, expected + 1e-9);
        }
    }
}
