using System;
using System.Windows;
using WeldKit.Domain.Wpq.Models;

namespace WeldKit.Presentation.Modules.Wpq
{
    /// <summary>
    /// 填充金属**分类目录**编辑对话框：分类代号 / 类型 / 标准 / 熔敷金属σb下限 / 适用母材类别号 / 分类依据。
    ///
    /// <para>2026-11-06 去掉两项：「冲击吸收能量指标」与「备注」。前者的 6.1.3.3 判定读的是
    /// `filler_metal_grade_standards.impact_energy_j`（牌号级、且一个牌号可有多组试验温度-冲击功，
    /// 2026-11-16 起在规格明细表），在分类目录里填没有意义；
    /// 后者 85 行全空，且与「分类依据」语义重叠。</para>
    /// </summary>
    public sealed partial class FillerMetalEditDialog : Window
    {
        /// <summary>编辑后的模型（确定时才写回仓储）。</summary>
        public FillerMetal FillerMetal { get; private set; }

        public FillerMetalEditDialog(FillerMetal fm)
        {
            FillerMetal = fm ?? new FillerMetal();
            InitializeComponent();
            Title = FillerMetal.Id > 0 ? "编辑填充金属" : "新增填充金属";

            // 复刻原 InitializeUI：类型下拉项 + 默认选中第一项（与 WinForms 的字符串项一致）
            cmbType.Items.Add("焊条");
            cmbType.Items.Add("焊丝");
            cmbType.Items.Add("填充丝");
            cmbType.Items.Add("焊丝-焊剂组合");
            cmbType.Items.Add("焊带");
            cmbType.Items.Add("焊剂");
            cmbType.SelectedIndex = 0;

            // 原版：仅编辑（fm != null）时回填，新增时保持空白
            if (fm != null) LoadData();
        }

        /// <summary>对应原 LoadData()。</summary>
        private void LoadData()
        {
            txtClass.Text = FillerMetal.ClassificationCode;
            cmbType.SelectedItem = FillerMetal.FillerType;
            txtStandard.Text = FillerMetal.Standard;
            txtTensile.Text = FillerMetal.TensileStrengthMin?.ToString();
            txtApplicable.Text = FillerMetal.ApplicableBaseMetalCategory;
            txtBasis.Text = FillerMetal.ClassificationBasis;
        }

        /// <summary>对应原 SaveData()。</summary>
        private void BtnOk_Click(object sender, RoutedEventArgs e)
        {
            FillerMetal.ClassificationCode = txtClass.Text.Trim();
            FillerMetal.FillerType = cmbType.SelectedItem?.ToString();
            FillerMetal.Standard = txtStandard.Text.Trim();

            // 原版：解析失败时保留原值（不清空）
            double ts;
            if (double.TryParse(txtTensile.Text, out ts)) FillerMetal.TensileStrengthMin = ts;

            // 冲击吸收能量指标不在这里填：牌号级属性，在「填充金属牌号表」标签页维护（6.1.3.3 读的是那边）
            FillerMetal.ApplicableBaseMetalCategory = txtApplicable.Text.Trim();
            FillerMetal.ClassificationBasis = txtBasis.Text.Trim();

            if (string.IsNullOrEmpty(FillerMetal.ClassificationCode))
            {
                MessageBox.Show("请填写分类代号！", "提示", MessageBoxButton.OK, MessageBoxImage.Warning);
                // 对应原版 DialogResult = DialogResult.None：保持对话框打开
                return;
            }
            DialogResult = true;
        }

        private void BtnCancel_Click(object sender, RoutedEventArgs e)
        {
            DialogResult = false;
        }
    }
}
