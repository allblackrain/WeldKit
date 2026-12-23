using System;
using System.Globalization;
using System.Text;

namespace WeldKit.Domain.Wpq.Models
{
    /// <summary>
    /// 母材「规格」的解析与格式化。
    ///
    /// 表G.1 / 表G.2 的母材栏在标准上是**一格**「规格」，写法是「板厚」或「管外径×管壁厚」
    /// （20 / φ25×2.5），数据库要拿去判定，必须落成数值列。
    ///
    /// <para>
    /// **2026-11-05 调整**：录入表单不再用单框解析 —— 用户要求母材栏照标准表格逐格录
    /// （牌号 / 标准 / 厚度 / 管外径 / 管壁厚 / 其他 六个框），录入侧的三格切换由界面直接处理。
    /// 本类现在的用途收窄为：<b>报告与台账把数值列拼回标准写法</b>（<see cref="Format"/>），
    /// 以及外部文本（历史 Excel、旧记录导入）的容错解析（<see cref="TryParse"/>）。
    /// </para>
    ///
    /// 容忍的写法：`φ Φ ϕ ø Ø ⌀` 都当直径符；`× x X * ✕` 都当乘号；
    /// 前后的 `δ`、`mm`、逗号、空格一律忽略。解析不出就返回 false，由调用方提示，
    /// **不静默当成 0**（三态约定：没记录就是 NULL，不是 0）。
    /// </summary>
    public static class BaseMetalSpec
    {
        /// <summary>
        /// 解析规格文本。
        /// </summary>
        /// <param name="text">如 "20"、"δ20"、"φ25×2.5"、"25*2.5"</param>
        /// <param name="thickness">评定厚度（板=板厚；管=壁厚，见 NB/T 47014 评定厚度定义）</param>
        /// <param name="outerDiameter">管外径，板件为 null</param>
        /// <param name="wallThickness">管壁厚，与 thickness 对管件同值；板件为 null</param>
        /// <returns>能解析成有效数值返回 true；空文本或无法识别返回 false</returns>
        public static bool TryParse(string text, out double? thickness, out double? outerDiameter, out double? wallThickness)
        {
            thickness = null;
            outerDiameter = null;
            wallThickness = null;

            string s = Normalize(text);
            if (s.Length == 0) return false;

            // 含乘号 → 管：外径 × 壁厚
            if (s.IndexOf('×') >= 0)
            {
                string[] parts = s.Split('×');
                if (parts.Length != 2) return false;
                if (!TryPositive(parts[0], out double od)) return false;
                if (!TryPositive(parts[1], out double wt)) return false;
                outerDiameter = od;
                wallThickness = wt;
                // 管的「评定厚度」就是壁厚：判定与评定范围都按这个值算
                thickness = wt;
                return true;
            }

            if (!TryPositive(s, out double t)) return false;
            thickness = t;
            return true;
        }

        /// <summary>
        /// 拼回标准表格上的写法：管件 "φ25×2.5"，板件 "20"，没有记录返回空串。
        /// PQR 只存 thickness + outerDiameter（壁厚即厚度），此时 wallThickness 传 null 即可。
        /// </summary>
        public static string Format(double? thickness, double? outerDiameter, double? wallThickness = null)
        {
            // 0 不是「未记录」（库里 NULL 才是），但规格上的 0 是无意义值，按未填处理
            if (outerDiameter.HasValue && outerDiameter.Value > 0)
            {
                double? wt = wallThickness ?? thickness;
                return "φ" + Num(outerDiameter.Value) + "×"
                     + (wt.HasValue && wt.Value > 0 ? Num(wt.Value) : "?");
            }
            return thickness.HasValue && thickness.Value > 0 ? Num(thickness.Value) : string.Empty;
        }

        /// <summary>把 "25 x 2.5"、"Φ25mm×2.5" 之类的写法归一成 "25×2.5"。</summary>
        private static string Normalize(string text)
        {
            if (string.IsNullOrWhiteSpace(text)) return string.Empty;

            var sb = new StringBuilder(text.Length);
            foreach (char raw in text.Trim())
            {
                char c = raw;
                // 全角数字/字母 → 半角
                if (c >= '０' && c <= '９') c = (char)('0' + (c - '０'));
                if (c == '．') c = '.';
                if (c == '，') c = ',';

                // 直径符与 δ 直接丢掉（后面跟着数字就够）
                if ("φΦϕ∅øØ⌀ⓞδΔ".IndexOf(c) >= 0) continue;
                // 乘号各种写法
                if (c == 'x' || c == 'X' || c == '*' || c == '✕' || c == '×') { sb.Append('×'); continue; }
                // 单位与千分位分隔符
                if (c == 'm' || c == 'M') continue;
                if (c == ',' || c == ' ' || c == '\t' || c == '，') continue;
                if (c == '：' || c == ':') continue;

                sb.Append(c);
            }
            return sb.ToString();
        }

        private static bool TryPositive(string part, out double value)
        {
            value = 0;
            if (string.IsNullOrWhiteSpace(part)) return false;
            if (!double.TryParse(part, NumberStyles.Float, CultureInfo.InvariantCulture, out value)) return false;
            return value > 0;
        }

        private static string Num(double v) => v.ToString("0.###", CultureInfo.InvariantCulture);
    }
}
