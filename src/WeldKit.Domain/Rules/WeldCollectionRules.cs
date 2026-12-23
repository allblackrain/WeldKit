using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using WeldKit.Domain.Models;

namespace WeldKit.Domain.Rules
{
    /// <summary>
    /// 从受压元件过程卡 / 接管过程卡 / BOM 收集焊缝数据（焊接数据页「从工艺卡收集」，2026-12-14）。
    ///
    /// <para><b>取数口径</b>（用户逐条定）：</para>
    /// <list type="bullet">
    /// <item><term>A 类</term><description>受压卡主要受压件里名称含筒节/短节/接管，一件一条纵缝；
    ///       表头「焊缝编号」填了就用填的，空的按件序编 A1…An。</description></item>
    /// <item><term>B 类</term><description>接管卡「法兰与接管」焊缝（WN 法兰）：编号沿用卡上的 B1…，
    ///       那是图纸编号，收集时**不重编**。</description></item>
    /// <item><term>C 类</term><description>两路并存、分开编号：① 接管卡里非 WN 法兰的 C1…原样搬；
    ///       ② 设备法兰（名称含「管箱法兰」）与同主号短节各成一条，从 <c>C101</c> 起排，
    ///       避开接管卡 C1…C99，两条来源不会撞号。</description></item>
    /// <item><term>D 类</term><description>接管卡 D1…（接管与筒体/管箱），编号原样。</description></item>
    /// <item><term>E 类</term><description>BOM 附件按类归一条，**数量用编号范围表达**（4 件吊耳 = E1-E4），
    ///       焊缝表不新增数量列。</description></item>
    /// <item><term>Ct 类</term><description>换热管根数 × 管板数 记进「管头数」，一条 Ct1。</description></item>
    /// </list>
    /// <para>纯函数：材质/规格/数量全部来自入参，缺数据就留空并在 <see cref="Outcome.Notes"/> 里说，不猜。</para>
    /// </summary>
    public static class WeldCollectionRules
    {
        /// <summary>收集结果：焊缝行 + 给人看的提示（缺哪张卡、哪件没材质等）。</summary>
        public sealed class Outcome
        {
            public List<WeldDataModel> Welds { get; } = new List<WeldDataModel>();
            public List<string> Notes { get; } = new List<string>();

            public void Note(string text)
            {
                if (!string.IsNullOrWhiteSpace(text) && !Notes.Contains(text)) Notes.Add(text);
            }
        }

        private static readonly Regex DnPattern = new Regex(@"DN\s*(\d+(?:\.\d+)?)", RegexOptions.Compiled | RegexOptions.IgnoreCase);
        private static readonly Regex PhiPattern = new Regex(@"[φΦ]\s*(\d+(?:\.\d+)?)", RegexOptions.Compiled);
        private static readonly Regex WnPattern = new Regex(@"\bWN\s*(\d+(?:\.\d+)?)", RegexOptions.Compiled | RegexOptions.IgnoreCase);
        private static readonly Regex ArcPattern = new Regex(@"(\d+(?:\.\d+)?)\s*[(（]弧[)）]", RegexOptions.Compiled);
        private static readonly Regex LengthPattern = new Regex(@"L\s*=\s*(\d+(?:\.\d+)?)", RegexOptions.Compiled | RegexOptions.IgnoreCase);
        private static readonly Regex DeltaPattern = new Regex(@"[δΔ]\s*=?\s*(\d+(?:\.\d+)?)", RegexOptions.Compiled);
        private static readonly Regex WallPairPattern = new Regex(
            @"[φΦ]\s*(\d+(?:\.\d+)?)\s*/\s*[φΦ]?\s*(\d+(?:\.\d+)?)", RegexOptions.Compiled);
        private static readonly Regex FirstNumber = new Regex(@"(\d+(?:\.\d+)?)", RegexOptions.Compiled);

        /// <summary>E 类按这个顺序找，命中即归一类（名称包含即算）。</summary>
        private static readonly string[][] AttachmentGroups =
        {
            new[] { "隔板" },
            new[] { "吊耳" },
            new[] { "耳座" },
            new[] { "鞍座垫板" }
        };

        private static readonly string[] HeatTransferTubeKeys = { "换热管", "高效冷凝管", "高通量", "波纹管" };

        /// <summary>收集入口。</summary>
        public static Outcome Collect(IEnumerable<BomItem> bomRows,
            IEnumerable<PressureCardRow> pressureRows,
            IReadOnlyDictionary<string, List<NozzleCardRow>> nozzleCards)
        {
            var outcome = new Outcome();
            var bom = (bomRows ?? Enumerable.Empty<BomItem>()).Where(b => b != null).ToList();
            var parts = MainPressureParts(pressureRows);

            CollectClassA(parts, outcome);
            CollectNozzleWelds(nozzleCards, bom, outcome);
            CollectDeviceFlangeC(parts, bom, outcome);
            CollectAttachmentsE(bom, outcome);
            CollectTubeToTubesheet(parts, bom, outcome);
            return outcome;
        }

        // ============================ A 类 ============================

        /// <summary>
        /// 受压卡一行一道工序，同一零件在库里是重复行：按 part_order 去重，
        /// 只留每件的首行（名称/材质/规格/焊缝编号都在行上，重复行内容一致）。
        /// </summary>
        private static List<PressureCardRow> MainPressureParts(IEnumerable<PressureCardRow> rows)
        {
            return (rows ?? Enumerable.Empty<PressureCardRow>())
                .Where(r => r != null && string.Equals((r.Kind ?? "").Trim(), "Pressure", StringComparison.Ordinal))
                .GroupBy(r => r.PartOrder)
                .Select(g => g.First())
                .OrderBy(r => r.PartOrder)
                .ToList();
        }

        private static void CollectClassA(List<PressureCardRow> parts, Outcome outcome)
        {
            var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var p in parts)
            {
                string no = (p.WeldNo ?? "").Trim();
                if (no.Length > 0) used.Add(no);
            }

            int auto = 1;
            foreach (var p in parts)
            {
                string name = (p.Name ?? "").Trim();
                bool isTube = name.IndexOf("接管", StringComparison.Ordinal) >= 0;
                bool isPlatePart = name.IndexOf("筒节", StringComparison.Ordinal) >= 0
                    || name.IndexOf("短节", StringComparison.Ordinal) >= 0;
                if (!isTube && !isPlatePart) continue;

                string weldNo = (p.WeldNo ?? "").Trim();
                if (weldNo.Length == 0)
                {
                    while (used.Contains("A" + auto.ToString(CultureInfo.InvariantCulture))) auto++;
                    weldNo = "A" + auto.ToString(CultureInfo.InvariantCulture);
                    used.Add(weldNo);
                }

                var weld = new WeldDataModel
                {
                    WeldNo = weldNo,
                    Part = isTube ? "接管" : "筒体",
                    Material1 = p.Material,
                    Diameter = ParseDiameter(p.Spec),
                    Length = ParseLength(p.Spec),
                    PlateThickness1 = isTube ? null : ParseThickness(p.Spec),
                    PipeThickness = isTube ? ParseThickness(p.Spec) : null
                };
                if (string.IsNullOrWhiteSpace(weld.Material1)) outcome.Note("A 类 " + weldNo + "（" + name + "）没有材质，需人工补");
                outcome.Welds.Add(weld);
            }
        }

        // ============================ B / C（接管卡）/ D 类 ============================

        private static void CollectNozzleWelds(IReadOnlyDictionary<string, List<NozzleCardRow>> nozzleCards,
            List<BomItem> bom, Outcome outcome)
        {
            if (nozzleCards == null) return;

            foreach (string card in NozzleCardKinds.All)
            {
                List<NozzleCardRow> rows;
                if (!nozzleCards.TryGetValue(card, out rows) || rows == null) continue;

                var welds = rows.GroupBy(r => (r.WeldNo ?? "").Trim() + "\u0001" + (r.Nozzle ?? "").Trim())
                    .Select(g => g.First())
                    .ToList();

                foreach (var row in welds)
                {
                    string weldNo = (row.WeldNo ?? "").Trim();
                    if (weldNo.Length == 0) continue;
                    char cat = char.ToUpperInvariant(weldNo[0]);
                    if (cat != 'B' && cat != 'C' && cat != 'D') continue;

                    string nozzle = (row.Nozzle ?? "").Trim();
                    BomItem flange = null, tube = null;
                    FindNozzleParts(bom, nozzle, out flange, out tube);

                    var weld = new WeldDataModel
                    {
                        WeldNo = weldNo,
                        Part = "接管",
                        Material1 = tube != null ? tube.Material : (flange != null ? flange.Material : ""),
                        Material2 = flange != null ? flange.Material : "",
                        Diameter = NozzleCardRules.ParseDn(flange == null ? "" : flange.Spec,
                            tube == null ? "" : tube.Spec),
                        PipeThickness = tube == null ? null : ParseThickness(tube.Spec)
                    };
                    if (weld.Material2 == weld.Material1) weld.Material2 = "";
                    if (tube == null && flange == null)
                    {
                        outcome.Note("接管卡 " + weldNo + "（管口 " + nozzle + "）在 BOM 里找不到法兰/接管，材质与规格留空");
                    }
                    else if (weld.Diameter == null)
                    {
                        outcome.Note("接管卡 " + weldNo + "（管口 " + nozzle + "）规格里解析不出 DN，直径留空");
                    }
                    outcome.Welds.Add(weld);
                }
            }
        }

        /// <summary>按管口名反查 BOM：法兰行（名称含法兰）与接管/厚壁管行。</summary>
        private static void FindNozzleParts(List<BomItem> bom, string nozzle, out BomItem flange, out BomItem tube)
        {
            flange = null;
            tube = null;
            if (string.IsNullOrWhiteSpace(nozzle)) return;
            foreach (var b in bom)
            {
                if (!NozzleCardRules.ParseNozzleNames(b.PartNum).Contains(nozzle, StringComparer.Ordinal)) continue;
                string name = b.Name ?? "";
                if (name.IndexOf("法兰盖", StringComparison.Ordinal) >= 0) continue;
                if (name.IndexOf("法兰", StringComparison.Ordinal) >= 0)
                {
                    if (flange == null) flange = b;
                }
                else if (tube == null)
                {
                    tube = b;
                }
            }
        }

        // ============================ C 类：设备法兰与短节 ============================

        /// <summary>
        /// 设备法兰（管箱法兰 FM/LWN…）与**同主号**的受压件短节/筒节焊成一条 C 焊缝。
        /// 编号从 C101 起 —— 接管卡的 C1…C99 是图纸编号不能动，这里分段排开，两组不撞号。
        /// </summary>
        private static void CollectDeviceFlangeC(List<PressureCardRow> parts, List<BomItem> bom, Outcome outcome)
        {
            int index = 0;
            foreach (var flange in bom)
            {
                string name = flange.Name ?? "";
                if (name.IndexOf("管箱法兰", StringComparison.Ordinal) < 0) continue;

                string main = MainPartOf(flange.PartNo);
                var tubePart = parts.FirstOrDefault(p => MainPartOf(p.PartNo) == main
                    && ((p.Name ?? "").IndexOf("短节", StringComparison.Ordinal) >= 0
                        || (p.Name ?? "").IndexOf("筒节", StringComparison.Ordinal) >= 0));

                var weld = new WeldDataModel
                {
                    WeldNo = "C" + (101 + index).ToString(CultureInfo.InvariantCulture),
                    Part = "筒体",
                    Material1 = tubePart != null ? tubePart.Material : "",
                    Material2 = flange.Material,
                    Diameter = tubePart != null ? ParseDiameter(tubePart.Spec) : null,
                    PlateThickness1 = tubePart != null ? ParseThickness(tubePart.Spec) : ParseThickness(flange.Spec)
                };
                if (weld.Material1 == weld.Material2) weld.Material2 = "";
                if (tubePart == null)
                {
                    outcome.Note("设备法兰 " + name + "（" + flange.PartNum + "）找不到同主号短节，C"
                        + (101 + index).ToString(CultureInfo.InvariantCulture) + " 按法兰单侧数据出，直径/板厚留空");
                }
                outcome.Welds.Add(weld);
                index++;
            }
        }

        /// <summary>
        /// 件号主号：受压制件号写成 △1-2、外购/接管写 ○N1-1，BOM 的 numeric_part_no 不带这些标记，
        /// 比对前先统一去掉 △ / ○ 与空格，否则「△1」永远配不上「1」。
        /// </summary>
        private static string MainPartOf(string partNo)
        {
            string s = (partNo ?? "").Trim().TrimStart('△', '○').Trim();
            if (s.Length == 0) return "";
            int dash = s.IndexOf('-');
            return dash > 0 ? s.Substring(0, dash).Trim() : s;
        }

        // ============================ E 类：附件 ============================

        /// <summary>
        /// 附件焊缝：按「隔板 / 吊耳 / 耳座 / 鞍座垫板」归类，一类一条，
        /// 数量体现在编号范围上（4 件 → E1-E4；1 件 → E1）。
        /// </summary>
        private static void CollectAttachmentsE(List<BomItem> bom, Outcome outcome)
        {
            int next = 1;
            foreach (var keys in AttachmentGroups)
            {
                var hits = bom.Where(b => keys.Any(k => (b.Name ?? "").IndexOf(k, StringComparison.Ordinal) >= 0)).ToList();
                if (hits.Count == 0) continue;

                int count = hits.Sum(h => (int)Math.Round(h.Quantity <= 0 ? 1 : h.Quantity));
                if (count <= 0) continue;

                int first = next, last = next + count - 1;
                string weldNo = count == 1
                    ? "E" + first.ToString(CultureInfo.InvariantCulture)
                    : "E" + first.ToString(CultureInfo.InvariantCulture) + "-E" + last.ToString(CultureInfo.InvariantCulture);

                outcome.Welds.Add(new WeldDataModel
                {
                    WeldNo = weldNo,
                    Part = keys[0],
                    Material1 = hits[0].Material,
                    PlateThickness1 = ParseThickness(hits[0].Spec)
                });
                next = last + 1;
            }
        }

        // ============================ Ct 类：换热管-管板 ============================

        private static void CollectTubeToTubesheet(List<PressureCardRow> parts, List<BomItem> bom, Outcome outcome)
        {
            var tubes = bom.Where(b => HeatTransferTubeKeys.Any(k =>
                (b.Name ?? "").IndexOf(k, StringComparison.Ordinal) >= 0)).ToList();
            if (tubes.Count == 0) return;

            int tubeCount = tubes.Sum(t => (int)Math.Round(t.Quantity <= 0 ? 1 : t.Quantity));
            int tubeSheets = parts.Count(p => (p.Name ?? "").IndexOf("管板", StringComparison.Ordinal) >= 0);
            if (tubeSheets == 0)
            {
                tubeSheets = bom.Count(b => (b.Name ?? "").IndexOf("管板", StringComparison.Ordinal) >= 0);
            }

            var weld = new WeldDataModel
            {
                WeldNo = "Ct1",
                Part = "管板",
                Material1 = tubes[0].Material,
                Material2 = parts.FirstOrDefault(p => (p.Name ?? "").IndexOf("管板", StringComparison.Ordinal) >= 0)?.Material,
                PipeThickness = ParseThickness(tubes[0].Spec),
                TubeCount = tubeSheets > 0 ? tubeCount * tubeSheets : (int?)null
            };
            if (weld.Material2 == weld.Material1) weld.Material2 = "";

            if (tubeSheets == 0)
            {
                outcome.Note("Ct：找到换热管 " + tubeCount + " 根，但没找到管板，管头数留空");
            }
            else
            {
                outcome.Note("Ct：换热管 " + tubeCount + " 根 × 管板 " + tubeSheets
                    + " 块 = 管头 " + weld.TubeCount.GetValueOrDefault() + " 个");
            }
            outcome.Welds.Add(weld);
        }

        // ============================ 规格解析 ============================

        /// <summary>直径：DN1702 → 1702；φ1950 → 1950；5391(弧) → 弧长/π（筒节/短节卷制件只给弧长）。</summary>
        public static double? ParseDiameter(string spec)
        {
            if (string.IsNullOrWhiteSpace(spec)) return null;
            var m = DnPattern.Match(spec);
            if (m.Success) return ParseNumber(m.Groups[1].Value);
            // WN450-300（带颈对焊法兰）：规格里只有形式+公称尺寸，DN 就是 450。
            // 用 \b 卡住，别把 LWN20 的 WN 也当形式码。
            m = WnPattern.Match(spec);
            if (m.Success) return ParseNumber(m.Groups[1].Value);
            m = PhiPattern.Match(spec);
            if (m.Success) return ParseNumber(m.Groups[1].Value);
            m = ArcPattern.Match(spec);
            if (m.Success)
            {
                double? arc = ParseNumber(m.Groups[1].Value);
                if (arc.HasValue) return Math.Round(arc.Value / Math.PI, 1);
            }
            return null;
        }

        /// <summary>长度：规格里的 <c>L=2490</c>。</summary>
        public static double? ParseLength(string spec)
        {
            if (string.IsNullOrWhiteSpace(spec)) return null;
            var m = LengthPattern.Match(spec);
            if (m.Success) return ParseNumber(m.Groups[1].Value);

            // 短节/筒节卷制件的规格写成「弧长×长度×厚」（5391(弧)×860×16），没有 L=：
            // 中间那一段就是长度。只有两段时不敢猜，留空。
            var segs = spec.Split(new[] { '×', 'x', 'X' });
            if (segs.Length >= 3)
            {
                m = FirstNumber.Match(segs[segs.Length - 2]);
                if (m.Success) return ParseNumber(m.Groups[1].Value);
            }
            return null;
        }

        /// <summary>
        /// 厚度：δ=20 / φ485/φ433（外径/内径 → (外-内)/2）/ 最后一个「×20」。
        /// 只认这三种写法——「φ19 L=9000」这类没有壁厚信息的一律返回 null，别把 L 的数字当壁厚。
        /// </summary>
        public static double? ParseThickness(string spec)
        {
            if (string.IsNullOrWhiteSpace(spec)) return null;

            var m = WallPairPattern.Match(spec);
            if (m.Success)
            {
                double? outer = ParseNumber(m.Groups[1].Value);
                double? inner = ParseNumber(m.Groups[2].Value);
                if (outer.HasValue && inner.HasValue && outer.Value > inner.Value)
                {
                    return Math.Round((outer.Value - inner.Value) / 2, 2);
                }
            }

            m = DeltaPattern.Match(spec);
            if (m.Success) return ParseNumber(m.Groups[1].Value);

            // 「×16」/「×20 L=2490」：按 × 切成段，**最后一段的第一个数字**才是厚度
            // —— 整串取最后一个数字会被 L=2490 抢走（DN1702×20 L=2490）。
            int cross = Math.Max(spec.LastIndexOf('×'), Math.Max(spec.LastIndexOf('x'), spec.LastIndexOf('X')));
            if (cross >= 0 && cross + 1 < spec.Length)
            {
                m = FirstNumber.Match(spec.Substring(cross + 1));
                if (m.Success) return ParseNumber(m.Groups[1].Value);
            }
            return null;
        }

        private static double? ParseNumber(string text)
        {
            double value;
            return double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out value)
                ? value : (double?)null;
        }
    }
}
