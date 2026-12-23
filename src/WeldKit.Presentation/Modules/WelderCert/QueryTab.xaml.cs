using System;
using System.Collections.Generic;
using System.Data;
using System.Linq;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using WeldKit.Application.Abstractions.WelderCert;
using WeldKit.Application.Welding;
using WeldKit.Domain.WelderCert.Models;
using WeldKit.Domain.WelderCert.Rules;

namespace WeldKit.Presentation.Modules.WelderCert
{
    /// <summary>
    /// 资格查询 Tab —— 逐行复刻原 TSG Z6002 参考实现 的
    /// <c>Forms/MainForm.cs</c> 中 <c>panelQueryTop</c> / <c>splitQuery</c> / <c>txtQueryRecommend</c>
    /// 相关全部逻辑（<c>#region 资格查询</c>）。
    ///
    /// 精确查询（按各维度精确筛选）与覆盖查询（八维覆盖判定 + 智能推荐 + 资格覆盖分析/补考建议）
    /// 分别对应原版 <c>btnQuerySearchExact_Click</c> / <c>btnQuerySearchCoverage_Click</c>，
    /// 覆盖判定委托 <see cref="CoverageRuleService"/>（TSG Z6002-2026）。
    /// </summary>
    public sealed partial class QueryTab : UserControl, IRefreshable
    {
        private readonly IWelderCertRepository _repo;
        private readonly WelderQualificationService _qual;

        public QueryTab(IWelderCertRepository repo, WelderQualificationService qualService)
        {
            if (repo == null) throw new ArgumentNullException("repo");
            if (qualService == null) throw new ArgumentNullException("qualService");
            _repo = repo;
            _qual = qualService;

            InitializeComponent();
            LoadQueryCombos();
        }

        /// <summary>切回本 Tab 时刷新下拉数据源（对应原版切换时刷新），保留用户当前选择。</summary>
        public void RefreshData()
        {
            // 记住当前选择，重建下拉数据源后回填
            string welderSel = cmbQueryWelder.SelectedItem as string;
            string methodCode = GroupedControlHelper.GetSelectedCode(cmbQueryMethod);
            string materialCode = GroupedControlHelper.GetSelectedCode(cmbQueryMaterial);
            string materialSecondCode = GroupedControlHelper.GetSelectedCode(cmbQueryMaterialSecond);
            string positionCode = GroupedControlHelper.GetSelectedCode(cmbQueryPosition);
            string fillerCode = GroupedControlHelper.GetSelectedCode(cmbQueryFiller);
            int stackIdx = cmbQueryStackType.SelectedIndex;
            int backingIdx = cmbQueryBacking.SelectedIndex;
            int operatorIdx = cmbQueryOperatorType.SelectedIndex;

            LoadQueryCombos();

            if (welderSel != null && cmbQueryWelder.Items.Contains(welderSel))
                cmbQueryWelder.SelectedItem = welderSel;
            GroupedControlHelper.SetSelectedCode(cmbQueryMethod, methodCode);
            GroupedControlHelper.SetSelectedCode(cmbQueryMaterial, materialCode);
            GroupedControlHelper.SetSelectedCode(cmbQueryMaterialSecond, materialSecondCode);
            GroupedControlHelper.SetSelectedCode(cmbQueryPosition, positionCode);
            GroupedControlHelper.SetSelectedCode(cmbQueryFiller, fillerCode);
            if (stackIdx > 0 && cmbQueryStackType.Items.Count > stackIdx) cmbQueryStackType.SelectedIndex = stackIdx;
            if (backingIdx > 0 && cmbQueryBacking.Items.Count > backingIdx) cmbQueryBacking.SelectedIndex = backingIdx;
            if (operatorIdx > 0 && cmbQueryOperatorType.Items.Count > operatorIdx) cmbQueryOperatorType.SelectedIndex = operatorIdx;

            ApplyOperatorTypeState();
        }

        #region 下拉装载（对应原版 LoadQueryCombos）

        private void LoadQueryCombos()
        {
            // 焊工下拉
            cmbQueryWelder.Items.Clear();
            cmbQueryWelder.Items.Add("-- 全部 --");
            foreach (var w in _repo.GetAllWelders())
                cmbQueryWelder.Items.Add(string.Format("{0} (ID:{1})", w.Name, w.Id));
            cmbQueryWelder.SelectedIndex = 0;

            // 焊接方法下拉（按电弧焊/气焊/螺柱焊/固相焊分组）
            GroupedControlHelper.FillGrouped(cmbQueryMethod, _repo.GetWeldMethods(),
                CodeGroupHelper.GetMethodGroup, false, "-- 全部 --");

            // 母材类别下拉（按母材种类分组）
            GroupedControlHelper.FillGrouped(cmbQueryMaterial, _repo.GetMaterialCategories(),
                CodeGroupHelper.GetMaterialGroup, false, "-- 全部 --");

            // 异类别(异种钢)第二材料下拉：默认禁用，勾选"异类别"后启用
            GroupedControlHelper.FillGrouped(cmbQueryMaterialSecond, _repo.GetMaterialCategories(),
                CodeGroupHelper.GetMaterialGroup, false, "-- 不适用 --");
            cmbQueryMaterialSecond.IsEnabled = false;
            chkQueryDissimilar.IsChecked = false;

            // 焊缝位置下拉（按板材对接/管材对接/角焊缝等类别分组）
            GroupedControlHelper.FillGrouped(cmbQueryPosition,
                CodeGroupHelper.WithPositionCategory(_repo.GetTestPiecePositionsWithCategory()),
                CodeGroupHelper.GetPositionGroup, false, "-- 全部 --");

            // 填充金属类别下拉
            GroupedControlHelper.FillGrouped(cmbQueryFiller, _repo.GetFillerMetalCategories(),
                CodeGroupHelper.GetFillerGroup, true, "-- 全部 --");

            // 堆焊类型下拉（焊缝类型已移除：对接/角接等信息由焊缝位置表达）
            cmbQueryStackType.Items.Clear();
            cmbQueryStackType.Items.Add("-- 全部 --");
            cmbQueryStackType.Items.Add("耐蚀堆焊(NS)");
            cmbQueryStackType.Items.Add("耐磨堆焊(NM)");
            cmbQueryStackType.SelectedIndex = 0;

            // 是否带衬垫下拉
            cmbQueryBacking.Items.Clear();
            cmbQueryBacking.Items.Add("-- 全部 --");
            cmbQueryBacking.Items.Add("不带衬垫");
            cmbQueryBacking.Items.Add("带衬垫");
            cmbQueryBacking.SelectedIndex = 0;

            // 操作类型下拉
            cmbQueryOperatorType.Items.Clear();
            cmbQueryOperatorType.Items.Add("-- 全部 --");
            cmbQueryOperatorType.Items.Add("手工焊");
            cmbQueryOperatorType.Items.Add("机动焊");
            cmbQueryOperatorType.Items.Add("自动焊");
            cmbQueryOperatorType.SelectedIndex = 0;

            // 初始化操作类型联动的控件可用状态
            ApplyOperatorTypeState();
        }

        /// <summary>根据操作类型联动屏蔽控件：机动焊/自动焊 的母材类别/牌号、焊缝厚度、管材外径、异类别在覆盖规则中为"不限"，予以禁用</summary>
        private void ApplyOperatorTypeState()
        {
            bool machine = IsMachineQuery();
            // 母材类别/牌号、焊缝厚度、管材外径：机器操作工时"不限"，屏蔽编辑
            cmbQueryMaterial.IsEnabled = !machine;
            lblQueryMaterial.IsEnabled = !machine;
            txtQueryMaterialGrade.IsEnabled = !machine;
            lblQueryMaterialGrade.IsEnabled = !machine;
            txtQueryThickness.IsEnabled = !machine;
            lblQueryThickness.IsEnabled = !machine;
            txtQueryDiameter.IsEnabled = !machine;
            lblQueryDiameter.IsEnabled = !machine;
            // 异类别：机器操作工覆盖任意材料类别，屏蔽
            chkQueryDissimilar.IsEnabled = !machine;
            // 异类别材料：机器模式恒禁用；手工/全部模式随复选框
            cmbQueryMaterialSecond.IsEnabled = !machine && chkQueryDissimilar.IsChecked == true;
            lblQueryMaterialSecond.IsEnabled = cmbQueryMaterialSecond.IsEnabled;
            // 机器模式：清空这些"不限"维度的值，避免灰显仍带值造成误解
            if (machine)
            {
                cmbQueryMaterial.SelectedIndex = 0;
                txtQueryMaterialGrade.Text = "";
                txtQueryThickness.Text = "";
                txtQueryDiameter.Text = "";
                chkQueryDissimilar.IsChecked = false;
                cmbQueryMaterialSecond.SelectedIndex = 0;
            }
        }

        /// <summary>是否选择了机动焊/自动焊（材料/厚度/外径在覆盖规则中为"不限"）</summary>
        private bool IsMachineQuery()
        {
            if (cmbQueryOperatorType.SelectedIndex <= 0) return false;
            var s = (cmbQueryOperatorType.SelectedItem as string) ?? "";
            return s.Contains("机动焊") || s.Contains("自动焊");
        }

        private void CmbQueryOperatorType_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            ApplyOperatorTypeState();
        }

        /// <summary>组合查询的母材类别：勾选异类别时返回 "主/第二"（如 FeⅡ/FeⅣ），否则返回单一类别或空</summary>
        private string GetCombinedQueryMaterial()
        {
            string primary = cmbQueryMaterial.SelectedIndex > 0 ? GroupedControlHelper.GetSelectedCode(cmbQueryMaterial) : null;
            string second = chkQueryDissimilar.IsChecked == true && cmbQueryMaterialSecond.SelectedIndex > 0
                ? GroupedControlHelper.GetSelectedCode(cmbQueryMaterialSecond) : null;
            if (string.IsNullOrEmpty(second)) return primary;
            return string.IsNullOrEmpty(primary) ? second : primary + "/" + second;
        }

        private void ChkQueryDissimilar_CheckedChanged(object sender, RoutedEventArgs e)
        {
            ApplyOperatorTypeState();
            if (chkQueryDissimilar.IsChecked != true)
                cmbQueryMaterialSecond.SelectedIndex = 0;
        }

        #endregion

        #region 牌号反查（对应原版 ResolveGrade / *_Leave）

        private void TxtQueryMaterialGrade_LostKeyboardFocus(object sender, KeyboardFocusChangedEventArgs e)
        {
            ResolveGrade(txtQueryMaterialGrade, cmbQueryMaterial, LookupMaterial);
        }

        private void TxtQueryFillerGrade_LostKeyboardFocus(object sender, KeyboardFocusChangedEventArgs e)
        {
            ResolveGrade(txtQueryFillerGrade, cmbQueryFiller, LookupFiller);
        }

        private CategoryRow LookupMaterial(string grade) { return _qual.LookupMaterialCategory(grade); }

        private CategoryRow LookupFiller(string grade) { return _qual.LookupFillerCategory(grade); }

        /// <summary>按牌号反查类别并回填下拉；命中标浅绿、未命中标浅粉（对应原版 BackColor）。</summary>
        private void ResolveGrade(TextBox box, ComboBox combo, Func<string, CategoryRow> finder)
        {
            string g = box.Text.Trim();
            if (string.IsNullOrEmpty(g))
            {
                box.ClearValue(Control.BackgroundProperty);
                return;
            }
            var row = finder(g);
            if (row != null)
            {
                GroupedControlHelper.SetSelectedCode(combo, row.Code);
                box.Background = new SolidColorBrush(Color.FromRgb(0x90, 0xEE, 0x90));   // LightGreen
            }
            else
            {
                box.Background = new SolidColorBrush(Color.FromRgb(0xFF, 0xB6, 0xC1));   // LightPink
            }
        }

        #endregion

        #region 精确查询（对应原版 btnQuerySearchExact_Click）

        private void BtnQuerySearchExact_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                RunExactSearch();
            }
            catch (Exception ex)
            {
                MessageBox.Show("查询失败：" + ex.Message, "错误", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private void RunExactSearch()
        {
            string method = GroupedControlHelper.GetSelectedCode(cmbQueryMethod);
            string material = GetCombinedQueryMaterial();
            string position = GroupedControlHelper.GetSelectedCode(cmbQueryPosition);
            string filler = GroupedControlHelper.GetSelectedCode(cmbQueryFiller);
            string operatorType = GetSelectedOperatorType();

            // 按牌号反查类别代号（牌号输入优先于下拉选择；异类别查询时不适用，避免覆盖组合值）
            if (chkQueryDissimilar.IsChecked != true && !string.IsNullOrWhiteSpace(txtQueryMaterialGrade.Text))
            {
                var m = LookupMaterial(txtQueryMaterialGrade.Text.Trim());
                if (m != null) material = m.Code;
            }
            if (!string.IsNullOrWhiteSpace(txtQueryFillerGrade.Text))
            {
                var f = LookupFiller(txtQueryFillerGrade.Text.Trim());
                if (f != null) filler = f.Code;
            }

            // 机动焊/自动焊：材料/厚度/外径在覆盖规则中为"不限"，查询时忽略材料维度
            if (CoverageRuleService.IsMachineOperator(operatorType)) material = null;

            // 精确查询：各字段精确相等匹配（含操作类型）
            var quals = _repo.SearchQualifications(method, material, position, filler, operatorType);

            if (cmbQueryWelder.SelectedIndex > 0)
            {
                int welderId = ParseWelderId(cmbQueryWelder.SelectedItem as string);
                quals = quals.Where(q => q.WelderId == welderId).ToList();
            }

            // 精确模式：厚度/外径按文本相等，衬垫/堆焊类型按精确分类
            string thk = txtQueryThickness.Text.Trim();
            string dia = txtQueryDiameter.Text.Trim();
            if (!string.IsNullOrEmpty(thk))
                quals = quals.Where(q => string.Equals((q.WeldMetalThickness ?? "").Trim(), thk, StringComparison.OrdinalIgnoreCase)).ToList();
            if (!string.IsNullOrEmpty(dia))
                quals = quals.Where(q => string.Equals((q.OuterDiameter ?? "").Trim(), dia, StringComparison.OrdinalIgnoreCase)).ToList();
            if (cmbQueryBacking.SelectedIndex > 0)
            {
                bool withBacking = cmbQueryBacking.SelectedIndex == 2;
                quals = quals.Where(q => (q.Backing ?? "").Contains("带衬垫") == withBacking).ToList();
            }
            // 堆焊类型 / 堆焊母材厚度
            if (cmbQueryStackType.SelectedIndex > 0)
            {
                string stack = cmbQueryStackType.SelectedIndex == 1 ? "NS" : "NM";
                quals = quals.Where(q => string.Equals(q.StackType ?? "", stack, StringComparison.OrdinalIgnoreCase)).ToList();
            }
            string stackThk = txtQueryStackThickness.Text.Trim();
            if (!string.IsNullOrEmpty(stackThk))
                quals = quals.Where(q => string.Equals(q.StackThickness ?? "", stackThk, StringComparison.OrdinalIgnoreCase)).ToList();

            DisplayQualifications(quals, method, material, position, null);
        }

        #endregion

        #region 覆盖查询（对应原版 btnQuerySearchCoverage_Click）

        private void BtnQuerySearchCoverage_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                RunCoverageSearch();
            }
            catch (Exception ex)
            {
                MessageBox.Show("查询失败：" + ex.Message, "错误", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private void RunCoverageSearch()
        {
            string method = GroupedControlHelper.GetSelectedCode(cmbQueryMethod);
            string material = GetCombinedQueryMaterial();
            string position = GroupedControlHelper.GetSelectedCode(cmbQueryPosition);
            string filler = GroupedControlHelper.GetSelectedCode(cmbQueryFiller);
            string operatorType = GetSelectedOperatorType();

            if (chkQueryDissimilar.IsChecked != true && !string.IsNullOrWhiteSpace(txtQueryMaterialGrade.Text))
            {
                var m = LookupMaterial(txtQueryMaterialGrade.Text.Trim());
                if (m != null) material = m.Code;
            }
            if (!string.IsNullOrWhiteSpace(txtQueryFillerGrade.Text))
            {
                var f = LookupFiller(txtQueryFillerGrade.Text.Trim());
                if (f != null) filler = f.Code;
            }

            // 机动焊/自动焊：材料为"不限"，忽略材料维度（位置/填充金属仍参与判定）
            if (CoverageRuleService.IsMachineOperator(operatorType)) material = null;

            // 覆盖查询：材料/位置不在 SQL 中预设（覆盖关系可能跨类别），交由 CoverageRuleService 判定
            var candidates = _repo.SearchQualifications(method, null, null, filler, operatorType);

            if (cmbQueryWelder.SelectedIndex > 0)
            {
                int welderId = ParseWelderId(cmbQueryWelder.SelectedItem as string);
                candidates = candidates.Where(q => q.WelderId == welderId).ToList();
            }

            var req = new CoverageRequirement
            {
                Method = method,
                Material = material,
                Position = position,
                Thickness = txtQueryThickness.Text.Trim(),
                Diameter = txtQueryDiameter.Text.Trim(),
                Filler = filler,
                StackType = cmbQueryStackType.SelectedIndex == 1 ? "NS"
                          : cmbQueryStackType.SelectedIndex == 2 ? "NM" : null
            };

            var quals = candidates
                .Where(q => CoverageRuleService.CheckCoverage(q, req, operatorType))
                .ToList();

            // 衬垫/堆焊母材厚度作为覆盖语义下的附加精确约束（堆焊类型由 CheckStackCoverage 判定）
            if (cmbQueryBacking.SelectedIndex > 0)
            {
                bool withBacking = cmbQueryBacking.SelectedIndex == 2;
                quals = quals.Where(q => (q.Backing ?? "").Contains("带衬垫") == withBacking).ToList();
            }
            string stackThk = txtQueryStackThickness.Text.Trim();
            if (!string.IsNullOrEmpty(stackThk))
                quals = quals.Where(q => string.Equals(q.StackThickness ?? "", stackThk, StringComparison.OrdinalIgnoreCase)).ToList();

            // 逐项不通过原因（八维覆盖诊断，来自 WelderQualificationService.FindWithDiagnosis）
            var diagnosis = BuildDiagnosis(req, operatorType, candidates);

            DisplayQualifications(quals, method, material, position, diagnosis);
        }

        /// <summary>对候选资格逐项给出八维覆盖的不通过原因（仅保留未覆盖项，供结果区展示）。</summary>
        private List<QualificationMatchDiagnosis> BuildDiagnosis(
            CoverageRequirement req, string operatorType, List<WeldingQualification> candidates)
        {
            if (candidates == null || candidates.Count == 0) return null;
            var ids = new HashSet<int>(candidates.Select(c => c.Id));
            var all = _qual.FindWithDiagnosis(req, operatorType);
            if (all == null) return null;
            return all.Where(d => d.Qualification != null && !d.Covered && ids.Contains(d.Qualification.Id)).ToList();
        }

        #endregion

        #region 结果展示与推荐（对应原版 DisplayQualifications / GenerateRecommendations）

        /// <summary>把资格列表展示到结果表，并生成推荐/覆盖分析。</summary>
        private void DisplayQualifications(List<WeldingQualification> quals, string method, string material,
            string position, List<QualificationMatchDiagnosis> diagnosis)
        {
            var dt = new DataTable();
            dt.Columns.Add("ID", typeof(int));
            dt.Columns.Add("焊工ID", typeof(int));
            dt.Columns.Add("焊工姓名", typeof(string));
            dt.Columns.Add("考试项目代号", typeof(string));
            dt.Columns.Add("焊接方法", typeof(string));
            dt.Columns.Add("材料类别", typeof(string));
            dt.Columns.Add("试件位置", typeof(string));
            dt.Columns.Add("衬垫", typeof(string));
            dt.Columns.Add("焊缝厚度", typeof(string));
            dt.Columns.Add("外径", typeof(string));
            dt.Columns.Add("填充金属", typeof(string));
            dt.Columns.Add("工艺因素", typeof(string));
            dt.Columns.Add("考试日期", typeof(string));
            dt.Columns.Add("发证日期", typeof(string));
            dt.Columns.Add("有效期至", typeof(string));
            dt.Columns.Add("考试结果", typeof(string));
            dt.Columns.Add("考试机构", typeof(string));
            dt.Columns.Add("证书编号", typeof(string));

            foreach (var q in quals)
            {
                dt.Rows.Add(q.Id, q.WelderId, q.WelderName, q.ProjectCode, q.WeldMethod,
                    q.MaterialCategory, q.TestPiecePosition, q.Backing,
                    q.WeldMetalThickness, q.OuterDiameter, q.FillerMetalCategory,
                    q.WeldingProcessFactor,
                    q.ExamDate?.ToString("yyyy-MM-dd") ?? "",
                    q.CertIssueDate?.ToString("yyyy-MM-dd") ?? "",
                    q.CertExpireDate?.ToString("yyyy-MM-dd") ?? "",
                    q.ExamResult, q.ExamInstitution, q.CertificateNo);
            }

            dgvQualifications.ItemsSource = dt.DefaultView;

            GenerateRecommendations(method, material, position, quals, diagnosis);
        }

        /// <summary>
        /// 生成"查询结果与推荐考试代号"文本（对应原版 GenerateRecommendations）：
        /// 未找到时按 TSG Z6002-2026 附件A 推荐考试代号；找到时给出已有资格覆盖分析并提示 6G 补考建议。
        /// 覆盖查询下追加"逐项不通过原因"诊断段（来自 FindWithDiagnosis）。
        /// </summary>
        private void GenerateRecommendations(string method, string material, string position,
            List<WeldingQualification> existing, List<QualificationMatchDiagnosis> diagnosis)
        {
            var sb = new StringBuilder();

            if (existing.Count == 0)
            {
                sb.AppendLine("⚠️ 未找到符合条件的焊工资格记录！");
                sb.AppendLine();
                sb.AppendLine("📋 推荐考试代号（根据TSG Z6002-2026附件A）：");
                sb.AppendLine("═══════════════════════════════════════════");
                sb.AppendLine();

                if (!string.IsNullOrEmpty(method))
                {
                    sb.AppendLine(string.Format("【焊接方法】{0} - {1}", method, GetValueOrDefault(CodeBuilderService.WeldMethods, method, "")));
                    sb.AppendLine();

                    // 推荐手工焊考试代号
                    sb.AppendLine("▸ 手工焊焊工推荐考试代号：");
                    sb.AppendLine("  格式: 焊接方法-材料类别-试件位置(衬垫)-焊缝厚度/外径-填充金属-工艺因素");
                    sb.AppendLine();

                    var mats = string.IsNullOrEmpty(material) ? new[] { "FeⅠ", "FeⅡ", "FeⅢ", "FeⅣ" } : new[] { material };
                    var positions = string.IsNullOrEmpty(position) ? new[] { "6G", "5G", "2G" } : new[] { position };

                    foreach (var mat in mats)
                    {
                        foreach (var pos in positions)
                        {
                            sb.AppendLine(string.Format("  {0}-{1}-{2}-t≥12-Fef3J", method, mat, pos));
                        }
                    }

                    sb.AppendLine();
                    sb.AppendLine("▸ 机动焊/自动焊焊工推荐考试代号：");
                    sb.AppendLine("  格式: 焊接方法-试件位置(衬垫)-工艺因素");
                    sb.AppendLine();
                    foreach (var pos in positions)
                    {
                        sb.AppendLine(string.Format("  {0}-{1}-06", method, pos));
                    }
                }
                else
                {
                    sb.AppendLine("请先选择焊接方法以获取推荐考试代号。");
                }
            }
            else
            {
                sb.AppendLine(string.Format("✅ 找到 {0} 条符合条件的资格记录。", existing.Count));
                sb.AppendLine();

                // 分析已有资格覆盖情况
                var methods = existing.Select(q => q.WeldMethod).Distinct().ToList();
                sb.AppendLine("📊 已有资格覆盖分析：");
                sb.AppendLine("═══════════════════════════════════════════");
                foreach (var m in methods)
                {
                    var methodQuals = existing.Where(q => q.WeldMethod == m).ToList();
                    sb.AppendLine(string.Format("\n【{0}】共 {1} 项资格：", m, methodQuals.Count));
                    foreach (var q in methodQuals)
                    {
                        sb.AppendLine(string.Format("  • {0} (材料:{1}, 位置:{2})", q.ProjectCode, q.MaterialCategory, q.TestPiecePosition));
                    }
                }

                // 检查是否有6G资格（覆盖所有位置）
                var has6G = existing.Any(q => (q.TestPiecePosition ?? "").Contains("6G"));
                if (!has6G)
                {
                    sb.AppendLine();
                    sb.AppendLine("💡 建议：当前缺少6G位置资格，建议考取6G资格以覆盖所有焊接位置。");
                }
            }

            // 覆盖查询：追加逐项不通过原因诊断（八维覆盖）
            if (diagnosis != null && diagnosis.Count > 0)
            {
                sb.AppendLine();
                sb.AppendLine("🔎 未通过项诊断（逐项覆盖不通过原因）：");
                sb.AppendLine("═══════════════════════════════════════════");
                int shown = 0;
                foreach (var d in diagnosis)
                {
                    if (shown >= 20)
                    {
                        sb.AppendLine(string.Format("  …（其余 {0} 项略）", diagnosis.Count - shown));
                        break;
                    }
                    sb.AppendLine(string.Format("  • {0}（焊工：{1}）",
                        d.Qualification.ProjectCode, d.Qualification.WelderName));
                    if (d.RejectReasons != null && d.RejectReasons.Count > 0)
                        sb.AppendLine("      未通过：" + string.Join("、", d.RejectReasons));
                    shown++;
                }
            }

            txtQueryRecommend.Text = sb.ToString();
        }

        #endregion

        #region 重置（对应原版 btnQueryReset_Click）

        private void BtnQueryReset_Click(object sender, RoutedEventArgs e)
        {
            cmbQueryWelder.SelectedIndex = 0;
            cmbQueryMethod.SelectedIndex = 0;
            cmbQueryMaterial.SelectedIndex = 0;
            chkQueryDissimilar.IsChecked = false;
            cmbQueryMaterialSecond.SelectedIndex = 0;
            txtQueryMaterialGrade.Text = "";
            cmbQueryPosition.SelectedIndex = 0;
            txtQueryThickness.Text = "";
            txtQueryDiameter.Text = "";
            cmbQueryFiller.SelectedIndex = 0;
            txtQueryFillerGrade.Text = "";
            cmbQueryStackType.SelectedIndex = 0;
            txtQueryStackThickness.Text = "";
            cmbQueryBacking.SelectedIndex = 0;
            RunExactSearch();
        }

        #endregion

        #region 取值辅助

        private string GetSelectedOperatorType()
        {
            return cmbQueryOperatorType.SelectedIndex > 0 ? (cmbQueryOperatorType.SelectedItem as string) : null;
        }

        private static int ParseWelderId(string welderStr)
        {
            int idx = welderStr.IndexOf("ID:", StringComparison.Ordinal);
            return int.Parse(welderStr.Substring(idx + 3).TrimEnd(')'));
        }

        /// <summary>与原版 DictExt.GetValueOrDefault 等价的字典取值。</summary>
        private static string GetValueOrDefault(Dictionary<string, string> dict, string key, string defaultValue)
        {
            string val;
            return dict != null && key != null && dict.TryGetValue(key, out val) ? val : defaultValue;
        }

        #endregion
    }
}
