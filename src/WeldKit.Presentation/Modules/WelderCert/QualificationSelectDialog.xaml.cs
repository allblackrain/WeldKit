using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Input;
using WeldKit.Domain.WelderCert.Models;

namespace WeldKit.Presentation.Modules.WelderCert
{
    /// <summary>
    /// 多资格选择对话框 —— 复刻原 TSG Z6002 参考实现 <c>QualificationSelectForm</c>：
    /// 从某焊工的多项资格中选择一项（用于编辑 / 删除）。双击即选，未选中时提示。
    /// </summary>
    public sealed partial class QualificationSelectDialog : Window
    {
        /// <summary>选中的资格（确定 / 双击时赋值）。</summary>
        public WeldingQualification SelectedQualification { get; private set; }

        /// <summary>列表项（复刻原 QualItem：以「代号 | 方法/类别/位置 | 有效期至 …」呈现）。</summary>
        private sealed class QualItem
        {
            public WeldingQualification Qualification { get; set; }

            public override string ToString()
            {
                var q = Qualification;
                string code = string.IsNullOrWhiteSpace(q.ProjectCode)
                    ? string.Format("{0}-{1}-{2}", q.WeldMethod, q.MaterialCategory, q.TestPiecePosition)
                    : q.ProjectCode;
                string expiry = q.CertExpireDate.HasValue
                    ? q.CertExpireDate.Value.ToString("yyyy-MM-dd")
                    : "未填写有效期";
                return string.Format("{0}   |   {1} / {2} / {3}   |   有效期至 {4}",
                    code, q.WeldMethod, q.MaterialCategory, q.TestPiecePosition, expiry);
            }
        }

        public QualificationSelectDialog(string welderName, List<WeldingQualification> quals, string action)
        {
            InitializeComponent();
            Title = action + "资格 - " + welderName;
            lblPrompt.Text = string.Format("请选择要{0}的资格（{1}，共 {2} 项）：", action, welderName, quals.Count);

            var items = new List<QualItem>();
            foreach (var q in quals) items.Add(new QualItem { Qualification = q });
            lstQuals.ItemsSource = items;
            if (items.Count > 0) lstQuals.SelectedIndex = 0;
        }

        /// <summary>对应原 btnOK 的 Click：未选中则提示并保持对话框打开。</summary>
        private void BtnOk_Click(object sender, RoutedEventArgs e)
        {
            var item = lstQuals.SelectedItem as QualItem;
            if (item == null)
            {
                MessageBox.Show("请选择一项资格", "提示", MessageBoxButton.OK, MessageBoxImage.Information);
                // 对应原版 DialogResult = DialogResult.None：保持对话框打开
                return;
            }
            SelectedQualification = item.Qualification;
            DialogResult = true;
        }

        /// <summary>对应原 list.DoubleClick：双击直接选择并关闭。</summary>
        private void LstQuals_MouseDoubleClick(object sender, MouseButtonEventArgs e)
        {
            var item = lstQuals.SelectedItem as QualItem;
            if (item == null) return;
            SelectedQualification = item.Qualification;
            DialogResult = true;
        }

        private void BtnCancel_Click(object sender, RoutedEventArgs e)
        {
            DialogResult = false;
        }
    }
}
