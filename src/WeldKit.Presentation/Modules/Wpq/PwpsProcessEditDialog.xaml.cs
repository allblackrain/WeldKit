using System;
using System.Data;
using System.Data.Common;
using System.Windows;
using System.Windows.Controls;
using WeldKit.Application.Abstractions.Wpq;
using WeldKit.Domain.Wpq.Models;
using WeldKit.Domain.Wpq.Rules;

namespace WeldKit.Presentation.Modules.Wpq
{
    /// <summary>
    /// pWPS 单条焊接工艺参数（焊层/焊道）编辑对话框 —— 复刻原 PwpsProcessEditDialog，
    /// 对应表G.1 工艺参数子表的一行：焊层/焊道、焊接方法、填充金属、电特性参数。
    /// </summary>
    public sealed partial class PwpsProcessEditDialog : Window
    {
        /// <summary>编辑后的工艺参数行（确定时才由调用方收集）。</summary>
        public PwpsProcess Process { get; private set; }

        private readonly IWpqMaterialRepository _matRepo;
        private readonly IWpqWeldingMethodRepository _wmRepo;

        public PwpsProcessEditDialog(IWpqMaterialRepository mRepo,
                                     IWpqWeldingMethodRepository wRepo,
                                     PwpsProcess existing = null)
        {
            if (mRepo == null) throw new ArgumentNullException("mRepo");
            if (wRepo == null) throw new ArgumentNullException("wRepo");
            _matRepo = mRepo;
            _wmRepo = wRepo;
            Process = existing ?? new PwpsProcess();
            InitializeComponent();
            LoadComboBoxData();
            if (existing != null) LoadData();
        }

        private void LoadComboBoxData()
        {
            cmbCurrentType.ItemsSource = new[] { "交流", "直流反接", "直流正接" };
            // 2026-11-17：机动化程度逐焊道录入，主表由子表去重汇总回填
            cmbMechanization.ItemsSource = new[] { "手工", "机动", "自动" };
            cmbMechanization.SelectedIndex = 0;
            foreach (DataRow row in _wmRepo.GetAll().Rows)
                cmbMethod.Items.Add(new ComboItem(row["name"].ToString() + " (" + row["abbreviation"].ToString() + ")", Convert.ToInt32(row["id"])));
            if (cmbMethod.Items.Count > 0) cmbMethod.SelectedIndex = 0;
            // 填充金属改为直接输入（TextBox），按牌号/型号解析种类，见 Save()
        }

        /// <summary>
        /// 就地新增牌号别名 —— 与 PQR 侧、以及「填充金属 → 填充金属牌号表」标签页的同一个动作，都写 filler_metal_grades。
        /// 2026-11-05 起不再写 filler_metal_categories 主数据（理由见 PqrProcessEditDialog 同名方法）。
        /// </summary>
        private void BtnAddFiller_Click(object sender, RoutedEventArgs e)
        {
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

            // 商业牌号可能为空（只有标准型号的焊材）→ 回填显示名，否则焊材框会被写成空白
            txtFiller.Text = dlg.Grade.DisplayName;
            TxtFiller_TextChanged(txtFiller, null);
        }

        private FillerMetal ResolveFiller(string text)
        {
            return _matRepo.ResolveFillerInput(text);
        }

        private void UpdateFillerKind()
        {
            var fm = ResolveFiller(txtFiller.Text);
            if (fm != null && !string.IsNullOrEmpty(fm.ClassificationCode))
                lblFillerKind.Text = "种类: " + fm.ClassificationCode;
            else if (!string.IsNullOrWhiteSpace(txtFiller.Text))
                lblFillerKind.Text = "⚠ 未匹配种类";
            else
                lblFillerKind.Text = "";
        }

        private void TxtFiller_TextChanged(object sender, TextChangedEventArgs e)
        {
            UpdateFillerKind();
        }

        private void LoadData()
        {
            txtLayer.Text = Process.WeldLayer;
            txtPass.Text = Process.WeldPass;
            cmbCurrentType.Text = WpqTextNormalizer.CurrentType(Process.CurrentType);
            if (!string.IsNullOrWhiteSpace(Process.MechanizationLevel))
                cmbMechanization.SelectedItem = Process.MechanizationLevel.Trim();
            if (Process.WeldingMethodId.HasValue)
                foreach (var o in cmbMethod.Items)
                {
                    var it = o as ComboItem;
                    if (it != null && it.Id == Process.WeldingMethodId.Value) { cmbMethod.SelectedItem = it; break; }
                }
            txtFiller.Text = Process.FillerMetalGrade ?? "";
            UpdateFillerKind();
            txtFillerSpec.Text = Process.FillerMetalSpec ?? "";
            NumericHelper.Set(txtCurrentMin, Process.WeldingCurrentMin);
            NumericHelper.Set(txtCurrentMax, Process.WeldingCurrentMax);
            NumericHelper.Set(txtBaseCurrentMin, Process.WeldingCurrentBaseMin);
            NumericHelper.Set(txtBaseCurrentMax, Process.WeldingCurrentBaseMax);
            NumericHelper.Set(txtVoltageMin, Process.ArcVoltageMin);
            NumericHelper.Set(txtVoltageMax, Process.ArcVoltageMax);
            NumericHelper.Set(txtSpeedMin, Process.WeldingSpeedMin);
            NumericHelper.Set(txtSpeedMax, Process.WeldingSpeedMax);
            NumericHelper.Set(txtHeat, Process.HeatInput);
            txtTungstenType.Text = Process.TungstenType;
            NumericHelper.Set(txtTungstenDia, Process.TungstenDiameter);
            NumericHelper.Set(txtNozzleDia, Process.NozzleDiameter);
            txtTransferMode.Text = Process.MetalTransferMode;
        }

        private void BtnOK_Click(object sender, RoutedEventArgs e)
        {
            Save();
            DialogResult = true;
        }

        private void BtnCancel_Click(object sender, RoutedEventArgs e)
        {
            DialogResult = false;
        }

        private void Save()
        {
            var mItem = cmbMethod.SelectedItem as ComboItem;
            var fm = ResolveFiller(txtFiller.Text);
            Process.WeldLayer = txtLayer.Text.Trim();
            Process.WeldPass = txtPass.Text.Trim();
            Process.WeldingMethodId = mItem != null ? (int?)mItem.Id : null;
            Process.WeldingMethodName = mItem != null ? mItem.Text.Split('(')[0].Trim() : null;
            Process.MechanizationLevel = cmbMechanization.SelectedItem == null
                ? null : cmbMechanization.SelectedItem.ToString();
            Process.FillerMetalId = fm != null ? (int?)fm.Id : null;
            // 牌号原文取输入框：解析结果只有分类代号（filler_metal_categories 无牌号列），牌号是用户敲的那串字
            Process.FillerMetalGrade = txtFiller.Text.Trim();
            Process.FillerMetalClassification = fm != null ? fm.ClassificationCode : null;
            Process.FillerMetalStandard = fm != null ? fm.Standard : null;
            Process.FillerMetalStandardModel = fm != null ? fm.StandardModel : null;
            Process.FillerMetalType = fm != null ? fm.FillerType : null;
            // 规格按原文存（φ4.0 / 50×0.4）—— 文本，不再解析成数值
            Process.FillerMetalSpec = string.IsNullOrWhiteSpace(txtFillerSpec.Text) ? null : txtFillerSpec.Text.Trim();
            Process.CurrentType = cmbCurrentType.Text.Trim();
            Process.WeldingCurrentMin = NumericHelper.Get(txtCurrentMin);
            Process.WeldingCurrentMax = NumericHelper.Get(txtCurrentMax);
            Process.WeldingCurrentBaseMin = NumericHelper.Get(txtBaseCurrentMin);
            Process.WeldingCurrentBaseMax = NumericHelper.Get(txtBaseCurrentMax);
            Process.ArcVoltageMin = NumericHelper.Get(txtVoltageMin);
            Process.ArcVoltageMax = NumericHelper.Get(txtVoltageMax);
            Process.WeldingSpeedMin = NumericHelper.Get(txtSpeedMin);
            Process.WeldingSpeedMax = NumericHelper.Get(txtSpeedMax);
            Process.HeatInput = NumericHelper.Get(txtHeat);
            Process.TungstenType = txtTungstenType.Text.Trim();
            double td = NumericHelper.Get(txtTungstenDia);
            Process.TungstenDiameter = td > 0 ? (double?)td : null;
            double nd = NumericHelper.Get(txtNozzleDia);
            Process.NozzleDiameter = nd > 0 ? (double?)nd : null;
            Process.MetalTransferMode = txtTransferMode.Text.Trim();
        }
    }
}
