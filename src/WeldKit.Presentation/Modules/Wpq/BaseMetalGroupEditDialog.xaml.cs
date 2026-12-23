using System.Windows;
using WeldKit.Domain.Wpq.Models;

namespace WeldKit.Presentation.Modules.Wpq
{
    /// <summary>
    /// 母材分类分组编辑（类别号 / 组别号 / 备注）—— 2026-11-06 拆表后新增。
    ///
    /// <para>这一层原来没有独立入口：类别和组别是牌号行上的两列，录哪个牌号就顺手写一次。
    /// 拆出来后必须能单独维护，否则「表1 有 42 组」这件事只能靠录牌号间接完成。</para>
    /// </summary>
    public sealed partial class BaseMetalGroupEditDialog : Window
    {
        public BaseMetalGroup Group { get; private set; }

        public BaseMetalGroupEditDialog(BaseMetalGroup g)
        {
            Group = g ?? new BaseMetalGroup();
            InitializeComponent();
            Title = Group.Id > 0 ? "编辑分类分组" : "新增分类分组";
            if (g != null) LoadData();
        }

        private void LoadData()
        {
            txtCategory.Text = Group.CategoryCode;
            txtGroup.Text = Group.GroupCode == "—" ? "" : Group.GroupCode;
            txtRemarks.Text = Group.Remarks;
        }

        private void BtnOk_Click(object sender, RoutedEventArgs e)
        {
            Group.CategoryCode = (txtCategory.Text ?? "").Trim();
            // 组别号留空 = 该类别没有细分，按标准写法记「—」
            string grp = (txtGroup.Text ?? "").Trim();
            Group.GroupCode = grp.Length == 0 ? "—" : grp;
            Group.Remarks = (txtRemarks.Text ?? "").Trim();

            if (Group.CategoryCode.Length == 0)
            {
                MessageBox.Show("请填写类别号（如 Fe-1）。", "提示", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
            DialogResult = true;
        }

        private void BtnCancel_Click(object sender, RoutedEventArgs e)
        {
            DialogResult = false;
        }
    }
}
