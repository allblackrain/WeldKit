using System;
using System.Windows.Controls;
using WeldKit.Domain.Wpq.Models;

namespace WeldKit.Presentation.Modules.Wpq
{
    /// <summary>
    /// 母材「标准」按牌号自动代入（PQR / pWPS 两个新建弹窗共用）。
    ///
    /// <para>
    /// **为什么需要这个类**：2026-11-12 之前 pWPS 里那段逻辑是「标准框空着才带出、非空一律不动」。
    /// 牌号输入框是 <c>TextChanged</c> 逐字符触发，敲 "Q345R" 敲到 "Q3" 时
    /// <see cref="WeldKit.Application.Abstractions.Wpq.IWpqMaterialRepository.ResolveBaseMetal"/>
    /// 会走 <c>LIKE '%Q3%'</c> 模糊匹配，命中排在前面、含 "Q3" 的**别的**牌号，
    /// 于是标准被写成那个牌号的标准；继续敲到 "Q345R" 时标准框已经非空 → 按旧规则不再覆盖，
    /// 最终停在错误的标准上。这就是「自动代入的标准不对」的根因。
    /// </para>
    ///
    /// <para>
    /// **修法两条**：
    /// ① 只认**可信命中**才带出 —— 输入与解析到的牌号（grade 或统一数字代号）实质相等，
    ///    或只是多了锻件等级后缀（16MnIV → 16Mn）。输入中途的模糊命中一律不写标准。
    /// ② 记住「上次程序写入的值」(<paramref name="lastAuto"/>)：标准框仍是它 → 说明没人手改过，
    ///    随牌号更新；一旦用户手改过（内容与它不同）→ 从此不再自动覆盖。
    /// </para>
    /// </summary>
    internal static class BaseMetalStandardFiller
    {
        /// <summary>
        /// 按牌号刷新标准框。调用方把「上次自动写入的值」用字段存着、按 ref 传进来。
        /// </summary>
        /// <param name="gradeBox">牌号输入框（取当前文本做可信性判定）</param>
        /// <param name="stdBox">标准输入框（可能为 null，此时什么也不做）</param>
        /// <param name="bm">牌号解析结果（可能为 null）</param>
        /// <param name="lastAuto">上次由本方法写入的标准值；手改后调用方不必清理，比较即可</param>
        public static void Apply(TextBox gradeBox, TextBox stdBox, BaseMetal bm, ref string lastAuto)
        {
            if (gradeBox == null || stdBox == null) return;

            string current = stdBox.Text ?? "";

            // 用户手改过（当前内容既不是空、也不是上次自动写入的值）→ 永久让位，不再碰
            bool untouched = string.IsNullOrWhiteSpace(current)
                             || string.Equals(current.Trim(), lastAuto ?? "", StringComparison.Ordinal);
            if (!untouched) return;

            string typed = gradeBox.Text ?? "";

            // 牌号被清空：只收回「程序自己写的」那部分，用户手填的不动（上面已排除）
            if (string.IsNullOrWhiteSpace(typed))
            {
                if (!string.IsNullOrWhiteSpace(current))
                {
                    stdBox.Text = "";
                    lastAuto = null;
                }
                return;
            }

            if (!IsTrustworthyHit(bm, typed)) return;   // 输入中途的模糊命中：先不写

            string standard = bm.Standard;
            if (string.IsNullOrWhiteSpace(standard)) return;

            if (!string.Equals(current.Trim(), standard.Trim(), StringComparison.Ordinal))
            {
                stdBox.Text = standard;
                lastAuto = standard;
            }
            else
            {
                lastAuto = standard;   // 内容已经对上了，只需记住它是自动值
            }
        }

        /// <summary>
        /// 这次解析结果能不能用来带出标准。
        ///
        /// <para>
        /// 判据是「输入与解析到的牌号实质相同」，而不是简单的模糊匹配成功 ——
        /// 仓储的解析在精确/UNS 都没命中时会退化成 <c>LIKE '%输入%'</c>，
        /// 输入越短越容易撞到无关牌号。
        /// </para>
        /// </summary>
        private static bool IsTrustworthyHit(BaseMetal bm, string typed)
        {
            if (bm == null) return false;

            string t = Compact(typed);
            if (t.Length == 0) return false;

            string grade = Compact(bm.Grade);
            string uns = Compact(bm.Uns);

            if (grade.Length > 0 && string.Equals(t, grade, StringComparison.OrdinalIgnoreCase)) return true;
            if (uns.Length > 0 && string.Equals(t, uns, StringComparison.OrdinalIgnoreCase)) return true;

            // 锻件等级后缀（16MnIV → 16Mn、S30408III → S30408）：
            // 多出来的部分只是罗马数字，牌号本身仍然可信。
            if (grade.Length > 0 && t.Length > grade.Length
                && t.StartsWith(grade, StringComparison.OrdinalIgnoreCase)
                && IsRomanDigitSuffix(t.Substring(grade.Length)))
            {
                return true;
            }

            return false;
        }

        /// <summary>去空格并大写，用于牌号比对（"Q 345 R" 与 "Q345R" 视为同一牌号）。</summary>
        private static string Compact(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            return s.Replace(" ", "").Replace("\u3000", "").Trim().ToUpperInvariant();
        }

        /// <summary>是否是锻件等级后缀（Ⅰ/Ⅱ/Ⅲ/Ⅳ，即 I / II / III / IV 的字母形式）。</summary>
        private static bool IsRomanDigitSuffix(string suffix)
        {
            if (suffix.Length == 0 || suffix.Length > 4) return false;
            foreach (char c in suffix)
            {
                if (c != 'I' && c != 'V' && c != 'X') return false;
            }
            return true;
        }
    }
}
