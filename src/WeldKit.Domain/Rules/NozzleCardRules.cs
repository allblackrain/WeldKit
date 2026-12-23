using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text.RegularExpressions;

namespace WeldKit.Domain.Rules
{
    /// <summary>
    /// 接管组装过程卡规则（2026-11-25 用户资料《接管与法兰手工焊》）。
    /// 纯函数、无 I/O，可单测。四类卡共用：法兰自动焊/手工焊（B/C 类）与筒体/管箱（D 类）。
    /// <para>B/C：法兰为 WN 形式 → B 类，其余 → C 类；接管 DN≥400 自动焊、&lt;400 手工焊；
    /// B 类按 DN≥250 / &lt;250 分两组探伤要求，C 类单独一组；DN&lt;80 时 MT 改 PT。</para>
    /// <para>D：按主件名含"管箱"→管箱卡，含"筒体/壳体"或无主件名→筒体卡；
    /// 探伤要求取 D 类，无要求不写检测；DN&lt;80 时 MT 改 PT；倾斜量按 DN 分档。</para>
    /// </summary>
    public static class NozzleCardRules
    {
        // 探伤部位取值（沿用 product_inspect_req.part，不改表结构）
        public const string PartBGe250 = "B(管口DN≥250)";
        public const string PartBLt250 = "B(管口DN<250)";
        public const string PartC = "C类";
        public const string PartD = "D类";

        /// <summary>产品信息「探伤要求」部位下拉选项（含受压卡原有三项 + 接管卡四项）。</summary>
        public static readonly string[] InspectPartChoices =
        {
            "壳程", "管程", "换热管与管板", PartBGe250, PartBLt250, PartC, PartD
        };

        // 管口件带 △（受压件）或 ○（接管/法兰/厚壁管）标记；资料示例的 SD/SV 正是 ○SD/○SV-1。
        // ① 带序号：△T1/T2-1 → T1,T2；○V1-1 → V1；○LT1/LT2/LG1/LG2-3 → 四个；
        // ② 无序号：○SD → SD（资料 D 类示例），但 △ST/△SG 试板、△1-1/○2 纯数字件排除。
        private static readonly Regex NozzleHead = new Regex(
            @"^[△○]([A-Za-z]+\d+[A-Za-z]?(?:/[A-Za-z]+\d+[A-Za-z]?)*)\s*-", RegexOptions.Compiled);
        private static readonly Regex NozzleBare = new Regex(@"^○([A-Za-z]{2,4})$", RegexOptions.Compiled);
        private static readonly Regex WnDn = new Regex(@"WN\s*(\d+(?:\.\d+)?)", RegexOptions.Compiled | RegexOptions.IgnoreCase);
        private static readonly Regex PhiDn = new Regex(@"[φΦ]\s*(\d+(?:\.\d+)?)", RegexOptions.Compiled);
        private static readonly Regex FirstNumber = new Regex(@"\d+(?:\.\d+)?", RegexOptions.Compiled);

        /// <summary>从件号解析管口名列表（实例：△T1/T2-1 → T1、T2）。非管口行返回空。</summary>
        public static IReadOnlyList<string> ParseNozzleNames(string partNo)
        {
            var result = new List<string>();
            if (string.IsNullOrWhiteSpace(partNo)) return result;
            string full = partNo.Trim();
            var m = NozzleHead.Match(full);
            if (!m.Success)
            {
                var bare = NozzleBare.Match(full);
                if (bare.Success) result.Add(bare.Groups[1].Value);
                return result;
            }
            foreach (var seg in m.Groups[1].Value.Split('/'))
            {
                string s = seg.Trim();
                if (s.Length > 0 && !result.Contains(s)) result.Add(s);
            }
            return result;
        }

        /// <summary>法兰是否为 WN 形式（WN 形式 → B 类焊缝，其余 → C 类）。</summary>
        public static bool IsWnFlange(string spec, string standard = null, string name = null)
        {
            string s = (spec ?? "") + " " + (standard ?? "") + " " + (name ?? "");
            return WnDn.IsMatch(s) || s.IndexOf("WN", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        /// <summary>
        /// 管口 DN（mm）。优先法兰规格 WNxxx，其次接管规格 φ外径 / 弧长，
        /// 解析不出返回 null（按手工焊、按 B(&lt;250) 组兜底）。
        /// </summary>
        public static double? ParseDn(string flangeSpec, string nozzleSpec)
        {
            var w = WnDn.Match(flangeSpec ?? "");
            if (w.Success) return Parse(w.Groups[1].Value);
            w = WnDn.Match(nozzleSpec ?? "");
            if (w.Success) return Parse(w.Groups[1].Value);
            var phi = PhiDn.Match(nozzleSpec ?? "");
            if (phi.Success) return Parse(phi.Groups[1].Value);
            var dn = GrooveRules.ParseDiameter(nozzleSpec, null);
            if (dn.HasValue && dn.Value > 0) return dn.Value;
            var first = FirstNumber.Match(nozzleSpec ?? "");
            return first.Success ? Parse(first.Value) : (double?)null;
        }

        /// <summary>DN≥400 自动焊，&lt;400 手工焊。DN 未知按手工焊（保守）。</summary>
        public static bool IsAutoWeld(double? dn) => dn.HasValue && dn.Value >= 400;

        /// <summary>主件名 → 管箱/筒体。含"管箱"→管箱；含"筒体/壳体"或空→筒体。</summary>
        public static string SideFromMainPartName(string mainName)
        {
            string s = mainName ?? "";
            if (s.IndexOf("管箱", StringComparison.Ordinal) >= 0) return "管箱";
            return "筒体"; // 筒体/壳体/判不出都出筒体卡（资料口径）
        }

        /// <summary>B/C 类探伤部位键：B 类按 DN 分两组，C 类单独一组。</summary>
        public static string DetectPartKey(bool isB, double? dn)
        {
            if (!isB) return PartC;
            return dn.HasValue && dn.Value >= 250 ? PartBGe250 : PartBLt250;
        }

        /// <summary>直径&lt;80 时 MT 改 PT（空间狭小不易 MT）。其它方法原样返回。</summary>
        public static string DetectMethod(string method, double? dn)
        {
            string m = (method ?? "").Trim().ToUpperInvariant();
            if (dn.HasValue && dn.Value < 80 && m == "MT") return "PT";
            return m;
        }

        /// <summary>
        /// D 类法兰面倾斜量（mm）。50-100→1.5，150-300→2.5，≥350→4.5；
        /// 资料未给出的空档（100~150、300~350）与未知 DN 返回 null（话术写"按图纸"）。
        /// </summary>
        public static double? TiltLimit(double? dn)
        {
            if (!dn.HasValue) return null;
            double d = dn.Value;
            if (d >= 350) return 4.5;
            if (d >= 150 && d < 300) return 2.5;
            if (d >= 50 && d < 100) return 1.5;
            return null;
        }

        private static double Parse(string s) =>
            double.TryParse(s, NumberStyles.Any, CultureInfo.InvariantCulture, out double v) ? v : 0;

        /// <summary>按 .NET 格式输出（整数不带小数，否则最多两位）。</summary>
        public static string Format(double? v) =>
            v.HasValue
                ? v.Value.ToString(v.Value == Math.Floor(v.Value) ? "0" : "0.##", CultureInfo.InvariantCulture)
                : "";

        /// <summary>探伤工序文本（资料示例：100％MT检测，I级合格。）。</summary>
        public static string FormatDetect(string method, string ratio, string level)
        {
            string m = (method ?? "").Trim().ToUpperInvariant();
            string r = (ratio ?? "").Trim();
            string l = (level ?? "").Trim();
            if (m.Length == 0) return "";
            return (r.Length > 0 ? r : "100%") + m + "检测，" + (l.Length > 0 ? l : "I级") + "合格。";
        }
    }
}
