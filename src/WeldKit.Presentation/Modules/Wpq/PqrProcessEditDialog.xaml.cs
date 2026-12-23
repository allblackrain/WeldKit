using System;
using System.Data;
using System.Data.Common;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using WeldKit.Application.Abstractions.Wpq;
using WeldKit.Domain.Wpq.Models;
using WeldKit.Domain.Wpq.Rules;

namespace WeldKit.Presentation.Modules.Wpq
{
    /// <summary>
    /// PQR 单条焊接工艺参数（焊层/焊道）编辑对话框
    /// —— 复刻原参考实现 的 PqrProcessEditDialog：对应表G.2 工艺参数子表的一行（实测值）。
    /// </summary>
    public sealed partial class PqrProcessEditDialog : Window
    {
        /// <summary>编辑后的工艺参数（确定时才写回调用方）。</summary>
        public PqrProcess Process { get; private set; }

        private readonly IWpqMaterialRepository _matRepo;
        private readonly IWpqWeldingMethodRepository _wmRepo;

        public PqrProcessEditDialog(IWpqMaterialRepository matRepo,
                                    IWpqWeldingMethodRepository wmRepo,
                                    PqrProcess existing = null)
        {
            if (matRepo == null) throw new ArgumentNullException("matRepo");
            if (wmRepo == null) throw new ArgumentNullException("wmRepo");
            _matRepo = matRepo;
            _wmRepo = wmRepo;
            Process = existing ?? new PqrProcess();
            InitializeComponent();
            LoadComboBoxData();
            if (existing != null) LoadData();
        }

        /// <summary>对应原 LoadComboBoxData()：焊接方法下拉（名称 + 缩写）。</summary>
        private void LoadComboBoxData()
        {
            foreach (DataRow row in _wmRepo.GetAll().Rows)
            {
                cmbMethod.Items.Add(new ComboItem(
                    row["name"].ToString() + " (" + row["abbreviation"].ToString() + ")",
                    Convert.ToInt32(row["id"])));
            }
            if (cmbMethod.Items.Count > 0) cmbMethod.SelectedIndex = 0;
            // 填充金属改为直接输入（TextBox），按牌号/型号解析种类，见 Save()
            foreach (var t in new[] { "交流", "直流反接", "直流正接" })
                cmbCurrentType.Items.Add(t);
            // 2026-11-17：机动化程度逐焊道录入，主表由子表去重汇总回填
            foreach (var t in new[] { "手工", "机动", "自动" })
                cmbMechanization.Items.Add(t);
            if (cmbMechanization.Items.Count > 0) cmbMechanization.SelectedIndex = 0;
        }

        /// <summary>对应原 LoadData()：回填一条已有的工艺参数。</summary>
        private void LoadData()
        {
            txtLayer.Text = Process.WeldLayer ?? "";
            txtPass.Text = Process.WeldPass ?? "";
            cmbCurrentType.Text = WpqTextNormalizer.CurrentType(Process.CurrentType);
            if (!string.IsNullOrWhiteSpace(Process.MechanizationLevel))
                cmbMechanization.SelectedItem = Process.MechanizationLevel.Trim();
            if (Process.WeldingMethodId.HasValue)
            {
                foreach (var o in cmbMethod.Items)
                {
                    var it = o as ComboItem;
                    if (it != null && it.Id == Process.WeldingMethodId.Value) { cmbMethod.SelectedItem = it; break; }
                }
            }
            txtFiller.Text = Process.FillerMetalGrade ?? "";
            UpdateFillerKind();
            txtFillerSpec.Text = Process.FillerMetalSpec ?? "";
            SetNum(txtCurrentMin, Process.WeldingCurrentMin, 0, 2000);
            SetNum(txtCurrentMax, Process.WeldingCurrentMax, 0, 2000);
            SetNum(txtBaseCurrentMin, Process.WeldingCurrentBaseMin, 0, 2000);
            SetNum(txtBaseCurrentMax, Process.WeldingCurrentBaseMax, 0, 2000);
            SetNum(txtVoltageMin, Process.ArcVoltageMin, 0, 200);
            SetNum(txtVoltageMax, Process.ArcVoltageMax, 0, 200);
            SetNum(txtSpeedMin, Process.WeldingSpeedMin, 0, 5000);
            SetNum(txtSpeedMax, Process.WeldingSpeedMax, 0, 5000);
            SetNum(txtHeat, Process.HeatInput, 0, 100);
            txtTungstenType.Text = Process.TungstenType ?? "";
            SetNum(txtTungstenDia, Process.TungstenDiameter, 0, 10);
            SetNum(txtNozzleDia, Process.NozzleDiameter, 0, 50);
            txtTransferMode.Text = Process.MetalTransferMode ?? "";
        }

        /// <summary>对应原 Save()：把界面值写回模型。</summary>
        private void Save()
        {
            var mItem = cmbMethod.SelectedItem as ComboItem;
            var fm = ResolveFiller(txtFiller.Text);
            Process.WeldLayer = txtLayer.Text.Trim();
            Process.WeldPass = txtPass.Text.Trim();
            Process.WeldingMethodId = mItem == null ? (int?)null : mItem.Id;
            Process.WeldingMethodName = mItem == null ? null : mItem.Text.Split('(')[0].Trim();
            Process.MechanizationLevel = cmbMechanization.SelectedItem == null
                ? null : cmbMechanization.SelectedItem.ToString();
            Process.FillerMetalId = fm == null ? (int?)null : fm.Id;
            // 牌号原文取输入框：解析结果只有分类代号（filler_metal_categories 无牌号列），牌号是用户敲的那串字
            Process.FillerMetalGrade = txtFiller.Text.Trim();
            Process.FillerMetalClassification = fm == null ? null : fm.ClassificationCode;
            Process.FillerMetalStandard = fm == null ? null : fm.Standard;
            Process.FillerMetalStandardModel = fm == null ? null : fm.StandardModel;
            Process.FillerMetalType = fm == null ? null : fm.FillerType;
            // 规格按原文存（φ4.0 / 50×0.4）—— 它是文本，不再当数值夹到 0~10 之间
            Process.FillerMetalSpec = string.IsNullOrWhiteSpace(txtFillerSpec.Text) ? null : txtFillerSpec.Text.Trim();
            Process.CurrentType = cmbCurrentType.Text.Trim();
            // 范围值：两侧都留空 = 未记录（NULL），只填一侧也照存 —— 缺一侧不该丢掉另一侧
            Process.WeldingCurrentMin = ReadOptionalNum(txtCurrentMin, 0, 2000);
            Process.WeldingCurrentMax = ReadOptionalNum(txtCurrentMax, 0, 2000);
            Process.WeldingCurrentBaseMin = ReadOptionalNum(txtBaseCurrentMin, 0, 2000);
            Process.WeldingCurrentBaseMax = ReadOptionalNum(txtBaseCurrentMax, 0, 2000);
            Process.ArcVoltageMin = ReadOptionalNum(txtVoltageMin, 0, 200);
            Process.ArcVoltageMax = ReadOptionalNum(txtVoltageMax, 0, 200);
            Process.WeldingSpeedMin = ReadOptionalNum(txtSpeedMin, 0, 5000);
            Process.WeldingSpeedMax = ReadOptionalNum(txtSpeedMax, 0, 5000);
            Process.HeatInput = ReadOptionalNum(txtHeat, 0, 100);
            Process.TungstenType = txtTungstenType.Text.Trim();
            Process.TungstenDiameter = ReadOptionalNum(txtTungstenDia, 0, 10);
            Process.NozzleDiameter = ReadOptionalNum(txtNozzleDia, 0, 50);
            Process.MetalTransferMode = txtTransferMode.Text.Trim();
        }

        private void BtnOk_Click(object sender, RoutedEventArgs e)
        {
            Save();
            DialogResult = true;
        }

        private void BtnCancel_Click(object sender, RoutedEventArgs e)
        {
            DialogResult = false;
        }

        private void TxtFiller_TextChanged(object sender, TextChangedEventArgs e)
        {
            UpdateFillerKind();
        }

        /// <summary>
        /// 就地新增牌号别名 —— 与「填充金属 → 填充金属牌号表」标签页的新增是同一件事，都写 filler_metal_grades。
        ///
        /// 2026-11-05 起不再写 filler_metal_categories 主数据：评定只认「叫法 → 分类代号」这一层映射
        /// （现在它是**唯一**的映射来源，ResolveFillerInput 只查别名表，2026-11-06 起不再认分类代号），
        /// 主数据里多一行对判定没有任何增益，反而让同一牌号在两张表各存一份、改一处另一处不同步。
        /// </summary>
        private void BtnAddFiller_Click(object sender, RoutedEventArgs e)
        {
            // 把输入框里已经敲了一半的牌号带进去，省得再打一遍（Id=0，标题仍是"新增"）
            var seed = new FillerMetalGrade { Grade = (txtFiller.Text ?? "").Trim() };
            var dlg = new FillerMetalGradeEditDialog(seed, _matRepo) { Owner = this };
            if (dlg.ShowDialog() != true) return;

            try
            {
                _matRepo.InsertFillerMetalGrade(dlg.Grade);
            }
            catch (DbException ex) when (ex.Message.Contains("UNIQUE"))
            {
                MessageBox.Show("该牌号/型号已存在，请修改后重试。", "重复",
                    MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            // 商业牌号可能为空（只有标准型号的焊材）→ 回填显示名，否则焊材框会被写成空白，
            // 紧接着的 TxtFiller_TextChanged 又解析不到任何东西
            txtFiller.Text = dlg.Grade.DisplayName;
            TxtFiller_TextChanged(txtFiller, null);
        }

        private FillerMetal ResolveFiller(string text)
        {
            return _matRepo.ResolveFillerInput(text);
        }

        /// <summary>对应原 UpdateFillerKind()：按牌号/型号显示匹配到的分类代号。</summary>
        private void UpdateFillerKind()
        {
            if (lblFillerKind == null) return;
            var fm = ResolveFiller(txtFiller.Text);
            if (fm != null && !string.IsNullOrEmpty(fm.ClassificationCode))
                lblFillerKind.Text = "种类: " + fm.ClassificationCode;
            else if (!string.IsNullOrWhiteSpace(txtFiller.Text))
                lblFillerKind.Text = "⚠ 未匹配种类";
            else
                lblFillerKind.Text = "";
        }

        /// <summary>把库中数值夹到控件上下限内显示（对应 NumericUpDown 的取值范围）。</summary>
        private static void SetNum(TextBox txt, double? v, double min, double max)
        {
            double val = v ?? 0;
            if (val < min) val = min;
            else if (val > max) val = max;
            txt.Text = val.ToString("0.0", CultureInfo.InvariantCulture);
        }

        /// <summary>读取必填数值（空/非法按 0，超范围夹到上下限）。</summary>
        private static double ReadNum(TextBox txt, double min, double max)
        {
            // 2026-11-27：现场爱写「φ2.4」「2.4mm」「Φ 2.4」。解析内核统一在 NumericHelper.Parse
            // （pWPS 侧与其它数值框共用同一口径），这里只负责夹取范围。
            double val = NumericHelper.Parse(txt == null ? string.Empty : txt.Text);
            if (val < min) val = min;
            else if (val > max) val = max;
            return val;
        }

        /// <summary>读取可空数值（0 视为「未填」→ null，与原版 `Value > 0 ? Value : null` 一致）。</summary>
        private static double? ReadOptionalNum(TextBox txt, double min, double max)
        {
            double val = ReadNum(txt, min, max);
            return val > 0 ? (double?)val : null;
        }
    }
}
