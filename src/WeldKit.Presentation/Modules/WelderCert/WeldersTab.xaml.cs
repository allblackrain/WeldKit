using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using WeldKit.Application.Abstractions.WelderCert;
using WeldKit.Domain.WelderCert.Models;

namespace WeldKit.Presentation.Modules.WelderCert
{
    /// <summary>
    /// 焊工管理页 —— 复刻原 TSG Z6002 参考实现 <c>MainForm</c> 的「👷 焊工管理」Tab（region 焊工管理
    /// 与 region 焊工资格操作）：
    /// 顶部工具栏（<c>panelWelderTop</c>：搜索框 + 查询/新增/编辑/删除/刷新 +
    /// 查看资格/新增资格/编辑资格/删除资格 共 9 个按钮）
    /// + <c>dgvWelders</c>（焊工列表）+ <c>dgvQualifications</c>（资格列表）。
    ///
    /// 「查看资格/新增资格/编辑资格/删除资格」四项均针对焊工列表中选中的焊工；
    /// 焊工持有多项资格时弹出选择列表（<see cref="QualificationSelectDialog"/>）。
    /// </summary>
    public sealed partial class WeldersTab : UserControl, IRefreshable
    {
        private readonly IWelderCertRepository _repo;

        public WeldersTab(IWelderCertRepository repo)
        {
            if (repo == null) throw new ArgumentNullException("repo");
            _repo = repo;
            InitializeComponent();
            LoadWelders();
        }

        /// <summary>主壳切回本页时刷新（对应原版「切换至该页时自动刷新」）。</summary>
        public void RefreshData()
        {
            LoadWelders(txtWelderSearch.Text.Trim(), SelectedWelderId());
        }

        #region 焊工列表

        /// <summary>当前选中焊工的 Id（原版 dgvWelders.SelectedRows[0].Cells["ID"]）。</summary>
        private int? SelectedWelderId()
        {
            var w = dgvWelders.SelectedItem as Welder;
            return w == null ? (int?)null : w.Id;
        }

        /// <summary>
        /// 对应原 <c>LoadWelders(keyword, materialCode, fillerCode)</c>。
        /// 本 Tab 没有母材 / 焊材筛选控件（原版也只有搜索框），故按原版分支：
        /// 关键词为空 → <c>GetAllWelders()</c>；否则 → <c>SearchWelders(keyword)</c>。
        /// 原版仅在 materialCode/fillerCode 非空时才走 <c>SearchWeldersByCategory</c>，本页不触发该分支。
        /// </summary>
        /// <param name="reselectId">刷新后需重新选中的焊工 Id（保持资格列表跟随同一焊工）。</param>
        private void LoadWelders(string keyword = null, int? reselectId = null)
        {
            try
            {
                List<Welder> welders;
                if (string.IsNullOrEmpty(keyword))
                    welders = _repo.GetAllWelders();
                else
                    welders = _repo.SearchWelders(keyword);

                dgvWelders.ItemsSource = welders;
                if (reselectId.HasValue)
                {
                    foreach (var w in welders)
                    {
                        if (w.Id == reselectId.Value)
                        {
                            dgvWelders.SelectedItem = w;
                            break;
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show("加载焊工数据失败：" + ex.Message, "错误", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private void DgvWelders_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            LoadQualificationsForSelectedWelder();
        }

        /// <summary>
        /// 资格列表展示当前选中焊工的持证项目（列头同原 <c>DisplayQualifications</c> 的 18 列）。
        /// 原版 <c>dgvQualifications</c> 由「资格查询」页的精确查询填充；本页作为焊工管理页，
        /// 让其跟随当前选中焊工展示，与四个「资格操作」按钮的语义一致。
        /// </summary>
        private void LoadQualificationsForSelectedWelder()
        {
            var welder = dgvWelders.SelectedItem as Welder;
            if (welder == null)
            {
                dgvQualifications.ItemsSource = null;
                return;
            }
            dgvQualifications.ItemsSource = _repo.GetQualificationsByWelderId(welder.Id);
        }

        #endregion

        #region 焊工工具栏

        private void TxtWelderSearch_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Enter) LoadWelders(txtWelderSearch.Text.Trim());
        }

        /// <summary>对应原 btnWelderSearch_Click。</summary>
        private void BtnWelderSearch_Click(object sender, RoutedEventArgs e)
        {
            LoadWelders(txtWelderSearch.Text.Trim());
        }

        /// <summary>对应原 btnWelderAdd_Click。</summary>
        private void BtnWelderAdd_Click(object sender, RoutedEventArgs e)
        {
            var dlg = new WelderEditDialog(null) { Owner = Window.GetWindow(this) };
            if (dlg.ShowDialog() == true)
            {
                _repo.AddWelder(dlg.Welder);
                LoadWelders();
            }
        }

        /// <summary>对应原 btnWelderEdit_Click。</summary>
        private void BtnWelderEdit_Click(object sender, RoutedEventArgs e)
        {
            var row = dgvWelders.SelectedItem as Welder;
            if (row == null)
            {
                MessageBox.Show("请先选择一条焊工记录", "提示", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            var welder = _repo.GetWelderById(row.Id);
            if (welder == null) return;

            var dlg = new WelderEditDialog(welder) { Owner = Window.GetWindow(this) };
            if (dlg.ShowDialog() == true)
            {
                _repo.UpdateWelder(dlg.Welder);
                LoadWelders();
            }
        }

        /// <summary>对应原 btnWelderDelete_Click。</summary>
        private void BtnWelderDelete_Click(object sender, RoutedEventArgs e)
        {
            var row = dgvWelders.SelectedItem as Welder;
            if (row == null)
            {
                MessageBox.Show("请先选择一条焊工记录", "提示", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            if (MessageBox.Show(string.Format("确定要删除焊工 \"{0}\" 及其所有资格记录吗？", row.Name), "确认删除",
                MessageBoxButton.YesNo, MessageBoxImage.Warning) == MessageBoxResult.Yes)
            {
                _repo.DeleteWelder(row.Id);
                LoadWelders();
            }
        }

        /// <summary>对应原 btnWelderRefresh_Click。</summary>
        private void BtnWelderRefresh_Click(object sender, RoutedEventArgs e)
        {
            txtWelderSearch.Text = "";
            LoadWelders();
        }

        #endregion

        #region 焊工资格操作（基于焊工列表中选中的焊工）

        /// <summary>对应原 GetSelectedWelder()。</summary>
        private Welder GetSelectedWelder()
        {
            var row = dgvWelders.SelectedItem as Welder;
            if (row == null)
            {
                MessageBox.Show("请先在焊工列表中选择一名焊工", "提示", MessageBoxButton.OK, MessageBoxImage.Information);
                return null;
            }
            return _repo.GetWelderById(row.Id);
        }

        /// <summary>
        /// 对应原 SelectQualification(welder, action)：焊工持有多项资格时弹出选择列表，
        /// 仅一项时直接返回，无资格时提示。
        /// </summary>
        private WeldingQualification SelectQualification(Welder welder, string action)
        {
            var quals = _repo.GetQualificationsByWelderId(welder.Id);
            if (quals.Count == 0)
            {
                MessageBox.Show(string.Format("焊工 {0} 暂无持证项目。", welder.Name), "提示",
                    MessageBoxButton.OK, MessageBoxImage.Information);
                return null;
            }
            if (quals.Count == 1) return quals[0];

            var dlg = new QualificationSelectDialog(welder.Name, quals, action) { Owner = Window.GetWindow(this) };
            return dlg.ShowDialog() == true ? dlg.SelectedQualification : null;
        }

        /// <summary>对应原 btnQualView_Click。</summary>
        private void BtnQualView_Click(object sender, RoutedEventArgs e)
        {
            var welder = GetSelectedWelder();
            if (welder == null) return;

            var quals = _repo.GetQualificationsByWelderId(welder.Id);
            var dlg = new WelderQualificationViewDialog(welder, quals) { Owner = Window.GetWindow(this) };
            dlg.ShowDialog();
        }

        /// <summary>
        /// 对应原 btnQualAdd_Click：打开资格新增对话框（原 QualificationEditForm，
        /// 本模块由并行工作提供 <see cref="QualificationEditDialog"/>），新增后刷新两表并提示。
        /// </summary>
        private void BtnQualAdd_Click(object sender, RoutedEventArgs e)
        {
            var welder = GetSelectedWelder();
            if (welder == null) return;

            var dlg = new QualificationEditDialog(_repo, _repo.GetAllWelders()) { Owner = Window.GetWindow(this) };
            dlg.PreselectWelder(welder.Id);
            if (dlg.ShowDialog() != true) return;

            _repo.AddQualification(dlg.Qualification);
            LoadWelders(null, welder.Id);
            MessageBox.Show(string.Format("已为 {0} 添加资格：{1}", welder.Name, dlg.Qualification.ProjectCode), "完成",
                MessageBoxButton.OK, MessageBoxImage.Information);
        }

        /// <summary>对应原 btnQualEdit_Click：持多项资格时先弹选择列表，再打开资格编辑对话框。</summary>
        private void BtnQualEdit_Click(object sender, RoutedEventArgs e)
        {
            var welder = GetSelectedWelder();
            if (welder == null) return;

            var qual = SelectQualification(welder, "编辑");
            if (qual == null) return;

            var dlg = new QualificationEditDialog(_repo, _repo.GetAllWelders(), qual) { Owner = Window.GetWindow(this) };
            if (dlg.ShowDialog() != true) return;

            _repo.UpdateQualification(dlg.Qualification);
            LoadWelders(null, welder.Id);
            MessageBox.Show("资格已更新。", "完成", MessageBoxButton.OK, MessageBoxImage.Information);
        }

        /// <summary>对应原 btnQualDelete_Click：持多项资格时先弹选择列表，确认后删除。</summary>
        private void BtnQualDelete_Click(object sender, RoutedEventArgs e)
        {
            var welder = GetSelectedWelder();
            if (welder == null) return;

            var qual = SelectQualification(welder, "删除");
            if (qual == null) return;

            string code = string.IsNullOrWhiteSpace(qual.ProjectCode)
                ? string.Format("{0}-{1}-{2}", qual.WeldMethod, qual.MaterialCategory, qual.TestPiecePosition)
                : qual.ProjectCode;

            if (MessageBox.Show(string.Format("确定要删除 {0} 的资格 \"{1}\" 吗？", welder.Name, code), "确认删除",
                MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes) return;

            _repo.DeleteQualification(qual.Id);
            LoadWelders(null, welder.Id);
        }

        #endregion
    }
}
