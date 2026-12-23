using System;
using System.Data;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using WeldKit.Application.Abstractions.Wpq;
using WeldKit.Domain.Wpq.Models;

namespace WeldKit.Presentation.Modules.Wpq
{
    /// <summary>
    /// 母材管理页（原 BaseMetalForm）。2026-11-06 起一张表拆成两张，页面用标签页切换：
    /// <list type="bullet">
    /// <item>「母材牌号」= 牌号 / 标准 / UNS / σb下限（base_metal_grades）；</item>
    /// <item>「分类分组」= 类别号 / 组别号 / 备注（base_metal_class_groups）。</item>
    /// </list>
    /// 牌号页的类别号/组别号是 JOIN 出来的只读列 —— 要改归属请到「分类分组」页，
    /// 否则同一个组别会在两个地方各有说法。
    /// </summary>
    public sealed partial class BaseMetalView : UserControl, IRefreshable
    {
        private readonly IWpqMaterialRepository _repo;

        public BaseMetalView(IWpqMaterialRepository repo)
        {
            if (repo == null) throw new ArgumentNullException("repo");
            _repo = repo;
            InitializeComponent();
            LoadData();
        }

        public void RefreshData()
        {
            LoadData();
        }

        // ==================== 母材牌号 ====================

        /// <summary>对应原 txtSearch_KeyDown：回车即搜索。</summary>
        private void TxtSearch_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Enter) SearchData();
        }

        /// <summary>取全部启用牌号（列名=数据库列名，直接绑定；类别/组别由仓储 JOIN 出来）。</summary>
        private void LoadData()
        {
            dgv.ItemsSource = _repo.GetAllBaseMetals().DefaultView;
            dgvGroup.ItemsSource = _repo.GetAllBaseMetalGroups().DefaultView;
        }

        /// <summary>按 牌号/类别号/组别号/标准/UNS 模糊匹配。</summary>
        private void SearchData()
        {
            dgv.ItemsSource = _repo.SearchBaseMetals(txtSearch.Text.Trim()).DefaultView;
        }

        private void BtnSearch_Click(object sender, RoutedEventArgs e)
        {
            SearchData();
        }

        private void BtnRefresh_Click(object sender, RoutedEventArgs e)
        {
            LoadData();
        }

        private void BtnAdd_Click(object sender, RoutedEventArgs e)
        {
            AddRecord();
        }

        private void BtnEdit_Click(object sender, RoutedEventArgs e)
        {
            EditRecord();
        }

        private void BtnDelete_Click(object sender, RoutedEventArgs e)
        {
            DeleteRecord();
        }

        /// <summary>空模型打开编辑对话框，确定后插入并刷新。</summary>
        private void AddRecord()
        {
            var dlg = new BaseMetalEditDialog(null, _repo) { Owner = Window.GetWindow(this) };
            if (dlg.ShowDialog() == true)
            {
                TrySave(() => _repo.InsertBaseMetal(dlg.BaseMetal), "新增母材牌号");
            }
        }

        /// <summary>取当前行 id → 载入模型 → 编辑 → 确定后更新并刷新。</summary>
        private void EditRecord()
        {
            var row = dgv.SelectedItem as DataRowView;
            if (row == null) return;
            int id = Convert.ToInt32(row["id"]);
            var bm = _repo.GetBaseMetalById(id);
            if (bm == null) return;

            var dlg = new BaseMetalEditDialog(bm, _repo) { Owner = Window.GetWindow(this) };
            if (dlg.ShowDialog() == true)
            {
                TrySave(() => _repo.UpdateBaseMetal(dlg.BaseMetal), "修改母材牌号");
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
                _repo.DeleteBaseMetal(id);
                LoadData();
            }
        }

        /// <summary>双击行进入编辑（与原 WeldingMethodForm 交互一致）。</summary>
        private void Dgv_MouseDoubleClick(object sender, MouseButtonEventArgs e)
        {
            EditRecord();
        }

        // ==================== 分类分组 ====================

        private void TxtGroupSearch_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Enter) SearchGroupData();
        }

        private void SearchGroupData()
        {
            dgvGroup.ItemsSource = _repo.SearchBaseMetalGroups(txtGroupSearch.Text.Trim()).DefaultView;
        }

        private void BtnGroupSearch_Click(object sender, RoutedEventArgs e)
        {
            SearchGroupData();
        }

        private void BtnGroupRefresh_Click(object sender, RoutedEventArgs e)
        {
            LoadData();
        }

        private void BtnGroupAdd_Click(object sender, RoutedEventArgs e)
        {
            var dlg = new BaseMetalGroupEditDialog(null) { Owner = Window.GetWindow(this) };
            if (dlg.ShowDialog() != true) return;
            try
            {
                _repo.InsertBaseMetalGroup(dlg.Group);
                LoadData();
            }
            catch (Microsoft.Data.Sqlite.SqliteException ex) when (ex.Message.IndexOf("UNIQUE", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                MessageBox.Show("这个「类别号 + 组别号」已经存在了。", "重复",
                    MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }

        private void BtnGroupEdit_Click(object sender, RoutedEventArgs e)
        {
            EditGroup();
        }

        private void DgvGroup_MouseDoubleClick(object sender, MouseButtonEventArgs e)
        {
            EditGroup();
        }

        private void EditGroup()
        {
            var row = dgvGroup.SelectedItem as DataRowView;
            if (row == null) return;
            int id = Convert.ToInt32(row["id"]);
            var grp = _repo.GetBaseMetalGroupById(id);
            if (grp == null) return;

            var dlg = new BaseMetalGroupEditDialog(grp) { Owner = Window.GetWindow(this) };
            if (dlg.ShowDialog() != true) return;
            try
            {
                _repo.UpdateBaseMetalGroup(dlg.Group);
                LoadData();
            }
            catch (Microsoft.Data.Sqlite.SqliteException ex) when (ex.Message.IndexOf("UNIQUE", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                MessageBox.Show("这个「类别号 + 组别号」已经存在了。", "重复",
                    MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }

        private void BtnGroupDelete_Click(object sender, RoutedEventArgs e)
        {
            var row = dgvGroup.SelectedItem as DataRowView;
            if (row == null) return;
            int id = Convert.ToInt32(row["id"]);
            int count = _repo.CountBaseMetalsInGroup(id);
            if (count > 0)
            {
                MessageBox.Show(
                    string.Format("该分组下还有 {0} 个牌号，不能删除。\n请先到「母材牌号」页把这些牌号改到别的分组，或停用它们。",
                        count),
                    "无法删除", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
            if (MessageBox.Show("确定要删除此分组吗？", "确认删除", MessageBoxButton.YesNo, MessageBoxImage.Warning)
                != MessageBoxResult.Yes) return;
            try
            {
                _repo.DeleteBaseMetalGroup(id);
                LoadData();
            }
            catch (InvalidOperationException ex)
            {
                MessageBox.Show(ex.Message, "无法删除", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }

        /// <summary>新增/修改牌号时的异常兜底：让"缺类别号"这类可预期错误显示成提示，而不是崩掉整个页面。</summary>
        private void TrySave(Action save, string title)
        {
            try
            {
                save();
                LoadData();
            }
            catch (InvalidOperationException ex)
            {
                MessageBox.Show(ex.Message, title, MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }
    }
}
