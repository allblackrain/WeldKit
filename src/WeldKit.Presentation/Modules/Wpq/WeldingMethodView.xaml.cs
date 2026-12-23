using System;
using System.Data;
using System.Windows.Controls;
using System.Windows.Input;
using WeldKit.Application.Abstractions.Wpq;

namespace WeldKit.Presentation.Modules.Wpq
{
    /// <summary>
    /// 焊接方法管理页 —— 复刻原参考实现 的 WeldingMethodForm：
    /// 标题 + 数据表；列头与列宽按原版 LoadData() 设置，双击行进入编辑对话框。
    /// </summary>
    public sealed partial class WeldingMethodView : UserControl, IRefreshable
    {
        private readonly IWpqWeldingMethodRepository _repo;

        public WeldingMethodView(IWpqWeldingMethodRepository repo)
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

        /// <summary>对应原 LoadData()：取全部启用方法并按原版列头/列宽呈现。</summary>
        private void LoadData()
        {
            DataTable dt = _repo.GetAll();
            // 原版隐藏 id / is_active / created_at 等技术列
            foreach (var col in new[] { "is_active", "created_at" })
            {
                if (dt.Columns.Contains(col)) dt.Columns.Remove(col);
            }
            dgv.ItemsSource = dt.DefaultView;
        }

        private void Dgv_MouseDoubleClick(object sender, MouseButtonEventArgs e)
        {
            EditRecord();
        }

        /// <summary>对应原 EditRecord()：取当前行 id → 载入模型 → 打开编辑对话框 → 确定后写回并刷新。</summary>
        private void EditRecord()
        {
            var row = dgv.SelectedItem as DataRowView;
            if (row == null) return;
            int id = Convert.ToInt32(row["id"]);
            var wm = _repo.GetById(id);
            if (wm == null) return;

            var dlg = new WeldingMethodEditDialog(wm) { Owner = System.Windows.Window.GetWindow(this) };
            if (dlg.ShowDialog() == true)
            {
                _repo.Update(dlg.WeldingMethod);
                LoadData();
            }
        }
    }
}
