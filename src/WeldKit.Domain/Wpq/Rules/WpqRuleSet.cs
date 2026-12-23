using System.Collections.Generic;

namespace WeldKit.Domain.Wpq.Rules
{
    /// <summary>
    /// 规则集（表5 / 表15）的纯数据模型。
    /// Domain 层不依赖数据库：由上层从 rule_* 四张表加载后注入判定器，
    /// 保证「规则展示」与「规则判定」读的是同一份数据。
    /// </summary>
    public sealed class WpqRuleSet
    {
        public WpqRuleSet()
        {
            Entries = new List<WpqRuleEntry>();
        }

        /// <summary>规则集编号：TB5 / TB15。</summary>
        public string RuleCode { get; set; }

        /// <summary>规则集名称（标准表名）。</summary>
        public string Name { get; set; }

        /// <summary>因素 × 方法明细，一行一条（可能含次要因素）。</summary>
        public List<WpqRuleEntry> Entries { get; set; }

        /// <summary>该规则集是否覆盖某焊接方法（表5 覆盖 10 种、表15 覆盖 7 种）。</summary>
        public bool Covers(string processAbbr)
        {
            if (string.IsNullOrEmpty(processAbbr)) return false;
            return Entries.Exists(e => e.ProcessAbbr == processAbbr);
        }
    }

    /// <summary>规则集里的一条「因素 × 方法」记录。</summary>
    public sealed class WpqRuleEntry
    {
        /// <summary>因素编号（J-01 / F-01 / S-01 …），与表5/表15 原文编号对应。</summary>
        public string FactorCode { get; set; }

        /// <summary>类别（接头 / 填充金属 / 焊接位置 …）。</summary>
        public string Category { get; set; }

        /// <summary>标准原文。</summary>
        public string NameText { get; set; }

        /// <summary>焊接方法缩写（SMAW / SAW …）。</summary>
        public string ProcessAbbr { get; set; }

        /// <summary>级别：important / supplementary / secondary / review（表15 需重评）。</summary>
        public string Level { get; set; }
    }
}
