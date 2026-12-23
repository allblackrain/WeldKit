using System;
using System.Data;
using System.Windows.Controls;
using WeldKit.Application.Abstractions.Wpq;

namespace WeldKit.Presentation.Modules.Wpq
{
    /// <summary>
    /// 规则库只读展示页（NB/T 47014-2023 表5 / 表15）。
    /// 数据源与判定引擎共用 rule_* 四张表 —— 展示的就是判定实际使用的规则，不存在第二份。
    /// </summary>
    public partial class RuleBrowserView : UserControl
    {
        private readonly IWpqRuleRepository _rules;
        private bool _loading;

        public RuleBrowserView(IWpqRuleRepository rules)
        {
            if (rules == null) throw new ArgumentNullException("rules");
            _rules = rules;
            InitializeComponent();
            LoadRuleSets();
        }

        private void LoadRuleSets()
        {
            _loading = true;
            DataTable dt = _rules.GetRuleSets();
            cmbRuleSet.ItemsSource = dt.DefaultView;
            cmbRuleSet.DisplayMemberPath = "name";
            cmbRuleSet.SelectedValuePath = "rule_code";
            if (dt.Rows.Count > 0) cmbRuleSet.SelectedIndex = 0;
            _loading = false;
            LoadProcesses();
        }

        private void LoadProcesses()
        {
            if (cmbRuleSet.SelectedValue == null) return;
            string ruleCode = cmbRuleSet.SelectedValue.ToString();

            _loading = true;
            DataTable dt = _rules.GetProcesses(ruleCode);
            cmbProcess.ItemsSource = dt.DefaultView;
            cmbProcess.DisplayMemberPath = "name_cn";
            cmbProcess.SelectedValuePath = "abbr";
            if (dt.Rows.Count > 0) cmbProcess.SelectedIndex = 0;
            _loading = false;

            LoadFactors();
        }

        private void LoadFactors()
        {
            if (cmbRuleSet.SelectedValue == null || cmbProcess.SelectedValue == null) return;
            string ruleCode = cmbRuleSet.SelectedValue.ToString();
            string process = cmbProcess.SelectedValue.ToString();

            DataTable dt = _rules.GetFactors(ruleCode, process);
            dgv.ItemsSource = dt.DefaultView;

            string ruleName = cmbRuleSet.Text;
            string processName = cmbProcess.Text;
            lblSummary.Text = string.Format("{0} · {1}：{2} 项因素", ruleName, processName, dt.Rows.Count);
        }

        private void RuleSet_Changed(object sender, SelectionChangedEventArgs e)
        {
            if (_loading) return;
            LoadProcesses();
        }

        private void Process_Changed(object sender, SelectionChangedEventArgs e)
        {
            if (_loading) return;
            LoadFactors();
        }
    }
}
