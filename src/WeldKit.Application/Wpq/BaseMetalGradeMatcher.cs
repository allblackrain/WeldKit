using System;
using System.Data;

namespace WeldKit.Application.Wpq
{
    /// <summary>
    /// 母材牌号在「母材库快照」里的匹配口径 —— 评定查询、焊接数据推荐、录入侧共用这一处。
    ///
    /// <para><b>为什么需要它</b>：车间牌号常带锻件等级后缀（16MnIII、S30408III、16MnIV），
    /// 而母材库只建到牌号本体（16Mn、S30408）。原样查必然落空，界面就报「母材中找不到该材质」。
    /// 这类后缀是**锻件等级**，不是牌号的一部分，去掉后按本体匹配即可。</para>
    ///
    /// <para><b>匹配顺序</b>（与界面原实现一致，保持唯一性判断）：</para>
    /// <list type="number">
    /// <item>牌号精确匹配 → <c>uns</c> 列精确匹配；</item>
    /// <item>牌号唯一的前缀匹配，牌号无命中时再试 <c>uns</c> 唯一前缀；</item>
    /// <item>牌号唯一的包含匹配，牌号无命中时再试 <c>uns</c> 唯一包含；</item>
    /// <item>以上全部落空时，<b>去掉末端锻件等级后缀</b>（Ⅰ/Ⅱ/Ⅲ/Ⅳ 级 = I/II/III/IV）再走一遍 1~3。</item>
    /// </list>
    ///
    /// <para><b>为什么先原样、后去后缀</b>：库里真存在 16MnD / 16MnDR 这类本身以 D/R 结尾的牌号，
    /// 先去后缀会改变语义；且 16Mn 与 16MnD 是两行，必须先让精确命中优先，不能一上来就截短。</para>
    ///
    /// <para><b>为什么要查 <c>uns</c> 列</b>（2026-12-04）：<c>base_metal_grades</c> 是「牌号 + 标准 + UNS」
    /// 一行三列，不锈钢常被写成统一数字代号（<c>S30408</c> 就是 <c>06Cr19Ni10</c> 的 UNS），
    /// 而它只存在 <c>uns</c> 列里。原来本方法只比 <c>grade</c>，输入 S30408 一律报「未找到该牌号」；
    /// 仓储层 <c>ResolveBaseMetal</c> 查库时是带 <c>uns</c> 的，于是出现「录入侧能建、查询侧找不到」。
    /// 两处口径现按这里对齐。</para>
    /// </summary>
    public static class BaseMetalGradeMatcher
    {
        /// <summary>锻件等级后缀（Ⅰ、Ⅱ、Ⅲ、Ⅳ 级），长后缀优先，避免 III 被 II 抢走</summary>
        private static readonly string[] ForgingGradeSuffixes = { "IV", "III", "II", "I" };

        /// <summary>罗马数字字符，用于判断后缀边界</summary>
        private const string RomanNumeralChars = "IVXLCDM";

        /// <summary>
        /// 去掉牌号末尾的锻件等级后缀：16MnIV → 16Mn，S30408III → S30408。
        ///
        /// <para>只识别 Ⅰ/Ⅱ/Ⅲ/Ⅳ 四种（IV/III/II/I）：其余字母一律不动，因此 304L、Q345R、
        /// 16MnDR 等牌号不受影响；后缀前必须不是罗马数字字符，故 16MnVI 这类更长的罗马数字串不会被截短。</para>
        /// </summary>
        public static string StripForgingGrade(string grade)
        {
            if (string.IsNullOrWhiteSpace(grade)) return grade ?? string.Empty;
            string s = grade.Trim();
            foreach (var suffix in ForgingGradeSuffixes)
            {
                if (!s.EndsWith(suffix, StringComparison.OrdinalIgnoreCase)) continue;
                int cut = s.Length - suffix.Length;
                if (cut <= 0) continue;
                if (RomanNumeralChars.IndexOf(char.ToUpperInvariant(s[cut - 1])) >= 0) continue;
                return s.Substring(0, cut).Trim();
            }
            return s;
        }

        /// <summary>
        /// 在母材库快照里按牌号找行：精确 → 唯一前缀 → 唯一包含；都落空时去掉锻件等级后缀再来一遍。
        /// 返回 null 表示**确实**没有这个牌号（界面据此提示未建档）。
        /// </summary>
        public static DataRow Find(DataTable baseMetals, string grade)
        {
            if (baseMetals == null || string.IsNullOrWhiteSpace(grade)) return null;

            string raw = grade.Trim();
            DataRow hit = FindCore(baseMetals, raw);
            if (hit != null) return hit;

            // 16MnIII → 16Mn：锻件等级后缀不是牌号的一部分
            string stripped = StripForgingGrade(raw);
            if (stripped.Length > 0 && !string.Equals(stripped, raw, StringComparison.OrdinalIgnoreCase))
                return FindCore(baseMetals, stripped);

            return null;
        }

        private static DataRow FindCore(DataTable baseMetals, string grade)
        {
            // 快照表可能没有 uns 列（单元测试的手工表、或将来别的投影），缺列就退化成只比牌号。
            bool hasUns = baseMetals.Columns.Contains("uns");

            // ① 精确：牌号优先，其后再看 UNS
            foreach (DataRow r in baseMetals.Rows)
            {
                if (string.Equals(r["grade"].ToString(), grade, StringComparison.OrdinalIgnoreCase)) return r;
            }
            if (hasUns)
            {
                foreach (DataRow r in baseMetals.Rows)
                {
                    if (string.Equals(Uns(r), grade, StringComparison.OrdinalIgnoreCase)) return r;
                }
            }

            // ② 唯一前缀 → ③ 唯一包含。两级都是「牌号列先试，牌号完全没命中才轮到 UNS」——
            //    这样 UNS 只补空缺，不会和牌号列抢同一批候选、把唯一命中搅成多义。
            DataRow hit = UniqueMatch(baseMetals, grade, "grade", startsWith: true)
                       ?? (hasUns ? UniqueMatch(baseMetals, grade, "uns", startsWith: true) : null);
            if (hit != null) return hit;

            hit = UniqueMatch(baseMetals, grade, "grade", startsWith: false)
               ?? (hasUns ? UniqueMatch(baseMetals, grade, "uns", startsWith: false) : null);
            return hit;
        }

        /// <summary>在指定列上找唯一命中（0 条或多条都返回 null —— 多义不猜）。</summary>
        private static DataRow UniqueMatch(DataTable table, string key, string column, bool startsWith)
        {
            DataRow hit = null;
            int count = 0;
            foreach (DataRow r in table.Rows)
            {
                string v = column == "uns"
                    ? Uns(r)
                    : (r[column] == DBNull.Value ? string.Empty : r[column].ToString());
                v = v.Trim();
                if (v.Length == 0) continue;

                bool ok = startsWith
                    ? v.StartsWith(key, StringComparison.OrdinalIgnoreCase)
                    : v.IndexOf(key, StringComparison.OrdinalIgnoreCase) >= 0;
                if (!ok) continue;

                hit = r;
                count++;
            }
            return count == 1 ? hit : null;
        }

        /// <summary>取行的 uns 值（列不存在或为 NULL 时给空串）。</summary>
        private static string Uns(DataRow r)
        {
            if (!r.Table.Columns.Contains("uns")) return string.Empty;
            object v = r["uns"];
            return v == null || v == DBNull.Value ? string.Empty : v.ToString();
        }
    }
}
