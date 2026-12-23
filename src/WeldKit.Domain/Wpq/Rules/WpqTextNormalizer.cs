using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace WeldKit.Domain.Wpq.Rules
{
    /// <summary>
    /// 规则文本归一化：把同一事物的不同写法收敛成一个规范串。
    ///
    /// 为什么需要它：表5/表15 的「改变保护气体种类」「改变坡口形式」是按文本比较的，
    /// 而录入端是自由文本——"氩气" / "Ar" / "AR气" 会被判成"改变了气体种类 → 需重新评定"，
    /// 这是**写法差异**造成的假阳性，不是工艺真的变了。
    ///
    /// 边界：只统一写法，**不抹平实质差异**。
    /// · 气体配比只取数字（80%Ar+20%CO2 与 80/20 视为同一配比），但 80/20 与 85/15 仍是两个值；
    /// · 坡口只归并同义写法（双V形 = X形），不把 V 与 U 混为一谈。
    /// </summary>
    public static class WpqTextNormalizer
    {
        /// <summary>气体别名 → 规范化学式（键按出现顺序匹配，长的在前避免被短串抢先）。</summary>
        private static readonly string[,] GasAliases =
        {
            { "二氧化碳", "CO2" }, { "碳酸气", "CO2" }, { "一氧化碳", "CO" },
            { "氩气", "AR" }, { "氩", "AR" }, { "ARGON", "AR" },
            { "氦气", "HE" }, { "氦", "HE" }, { "HELIUM", "HE" },
            { "氮气", "N2" }, { "氮", "N2" },
            { "氧气", "O2" }, { "氧", "O2" },
            { "氢气", "H2" }, { "氢", "H2" }
        };

        /// <summary>统一全角符号、去空白、转大写。</summary>
        private static string Skeleton(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            var sb = new StringBuilder(s.Length);
            foreach (var ch in s)
            {
                switch (ch)
                {
                    case '＋': sb.Append('+'); break;
                    case '／': sb.Append('/'); break;
                    case '％': sb.Append('%'); break;
                    case '（': sb.Append('('); break;
                    case '）': sb.Append(')'); break;
                    case '：': sb.Append(':'); break;
                    case '、': sb.Append('+'); break;
                    case '　': break;
                    // 下标数字（CO₂ / H₂O）统一成普通数字，否则 "CO₂" 会被切成 "CO"
                    case '₀': sb.Append('0'); break;
                    case '₁': sb.Append('1'); break;
                    case '₂': sb.Append('2'); break;
                    case '₃': sb.Append('3'); break;
                    case '₄': sb.Append('4'); break;
                    case '₅': sb.Append('5'); break;
                    case '₆': sb.Append('6'); break;
                    case '₇': sb.Append('7'); break;
                    case '₈': sb.Append('8'); break;
                    case '₉': sb.Append('9'); break;
                    default:
                        if (!char.IsWhiteSpace(ch)) sb.Append(char.ToUpperInvariant(ch));
                        break;
                }
            }
            return sb.ToString();
        }

        /// <summary>气体种类归一：中文名/英文名/化学式 → 统一化学式，多组分按字母序排列。</summary>
        public static string GasType(string raw)
        {
            string s = Skeleton(raw);
            if (s.Length == 0) return "";

            s = s.Replace("混合气体", "").Replace("保护气体", "").Replace("保护气", "").Replace("气体", "");

            // 组分分隔：+ / 和 / 与 / &
            var parts = s.Split(new[] { '+', '/', '&', '-', '—' }, StringSplitOptions.RemoveEmptyEntries)
                         .SelectMany(p => p.Split(new[] { '和', '与' }, StringSplitOptions.RemoveEmptyEntries))
                         .Select(NormalizeOneGas)
                         .Where(p => p.Length > 0)
                         .Distinct()
                         .OrderBy(p => p, StringComparer.Ordinal)
                         .ToList();

            return parts.Count == 0 ? "" : string.Join("+", parts);
        }

        private static string NormalizeOneGas(string part)
        {
            string p = part.Trim();
            if (p.Length == 0) return "";

            for (int i = 0; i < GasAliases.GetLength(0); i++)
                if (p.Contains(GasAliases[i, 0]))
                    return GasAliases[i, 1];

            // 已经是化学式（AR / CO2 / AR75 …）→ 去掉非字母数字后保留
            var sb = new StringBuilder();
            foreach (var ch in p)
                if (char.IsLetterOrDigit(ch)) sb.Append(ch);
            string t = sb.ToString();

            // 纯数字（配比被写进类型里）不当作组分
            if (t.Length == 0 || t.All(char.IsDigit)) return "";
            return t;
        }

        /// <summary>配比归一：只保留数字，逗号/冒号/斜杠统一成 "/"（80%Ar+20%CO2 → 80/20）。</summary>
        public static string GasMix(string raw)
        {
            string s = Skeleton(raw);
            if (s.Length == 0) return "";

            // 化学式里的数字不是配比：先把组分符号去掉，否则 "80%Ar+20%CO2" 会提出 80/20/2
            foreach (var f in new[] { "CO2", "H2", "O2", "N2", "AR", "HE", "CO" })
                s = s.Replace(f, "");

            var nums = new List<string>();
            var cur = new StringBuilder();
            foreach (var ch in s)
            {
                if (char.IsDigit(ch) || ch == '.') cur.Append(ch);
                else if (cur.Length > 0) { nums.Add(cur.ToString()); cur.Clear(); }
            }
            if (cur.Length > 0) nums.Add(cur.ToString());
            if (nums.Count == 0) return s;   // 不含数字（如“无”“单组分”）→ 保留原文
            return string.Join("/", nums);
        }

        /// <summary>气体完整标识（种类 + 配比），用于"是否改变"的比较。</summary>
        public static string Gas(string type, string mix)
        {
            string t = GasType(type);
            if (t.Length == 0) return "";
            string m = GasMix(mix);
            return m.Length == 0 ? t : t + " " + m;
        }

        /// <summary>坡口形式归一：去“坡口/形/型/空白”，并归并同义写法（双V形 = X形）。</summary>
        public static string Groove(string raw)
        {
            string s = Skeleton(raw);
            if (s.Length == 0) return "";

            s = s.Replace("坡口", "").Replace("形", "").Replace("型", "").Replace("(", "").Replace(")", "");
            s = s.Replace("带锁底", "").Replace("锁底", "");

            // 同义写法归并（长串先替换，避免被短串截断）
            s = s.Replace("双面V", "X").Replace("双V", "X").Replace("双面U", "双U").Replace("双U", "双U");
            s = s.Replace("单边V", "单V").Replace("单面V", "单V").Replace("单边U", "单U");

            return s.Trim();
        }

        /// <summary>
        /// 电源种类及极性归一：旧数据写成「交流电源AC / 直流反接DCEP / 直流正接DCEN」，
        /// 界面、报告与规则比较统一用中文短写（交流 / 直流反接 / 直流正接，2026-11-17 用户要求）。
        /// 认不出的写法原样返回，不猜。
        /// </summary>
        public static string CurrentType(string raw)
        {
            if (string.IsNullOrWhiteSpace(raw)) return "";
            string v = raw.Trim();
            if (v.IndexOf("交流", StringComparison.Ordinal) >= 0) return "交流";
            if (v.IndexOf("反接", StringComparison.Ordinal) >= 0) return "直流反接";
            if (v.IndexOf("正接", StringComparison.Ordinal) >= 0) return "直流正接";
            if (v.Equals("AC", StringComparison.OrdinalIgnoreCase)) return "交流";
            if (v.Equals("DCEP", StringComparison.OrdinalIgnoreCase)) return "直流反接";
            if (v.Equals("DCEN", StringComparison.OrdinalIgnoreCase)) return "直流正接";
            return v;
        }

        /// <summary>两种坡口写法是否表示同一形式。</summary>
        public static bool SameGroove(string a, string b)
            => string.Equals(Groove(a), Groove(b), StringComparison.Ordinal);

        /// <summary>
        /// 「单道焊或多道焊/每面」的文本 → 三态（2026-11-05 由复选框改为文本框）。
        /// 填「单道焊/单层」→ true；「多道焊/多层」→ false；空 → null（未记录，判定转待确认）。
        /// <para>
        /// **认不出就返回 null，不猜**：猜成"多道焊"等于替用户记下了一个他没说过的事实，
        /// 而表5 的 T08 正拿这个值判"是否改变道次"。调用方必须先校验文本非空时能解析。
        /// </para>
        /// </summary>
        public static bool? SinglePass(string raw)
        {
            var s = Skeleton(raw);
            if (s.Length == 0) return null;
            if (s.Contains("单道") || s.Contains("单层")) return true;
            if (s.Contains("多道") || s.Contains("多层")) return false;
            return null;
        }

        /// <summary>三态 → 界面文本（与 <see cref="SinglePass"/> 互逆；null 显示为空）</summary>
        public static string SinglePassText(bool? value)
            => value.HasValue ? (value.Value ? "单道焊" : "多道焊") : "";
    }
}
