using System.Collections.Generic;
using System.Linq;
using WeldKit.Domain.Models;
using WeldKit.Domain.Rules;
using Xunit;

namespace WeldKit.Tests
{
    /// <summary>
    /// 焊缝数据收集（2026-12-14 用户口径）：
    /// A 类取受压卡主要受压件（筒节/短节/接管），B/C/D 取接管卡，E 取 BOM 附件（编号范围表达数量），
    /// Ct 取换热管根数 × 管板数。样本照 261396 实测数据。
    /// </summary>
    public sealed class WeldCollectionTests
    {
        // ============================ 样本 ============================

        private static List<BomItem> Bom() => new List<BomItem>
        {
            new BomItem { PartNum = "△1-1", Name = "左管箱法兰", Material = "16MnIII", Spec = "FM-1700", Quantity = 1, PartNo = "1-1" },
            new BomItem { PartNum = "△1-2", Name = "短节", Material = "Q345R", Spec = "5391(弧)×860×16", Quantity = 1, PartNo = "1-2" },
            new BomItem { PartNum = "1-3", Name = "吊耳5", Material = "Q345R", Spec = "δ=24", Quantity = 2, PartNo = "1-3" },
            new BomItem { PartNum = "1-5", Name = "隔板", Material = "Q345R", Spec = "B=1698 L=1580 δ=24", Quantity = 1, PartNo = "1-5" },
            new BomItem { PartNum = "△N1-1", Name = "厚壁管", Material = "16MnIII", Spec = "φ485/φ433 L=276", Quantity = 1, PartNo = "1-6" },
            new BomItem { PartNum = "△N1-2", Name = "法兰", Material = "16MnIII", Spec = "WN450-300 RF B=433", Quantity = 1, PartNo = "1-7" },
            new BomItem { PartNum = "△3-1", Name = "筒节I", Material = "09MnNiDR正火", Spec = "5410(弧)×2490×20", Quantity = 1, PartNo = "3-1" },
            new BomItem { PartNum = "8-1", Name = "鞍座垫板", Material = "Q345R", Spec = "2270×450×10", Quantity = 1, PartNo = "8-1" },
            new BomItem { PartNum = "△2-7", Name = "高效冷凝管", Material = "09MnD正火", Spec = "φ19 L=9000", Quantity = 3500, PartNo = "2-7" }
        };

        private static List<PressureCardRow> Pressure() => new List<PressureCardRow>
        {
            new PressureCardRow { Kind = "Pressure", PartOrder = 1, PartNo = "△1-2", Name = "短节", Material = "Q345R", Spec = "5391(弧)×860×16", WeldNo = "", Quantity = 1 },
            new PressureCardRow { Kind = "Pressure", PartOrder = 2, PartNo = "△2-1", Name = "左管板", Material = "09MnNiDIII", Spec = "φ1950×102", WeldNo = "", Quantity = 1 },
            new PressureCardRow { Kind = "Pressure", PartOrder = 2, PartNo = "△2-1", Name = "左管板", Material = "09MnNiDIII", Spec = "φ1950×102", WeldNo = "", Quantity = 1, StepNo = 2 },
            new PressureCardRow { Kind = "Pressure", PartOrder = 3, PartNo = "△2-6", Name = "右管板", Material = "09MnNiDIII", Spec = "φ1950×102", WeldNo = "", Quantity = 1 },
            new PressureCardRow { Kind = "Pressure", PartOrder = 4, PartNo = "△3-1", Name = "筒节I", Material = "09MnNiDR正火", Spec = "DN1702×20 L=2490", WeldNo = "", Quantity = 1 },
            new PressureCardRow { Kind = "Pressure", PartOrder = 5, PartNo = "△N9-1", Name = "接管", Material = "Q345R", Spec = "φ159×6", WeldNo = "", Quantity = 1 },
            // 外购行不参与 A 类
            new PressureCardRow { Kind = "Purchased", PartOrder = 1, PartNo = "△1-4", Name = "椭圆封头", Material = "Q345R", Spec = "EHA 1700×16", Quantity = 1 }
        };

        private static Dictionary<string, List<NozzleCardRow>> NozzleCards() => new Dictionary<string, List<NozzleCardRow>>
        {
            [NozzleCardKinds.FlangeManual] = new List<NozzleCardRow>
            {
                new NozzleCardRow { Nozzle = "N1", WeldNo = "B1", StepName = "组对", StepText = "…" },
                new NozzleCardRow { Nozzle = "N1", WeldNo = "B1", StepName = "焊接", StepText = "…" },   // 同一焊缝多道工序
                new NozzleCardRow { Nozzle = "N7", WeldNo = "C1", StepName = "组对", StepText = "…" }
            },
            [NozzleCardKinds.Shell] = new List<NozzleCardRow>
            {
                new NozzleCardRow { Nozzle = "N1", WeldNo = "D1", StepName = "组对", StepText = "…" }
            },
            [NozzleCardKinds.FlangeAuto] = new List<NozzleCardRow>(),
            [NozzleCardKinds.Channel] = new List<NozzleCardRow>()
        };

        private static WeldCollectionRules.Outcome Collect()
        {
            return WeldCollectionRules.Collect(Bom(), Pressure(), NozzleCards());
        }

        private static WeldDataModel ByNo(WeldCollectionRules.Outcome outcome, string weldNo)
        {
            return outcome.Welds.FirstOrDefault(w => w.WeldNo == weldNo);
        }

        // ============================ A 类 ============================

        [Fact]
        public void A_来自受压卡筒节短节接管_一件一条()
        {
            var outcome = Collect();
            var a = outcome.Welds.Where(w => w.WeldNo.StartsWith("A") && !w.WeldNo.StartsWith("Ct")).ToList();

            Assert.Equal(3, a.Count);   // 短节 / 筒节I / 接管；管板与封头不算
            Assert.Equal(new[] { "A1", "A2", "A3" }, a.Select(w => w.WeldNo).ToArray());

            // 短节：弧长 5391 → φ1716，长 860，厚 16
            Assert.Equal("筒体", a[0].Part);
            Assert.Equal("Q345R", a[0].Material1);
            Assert.Equal(1716, a[0].Diameter);
            Assert.Equal(860, a[0].Length);
            Assert.Equal(16, a[0].PlateThickness1);

            // 筒节：DN1702×20 L=2490（厚度不能取成 L=2490）
            Assert.Equal(1702, a[1].Diameter);
            Assert.Equal(20, a[1].PlateThickness1);
            Assert.Equal(2490, a[1].Length);

            // 接管：管材按管壁厚填，不占板厚
            Assert.Equal("接管", a[2].Part);
            Assert.Equal(159, a[2].Diameter);
            Assert.Equal(6, a[2].PipeThickness);
            Assert.Null(a[2].PlateThickness1);
        }

        [Fact]
        public void A_表头填了焊缝编号就用_空的才自动编()
        {
            var pressure = Pressure();
            pressure.First(r => r.Name == "筒节I").WeldNo = "A7";   // 筒节I 手填 A7
            var outcome = WeldCollectionRules.Collect(Bom(), pressure, NozzleCards());
            var a = outcome.Welds.Where(w => w.WeldNo.StartsWith("A")).Select(w => w.WeldNo).ToList();

            Assert.Contains("A7", a);
            // 自动编号避开已用的 A7：短节 A1、接管 A2
            Assert.DoesNotContain("A4", a);
            Assert.Equal(2, a.Count(x => x == "A1" || x == "A2"));
        }

        // ============================ B / C / D 类 ============================

        [Fact]
        public void BCD_来自接管卡_编号原样_规格回查BOM()
        {
            var outcome = Collect();

            var b1 = ByNo(outcome, "B1");
            Assert.NotNull(b1);
            Assert.Equal("接管", b1.Part);
            Assert.Equal("16MnIII", b1.Material1);        // 接管/厚壁管材质
            Assert.Equal("", b1.Material2);               // 法兰同材质不留重复
            Assert.Equal(450, b1.Diameter);               // WN450
            Assert.Equal(26, b1.PipeThickness);           // φ485/φ433

            // 焊接卡上多道工序合并成一条焊缝
            Assert.Single(outcome.Welds, w => w.WeldNo == "B1");

            var d1 = ByNo(outcome, "D1");
            Assert.NotNull(d1);
            Assert.Equal(450, d1.Diameter);

            // 管口 N7 在 BOM 里找不到 → 编号照出，材质留空并提示
            var c1 = ByNo(outcome, "C1");
            Assert.NotNull(c1);
            Assert.Equal("", c1.Material1);
            Assert.Contains(outcome.Notes, n => n.Contains("C1") && n.Contains("N7"));
        }

        // ============================ C 类：设备法兰 ============================

        [Fact]
        public void C_设备法兰与同主号短节_从C101起()
        {
            var outcome = Collect();
            var c101 = ByNo(outcome, "C101");

            Assert.NotNull(c101);
            Assert.Equal("筒体", c101.Part);
            Assert.Equal("Q345R", c101.Material1);        // 短节侧
            Assert.Equal("16MnIII", c101.Material2);      // 管箱法兰侧
            Assert.Equal(1716, c101.Diameter);
            Assert.Equal(16, c101.PlateThickness1);
        }

        // ============================ E 类 ============================

        [Fact]
        public void E_附件按类归一条_数量用编号范围()
        {
            var outcome = Collect();
            var e = outcome.Welds.Where(w => w.WeldNo.StartsWith("E")).ToList();

            Assert.Equal(3, e.Count);                     // 隔板 / 吊耳 / 鞍座垫板
            Assert.Equal("E1", e[0].WeldNo);              // 隔板 1 件
            Assert.Equal("隔板", e[0].Part);
            Assert.Equal("E2-E3", e[1].WeldNo);           // 吊耳 2 件
            Assert.Equal("吊耳", e[1].Part);
            Assert.Equal("E4", e[2].WeldNo);              // 鞍座垫板 1 件
            Assert.Equal(24, e[0].PlateThickness1);       // δ=24
            Assert.Equal(10, e[2].PlateThickness1);       // 2270×450×10
        }

        // ============================ Ct 类 ============================

        [Fact]
        public void Ct_管头数等于换热管数乘管板数()
        {
            var outcome = Collect();
            var ct = ByNo(outcome, "Ct1");

            Assert.NotNull(ct);
            Assert.Equal("管板", ct.Part);
            Assert.Equal(7000, ct.TubeCount);             // 3500 根 × 2 块管板
            Assert.Equal("09MnD正火", ct.Material1);
            Assert.Null(ct.PipeThickness);                // φ19 L=9000 没有壁厚信息，不许把 9000 当壁厚
        }

        // ============================ 规格解析 ============================

        [Theory]
        [InlineData("DN1702×20 L=2490", 20.0)]
        [InlineData("5391(弧)×860×16", 16.0)]
        [InlineData("φ485/φ433 L=276", 26.0)]
        [InlineData("δ=24", 24.0)]
        [InlineData("B=1698 L=1580 δ=24", 24.0)]
        [InlineData("2270×450×10", 10.0)]
        [InlineData("φ19 L=9000", null)]
        [InlineData("/", null)]
        public void 厚度解析(string spec, double? expected)
        {
            Assert.Equal(expected, WeldCollectionRules.ParseThickness(spec));
        }

        [Theory]
        [InlineData("DN1702×20", 1702.0)]
        [InlineData("φ1950×102", 1950.0)]
        [InlineData("5391(弧)×860×16", 1716.0)]
        [InlineData("WN450-300 RF B=433", 450.0)]
        [InlineData("/", null)]
        public void 直径解析(string spec, double? expected)
        {
            Assert.Equal(expected, WeldCollectionRules.ParseDiameter(spec));
        }
    }
}
