using System;
using System.Data;
using System.Data.Common;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using WeldKit.Application.Abstractions.Wpq;

namespace WeldKit.Presentation.Modules.Wpq
{
    /// <summary>
    /// 填充金属管理页（2026-11-06 起两个标签页）：
    /// · 「填充金属牌号表」= `filler_metal_grades`，商业牌号/标准型号 → 分类代号的翻译表（**排在前**）；
    /// · 「填充金属类别」= `filler_metal_categories`，一行一个分类代号（标准表2~表4）。
    ///
    /// <para>两页并排是因为它们是一层上的两件事：录入时按别名表解析牌号，解析出来的分类代号
    /// 又必须在上面的类别表里存在。分成两个导航项时，改代号得跑去另一页看有哪些可选，
    /// 录别名时也看不到代号清单 —— 合成一页两标签，对照着看。
    /// 牌号表排前面是因为它是日常录入入口（录 PQR/pWPS 时现填），类别目录是查资料。</para>
    ///
    /// 列头与列宽按原版 FormatColumns() 设置（类别页隐藏 is_active/created_at/updated_at；
    /// 「型号」列随 `filler_metal_categories.grade` 于 2026-11-06 删除 —— 这张表只有分类代号，没有牌号）。
    /// </summary>
    public sealed partial class FillerMetalView : UserControl, IRefreshable
    {
        private readonly IWpqMaterialRepository _repo;

        public FillerMetalView(IWpqMaterialRepository repo)
        {
            if (repo == null) throw new ArgumentNullException("repo");
            _repo = repo;
            InitializeComponent();
            LoadData();
            LoadGradeData();
        }

        public void RefreshData()
        {
            LoadData();
            LoadGradeData();
        }

        // ==================== 填充金属类别 ====================

        /// <summary>对应原 txtSearch_KeyDown：回车即搜索。</summary>
        private void TxtSearch_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Enter) SearchData();
        }

        /// <summary>取全部启用填充金属（按 id = 播种顺序，不做业务字段排序）。</summary>
        private void LoadData()
        {
            DataTable dt = _repo.GetAllFillerMetals();
            dgv.ItemsSource = dt.DefaultView;
        }

        /// <summary>按 分类代号/类型/标准/分类依据 模糊匹配。</summary>
        private void SearchData()
        {
            DataTable dt = _repo.SearchFillerMetals(txtSearch.Text.Trim());
            dgv.ItemsSource = dt.DefaultView;
        }

        private void BtnSearch_Click(object sender, RoutedEventArgs e) { SearchData(); }

        private void BtnRefresh_Click(object sender, RoutedEventArgs e) { LoadData(); }

        private void BtnAdd_Click(object sender, RoutedEventArgs e) { AddRecord(); }

        private void BtnEdit_Click(object sender, RoutedEventArgs e) { EditRecord(); }

        private void BtnDelete_Click(object sender, RoutedEventArgs e) { DeleteRecord(); }

        /// <summary>空模型打开编辑对话框，确定后插入并刷新。</summary>
        private void AddRecord()
        {
            var dlg = new FillerMetalEditDialog(null) { Owner = Window.GetWindow(this) };
            if (dlg.ShowDialog() == true)
            {
                _repo.InsertFillerMetal(dlg.FillerMetal);
                LoadData();
            }
        }

        /// <summary>取当前行 id → 载入模型 → 编辑 → 确定后更新并刷新。</summary>
        private void EditRecord()
        {
            var row = dgv.SelectedItem as DataRowView;
            if (row == null) return;
            int id = Convert.ToInt32(row["id"]);
            var fm = _repo.GetFillerMetalById(id);
            if (fm == null) return;

            var dlg = new FillerMetalEditDialog(fm) { Owner = Window.GetWindow(this) };
            if (dlg.ShowDialog() == true)
            {
                _repo.UpdateFillerMetal(dlg.FillerMetal);
                LoadData();
            }
        }

        /// <summary>删除前确认，确认后软删除并刷新。</summary>
        private void DeleteRecord()
        {
            var row = dgv.SelectedItem as DataRowView;
            if (row == null) return;
            if (MessageBox.Show("确定要删除此记录吗？", "确认删除", MessageBoxButton.YesNo, MessageBoxImage.Warning) == MessageBoxResult.Yes)
            {
                int id = Convert.ToInt32(row["id"]);
                _repo.DeleteFillerMetal(id);
                LoadData();
            }
        }

        /// <summary>双击行进入编辑（与原 WeldingMethodForm 交互一致）。</summary>
        private void Dgv_MouseDoubleClick(object sender, MouseButtonEventArgs e) { EditRecord(); }

        // ==================== 填充金属牌号表（filler_metal_grades） ====================

        private void TxtGradeSearch_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Enter) SearchGradeData();
        }

        /// <summary>取全部别名（按 id 顺序）。</summary>
        private void LoadGradeData()
        {
            DataTable dt = _repo.GetAllFillerMetalGrades();
            dgvGrade.ItemsSource = dt.DefaultView;
        }

        /// <summary>按 别名/标准型号/分类代号/类型/标准 模糊匹配。</summary>
        private void SearchGradeData()
        {
            DataTable dt = _repo.SearchFillerMetalGrades(txtGradeSearch.Text.Trim());
            dgvGrade.ItemsSource = dt.DefaultView;
        }

        private void BtnGradeSearch_Click(object sender, RoutedEventArgs e) { SearchGradeData(); }

        private void BtnGradeRefresh_Click(object sender, RoutedEventArgs e) { LoadGradeData(); }

        private void BtnGradeAdd_Click(object sender, RoutedEventArgs e) { AddGradeRecord(); }

        private void BtnGradeEdit_Click(object sender, RoutedEventArgs e) { EditGradeRecord(); }

        private void BtnGradeDelete_Click(object sender, RoutedEventArgs e) { DeleteGradeRecord(); }

        /// <summary>空模型打开别名对话框，确定后插入并刷新；牌号唯一冲突时提示。</summary>
        private void AddGradeRecord()
        {
            var dlg = new FillerMetalGradeEditDialog(null, _repo) { Owner = Window.GetWindow(this) };
            if (dlg.ShowDialog() != true) return;
            try
            {
                _repo.InsertFillerMetalGrade(dlg.Grade);
                LoadGradeData();
            }
            catch (DbException ex) when (ex.Message.Contains("UNIQUE"))
            {
                MessageBox.Show("该牌号/型号已存在，请修改后重试。", "重复", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }

        /// <summary>取当前行 id → 载入模型 → 编辑 → 确定后更新并刷新。</summary>
        private void EditGradeRecord()
        {
            var row = dgvGrade.SelectedItem as DataRowView;
            if (row == null) return;
            int id = Convert.ToInt32(row["id"]);
            var a = _repo.GetFillerMetalGradeById(id);
            if (a == null) return;

            var dlg = new FillerMetalGradeEditDialog(a, _repo) { Owner = Window.GetWindow(this) };
            if (dlg.ShowDialog() != true) return;
            try
            {
                _repo.UpdateFillerMetalGrade(dlg.Grade);
                LoadGradeData();
            }
            catch (DbException ex) when (ex.Message.Contains("UNIQUE"))
            {
                MessageBox.Show("该牌号/型号已存在，请修改后重试。", "重复", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }

        /// <summary>删除前弹确认（含别名），确认后删除并刷新。</summary>
        private void DeleteGradeRecord()
        {
            var row = dgvGrade.SelectedItem as DataRowView;
            if (row == null) return;
            int id = Convert.ToInt32(row["id"]);
            // 商业牌号可能为空（只有标准型号的焊材），确认框里用兜底过的显示名，别弹出个空引号
            string name = Convert.ToString(row["grade_display"]);
            if (MessageBox.Show($"确定要删除别名“{name}”吗？", "确认删除", MessageBoxButton.YesNo, MessageBoxImage.Warning) == MessageBoxResult.Yes)
            {
                _repo.DeleteFillerMetalGrade(id);
                LoadGradeData();
            }
        }

        private void DgvGrade_MouseDoubleClick(object sender, MouseButtonEventArgs e) { EditGradeRecord(); }
    }
}
