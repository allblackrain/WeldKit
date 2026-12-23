using System;
using System.Collections.Generic;
using System.Windows;
using WeldKit.Domain.WelderCert.Models;

namespace WeldKit.Presentation.Modules.WelderCert
{
    /// <summary>
    /// 焊工资格查看对话框 —— 复刻原 TSG Z6002 参考实现 <c>WelderQualificationViewForm</c>：
    /// 顶部焊工信息条 + 持证项目一览表（16 列，含到期状态判定与着色）+ 底部统计说明 + 关闭。
    /// </summary>
    public sealed partial class WelderQualificationViewDialog : Window
    {
        /// <summary>表格行（复刻原 DataTable 的列；Status 为按有效期算出的到期状态）。</summary>
        private sealed class QualRow
        {
            public string ProjectCode { get; set; }
            public string WeldMethod { get; set; }
            public string MaterialCategory { get; set; }
            public string TestPiecePosition { get; set; }
            public string Backing { get; set; }
            public string WeldThickness { get; set; }
            public string OuterDiameter { get; set; }
            public string FillerMetal { get; set; }
            public string ProcessFactor { get; set; }
            public string ExamDate { get; set; }
            public string CertIssueDate { get; set; }
            public string CertExpireDate { get; set; }
            public string Status { get; set; }
            public string ExamResult { get; set; }
            public string ExamInstitution { get; set; }
            public string CertificateNo { get; set; }
        }

        public WelderQualificationViewDialog(Welder welder, List<WeldingQualification> quals)
        {
            InitializeComponent();
            Title = "持证项目一览 - " + welder.Name;

            var now = DateTime.Now.Date;
            int expiring = 0, expired = 0;
            var rows = new List<QualRow>();
            foreach (var q in quals)
            {
                string status = "有效";
                if (!q.CertExpireDate.HasValue)
                {
                    status = "未填写";
                }
                else
                {
                    var d = q.CertExpireDate.Value.Date;
                    if (d < now)
                    {
                        status = "已过期";
                        expired++;
                    }
                    else if ((d - now).TotalDays <= 90)
                    {
                        status = "即将到期";
                        expiring++;
                    }
                }

                rows.Add(new QualRow
                {
                    ProjectCode = q.ProjectCode,
                    WeldMethod = q.WeldMethod,
                    MaterialCategory = q.MaterialCategory,
                    TestPiecePosition = q.TestPiecePosition,
                    Backing = q.Backing,
                    WeldThickness = q.WeldMetalThickness,
                    OuterDiameter = q.OuterDiameter,
                    FillerMetal = q.FillerMetalCategory,
                    ProcessFactor = q.WeldingProcessFactor,
                    ExamDate = FmtDate(q.ExamDate),
                    CertIssueDate = FmtDate(q.CertIssueDate),
                    CertExpireDate = FmtDate(q.CertExpireDate),
                    Status = status,
                    ExamResult = q.ExamResult,
                    ExamInstitution = q.ExamInstitution,
                    CertificateNo = q.CertificateNo
                });
            }

            dgv.ItemsSource = rows;

            lblInfo.Text = string.Format("焊工：{0}    工号：{1}    单位：{2}    部门：{3}    状态：{4}",
                welder.Name, welder.EmployeeNo, welder.Company, welder.Department, welder.Status);
            lblSummary.Text = string.Format("共 {0} 项持证项目；其中 90 天内到期 {1} 项，已过期 {2} 项。",
                quals.Count, expiring, expired);
        }

        private static string FmtDate(DateTime? d)
        {
            return d.HasValue ? d.Value.ToString("yyyy-MM-dd") : "";
        }

        private void BtnClose_Click(object sender, RoutedEventArgs e)
        {
            DialogResult = false;
        }
    }
}
