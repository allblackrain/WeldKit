using System;
using System.Collections.Generic;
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
    /// 考试项目构建器 Tab —— 逐行复刻原 TSG Z6002 参考实现 的
    /// <c>Forms/MainForm.cs</c> 中 <c>panelBuilderMain</c> / <c>txtBuilderResult</c> /
    /// <c>txtBuilderExplanation</c> 相关全部逻辑（<c>#region 代号构建器</c>）。
    ///
    /// 按操作类型/焊接方法/材料类别(含异类别)/试件位置/衬垫/厚度/外径/填充金属/工艺因素生成
    /// 考试项目代号（委托 <see cref="CodeBuilderService.BuildCode"/>），并给出代号构成说明与覆盖规则摘要。
    /// </summary>
    public sealed partial class BuilderTab : UserControl, IRefreshable
    {
        private readonly IWelderCertRepository _repo;
        private readonly WelderQualificationService _qual;

        public BuilderTab(IWelderCertRepository repo, WelderQualificationService qualService)
        {
            if (repo == null) throw new ArgumentNullException("repo");
            if (qualService == null) throw new ArgumentNullException("qualService");
            _repo = repo;
            _qual = qualService;

            InitializeComponent();
            LoadBuilderCombos();
        }

        /// <summary>切回本 Tab 时刷新下拉数据源（对应原版切换时刷新），保留用户当前选择。</summary>
        public void RefreshData()
        {
            string methodCode = GroupedControlHelper.GetSelectedCode(cmbBuilderMethod);
            string positionCode = GroupedControlHelper.GetSelectedCode(cmbBuilderPosition);
            string materialCode = GroupedControlHelper.GetSelectedCode(cmbBuilderMaterial);
            string materialSecondCode = GroupedControlHelper.GetSelectedCode(cmbBuilderMaterialSecond);
            string fillerCode = GroupedControlHelper.GetSelectedCode(cmbBuilderFiller);
            string factors = GroupedControlHelper.GetCheckedCodes(clbBuilderFactor);
            bool dissimilar = chkBuilderDissimilar.IsChecked == true;

            LoadBuilderCombos();

            GroupedControlHelper.SetSelectedCode(cmbBuilderMethod, methodCode);
            GroupedControlHelper.SetSelectedCode(cmbBuilderPosition, positionCode);
            GroupedControlHelper.SetSelectedCode(cmbBuilderMaterial, materialCode);
            GroupedControlHelper.SetSelectedCode(cmbBuilderMaterialSecond, materialSecondCode);
            GroupedControlHelper.SetSelectedCode(cmbBuilderFiller, fillerCode);
            chkBuilderDissimilar.IsChecked = dissimilar;
            GroupedControlHelper.SetCheckedCodes(clbBuilderFactor, factors);
            ApplyBuilderTypeState();
        }

        #region 下拉装载（对应原版 LoadBuilderCombos）

        private void LoadBuilderCombos()
        {
            // 焊接方法（按电弧焊/气焊/螺柱焊/固相焊分组）
            GroupedControlHelper.FillGrouped(cmbBuilderMethod, CodeBuilderService.WeldMethods,
                CodeGroupHelper.GetMethodGroup);
            SelectFirstLeaf(cmbBuilderMethod);

            // 材料类别（按母材种类分组）
            GroupedControlHelper.FillGrouped(cmbBuilderMaterial, CodeBuilderService.MaterialCategories,
                CodeGroupHelper.GetMaterialGroup, false, "-- 不适用 --");

            // 异类别第二材料
            GroupedControlHelper.FillGrouped(cmbBuilderMaterialSecond, CodeBuilderService.MaterialCategories,
                CodeGroupHelper.GetMaterialGroup, false, "-- 不适用 --");
            cmbBuilderMaterialSecond.IsEnabled = false;
            chkBuilderDissimilar.IsChecked = false;

            // 试件位置（按试件类型分组；数据源：SQLite TestPiecePositions 表，保留板/管/角焊/管板条目）
            GroupedControlHelper.FillGrouped(cmbBuilderPosition,
                CodeGroupHelper.WithPositionCategory(_repo.GetTestPiecePositionsWithCategory()),
                CodeGroupHelper.GetPositionGroup);
            SelectFirstLeaf(cmbBuilderPosition);

            // 填充金属（按种类+焊条/焊丝分组）
            GroupedControlHelper.FillGrouped(cmbBuilderFiller, CodeBuilderService.FillerMetalCategories,
                CodeGroupHelper.GetFillerGroup, true, "-- 不适用 --");

            // 焊接工艺因素（按手工焊/机动焊/自动焊分组）
            GroupedControlHelper.FillGroupedChecked(clbBuilderFactor, CodeBuilderService.WeldingProcessFactors,
                CodeGroupHelper.GetFactorGroup);

            // 操作类型（手工焊=0，机动焊/自动焊>0）
            cmbBuilderType.Items.Clear();
            cmbBuilderType.Items.Add("手工焊");
            cmbBuilderType.Items.Add("机动焊");
            cmbBuilderType.Items.Add("自动焊");
            cmbBuilderType.SelectedIndex = 0;

            // 堆焊类型
            cmbBuilderStackType.Items.Clear();
            cmbBuilderStackType.Items.Add("— 无 —");
            cmbBuilderStackType.Items.Add("耐蚀堆焊(NS)");
            cmbBuilderStackType.Items.Add("耐磨堆焊(NM)");
            cmbBuilderStackType.SelectedIndex = 0;

            // 依据默认操作类型(手工焊)初始化联动状态
            ApplyBuilderTypeState();
        }

        private void ChkBuilderDissimilar_CheckedChanged(object sender, RoutedEventArgs e)
        {
            ApplyBuilderTypeState();
            if (chkBuilderDissimilar.IsChecked != true)
                cmbBuilderMaterialSecond.SelectedIndex = 0;
        }

        /// <summary>根据构建器操作类型联动屏蔽控件：机动焊/自动焊 只取"焊接方法-试件位置-工艺因素"三段，材料/厚度/外径/填充金属/堆焊均为"不限"，予以禁用</summary>
        private void ApplyBuilderTypeState()
        {
            bool machine = cmbBuilderType.SelectedIndex > 0;   // 手工焊=0，机动焊/自动焊>0
            // 材料维度（机器操作工为"不限"）
            cmbBuilderMaterial.IsEnabled = !machine;
            lblBuilderMaterial.IsEnabled = !machine;
            chkBuilderDissimilar.IsEnabled = !machine;
            cmbBuilderMaterialSecond.IsEnabled = !machine && chkBuilderDissimilar.IsChecked == true;
            lblBuilderMaterialSecond.IsEnabled = cmbBuilderMaterialSecond.IsEnabled;
            txtBuilderMaterialGrade.IsEnabled = !machine;
            lblBuilderMaterialGrade.IsEnabled = !machine;
            // 尺寸维度
            txtBuilderThickness.IsEnabled = !machine;
            lblBuilderThickness.IsEnabled = !machine;
            txtBuilderDiameter.IsEnabled = !machine;
            lblBuilderDiameter.IsEnabled = !machine;
            // 填充金属维度（机器操作工为"不限"，禁用）
            cmbBuilderFiller.IsEnabled = !machine;
            lblBuilderFiller.IsEnabled = !machine;
            txtBuilderFillerGrade.IsEnabled = !machine;
            lblBuilderFillerGrade.IsEnabled = !machine;
            // 堆焊维度（机器操作工方法段含堆焊——保持可编辑）
            cmbBuilderStackType.IsEnabled = true;
            lblBuilderStackType.IsEnabled = true;
            txtBuilderStackThickness.IsEnabled = true;
            lblBuilderStackThickness.IsEnabled = true;
            // 复位"不限"维度的值，避免灰显仍带值造成误解
            if (machine)
            {
                cmbBuilderMaterial.SelectedIndex = 0;
                txtBuilderMaterialGrade.Text = "";
                chkBuilderDissimilar.IsChecked = false;
                cmbBuilderMaterialSecond.SelectedIndex = 0;
                txtBuilderThickness.Text = "";
                txtBuilderDiameter.Text = "";
                cmbBuilderFiller.SelectedIndex = 0;
                txtBuilderFillerGrade.Text = "";
            }
        }

        private void CmbBuilderType_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            ApplyBuilderTypeState();
        }

        #endregion

        #region 牌号反查（对应原版 ResolveGrade / *_Leave）

        private void TxtBuilderMaterialGrade_LostKeyboardFocus(object sender, KeyboardFocusChangedEventArgs e)
        {
            ResolveGrade(txtBuilderMaterialGrade, cmbBuilderMaterial, LookupMaterial);
        }

        private void TxtBuilderFillerGrade_LostKeyboardFocus(object sender, KeyboardFocusChangedEventArgs e)
        {
            ResolveGrade(txtBuilderFillerGrade, cmbBuilderFiller, LookupFiller);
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

        #region 生成代号（对应原版 btnBuilderGenerate_Click）

        private void BtnBuilderGenerate_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                string bMat = GroupedControlHelper.GetSelectedCode(cmbBuilderMaterial) ?? "";
                string bMat2 = chkBuilderDissimilar.IsChecked == true
                    ? (GroupedControlHelper.GetSelectedCode(cmbBuilderMaterialSecond) ?? "") : "";
                if (!string.IsNullOrEmpty(bMat2)) bMat = string.IsNullOrEmpty(bMat) ? bMat2 : bMat + "/" + bMat2;

                var code = new TestProjectCode
                {
                    OperatorType = (cmbBuilderType.SelectedItem as string) ?? "手工焊",
                    WeldMethod = GroupedControlHelper.GetSelectedCode(cmbBuilderMethod),
                    MaterialCategory = bMat,
                    TestPiecePosition = GroupedControlHelper.GetSelectedCode(cmbBuilderPosition),
                    HasBacking = chkBuilderBacking.IsChecked == true,
                    WeldMetalThickness = txtBuilderThickness.Text.Trim(),
                    OuterDiameter = txtBuilderDiameter.Text.Trim(),
                    FillerMetalCategory = GroupedControlHelper.GetSelectedCode(cmbBuilderFiller) ?? "",
                    WeldingProcessFactor = GetSelectedFactors(),
                    StackType = cmbBuilderStackType.SelectedIndex == 1 ? "NS" : cmbBuilderStackType.SelectedIndex == 2 ? "NM" : "",
                    StackThickness = txtBuilderStackThickness.Text.Trim()
                };

                string result = CodeBuilderService.BuildCode(code);
                txtBuilderResult.Text = result;

                // 生成说明
                var sb = new StringBuilder();
                sb.AppendLine("═══════════════════════════════════════════════════");
                sb.AppendLine("  考试项目代号构成说明（TSG Z6002-2026 附件A A9条）");
                sb.AppendLine("═══════════════════════════════════════════════════");
                sb.AppendLine();

                if (code.OperatorType == "手工焊")
                {
                    sb.AppendLine("手工焊焊工格式: ①-②-③-④/⑤-⑥-⑦");
                    sb.AppendLine();
                    string methodDisp = code.WeldMethod + (string.IsNullOrEmpty(code.StackType) ? "" : string.Format("({0}{1})", code.StackType, code.StackThickness));
                    sb.AppendLine(string.Format("① 焊接方法: {0} ({1})", methodDisp, GetValueOrDefault(CodeBuilderService.WeldMethods, code.WeldMethod, "")));
                    if (!string.IsNullOrEmpty(code.MaterialCategory))
                    {
                        var matDesc = new StringBuilder();
                        foreach (var mp in code.MaterialCategory.Split('/'))
                        {
                            if (matDesc.Length > 0) matDesc.Append("/");
                            matDesc.Append(GetValueOrDefault(CodeBuilderService.MaterialCategories, mp.Trim(), mp.Trim()));
                        }
                        sb.AppendLine(string.Format("② 材料类别: {0} ({1})", code.MaterialCategory, matDesc));
                    }
                    string posDesc = code.TestPiecePosition + (code.HasBacking ? "(K)" : "");
                    sb.AppendLine(string.Format("③ 试件位置: {0} ({1})", posDesc, GetValueOrDefault(CodeBuilderService.TestPiecePositions, code.TestPiecePosition, "")));
                    if (!string.IsNullOrEmpty(code.WeldMetalThickness))
                        sb.AppendLine(string.Format("④ 焊缝金属厚度: {0}", code.WeldMetalThickness));
                    if (!string.IsNullOrEmpty(code.OuterDiameter))
                        sb.AppendLine(string.Format("⑤ 外径: {0}", code.OuterDiameter));
                    if (!string.IsNullOrEmpty(code.FillerMetalCategory))
                        sb.AppendLine(string.Format("⑥ 填充金属: {0} ({1})", code.FillerMetalCategory, GetValueOrDefault(CodeBuilderService.FillerMetalCategories, code.FillerMetalCategory, "")));
                    if (!string.IsNullOrEmpty(code.WeldingProcessFactor))
                    {
                        sb.AppendLine(string.Format("⑦ 工艺因素: {0}", code.WeldingProcessFactor));
                        foreach (var fp in code.WeldingProcessFactor.Split(new[] { '/', '-' }, StringSplitOptions.RemoveEmptyEntries))
                        {
                            string fDesc = GetValueOrDefault(CodeBuilderService.WeldingProcessFactors, fp, "");
                            if (!string.IsNullOrEmpty(fDesc))
                                sb.AppendLine(string.Format("    {0}: {1}", fp, fDesc));
                        }
                    }
                }
                else
                {
                    sb.AppendLine("机动焊/自动焊格式: ①-②-③");
                    sb.AppendLine();
                    string methodDisp = code.WeldMethod + (string.IsNullOrEmpty(code.StackType) ? "" : string.Format("({0}{1})", code.StackType, code.StackThickness));
                    sb.AppendLine(string.Format("① 焊接方法: {0} ({1})", methodDisp, GetValueOrDefault(CodeBuilderService.WeldMethods, code.WeldMethod, "")));
                    string posDesc = code.TestPiecePosition + (code.HasBacking ? "(K)" : "");
                    sb.AppendLine(string.Format("② 试件位置: {0} ({1})", posDesc, GetValueOrDefault(CodeBuilderService.TestPiecePositions, code.TestPiecePosition, "")));
                    if (!string.IsNullOrEmpty(code.WeldingProcessFactor))
                    {
                        sb.AppendLine(string.Format("③ 工艺因素: {0}", code.WeldingProcessFactor));
                        foreach (var fp in code.WeldingProcessFactor.Split(new[] { '/', '-' }, StringSplitOptions.RemoveEmptyEntries))
                        {
                            string fDesc = GetValueOrDefault(CodeBuilderService.WeldingProcessFactors, fp, "");
                            if (!string.IsNullOrEmpty(fDesc))
                                sb.AppendLine(string.Format("    {0}: {1}", fp, fDesc));
                        }
                    }
                }

                // 堆焊说明
                if (!string.IsNullOrEmpty(code.StackType))
                {
                    string stackName = code.StackType == "NS" ? "耐蚀堆焊" : "耐磨堆焊";
                    sb.AppendLine();
                    sb.AppendLine(string.Format("  堆焊类型: {0} ({1})", stackName, code.StackType));
                    if (!string.IsNullOrEmpty(code.StackThickness))
                        sb.AppendLine(string.Format("  堆焊母材厚度: {0}", code.StackThickness));
                    sb.AppendLine("  堆焊代号格式: 焊接方法+{NS/NM}+试件母材厚度");
                }

                sb.AppendLine();
                sb.AppendLine("═══════════════════════════════════════════════════");
                sb.AppendLine("  覆盖规则摘要");
                sb.AppendLine("═══════════════════════════════════════════════════");
                sb.AppendLine();

                // 位置覆盖
                if (code.TestPiecePosition == "6G")
                    sb.AppendLine("✓ 6G位置覆盖所有焊接位置");
                else if (code.TestPiecePosition == "5G")
                    sb.AppendLine("✓ 5G位置覆盖: 平、立、仰");

                // 材料覆盖
                if (code.MaterialCategory == "FeⅠ" || code.MaterialCategory == "FeⅡ" || code.MaterialCategory == "FeⅢ")
                    sb.AppendLine("✓ FeⅠ/FeⅡ/FeⅢ互相覆盖");
                else if (code.MaterialCategory == "FeⅣ")
                    sb.AppendLine("✓ FeⅣ覆盖FeⅣ及FeⅣ与FeⅠ/FeⅡ/FeⅢ异种钢");

                // 厚度覆盖
                sb.AppendLine("✓ T≥12mm时: 焊缝金属厚度不限");
                sb.AppendLine("✓ T<12mm时: 最大值=2t");

                // 外径覆盖
                sb.AppendLine("✓ D≥76mm时: 外径不限（最小76mm）");

                txtBuilderExplanation.Text = sb.ToString();
            }
            catch (Exception ex)
            {
                MessageBox.Show("生成代号失败：" + ex.Message, "错误", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private string GetSelectedFactors()
        {
            return GroupedControlHelper.GetCheckedCodes(clbBuilderFactor);
        }

        #endregion

        #region 重置（对应原版 btnBuilderReset_Click）

        private void BtnBuilderReset_Click(object sender, RoutedEventArgs e)
        {
            cmbBuilderType.SelectedIndex = 0;
            if (cmbBuilderMethod.Items.Count > 0) cmbBuilderMethod.SelectedIndex = 0;
            SelectFirstLeaf(cmbBuilderMethod);
            cmbBuilderMaterial.SelectedIndex = 0;
            chkBuilderDissimilar.IsChecked = false;
            cmbBuilderMaterialSecond.SelectedIndex = 0;
            if (cmbBuilderPosition.Items.Count > 0) cmbBuilderPosition.SelectedIndex = 0;
            SelectFirstLeaf(cmbBuilderPosition);
            chkBuilderBacking.IsChecked = false;
            txtBuilderThickness.Text = "";
            txtBuilderDiameter.Text = "";
            cmbBuilderFiller.SelectedIndex = 0;
            GroupedControlHelper.ClearChecked(clbBuilderFactor);
            txtBuilderResult.Text = "";
            txtBuilderExplanation.Text = "";
            ApplyBuilderTypeState();   // 重置后操作类型回到手工焊，恢复所有控件可编辑
        }

        #endregion

        #region 取值辅助

        /// <summary>选中分组复选下拉中的第一个叶子项（复刻原版 FillGrouped 末尾 SelectedIndex=0 后自动跳到首个可选子项）。</summary>
        private static void SelectFirstLeaf(ComboBox combo)
        {
            if (combo == null) return;
            var list = combo.ItemsSource as System.Collections.IEnumerable;
            if (list == null) return;
            foreach (var obj in list)
            {
                var it = obj as GroupItem;
                if (it != null && !it.IsGroupHeader && it.Value != null)
                {
                    combo.SelectedItem = it;
                    return;
                }
            }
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
