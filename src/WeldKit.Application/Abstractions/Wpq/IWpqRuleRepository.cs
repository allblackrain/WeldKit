using System.Data;
using WeldKit.Domain.Wpq.Rules;

namespace WeldKit.Application.Abstractions.Wpq
{
    /// <summary>
    /// 规则库只读查询（NB/T 47014-2023 表5 / 表15 专用评定因素）。
    /// 规则以数据形式存放（rule_set / rule_process / rule_factor / rule_factor_process），
    /// 供「规则库」页展示，并作为判定器的数据源。
    /// </summary>
    public interface IWpqRuleRepository
    {
        /// <summary>规则集清单（TB5 表5 / TB15 表15）。</summary>
        DataTable GetRuleSets();

        /// <summary>该规则集涉及的焊接方法（表5 10 种、表15 7 种）。</summary>
        DataTable GetProcesses(string ruleCode);

        /// <summary>某方法下该规则集的全部因素（含级别，多级别合并为 重要+补加 形式）。</summary>
        DataTable GetFactors(string ruleCode, string processAbbr);

        /// <summary>加载规则集为 Domain 模型，供判定器（Validator）使用。</summary>
        WpqRuleSet GetRuleSet(string ruleCode);
    }
}
