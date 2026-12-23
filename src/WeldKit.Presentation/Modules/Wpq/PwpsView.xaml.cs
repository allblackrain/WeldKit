using System;
using System.Data;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using WeldKit.Application.Abstractions.Wpq;
using WeldKit.Application.Wpq;

namespace WeldKit.Presentation.Modules.Wpq
{
    /// <summary>
    /// pWPS 管理页 —— 复刻原参考实现 的 PwpsForm：
    /// 标题 + 工具栏（搜索/新建/查看/生成报告/刷新）+ 数据表；
    /// 列头与列宽按原版 FormatColumns() 设置，双击行进入编辑对话框。
    /// </summary>
    public sealed partial class PwpsView : UserControl, IRefreshable
    {
        private readonly IWpqPwpsRepository _repo;
        private readonly IWpqMaterialRepository _matRepo;
        private readonly IWpqWeldingMethodRepository _wmRepo;
        private readonly IWpqReferenceRepository _refs;
        private readonly IWpqReportService _report;
        private readonly ISketchStorage _sketches;

        /// <summary>删记录时连带删接头简图（2026-11-13）；null 时退回裸删除（只删库行）。</summary>
        private readonly WpqRecordDeletionService _deletion;

        public PwpsView(IWpqPwpsRepository repo,
                        IWpqMaterialRepository matRepo,
                        IWpqWeldingMethodRepository wmRepo,
                        IWpqReportService report,
                        ISketchStorage sketches,
                        IWpqReferenceRepository refs,
                        WpqRecordDeletionService deletion = null)
        {
            if (repo == null) throw new ArgumentNullException("repo");
            if (matRepo == null) throw new ArgumentNullException("matRepo");
            if (wmRepo == null) throw new ArgumentNullException("wmRepo");
            _repo = repo;
            _matRepo = matRepo;
            _wmRepo = wmRepo;
            _refs = refs;
            _report = report ?? throw new ArgumentNullException("report");
            _sketches = sketches ?? throw new ArgumentNullException("sketches");
            _deletion = deletion;
            InitializeComponent();
            LoadData();
        }

        public void RefreshData()
        {
            LoadData();
        }

        /// <summary>对应原 LoadData()。</summary>
        private void LoadData()
        {
            dgv.ItemsSource = _repo.GetAll().DefaultView;
        }

        /// <summary>对应原 SearchData()。</summary>
        private void SearchData()
        {
            dgv.ItemsSource = _repo.Search(txtSearch.Text.Trim()).DefaultView;
        }

        /// <summary>对应原 txtSearch_KeyDown：回车触发搜索。</summary>
        private void TxtSearch_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Enter) SearchData();
        }

        private void Dgv_MouseDoubleClick(object sender, MouseButtonEventArgs e)
        {
            ViewRecord();
        }

        private void BtnSearch_Click(object sender, RoutedEventArgs e)
        {
            SearchData();
        }

        private void BtnRefresh_Click(object sender, RoutedEventArgs e)
        {
            LoadData();
        }

        /// <summary>对应原 AddRecord()：新建 pWPS 对话框 → 确定后 Insert 并刷新。</summary>
        private void BtnAdd_Click(object sender, RoutedEventArgs e)
        {
            AddRecord();
        }

        private void AddRecord()
        {
            var dlg = new PwpsEditDialog(_matRepo, _wmRepo, _sketches, _refs) { Owner = Window.GetWindow(this) };
            if (dlg.ShowDialog() == true)
            {
                _repo.Insert(dlg.Pwps);
                LoadData();
                MessageBox.Show("pWPS创建成功！", "提示", MessageBoxButton.OK, MessageBoxImage.Information);
            }
        }

        private void BtnView_Click(object sender, RoutedEventArgs e)
        {
            ViewRecord();
        }

        /// <summary>对应原 ViewRecord()：取当前行 id → 载入模型 → 打开编辑对话框 → 确定后写回并刷新。</summary>
        private void ViewRecord()
        {
            var row = dgv.SelectedItem as DataRowView;
            if (row == null) return;
            int id = Convert.ToInt32(row["id"]);
            var pwps = _repo.GetById(id);
            if (pwps == null) return;

            var dlg = new PwpsEditDialog(_matRepo, _wmRepo, pwps, _sketches, _refs) { Owner = Window.GetWindow(this) };
            if (dlg.ShowDialog() != true) return;
            _repo.Update(dlg.Pwps);
            LoadData();
            MessageBox.Show($"pWPS {dlg.Pwps.PwpsNo} 已保存！", "提示", MessageBoxButton.OK, MessageBoxImage.Information);
        }

        /// <summary>删除当前选中的 pWPS（2026-10-28 用户要求）。</summary>
        private void BtnDelete_Click(object sender, RoutedEventArgs e)
        {
            var row = dgv.SelectedItem as DataRowView;
            if (row == null)
            {
                MessageBox.Show("请先在列表中选择要删除的 pWPS。", "提示", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            int id = Convert.ToInt32(row["id"]);
            string no = Convert.ToString(row["pwps_no"]);
            if (MessageBox.Show(string.Format(
                    "确定要删除 pWPS「{0}」吗？\n\n将同时删除它的工艺参数、厚度覆盖范围与接头简图，删除后不可恢复。",
                    no),
                "确认删除", MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes)
            {
                return;
            }

            try
            {
                // 2026-11-13：图在 Sketches 目录里，只删库行会留下永远删不掉的无主文件
                if (_deletion != null) _deletion.DeletePwps(id); else _repo.Delete(id);
                LoadData();
            }
            catch (Exception ex)
            {
                // PQR 以 pWPS 为编制基准（pqr.pwps_id 外键），被引用时数据库会拒绝删除；
                // 这里翻译成人话，而不是抛「FOREIGN KEY constraint failed」。
                string msg = (ex.Message ?? string.Empty).IndexOf("FOREIGN KEY", StringComparison.OrdinalIgnoreCase) >= 0
                    ? string.Format("pWPS「{0}」已被 PQR 引用（评定以 pWPS 为编制基准），不能删除。\n\n"
                        + "请先删除引用它的 PQR，再回来删这条 pWPS。", no)
                    : "删除失败：" + ex.Message;
                MessageBox.Show(msg, "删除 pWPS", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }

        /// <summary>对应原 GenerateReport()：报告生成器尚未移植，按钮保留并给出提示。</summary>
        private void BtnReport_Click(object sender, RoutedEventArgs e)
        {
            var row = dgv.SelectedItem as DataRowView;
            if (row == null)
            {
                MessageBox.Show("请先选择一条 pWPS 记录。", "提示", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
            var pwps = _repo.GetById(Convert.ToInt32(row["id"]));
            if (pwps == null) return;
            string path = _report.SaveAndOpen(_report.GeneratePwpsReport(pwps), "pWPS_" + pwps.PwpsNo + ".html");
            MessageBox.Show("pWPS报告已生成:\n" + path, "报告生成成功", MessageBoxButton.OK, MessageBoxImage.Information);
        }
    }
}
