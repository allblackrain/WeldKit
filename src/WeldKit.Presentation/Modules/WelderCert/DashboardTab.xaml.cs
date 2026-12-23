using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using WeldKit.Application.Abstractions.WelderCert;
using WeldKit.Domain.WelderCert.Models;
using WeldKit.Domain.WelderCert.Rules;

namespace WeldKit.Presentation.Modules.WelderCert
{
    /// <summary>
    /// 首页仪表盘 —— 复刻原 TSG Z6002 参考实现 的 <c>Forms/DashboardControl.cs</c>：
    /// 顶部 5 张统计卡片（注册焊工 / 持证项目 / 焊接方法 / 即将到期(90天内) / 已过期）、
    /// 最近添加的焊工（建档时间倒序）、焊接方法分布、即将到期的资质预警（≤30 天红、≤90 天橙）。
    /// 数据源为 <see cref="IWelderCertRepository"/>，对应原版 DatabaseService.GetAllWelders/GetAllQualifications。
    /// </summary>
    public partial class DashboardTab : UserControl, IRefreshable
    {
        /// <summary>到期预警窗口（天）—— 原版常量 ExpiringDays。</summary>
        private const int ExpiringDays = 90;

        private readonly IWelderCertRepository _repo;

        public DashboardTab(IWelderCertRepository repo)
        {
            if (repo == null) throw new ArgumentNullException("repo");
            _repo = repo;
            InitializeComponent();

            // 首次创建时即加载（原版 MainForm.LoadAllData → RefreshDashboard）；
            // 之后主壳切回本页时由 IRefreshable.RefreshData 再刷新。
            RefreshData();
        }

        private void BtnRefresh_Click(object sender, RoutedEventArgs e)
        {
            RefreshData();
        }

        /// <summary>加载全部统计与列表（对应原版 DashboardControl.RefreshData）。</summary>
        public void RefreshData()
        {
            try
            {
                var welders = _repo.GetAllWelders();
                var quals = _repo.GetAllQualifications();
                var now = DateTime.Now.Date;

                var expiring = quals.Where(q => q.CertExpireDate.HasValue &&
                                                q.CertExpireDate.Value.Date >= now &&
                                                (q.CertExpireDate.Value.Date - now).TotalDays <= ExpiringDays).ToList();
                int expired = quals.Count(q => q.CertExpireDate.HasValue && q.CertExpireDate.Value.Date < now);

                valWelder.Text = welders.Count.ToString();
                valQual.Text = quals.Count.ToString();
                valMethod.Text = quals.Select(q => q.WeldMethod)
                                      .Where(m => !string.IsNullOrWhiteSpace(m))
                                      .Distinct().Count().ToString();
                valExpiring.Text = expiring.Count.ToString();
                valExpired.Text = expired.ToString();

                LoadRecentWelders(welders, quals);
                LoadMethodDistribution(quals, now);
                LoadExpiring(expiring, now);

                lblUpdate.Text = "最后更新：" + DateTime.Now.ToString("yyyy-MM-dd HH:mm");
            }
            catch (Exception ex)
            {
                lblUpdate.Text = "加载失败：" + ex.Message;
            }
        }

        /// <summary>最近添加的焊工（建档时间倒序，取前 8 条）—— 对应原版 LoadRecentWelders。</summary>
        private void LoadRecentWelders(List<Welder> welders, List<WeldingQualification> quals)
        {
            var rows = new List<RecentRow>();
            var recent = welders
                .OrderByDescending(w => w.CreateTime)
                .ThenByDescending(w => w.Id)
                .Take(8);

            foreach (var w in recent)
            {
                int count = quals.Count(q => q.WelderId == w.Id);
                var row = new RecentRow
                {
                    EmployeeNo = w.EmployeeNo,
                    Name = w.Name,
                    Company = w.Company,
                    Department = w.Department,
                    Status = w.Status,
                    QualCount = count,
                    CertExpireText = w.CertExpireDate.HasValue ? w.CertExpireDate.Value.ToString("yyyy-MM-dd") : "",
                    Severity = 0
                };
                // 证书已过期 → 整行标红（原版 DefaultCellStyle.ForeColor = ColorDanger）
                if (w.CertExpireDate.HasValue && w.CertExpireDate.Value.Date < DateTime.Now.Date)
                    row.Severity = 2;
                rows.Add(row);
            }

            dgRecent.ItemsSource = rows;
        }

        /// <summary>焊接方法分布（按项目数降序）—— 对应原版 LoadMethodDistribution。</summary>
        private void LoadMethodDistribution(List<WeldingQualification> quals, DateTime now)
        {
            var rows = new List<MethodRow>();
            var groups = quals
                .Where(q => !string.IsNullOrWhiteSpace(q.WeldMethod))
                .GroupBy(q => q.WeldMethod)
                .OrderByDescending(g => g.Count());

            foreach (var g in groups)
            {
                string name;
                CodeBuilderService.WeldMethods.TryGetValue(g.Key, out name);
                int soon = g.Count(q => q.CertExpireDate.HasValue &&
                                        q.CertExpireDate.Value.Date >= now &&
                                        (q.CertExpireDate.Value.Date - now).TotalDays <= ExpiringDays);
                rows.Add(new MethodRow
                {
                    Method = g.Key,
                    MethodName = name ?? "",
                    QualCount = g.Count(),
                    WelderCount = g.Select(q => q.WelderId).Distinct().Count(),
                    ExpiringSoon = soon
                });
            }

            dgMethod.ItemsSource = rows;
        }

        /// <summary>即将到期的资质预警（按到期日升序，取前 100 条）—— 对应原版 LoadExpiring。</summary>
        private void LoadExpiring(List<WeldingQualification> expiring, DateTime now)
        {
            var rows = new List<ExpiringRow>();
            foreach (var q in expiring.OrderBy(q => q.CertExpireDate.Value).Take(100))
            {
                int days = (q.CertExpireDate.Value.Date - now).Days;
                rows.Add(new ExpiringRow
                {
                    WelderName = q.WelderName,
                    ProjectCode = q.ProjectCode,
                    WeldMethod = q.WeldMethod,
                    MaterialCategory = q.MaterialCategory,
                    TestPiecePosition = q.TestPiecePosition,
                    ExpireText = q.CertExpireDate.Value.ToString("yyyy-MM-dd"),
                    Days = days,
                    // ≤30 天标红，其余（≤90 天）标橙
                    Severity = days <= 30 ? 2 : 1
                });
            }

            dgExpiring.ItemsSource = rows;
        }

        /// <summary>最近添加的焊工行（对应原版 DataTable 的 7 列）。</summary>
        public sealed class RecentRow
        {
            public string EmployeeNo { get; set; }
            public string Name { get; set; }
            public string Company { get; set; }
            public string Department { get; set; }
            public string Status { get; set; }
            public int QualCount { get; set; }
            public string CertExpireText { get; set; }
            /// <summary>0 = 默认；2 = 已过期（红）。</summary>
            public int Severity { get; set; }
        }

        /// <summary>焊接方法分布行（对应原版 DataTable 的 5 列）。</summary>
        public sealed class MethodRow
        {
            public string Method { get; set; }
            public string MethodName { get; set; }
            public int QualCount { get; set; }
            public int WelderCount { get; set; }
            public int ExpiringSoon { get; set; }
        }

        /// <summary>到期预警行（对应原版 DataTable 的 7 列）。</summary>
        public sealed class ExpiringRow
        {
            public string WelderName { get; set; }
            public string ProjectCode { get; set; }
            public string WeldMethod { get; set; }
            public string MaterialCategory { get; set; }
            public string TestPiecePosition { get; set; }
            public string ExpireText { get; set; }
            public int Days { get; set; }
            /// <summary>1 = ≤90 天（橙）；2 = ≤30 天（红）。</summary>
            public int Severity { get; set; }
        }
    }
}
