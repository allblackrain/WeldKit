using System.Windows.Controls;

namespace WeldKit.Presentation.Modules.Wpq
{
    /// <summary>
    /// 数值输入辅助 —— 原版使用 WinForms NumericUpDown（DecimalPlaces=1）承载全部数值字段；
    /// WPF 无对应内置控件，此处统一以 TextBox 承载并集中解析/格式化，语义与原版保持一致：
    /// 空文本或无法解析按 0 处理；取值时 0 视为“未填写”(返回 null)，由 Nz 完成。
    /// </summary>
    internal static class NumericHelper
    {
        /// <summary>读取数值；空/非法 → 0。</summary>
        internal static double Get(TextBox t)
        {
            if (t == null) return 0d;
            return Parse((t.Text ?? string.Empty).Trim());
        }

        /// <summary>
        /// 宽松数值解析：空/非法 → 0。
        ///
        /// <para>2026-11-27：直径这类字段现场爱写「φ2.4」「Φ 2.4」「2.4mm」「2.4毫米」，
        /// 原先直接 <c>double.TryParse</c> 一律失败 → 取 0 → 再经 <see cref="Nz"/> 变 null，
        /// <b>填了等于没填，界面上还看不出来</b>。这里先剥掉常见前后缀再解析；
        /// 仍失败就只保留数字与小数点。界面已注明「只填数字」，此处是兜底。</para>
        /// </summary>
        internal static double Parse(string raw)
        {
            if (string.IsNullOrWhiteSpace(raw)) return 0d;

            string text = raw.Trim()
                .Replace("φ", string.Empty).Replace("Φ", string.Empty).Replace("∮", string.Empty)
                .Replace("Ø", string.Empty).Replace("ø", string.Empty)
                .Replace("mm", string.Empty).Replace("MM", string.Empty).Replace("毫米", string.Empty)
                .Trim();

            double v;
            if (double.TryParse(text, out v)) return v;
            if (double.TryParse(text, System.Globalization.NumberStyles.Float,
                    System.Globalization.CultureInfo.InvariantCulture, out v)) return v;

            var digits = new System.Text.StringBuilder();
            foreach (char ch in text)
            {
                if ((ch >= '0' && ch <= '9') || ch == '.' || ch == '-' || ch == '+') digits.Append(ch);
            }
            return double.TryParse(digits.ToString(), System.Globalization.NumberStyles.Float,
                System.Globalization.CultureInfo.InvariantCulture, out v) ? v : 0d;
        }

        /// <summary>写入数值（null/0 显示为 "0"，与原版 ClampNud 行为一致）。</summary>
        internal static void Set(TextBox t, double? value)
        {
            if (t == null) return;
            double v = value ?? 0d;
            t.Text = v.ToString("0.###");
        }

        /// <summary>写入数值并夹取到 [min,max]（对应原版 ClampNud / ClampToNud）。</summary>
        internal static void SetClamped(TextBox t, double? value, double min, double max)
        {
            if (t == null) return;
            double v = value ?? 0d;
            if (v < min) v = min;
            if (v > max) v = max;
            t.Text = v.ToString("0.###");
        }

        /// <summary>取值：0（含负数）视为未填写 → null（对应原版 Nz）。</summary>
        internal static double? Nz(TextBox t)
        {
            double v = Get(t);
            return v <= 0d ? (double?)null : v;
        }
    }
}
