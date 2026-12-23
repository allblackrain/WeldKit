using System.Windows;
using WeldKit.Domain.Wpq.Models;

namespace WeldKit.Presentation.Modules.Wpq
{
    /// <summary>
    /// 焊接方法编辑对话框 —— 复刻原 WeldingMethodEditDialog（原版为代码内联构建的
    /// 450×400 固定对话框：三个文本框 + 四个适用性复选框 + 确定/取消）。
    /// </summary>
    public sealed partial class WeldingMethodEditDialog : Window
    {
        /// <summary>编辑后的模型（确定时才写回仓储）。</summary>
        public WeldingMethod WeldingMethod { get; private set; }

        public WeldingMethodEditDialog(WeldingMethod wm)
        {
            if (wm == null) throw new System.ArgumentNullException("wm");
            WeldingMethod = wm;
            InitializeComponent();

            txtName.Text = wm.Name ?? string.Empty;
            txtAbbr.Text = wm.Abbreviation ?? string.Empty;
            txtDesc.Text = wm.Description ?? string.Empty;
            chkButt.IsChecked = wm.ApplicableToButtWeld;
            chkFillet.IsChecked = wm.ApplicableToFilletWeld;
            chkSurf.IsChecked = wm.ApplicableToSurfacing;
            chkStud.IsChecked = wm.ApplicableToStudWeld;
        }

        /// <summary>对应原 Save()。</summary>
        private void BtnOk_Click(object sender, RoutedEventArgs e)
        {
            WeldingMethod.Name = txtName.Text.Trim();
            WeldingMethod.Abbreviation = txtAbbr.Text.Trim();
            WeldingMethod.Description = txtDesc.Text.Trim();
            WeldingMethod.ApplicableToButtWeld = chkButt.IsChecked == true;
            WeldingMethod.ApplicableToFilletWeld = chkFillet.IsChecked == true;
            WeldingMethod.ApplicableToSurfacing = chkSurf.IsChecked == true;
            WeldingMethod.ApplicableToStudWeld = chkStud.IsChecked == true;
            DialogResult = true;
        }

        private void BtnCancel_Click(object sender, RoutedEventArgs e)
        {
            DialogResult = false;
        }
    }
}
