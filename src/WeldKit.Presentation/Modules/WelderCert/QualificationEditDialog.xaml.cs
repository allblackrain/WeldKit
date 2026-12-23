using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using WeldKit.Application.Abstractions.WelderCert;
using WeldKit.Domain.WelderCert.Models;
using WeldKit.Domain.WelderCert.Rules;

namespace WeldKit.Presentation.Modules.WelderCert
{
    /// <summary>
    /// 焊接资格新增/编辑对话框 —— 逐行复刻原 TSG Z6002 参考实现
    /// <c>Forms/QualificationEditForm.cs</c> + <c>QualificationEditForm.Designer.cs</c>。
    ///
    /// 控件：焊工* / 项目代号(+构建项目代号) / 焊接方法 / 操作类型 / 堆焊类型 / 堆焊母材厚度 /
    /// 材料类别 / 异类别(X/X) / 异类别材料 / 材料牌号 / 试件位置 / 衬垫 / 焊缝厚度 / 外径 /
    /// 填充金属 / 填充金属牌号 / 工艺因素(分组复选) / 考试日期 / 发证日期 / 有效期至 /
    /// 考试结果 / 考试机构 / 证书编号 / 备注 + 确定 / 取消。
    ///
    /// 原版 <c>DateTimePicker</c>（ShowCheckBox 可空）→ WPF <c>DatePicker</c>（SelectedDate = null 表示未填写）；
    /// 分组下拉用 <see cref="GroupedControlHelper"/>，分组规则用 <see cref="CodeGroupHelper"/>；
    /// 代号生成委托 <see cref="CodeBuilderService.BuildCode"/>。
    /// </summary>
    public sealed partial class QualificationEditDialog : Window
    {
        /// <summary>编辑后的资格模型（点「确定」时写回调用方，由调用方落库）。</summary>
        public WeldingQualification Qualification { get; private set; }

        private readonly bool _isEdit;
        private readonly IWelderCertRepository _repo;
        private readonly List<Welder> _welders;

        // 牌号反查表 —— 原版在 GradeLookupService 内实时查库；移植后签名改为由调用方传入牌号表，
        // 故在构造时一次读入（对话框生命周期内数据不变）。
        private readonly List<MaterialGradeRow> _materialGrades;
        private readonly List<FillerGradeRow> _fillerGrades;

        /// <summary>新增模式。</summary>
        public QualificationEditDialog(IWelderCertRepository repo, List<Welder> welders)
            : this(repo, welders, null)
        {
        }

        /// <summary>编辑模式（qual 非空）；新增模式（qual 为 null）。</summary>
        public QualificationEditDialog(IWelderCertRepository repo, List<Welder> welders, WeldingQualification qual)
        {
            if (repo == null) throw new ArgumentNullException("repo");
            _repo = repo;
            _welders = welders ?? new List<Welder>();
            _isEdit = qual != null;
            Qualification = qual ?? new WeldingQualification();

            InitializeComponent();

            _materialGrades = _repo.GetAllMaterialGrades() ?? new List<MaterialGradeRow>();
            _fillerGrades = _repo.GetAllFillerMetalGrades() ?? new List<FillerGradeRow>();

            LoadCombos();

            if (_isEdit)
            {
                Title = "编辑焊接资格";
                SelectWelder(Qualification.WelderId);
                txtProjectCode.Text = Qualification.ProjectCode;
                SelectCombo(cmbMethod, Qualification.WeldMethod);
                SelectOperatorType(Qualification.OperatorType);
                cmbStackType.SelectedIndex = Qualification.StackType == "NS" ? 1 : Qualification.StackType == "NM" ? 2 : 0;
                txtStackThickness.Text = Qualification.StackThickness;
                SelectCombo(cmbMaterial, Qualification.MaterialCategory);
                if (!string.IsNullOrEmpty(Qualification.MaterialCategory) && Qualification.MaterialCategory.Contains("/"))
                {
                    string[] mm = Qualification.MaterialCategory.Split(new[] { '/' }, 2);
                    SelectCombo(cmbMaterial, mm[0]);
                    chkDissimilar.IsChecked = true;
                    SelectCombo(cmbMaterialSecond, mm[1].Trim());
                }
                SelectCombo(cmbPosition, Qualification.TestPiecePosition);
                cmbBacking.SelectedIndex = Qualification.Backing == "(K)" || Qualification.Backing == "带衬垫(K)" ? 1 : 0;
                txtThickness.Text = Qualification.WeldMetalThickness;
                txtDiameter.Text = Qualification.OuterDiameter;
                SelectCombo(cmbFiller, Qualification.FillerMetalCategory);
                // 恢复工艺因素多选
                GroupedControlHelper.SetCheckedCodes(clbFactor, Qualification.WeldingProcessFactor);
                dtpExamDate.SelectedDate = Qualification.ExamDate;
                dtpCertIssueDate.SelectedDate = Qualification.CertIssueDate;
                dtpCertExpireDate.SelectedDate = Qualification.CertExpireDate;
                SelectComboItem(cmbResult, Qualification.ExamResult);
                txtInstitution.Text = Qualification.ExamInstitution;
                txtCertNo.Text = Qualification.CertificateNo;
                txtRemark.Text = Qualification.Remark;
            }
            else
            {
                Title = "新增焊接资格";
            }

            ApplyOperatorTypeState();   // 按当前/已加载的操作类型同步控件可编辑状态
        }

        /// <summary>预选焊工（新增资格时指定所属焊工）。</summary>
        public void PreselectWelder(int welderId)
        {
            SelectWelder(welderId);
        }

        #region 下拉装载（对应原版 LoadCombos）

        private void LoadCombos()
        {
            // 焊工
            cmbWelder.Items.Clear();
            foreach (var w in _welders)
                cmbWelder.Items.Add(string.Format("{0} (ID:{1})", w.Name, w.Id));
            if (cmbWelder.Items.Count > 0) cmbWelder.SelectedIndex = 0;

            // 焊接方法（按电弧焊/气焊/螺柱焊/固相焊分组）
            GroupedControlHelper.FillGrouped(cmbMethod, _repo.GetWeldMethods(), CodeGroupHelper.GetMethodGroup);
            SelectFirstLeaf(cmbMethod);

            // 材料类别（按母材种类分组）
            GroupedControlHelper.FillGrouped(cmbMaterial, _repo.GetMaterialCategories(),
                CodeGroupHelper.GetMaterialGroup, false, "-- 不适用 --");

            // 异类别第二材料（与材料类别同数据源）
            GroupedControlHelper.FillGrouped(cmbMaterialSecond, _repo.GetMaterialCategories(),
                CodeGroupHelper.GetMaterialGroup, false, "-- 不适用 --");
            cmbMaterialSecond.IsEnabled = false;

            // 试件位置（按板材对接/管材对接/角焊缝等类别分组）
            GroupedControlHelper.FillGrouped(cmbPosition,
                CodeGroupHelper.WithPositionCategory(_repo.GetTestPiecePositionsWithCategory()),
                CodeGroupHelper.GetPositionGroup);
            SelectFirstLeaf(cmbPosition);

            // 填充金属（按种类+焊条/焊丝分组）
            GroupedControlHelper.FillGrouped(cmbFiller, _repo.GetFillerMetalCategories(),
                CodeGroupHelper.GetFillerGroup, true, "-- 不适用 --");

            // 工艺因素（按手工焊/机动焊/自动焊分组）
            GroupedControlHelper.FillGroupedChecked(clbFactor, _repo.GetWeldingProcessFactors(),
                CodeGroupHelper.GetFactorGroup);

            // 堆焊类型
            cmbStackType.Items.Clear();
            cmbStackType.Items.Add("— 无 —");
            cmbStackType.Items.Add("耐蚀堆焊(NS)");
            cmbStackType.Items.Add("耐磨堆焊(NM)");
            cmbStackType.SelectedIndex = 0;

            // 衬垫
            cmbBacking.Items.Clear();
            cmbBacking.Items.Add("无衬垫");
            cmbBacking.Items.Add("带衬垫(K)");
            cmbBacking.SelectedIndex = 0;

            // 考试结果
            cmbResult.Items.Clear();
            cmbResult.Items.Add("合格");
            cmbResult.Items.Add("不合格");
            cmbResult.SelectedIndex = 0;

            // 操作类型：手工焊 / 机动焊 / 自动焊
            cmbOperatorType.Items.Clear();
            cmbOperatorType.Items.Add("手工焊");
            cmbOperatorType.Items.Add("机动焊");
            cmbOperatorType.Items.Add("自动焊");
            cmbOperatorType.SelectedIndex = 0;

            ApplyOperatorTypeState();   // 按默认操作类型(手工焊)初始化联动状态
        }

        #endregion

        #region 代号生成（对应原版 BtnBuildCode_Click）

        private void BtnBuildCode_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                string method = GroupedControlHelper.GetSelectedCode(cmbMethod) ?? "";
                string material = GetCombinedMaterial();
                string position = GroupedControlHelper.GetSelectedCode(cmbPosition) ?? "";
                string filler = cmbFiller.SelectedIndex > 0 ? (GroupedControlHelper.GetSelectedCode(cmbFiller) ?? "") : "";
                string factor = GetSelectedFactors();

                var code = new TestProjectCode
                {
                    OperatorType = GetOperatorType(),
                    WeldMethod = method,
                    MaterialCategory = material,
                    TestPiecePosition = position,
                    HasBacking = cmbBacking.SelectedIndex == 1,
                    WeldMetalThickness = txtThickness.Text.Trim(),
                    OuterDiameter = txtDiameter.Text.Trim(),
                    FillerMetalCategory = filler,
                    WeldingProcessFactor = factor,
                    StackType = cmbStackType.SelectedIndex == 1 ? "NS" : cmbStackType.SelectedIndex == 2 ? "NM" : "",
                    StackThickness = txtStackThickness.Text.Trim()
                };

                txtProjectCode.Text = CodeBuilderService.BuildCode(code);
            }
            catch (Exception ex)
            {
                MessageBox.Show("构建代号失败：" + ex.Message, "错误", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        #endregion

        #region 确定 / 取消

        private void BtnOk_Click(object sender, RoutedEventArgs e)
        {
            if (cmbWelder.SelectedIndex < 0)
            {
                MessageBox.Show("请选择焊工！", "提示", MessageBoxButton.OK, MessageBoxImage.Warning);
                // 对应原版 DialogResult = DialogResult.None：保持对话框打开
                return;
            }

            string welderStr = cmbWelder.SelectedItem.ToString();
            int welderId = int.Parse(welderStr.Split(new[] { "ID:" }, StringSplitOptions.None)[1].TrimEnd(')'));
            string welderName = welderStr.Split('(')[0].Trim();

            Qualification.WelderId = welderId;
            Qualification.WelderName = welderName;
            Qualification.OperatorType = GetOperatorType();
            Qualification.ProjectCode = txtProjectCode.Text.Trim();
            Qualification.WeldMethod = GroupedControlHelper.GetSelectedCode(cmbMethod) ?? "";
            Qualification.MaterialCategory = GetCombinedMaterial();
            Qualification.TestPiecePosition = GroupedControlHelper.GetSelectedCode(cmbPosition) ?? "";
            Qualification.Backing = cmbBacking.SelectedIndex == 1 ? "带衬垫(K)" : "无衬垫";
            Qualification.WeldMetalThickness = txtThickness.Text.Trim();
            Qualification.OuterDiameter = txtDiameter.Text.Trim();
            Qualification.FillerMetalCategory = cmbFiller.SelectedIndex > 0 ? (GroupedControlHelper.GetSelectedCode(cmbFiller) ?? "") : "";
            Qualification.WeldingProcessFactor = GetSelectedFactors();
            Qualification.StackType = cmbStackType.SelectedIndex == 1 ? "NS" : cmbStackType.SelectedIndex == 2 ? "NM" : "";
            Qualification.StackThickness = txtStackThickness.Text.Trim();
            Qualification.ExamDate = dtpExamDate.SelectedDate;
            Qualification.CertIssueDate = dtpCertIssueDate.SelectedDate;
            Qualification.CertExpireDate = dtpCertExpireDate.SelectedDate;
            Qualification.ExamResult = cmbResult.SelectedItem == null ? "" : cmbResult.SelectedItem.ToString();
            Qualification.ExamInstitution = txtInstitution.Text.Trim();
            Qualification.CertificateNo = txtCertNo.Text.Trim();
            Qualification.Remark = txtRemark.Text.Trim();

            DialogResult = true;
        }

        private void BtnCancel_Click(object sender, RoutedEventArgs e)
        {
            DialogResult = false;
        }

        #endregion

        #region 联动（对应原版 ChkDissimilar / CmbOperatorType）

        private string GetSelectedFactors()
        {
            return GroupedControlHelper.GetCheckedCodes(clbFactor);
        }

        /// <summary>异类别(X/X)：主类别 + 第二类别用 "/" 连接。</summary>
        private string GetCombinedMaterial()
        {
            string primary = cmbMaterial.SelectedIndex > 0 ? (GroupedControlHelper.GetSelectedCode(cmbMaterial) ?? "") : "";
            string second = chkDissimilar.IsChecked == true && cmbMaterialSecond.SelectedIndex > 0
                ? (GroupedControlHelper.GetSelectedCode(cmbMaterialSecond) ?? "") : "";
            if (string.IsNullOrEmpty(second)) return primary;
            return string.IsNullOrEmpty(primary) ? second : primary + "/" + second;
        }

        private void ChkDissimilar_CheckedChanged(object sender, RoutedEventArgs e)
        {
            ApplyOperatorTypeState();
            if (chkDissimilar.IsChecked != true)
                cmbMaterialSecond.SelectedIndex = 0;
        }

        private void CmbOperatorType_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            ApplyOperatorTypeState();
            // 切到机动焊/自动焊时，清空"不限"维度(材料/厚度/外径)的值，避免灰显仍带值（与构建器一致）
            if (cmbOperatorType.SelectedIndex > 0)
            {
                cmbMaterial.SelectedIndex = 0;
                txtMaterialGrade.Text = "";
                chkDissimilar.IsChecked = false;
                cmbMaterialSecond.SelectedIndex = 0;
                txtThickness.Text = "";
                txtDiameter.Text = "";
            }
        }

        /// <summary>
        /// 根据操作类型联动屏蔽控件：机动焊/自动焊 只取"焊接方法-试件位置-工艺因素"三段，
        /// 材料/厚度/外径为"不限"，予以禁用；堆焊类型/厚度、填充金属保持可编辑（与考试项目代号构建器一致）。
        /// </summary>
        private void ApplyOperatorTypeState()
        {
            bool machine = cmbOperatorType.SelectedIndex > 0;   // 手工焊=0，机动焊/自动焊>0
            // 材料维度（机器操作工为"不限"）
            cmbMaterial.IsEnabled = !machine;
            lblMaterial.IsEnabled = !machine;
            chkDissimilar.IsEnabled = !machine;
            cmbMaterialSecond.IsEnabled = !machine && chkDissimilar.IsChecked == true;
            lblMaterialSecond.IsEnabled = cmbMaterialSecond.IsEnabled;
            txtMaterialGrade.IsEnabled = !machine;
            lblMaterialGrade.IsEnabled = !machine;
            // 尺寸维度
            txtThickness.IsEnabled = !machine;
            lblThickness.IsEnabled = !machine;
            txtDiameter.IsEnabled = !machine;
            lblDiameter.IsEnabled = !machine;
            // 堆焊、填充金属、试件位置、衬垫、工艺因素：保持可编辑
        }

        private string GetOperatorType()
        {
            return cmbOperatorType.SelectedItem == null ? "" : cmbOperatorType.SelectedItem.ToString();
        }

        #endregion

        #region 牌号反查（对应原版 TxtMaterialGrade_Leave / TxtFillerGrade_Leave / ResolveGrade）

        private void TxtMaterialGrade_Leave(object sender, KeyboardFocusChangedEventArgs e)
        {
            ResolveGrade(txtMaterialGrade, cmbMaterial, g => GradeLookupService.FindMaterial(g, _materialGrades));
        }

        private void TxtFillerGrade_Leave(object sender, KeyboardFocusChangedEventArgs e)
        {
            ResolveGrade(txtFillerGrade, cmbFiller, g => GradeLookupService.FindFiller(g, _fillerGrades));
        }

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

        #region 取值辅助

        private void SelectWelder(int welderId)
        {
            string token = string.Format("(ID:{0})", welderId);
            for (int i = 0; i < cmbWelder.Items.Count; i++)
            {
                if (cmbWelder.Items[i].ToString().EndsWith(token))
                {
                    cmbWelder.SelectedIndex = i;
                    return;
                }
            }
        }

        /// <summary>按代号前缀回选分组下拉项（复刻原 GroupedComboBox 的 SelectCombo StartsWith 语义）。</summary>
        private static void SelectCombo(ComboBox cmb, string value)
        {
            if (string.IsNullOrEmpty(value)) return;
            var list = cmb.ItemsSource as IEnumerable<GroupItem>;
            if (list == null) return;
            int i = 0;
            foreach (var it in list)
            {
                if (it.Text != null && it.Text.StartsWith(value))
                {
                    cmb.SelectedIndex = i;
                    return;
                }
                i++;
            }
        }

        /// <summary>按文本回选普通下拉项（对应原 GroupedComboBox.SelectedCode 空值/未命中退回首项）。</summary>
        private void SelectOperatorType(string op)
        {
            if (string.IsNullOrEmpty(op))
            {
                cmbOperatorType.SelectedIndex = 0;
                return;
            }
            for (int i = 0; i < cmbOperatorType.Items.Count; i++)
            {
                if (string.Equals(cmbOperatorType.Items[i].ToString(), op, StringComparison.Ordinal))
                {
                    cmbOperatorType.SelectedIndex = i;
                    return;
                }
            }
            // 未命中：原版 SelectedCode 找不到时保持不变（仍为默认 0）
        }

        /// <summary>按文本回选普通下拉项；未命中置 -1（对应原 SelectedItem = value 的 WinForms 行为）。</summary>
        private static void SelectComboItem(ComboBox combo, string value)
        {
            int idx = -1;
            if (!string.IsNullOrEmpty(value))
            {
                for (int i = 0; i < combo.Items.Count; i++)
                {
                    if (string.Equals(combo.Items[i].ToString(), value, StringComparison.Ordinal))
                    {
                        idx = i;
                        break;
                    }
                }
            }
            combo.SelectedIndex = idx;
        }

        /// <summary>选中分组下拉中的第一个叶子项（复刻原 FillGrouped 末尾 SelectedIndex=0 后自动跳到首个可选子项）。</summary>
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

        #endregion
    }
}
