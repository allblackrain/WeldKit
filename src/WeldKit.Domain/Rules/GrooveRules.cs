using System;
using System.Globalization;
using System.Text.RegularExpressions;

namespace WeldKit.Domain.Rules
{
    /// <summary>
    /// 焊接坡口选取（2026-11-24 用户资料「焊接坡口规定」）：
    /// 按 碳钢/低温 vs 不锈钢 × DN 四档 × 厚度分档 → 坡口描述，可带焊接方法标注。
    ///
    /// <para>DN 四档（资料口径）：DN≥900 大小 SAW 均可；800≤DN&lt;900 人工或小 SAW；
    /// 400≤DN&lt;800 人工或小 SAW（A 类焊缝≤500mm）；DN&lt;400 只能人工（GTAW 打底 + SMAW/SAW 填充）。</para>
    /// <para>厚度分档：碳钢/低温起点 &lt;10，不锈钢起点 &lt;12；24≤δ≤34 为内坡口25°钝边4（资料 2026-11-24 修正）。</para>
    /// <para>本类纯函数、无 I/O，可单测；DN 解析失败时按 DN≥900 兜底（内坡口档）。</para>
    /// </summary>
    public static class GrooveRules
    {
        /// <summary>是否不锈钢（资料：GB/T713.7 为不锈钢；兼容材质串含"不锈钢"或 S）。</summary>
        public static bool IsStainless(string material) =>
            !string.IsNullOrEmpty(material)
            && (material.IndexOf("不锈钢", StringComparison.Ordinal) >= 0
                || material.IndexOf("S", StringComparison.Ordinal) >= 0);

        /// <summary>
        /// 从规格串解析 DN（mm）。支持两种格式：
        /// ① "4768(弧)×1250×18"：弧长/π − 壁厚；
        /// ② "φ324×16 L=137"：外径 − 2×壁厚。
        /// 解析失败返回 null。
        /// </summary>
        public static double? ParseDiameter(string spec, double? thicknessHint = null)
        {
            if (string.IsNullOrWhiteSpace(spec)) return null;
            var nums = Regex.Matches(spec, @"\d+(?:\.\d+)?");
            if (nums.Count == 0) return null;

            double t = thicknessHint ?? ExtractThirdNumber(spec, nums);
            if (spec.Contains("弧"))
            {
                // 弧长×长度×壁厚
                double arc = Parse(nums[0].Value);
                if (t <= 0) return null;
                return arc / Math.PI - t;
            }
            // φ外径×壁厚：首数是外径
            double outer = Parse(nums[0].Value);
            if (t <= 0) return null;
            return outer - 2 * t;
        }

        private static double ExtractThirdNumber(string spec, MatchCollection nums)
        {
            // 弧长格式取第三段；φ 格式取第二段
            if (spec.Contains("弧")) return nums.Count >= 3 ? Parse(nums[2].Value) : 0;
            return nums.Count >= 2 ? Parse(nums[1].Value) : 0;
        }

        private static double Parse(string s) =>
            double.TryParse(s, NumberStyles.Any, CultureInfo.InvariantCulture, out double v) ? v : 0;

        /// <summary>
        /// 按材质 + DN + 厚度取坡口。返回格式如 "内坡口30°，钝边2（SMAW）"。
        /// DN 为 null 视为 ≥900（保守兜底，资料里该档覆盖面最广）。
        /// </summary>
        public static string Get(string material, double? dn, double thickness)
        {
            bool ss = IsStainless(material);
            double d = dn ?? 900;
            if (d < 400) return "外坡口35°，钝边1（GTAW打底+SMAW/SAW填充）";

            // DN≥900 与 800~900 的小SAW档：内坡口表（碳钢/不锈钢起点不同）
            string inner = InnerBevel(ss, thickness);
            if (d >= 800)
                return inner;
            // 400≤DN<800：δ 小于起点走人工外坡口30°钝边1(GTAW)，其余小SAW内坡口表
            double start = ss ? 12 : 10;
            if (thickness < start) return "外坡口30°，钝边1（GTAW）";
            return inner;
        }

        /// <summary>
        /// 只按内坡口档取（DN≥400 的法兰与接管备注用，2026-12-12 用户定）：
        /// 不看 DN 四档里「400≤DN&lt;800 且薄壁走外坡口」那条支路，一律内坡口。
        /// <para>角度与钝边**照表**（薄壁档仍是钝边2、10~34 是钝边4），表外壁厚仍返回「坡口见附图」。</para>
        /// </summary>
        public static string InnerOnly(string material, double thickness)
        {
            return InnerBevel(IsStainless(material), thickness);
        }

        /// <summary>内坡口分档表（碳钢/低温 &lt;10 起，不锈钢 &lt;12 起）。</summary>
        private static string InnerBevel(bool ss, double t)
        {
            double start = ss ? 12 : 10;
            if (t < start) return "内坡口30°，钝边2（SMAW）";
            if (t >= 10 && t <= 14) return "内坡口35°，钝边4（SAW）";
            if (t > 14 && t < 24) return "内坡口30°，钝边4（SAW）";
            if (t >= 24 && t <= 34) return "内坡口25°，钝边4（SAW）";
            if (t == 36) return "内坡口25°，钝边4（SAW）";
            return "坡口见附图";
        }
    }
}
