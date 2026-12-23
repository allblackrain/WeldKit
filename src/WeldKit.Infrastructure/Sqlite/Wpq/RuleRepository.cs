using System;
using System.Collections.Generic;
using System.Data;
using WeldKit.Application.Abstractions.Wpq;
using WeldKit.Domain.Wpq.Rules;

namespace WeldKit.Infrastructure.Sqlite.Wpq
{
    /// <summary>规则库（表5 / 表15）只读仓储。数据由 WpqSchema.SeedRules 播种。</summary>
    public sealed class RuleRepository : WpqRepositoryBase, IWpqRuleRepository
    {
        public RuleRepository(WpqDbFactory factory) : base(factory) { }

        public DataTable GetRuleSets()
        {
            return ExecuteQuery(
                "SELECT rule_code, name, clause_no, std_code FROM rule_set ORDER BY id");
        }

        public DataTable GetProcesses(string ruleCode)
        {
            string flag = ruleCode == "TB15" ? "is_table15" : "is_table5";
            return ExecuteQuery(
                "SELECT abbr, name_cn FROM rule_process WHERE " + flag + "=1 ORDER BY sort_no");
        }

        public DataTable GetFactors(string ruleCode, string processAbbr)        {
            var dt = new DataTable();
            dt.Columns.Add("category");
            dt.Columns.Add("code");
            dt.Columns.Add("name");
            dt.Columns.Add("level");
            dt.Columns.Add("note");
            if (string.IsNullOrEmpty(ruleCode) || string.IsNullOrEmpty(processAbbr)) return dt;

            DataTable raw = ExecuteQuery(
                "SELECT f.category, f.factor_code, f.name_text, fp.level " +
                "FROM rule_factor f " +
                "JOIN rule_factor_process fp ON fp.rule_code=f.rule_code AND fp.factor_code=f.factor_code " +
                "WHERE f.rule_code=@rc AND fp.process_abbr=@pa AND f.is_active=1 " +
                "ORDER BY f.sort_no",
                new Dictionary<string, object> { { "@rc", ruleCode }, { "@pa", processAbbr } });

            // 标准中同一因素可同时列入多个级别（如「改变电流种类或极性」对焊条电弧焊兼为重要+补加）。
            // 执行口径：**只按最高等级执行**（重要 > 补加 > 次要），界面显示最高级，
            // 其余级别放到「说明」列，既不丢失标准原文，也不让人误以为要执行两个动作。
            string[] order = { "important", "supplementary", "secondary", "review" };
            var names = new Dictionary<string, string>
            {
                { "important", "重要" }, { "supplementary", "补加" },
                { "secondary", "次要" }, { "review", "需重评" }
            };

            var done = new HashSet<string>();
            foreach (DataRow r in raw.Rows)
            {
                string code = GetString(r["factor_code"]);
                if (done.Contains(code)) continue;
                done.Add(code);

                var levels = new List<string>();
                foreach (DataRow r2 in raw.Rows)
                {
                    if (GetString(r2["factor_code"]) != code) continue;
                    string lv = GetString(r2["level"]);
                    if (!levels.Contains(lv)) levels.Add(lv);
                }
                levels.Sort((a, b) => Array.IndexOf(order, a).CompareTo(Array.IndexOf(order, b)));

                string top = names[levels[0]];
                string note = "";
                if (levels.Count > 1)
                {
                    var rest = new List<string>();
                    for (int i = 1; i < levels.Count; i++)
                        rest.Add(names[levels[i]]);
                    note = "标准另列为" + string.Join("+", rest);
                }

                dt.Rows.Add(GetString(r["category"]), code, GetString(r["name_text"]), top, note);
            }
            return dt;
        }

        /// <summary>加载规则集为 Domain 模型（含因素×方法全部明细，判定器使用）。</summary>
        public WpqRuleSet GetRuleSet(string ruleCode)
        {
            var set = new WpqRuleSet { RuleCode = ruleCode };
            if (string.IsNullOrEmpty(ruleCode)) return set;

            DataTable raw = ExecuteQuery(
                "SELECT f.factor_code, f.category, f.name_text, fp.process_abbr, fp.level " +
                "FROM rule_factor f " +
                "JOIN rule_factor_process fp ON fp.rule_code=f.rule_code AND fp.factor_code=f.factor_code " +
                "WHERE f.rule_code=@rc AND f.is_active=1 " +
                "ORDER BY f.sort_no, fp.process_abbr",
                new Dictionary<string, object> { { "@rc", ruleCode } });

            foreach (DataRow r in raw.Rows)
            {
                set.Entries.Add(new WpqRuleEntry
                {
                    FactorCode = GetString(r["factor_code"]),
                    Category = GetString(r["category"]),
                    NameText = GetString(r["name_text"]),
                    ProcessAbbr = GetString(r["process_abbr"]),
                    Level = GetString(r["level"])
                });
            }
            return set;
        }
    }
}
