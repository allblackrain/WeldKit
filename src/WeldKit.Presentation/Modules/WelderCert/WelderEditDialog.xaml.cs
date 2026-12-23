using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using WeldKit.Domain.WelderCert.Models;

namespace WeldKit.Presentation.Modules.WelderCert
{
    /// <summary>
    /// 焊工编辑对话框 —— 复刻原 TSG Z6002 参考实现 <c>WelderEditForm</c>：
    /// 工号 / 姓名* / 性别 / 身份证号 / 电话 / 单位 / 部门 / 出生日期 / 入职日期 /
    /// 证书编号 / 发证日期 / 有效期至 / 状态 / 备注 + 确定 / 取消。
    /// 原版 <c>DateTimePicker</c>（含 ShowCheckBox 可空）→ WPF <c>DatePicker</c>（SelectedDate 为 null 表示未填写）。
    /// </summary>
    public sealed partial class WelderEditDialog : Window
    {
        /// <summary>编辑后的焊工模型（确定时才写回仓储）。</summary>
        public Welder Welder { get; private set; }

        public WelderEditDialog(Welder welder)
        {
            bool isEdit = welder != null;
            Welder = welder ?? new Welder();
            InitializeComponent();

            cmbGender.ItemsSource = new[] { "男", "女" };
            cmbStatus.ItemsSource = new[] { "在职", "离职", "退休", "待考证" };

            if (isEdit)
            {
                Title = "编辑焊工信息";
                txtEmployeeNo.Text = Welder.EmployeeNo;
                txtName.Text = Welder.Name;
                SelectComboItem(cmbGender, Welder.Gender);
                txtIdCard.Text = Welder.IdCard;
                txtPhone.Text = Welder.Phone;
                txtCompany.Text = Welder.Company;
                txtDepartment.Text = Welder.Department;
                dtpBirthDate.SelectedDate = Welder.BirthDate;
                dtpHireDate.SelectedDate = Welder.HireDate;
                txtCertificateNo.Text = Welder.CertificateNo;
                dtpCertIssueDate.SelectedDate = Welder.CertIssueDate;
                dtpCertExpireDate.SelectedDate = Welder.CertExpireDate;
                SelectComboItem(cmbStatus, Welder.Status);
                txtRemark.Text = Welder.Remark;
            }
            else
            {
                Title = "新增焊工";
                // 原 Designer 初值：性别 = 男、状态 = 在职
                cmbGender.SelectedIndex = 0;
                cmbStatus.SelectedIndex = 0;
            }
        }

        /// <summary>按文本回选下拉项；无匹配（或文本为空）时不选中（对应原 SelectedItem = value）。</summary>
        private static void SelectComboItem(ComboBox combo, string value)
        {
            int idx = -1;
            if (!string.IsNullOrEmpty(value))
            {
                var items = combo.ItemsSource as IEnumerable<string>;
                if (items != null)
                {
                    int i = 0;
                    foreach (var s in items)
                    {
                        if (s == value) { idx = i; break; }
                        i++;
                    }
                }
            }
            combo.SelectedIndex = idx;
        }

        /// <summary>对应原 btnOK_Click：姓名必填，校验不过则保持对话框打开。</summary>
        private void BtnOk_Click(object sender, RoutedEventArgs e)
        {
            if (string.IsNullOrWhiteSpace(txtName.Text))
            {
                MessageBox.Show("请输入焊工姓名！", "提示", MessageBoxButton.OK, MessageBoxImage.Warning);
                // 对应原版 DialogResult = DialogResult.None：保持对话框打开
                return;
            }

            Welder.EmployeeNo = txtEmployeeNo.Text.Trim();
            Welder.Name = txtName.Text.Trim();
            Welder.Gender = cmbGender.SelectedItem == null ? "" : cmbGender.SelectedItem.ToString();
            Welder.IdCard = txtIdCard.Text.Trim();
            Welder.Phone = txtPhone.Text.Trim();
            Welder.Company = txtCompany.Text.Trim();
            Welder.Department = txtDepartment.Text.Trim();
            Welder.BirthDate = dtpBirthDate.SelectedDate;
            Welder.HireDate = dtpHireDate.SelectedDate;
            Welder.CertificateNo = txtCertificateNo.Text.Trim();
            Welder.CertIssueDate = dtpCertIssueDate.SelectedDate;
            Welder.CertExpireDate = dtpCertExpireDate.SelectedDate;
            Welder.Status = cmbStatus.SelectedItem == null ? "在职" : cmbStatus.SelectedItem.ToString();
            Welder.Remark = txtRemark.Text.Trim();

            DialogResult = true;
        }

        private void BtnCancel_Click(object sender, RoutedEventArgs e)
        {
            DialogResult = false;
        }
    }
}
