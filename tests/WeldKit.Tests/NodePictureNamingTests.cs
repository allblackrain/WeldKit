using System.Collections.Generic;
using System.Linq;
using WeldKit.Domain.Models;
using WeldKit.Domain.Rules;
using Xunit;

namespace WeldKit.Tests
{
    /// <summary>
    /// 节点图命名 v2：族判定、钝边映射、坡口推荐、候选路径。
    /// 纯领域、不碰文件系统 —— 「哪张图存在」由界面/导出器自己试，这里只锁规则算得对不对。
    ///
    /// <para>用例按「一条规则一个用例」合并：族/钝边/推荐用 Theory 铺参数，
    /// 同一条规则的边界与反例写在同一个 Fact 里断言，减少用例数量而不减覆盖。</para>
    /// </summary>
    public class NodePictureNamingTests
    {
        /// <summary>与共享库 node_picture_type 播种一致的子集（只放用例用到的码）。</summary>
        private static readonly List<NodePictureType> Types = new List<NodePictureType>
        {
            T("AB", "IV", "内坡口 V 形", "t1,t2,r", "{t1}-{t2}-{r}"),
            T("AB", "OV", "外坡口 V 形", "t1,t2,r", "{t1}-{t2}-{r}"),
            T("AB", "X",  "X 形",       "t1,t2,r", "{t1}-{t2}-{r}"),
            T("AB", "IV-K", "内坡口 V 形 · 斜锥", "t1,t2,r", "{t1}-{t2}-{r}"),
            T("AB", "IV-CP", "内坡口 V 形（复合板）", "clad,t1,r", "{clad}-{t1}-{r}"),
            T("AB", "IV-K-CP", "内坡口 V 形 · 斜锥（复合板）", "clad,t1,r", "{clad}-{t1}-{r}"),
            T("Ct", "OF", "外填角（图 7-19 a）", "od,wt,lf", "{od}-{wt}-{lf}"),
            T("Ct", "GW", "坡口（图 7-19 b）", "od,wt,lg", "{od}-{wt}-{lg}"),
            T("Ct", "MG", "熔化管头坡口（图 7-19 c）", "od,wt,lg", "{od}-{wt}-{lg}"),
            T("Ct", "GF", "坡口+外填角组合（整体管板）", "od,wt,lg,lf", "{od}-{wt}-{lg}-{lf}"),
            T("Ct", "MF", "熔化管头平齐组合（整体管板）", "od,wt,lg,lf", "{od}-{wt}-{lg}-{lf}"),
            T("Ct", "GF-CP", "坡口+外填角组合（复合板管板）", "od,wt,lg,lf", "{od}-{wt}-{lg}-{lf}"),
            T("C", "L1a", "管板 图 L-1A", "t1,fh", "{t1}-{fh}"),
            T("C", "L1b", "管板 图 L-1B", "t1,fh", "{t1}-{fh}"),
            T("C", "L1a-CP", "管板 图 L-1A（复合板）", "clad,t1,fh", "{clad}-{t1}-{fh}"),
            T("C", "L1", "管板 图 L-1", "t1", "{t1}"),
            T("C", "GG", "拱盖", "t1", "{t1}"),
            T("C", "GG-CP", "拱盖（复合板）", "clad,t1", "{clad}-{t1}"),
            T("D", "ZX-I", "正心·内坡口", "t1,wt,fh", "{t1}-{wt}-{fh}"),
            T("D", "ZX-O", "正心·外坡口", "t1,wt,fh", "{t1}-{wt}-{fh}"),
            T("D", "PX-I", "偏心·内坡口", "t1,wt,fh", "{t1}-{wt}-{fh}"),
            T("D", "PX-O", "偏心·外坡口", "t1,wt,fh", "{t1}-{wt}-{fh}"),
            T("D", "ZX-I-R", "正心·内坡口·带补强圈", "t1,wt,fh,pad", "{t1}-{wt}-{fh}-{pad}"),
            T("D", "ZX-O-R", "正心·外坡口·带补强圈", "t1,wt,fh,pad", "{t1}-{wt}-{fh}-{pad}"),
            T("D", "PX-I-R", "偏心·内坡口·带补强圈", "t1,wt,fh,pad", "{t1}-{wt}-{fh}-{pad}"),
            T("D", "PX-O-R", "偏心·外坡口·带补强圈", "t1,wt,fh,pad", "{t1}-{wt}-{fh}-{pad}"),
            T("E", "JB", "筋板", "", ""),
            T("E", "DR", "吊耳", "", "")
        };

        private static NodePictureType T(string family, string code, string name, string order, string template)
        {
            return new NodePictureType
            {
                Family = family, Code = code, DisplayName = name,
                ParamOrder = order, NameTemplate = template
            };
        }

        private static WeldDataModel Weld(string no, double? t1 = 14, double? t2 = 16, string method = "SAW")
        {
            var w = new WeldDataModel
            {
                WeldNo = no,
                Part = "筒体",
                PlateThickness1 = t1,
                PlateThickness2 = t2,
                Diameter = 1000,
                Length = 2000,
                PipeThickness = 2
            };
            if (method != null)
            {
                w.WeldingDataList.Add(new WeldingDataModel { Method = method, Layer = "1", Pass = "1" });
            }
            return w;
        }

        // ---- 族 ----

        [Theory]
        [InlineData("A1", "AB")]
        [InlineData("B12", "AB")]
        [InlineData("C3", "C")]
        [InlineData("Ct5", "Ct")]
        [InlineData("ct5", "Ct")]      // 编号大小写不敏感
        [InlineData("D2", "D")]
        [InlineData("E1", "E")]
        [InlineData("X9", "")]         // 认不出的编号不成族
        [InlineData("", "")]
        public void GetFamily_判族(string weldNo, string expected)
        {
            Assert.Equal(expected, NodePictureNaming.GetFamily(Weld(weldNo)));
        }

        // ---- 钝边：方法定值、只 AB 族、定位焊不参与 ----

        [Theory]
        [InlineData("SMAW", "2")]
        [InlineData("SAW", "4")]
        [InlineData("saw", "4")]
        [InlineData("GTAW", "1")]
        [InlineData("FCAW", "")]       // 表外方法留空，靠 _any 兜底
        [InlineData("", "")]
        public void RootFaceOf_按焊接方法定钝边(string method, string expected)
        {
            Assert.Equal(expected, NodePictureNaming.RootFaceOf(method));
        }

        [Fact]
        public void GetRootFace_只有AB族有钝边_且定位焊不参与()
        {
            // C / Ct / D / E 的参数段没有钝边，界面也不该显示
            Assert.Equal("", NodePictureNaming.GetRootFace(Weld("Ct1")));
            Assert.Equal("", NodePictureNaming.GetRootFace(Weld("C3")));
            Assert.Equal("", NodePictureNaming.GetRootFace(Weld("E1")));

            // 复合板不单独成族：仍是 AB，靠 -CP 码区分
            var clad = Weld("A1");
            clad.IsCladPlate = true;
            Assert.Equal("AB", NodePictureNaming.GetFamily(clad));
            Assert.Equal("4", NodePictureNaming.GetRootFace(clad));

            // 定位焊不算正式焊道；乱序时按层号取最小
            var w = Weld("A1", 14, 16, null);
            w.WeldingDataList.Add(new WeldingDataModel { Method = "SMAW", Layer = "定位焊", Pass = "1" });
            w.WeldingDataList.Add(new WeldingDataModel { Method = "SAW", Layer = "3", Pass = "1" });
            w.WeldingDataList.Add(new WeldingDataModel { Method = "GTAW", Layer = "1", Pass = "1" });
            Assert.Equal("1", NodePictureNaming.GetRootFace(w));
        }

        // ---- 坡口推荐（工厂规则）----

        [Theory]
        [InlineData("筒体", 14, 1000, false, "OV")]     // 直径 ≤1000 外坡口
        [InlineData("筒体", 14, 1001, false, "IV")]     // 直径 >1000 内坡口
        [InlineData("接管", 14, 400, false, "IV")]      // DN ≥400 内坡口
        [InlineData("接管", 14, 399, false, "OV")]
        [InlineData("筒体", 38, 1000, false, "X")]      // 板厚 ≥38 用 X
        [InlineData("筒体", 37, 1000, false, "OV")]
        [InlineData("锥体", 14, 1600, false, "IV-K")]   // 锥体加 -K
        [InlineData("锥体", 40, 1600, false, "X-K")]
        [InlineData("筒体", 16, 2000, true, "IV-CP")]   // 复合板再加 -CP
        [InlineData("锥体", 16, 1600, true, "IV-K-CP")] // 后缀顺序固定：先 K 后 CP
        public void SuggestCode_按工厂规则推荐(string part, double t, double dia, bool clad, string expected)
        {
            var w = Weld("A1", t, t);
            w.Part = part;
            w.Diameter = dia;
            w.IsCladPlate = clad;
            if (clad) w.CladThickness = 3;

            Assert.Equal(expected, NodePictureNaming.SuggestCode(w));
        }

        [Fact]
        public void SuggestCode_只有AB族能推_其余四族必须人选()
        {
            // C / Ct / D 的区分维度（管板图号、图 7-19 焊缝形式、正心偏心与内外坡口）
            // 焊缝数据里没有字段；E 的附件同样人选（选部件「吊耳」与选码 DR 是同一个动作，不重复选）
            Assert.Equal("", NodePictureNaming.SuggestCode(Weld("Ct1")));
            Assert.Equal("", NodePictureNaming.SuggestCode(Weld("C3")));
            Assert.Equal("", NodePictureNaming.SuggestCode(Weld("D2")));

            var e = Weld("E1", 6, null);
            e.Part = "隔板";                       // 就算部件填了附件名，也不再据此推码
            Assert.Equal("", NodePictureNaming.SuggestCode(e));
        }

        [Fact]
        public void GetCandidates_板对接参数段与空段清理()
        {
            // SAW → 钝边 4，精确图在前、通用图在后，不再兼容老命名
            var saw = NodePictureNaming.GetCandidates(Weld("A1", 14, 16, "SAW"), "IV", Types);
            Assert.Equal(new[] { @"AB\IV\14-16-4.jpg", @"AB\IV\_any.jpg" }, saw);

            // 没录焊接方法：钝边段整段去掉
            Assert.Equal(@"AB\IV\14-16.jpg",
                NodePictureNaming.GetCandidates(Weld("A1", 14, 16, null), "IV", Types)[0]);

            // 只填一个板厚：不能出现 12--1
            var nozzle = Weld("A1", 12, null, "GTAW");
            nozzle.Part = "接管";
            nozzle.Diameter = 450;
            Assert.Equal(@"AB\IV\12-1.jpg", NodePictureNaming.GetCandidates(nozzle, "IV", Types)[0]);

            // 复合板参数改成「覆层-基层-钝边」
            var clad = Weld("A1", 16, 16, "SMAW");
            clad.IsCladPlate = true;
            clad.CladThickness = 3;
            Assert.Equal(@"AB\IV-CP\3-16-2.jpg", NodePictureNaming.GetCandidates(clad, "IV-CP", Types)[0]);
        }

        [Fact]
        public void GetCandidates_C类按图号分图_参数只由码决定()
        {
            // L1 及以上只按板厚；脚高填了也不进文件名
            var plate = Weld("C3", 22, null);
            plate.FootHeight = 6;
            Assert.Equal(@"C\L1\22.jpg", NodePictureNaming.GetCandidates(plate, "L1", Types)[0]);

            // L1a~L1c 按「板厚-脚高」
            Assert.Equal(@"C\L1b\22-6.jpg", NodePictureNaming.GetCandidates(plate, "L1b", Types)[0]);

            // 复合板：码带 -CP 才加覆层厚；选普通码就是普通图（界面不会把普通码列给复合板）
            var clad = Weld("C6", 22, null);
            clad.FootHeight = 6;
            clad.IsCladPlate = true;
            clad.CladThickness = 3;
            Assert.Equal(@"C\L1a-CP\3-22-6.jpg", NodePictureNaming.GetCandidates(clad, "L1a-CP", Types)[0]);
            Assert.Equal(@"C\L1a\22-6.jpg", NodePictureNaming.GetCandidates(clad, "L1a", Types)[0]);
            Assert.Equal(@"C\GG-CP\3-22.jpg", NodePictureNaming.GetCandidates(clad, "GG-CP", Types)[0]);
        }

        /// <summary>
        /// Ct 的图名一律要求带 lg/lf（图 7-19 的焊脚），而焊缝表没有这两个尺寸的字段
        /// —— 算不出来就不猜，只给 <c>_any</c>；要具体图只能人工「指定图」。
        ///
        /// <para>不给「只有管径-壁厚」的图顶替：同一规格、不同坡口尺寸的接头图不一样，顶替等于悄悄选错。</para>
        /// </summary>
        [Fact]
        public void GetCandidates_Ct五种形式都只给通用图()
        {
            var w = Weld("Ct1", 32, null);
            w.Diameter = 19;
            w.PipeThickness = 2;
            w.FootHeight = 6;

            foreach (var code in new[] { "OF", "GW", "MG", "GF", "MF" })
            {
                Assert.Equal(new[] { @"Ct\" + code + @"\_any.jpg" },
                    NodePictureNaming.GetCandidates(w, code, Types));
            }

            // -CP 只换图，参数段不变
            w.IsCladPlate = true;
            w.CladThickness = 3;
            Assert.Equal(new[] { @"Ct\GF-CP\_any.jpg" },
                NodePictureNaming.GetCandidates(w, "GF-CP", Types));

            // 要具体图就人工指定，程序按人工值取用
            w.NodePicture = @"Ct\GF\19-2-6-5.jpg";
            Assert.Equal(new[] { @"Ct\GF\19-2-6-5.jpg" },
                NodePictureNaming.GetCandidates(w, "GF", Types));
        }

        [Fact]
        public void GetCandidates_插入式接管按参数_附件只有通用图()
        {
            var insert = Weld("D2", 22, 28);
            insert.PipeThickness = 8;
            insert.FootHeight = 6;
            // 正心/偏心只体现在码上（ZX/PX），内/外坡口也只体现在码上；参数段仍是「板厚-管壁厚-脚高」
            Assert.Equal(@"D\ZX-I\22-8-6.jpg", NodePictureNaming.GetCandidates(insert, "ZX-I", Types)[0]);
            Assert.Equal(@"D\PX-O\22-8-6.jpg", NodePictureNaming.GetCandidates(insert, "PX-O", Types)[0]);

            // 附件不登记参数：一码一张通用图，板厚/孔径填不填都一样
            var rib = Weld("E5", 6, null);
            rib.Part = "筋板";
            Assert.Equal(new[] { @"E\JB\_any.jpg" }, NodePictureNaming.GetCandidates(rib, "JB", Types));

            var lug = Weld("E6", 10, null);
            lug.Part = "吊耳";
            lug.Diameter = 20;
            Assert.Equal(new[] { @"E\DR\_any.jpg" }, NodePictureNaming.GetCandidates(lug, "DR", Types));
        }

        /// <summary>
        /// 带补强圈的插入式接管（<c>-R</c>）参数里要补强圈厚度，而焊缝表没有这个字段，
        /// 所以**不产精确图**：文件名少一段就会命中别人的图，宁可只给 <c>_any</c>。
        /// 要具体图就在焊缝上「指定图」，文件名自带补强圈厚（如 <c>22-8-6-8.jpg</c>）。
        /// </summary>
        [Fact]
        public void GetCandidates_插入式接管带补强圈只给通用图_可人工指定()
        {
            var w = Weld("D3", 22, 28);
            w.PipeThickness = 8;
            w.FootHeight = 6;

            foreach (var code in new[] { "ZX-I-R", "ZX-O-R", "PX-I-R", "PX-O-R" })
            {
                Assert.Equal(new[] { @"D\" + code + @"\_any.jpg" },
                    NodePictureNaming.GetCandidates(w, code, Types));
            }

            w.NodePicture = @"D\ZX-I-R\22-8-6-8.jpg";
            Assert.Equal(new[] { @"D\ZX-I-R\22-8-6-8.jpg" },
                NodePictureNaming.GetCandidates(w, "ZX-I-R", Types));
        }

        [Fact]
        public void GetCandidates_人工指定图优先且唯一()
        {
            var w = Weld("A1");
            w.NodePicture = @"特别图\A1专用.png";

            var list = NodePictureNaming.GetCandidates(w, "IV", Types);
            Assert.Single(list);
            Assert.Equal(@"特别图\A1专用.png", list[0]);
        }

        [Fact]
        public void GetCandidates_给不出路径的三种情况都返回空()
        {
            // 改过编号没清型式码：Ct 的码落到板对接焊缝上，不能拼出假路径
            Assert.Empty(NodePictureNaming.GetCandidates(Weld("A1"), "GF", Types));
            // 没码、该族又推不出
            Assert.Empty(NodePictureNaming.GetCandidates(Weld("Ct1"), "", Types));
            // 空焊缝
            Assert.Empty(NodePictureNaming.GetCandidates(null, "IV", Types));
        }

        // ---- 生效码：填了用填的，没填用推荐 ----

        [Fact]
        public void ResolveCode_人填优先_否则用推荐_推荐码不在码表里视为没有()
        {
            // 筒体 1000 → 推荐 OV
            Assert.Equal("OV", NodePictureNaming.ResolveCode(Weld("A1", 14, 14), Types));

            var manual = Weld("A1", 14, 14);
            manual.NodePictureCode = "IV";
            Assert.Equal("IV", NodePictureNaming.ResolveCode(manual, Types));

            // 推荐 X，但码表里删掉 X 后等于没推荐
            var noX = Types.Where(t => t.Code != "X").ToList();
            Assert.Equal("", NodePictureNaming.ResolveCode(Weld("A1", 40, 40), noX));
        }
    }
}
