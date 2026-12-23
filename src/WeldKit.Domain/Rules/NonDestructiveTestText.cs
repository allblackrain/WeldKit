namespace WeldKit.Domain.Rules
{
    /// <summary>
    /// 无损检测「比例 + 等级」的文本组合 / 拆分（2026-11-30）。
    ///
    /// <para><b>用在哪</b>（2026-11-30 库里也拆成两列 <c>rt_ratio</c> / <c>rt_level</c>）：</para>
    /// <list type="bullet">
    /// <item><b>老数据迁移</b>：<c>rt</c> 单列里的 <c>100% II级</c> 要拆到两个新列；</item>
    /// <item><b>导出</b>：<c>ClosedXmlWpsExporter</c> 把两列拼回 <c>RT:100% II级</c>（<c>WeldDataModel.RTText</c>）。</item>
    /// </list>
    /// <para>拆分/拼接口径是纯规则，放这里才能被单元测试钉住边界（"100%" 只有比例、"II级" 只有等级、空、"无"）。</para>
    ///
    /// <para><b>老格式</b>一律是「比例 + 空格 + 等级」；没有空格时，带 <c>%</c> 的当比例，
    /// 否则当等级。旧下拉的 5 个组合（20% III级、100% II级…）都被这条规则覆盖。</para>
    /// </summary>
    public static class NonDestructiveTestText
    {
        /// <summary>下拉里的「无」是占位项，表示"没有该项检测"，不能落库。</summary>
        public static string NormalizePart(string value)
        {
            string s = (value ?? "").Trim();
            return (s == "无" || s == "（无）" || s == "--") ? "" : s;
        }

        /// <summary>两格 → 一个串；两格都空返回 ""。</summary>
        public static string Compose(string ratio, string level)
        {
            string r = NormalizePart(ratio);
            string l = NormalizePart(level);
            if (r.Length == 0) return l;
            if (l.Length == 0) return r;
            return r + " " + l;
        }

        /// <summary>一个串 → 两格（空值输出 ""，"无" 也算空）。</summary>
        public static void Split(string raw, out string ratio, out string level)
        {
            ratio = "";
            level = "";

            string s = (raw ?? "").Trim();
            if (s.Length == 0) return;

            int sp = s.IndexOf(' ');
            if (sp > 0)
            {
                ratio = NormalizePart(s.Substring(0, sp));
                level = NormalizePart(s.Substring(sp + 1));
                return;
            }

            if (s.EndsWith("%")) ratio = NormalizePart(s);
            else level = NormalizePart(s);
        }
    }
}
