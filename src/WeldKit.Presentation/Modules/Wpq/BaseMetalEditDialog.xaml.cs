using System;
using System.Collections.Generic;
using System.Data;
using System.Windows;
using WeldKit.Application.Abstractions.Wpq;
using WeldKit.Domain.Wpq.Models;

namespace WeldKit.Presentation.Modules.Wpq
{
    /// <summary>
    /// 母材牌号编辑对话框（2026-11-06 拆表后）。
    ///
    /// <para>原版是「牌号 + 类别号 + 组别号 + 标准 + UNS + σb下限 + 备注」七个自由输入框；
    /// 拆表后类别/组别归「分类分组」页维护，这里改成一个下拉选择 ——
    /// 同一串代码不该有两处入口，否则改了一处、另一处还对不上。</para>
    /// </summary>
    public sealed partial class BaseMetalEditDialog : Window
    {
        /// <summary>编辑后的模型（确定时才写回仓储）。</summary>
        public BaseMetal BaseMetal { get; private set; }

        /// <summary>下拉项：一个分类分组。显示「类别号 / 组别号」，非铁基只显示类别号。</summary>
        private sealed class GroupItem
        {
            public int Id { get; set; }
            public string CategoryCode { get; set; }
            public string GroupCode { get; set; }

            public string Display
            {
                get
                {
                    // 非铁基的组别号是「—」，单独显示成「Al-1」比「Al-1 / —」直观
                    if (string.IsNullOrWhiteSpace(GroupCode) || GroupCode == "—") return CategoryCode;
                    return CategoryCode + " / " + GroupCode;
                }
            }

            public override string ToString() { return Display; }
        }

        public BaseMetalEditDialog(BaseMetal bm, IWpqMaterialRepository repo)
        {
            if (repo == null) throw new ArgumentNullException("repo");
            BaseMetal = bm ?? new BaseMetal();
            InitializeComponent();
            Title = BaseMetal.Id > 0 ? "编辑母材" : "新增母材";
            LoadGroups(repo);

            // 原版：仅编辑（bm != null）时回填，新增时保持空白
            if (bm != null) LoadData();
        }

        /// <summary>分类分组下拉：全部启用组，按「类别号 / 组别号」显示。</summary>
        private void LoadGroups(IWpqMaterialRepository repo)
        {
            var items = new List<GroupItem>();
            DataTable dt = repo.GetAllBaseMetalGroups();
            foreach (DataRow r in dt.Rows)
            {
                items.Add(new GroupItem
                {
                    Id = Convert.ToInt32(r["id"]),
                    CategoryCode = r["category_code"].ToString(),
                    GroupCode = r["group_code"].ToString()
                });
            }
            cmbGroup.ItemsSource = items;
            cmbGroup.DisplayMemberPath = "Display";
            UpdateGroupHint();
        }

        /// <summary>下拉没选项时的占位提示（新增记录默认不预选，免得一不留神存错组）。</summary>
        private void UpdateGroupHint()
        {
            if (lblGroupHint == null) return;
            lblGroupHint.Visibility = cmbGroup.SelectedItem == null ? Visibility.Visible : Visibility.Collapsed;
        }

        private void CmbGroup_SelectionChanged(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
        {
            UpdateGroupHint();
        }

        /// <summary>回填；分组优先按 GroupId 匹配，其次按「类别+组别」文本（老数据只带文本时也能对上）。</summary>
        private void LoadData()
        {
            txtGrade.Text = BaseMetal.Grade;
            txtStandard.Text = BaseMetal.Standard;
            txtUns.Text = BaseMetal.Uns;
            txtTensile.Text = BaseMetal.TensileStrengthMin?.ToString();
            txtRemarks.Text = BaseMetal.Remarks;

            SelectGroup();
        }

        private void SelectGroup()
        {
            var items = cmbGroup.ItemsSource as List<GroupItem>;
            if (items == null || items.Count == 0) return;

            foreach (var it in items)
            {
                if (BaseMetal.GroupId > 0 && it.Id == BaseMetal.GroupId) { cmbGroup.SelectedItem = it; return; }
            }
            string cat = (BaseMetal.CategoryCode ?? "").Trim();
            string grp = (BaseMetal.GroupCode ?? "").Trim();
            if (cat.Length > 0)
            {
                foreach (var it in items)
                {
                    if (string.Equals(it.CategoryCode, cat, StringComparison.OrdinalIgnoreCase)
                        && string.Equals(it.GroupCode, grp, StringComparison.OrdinalIgnoreCase))
                    {
                        cmbGroup.SelectedItem = it;
                        return;
                    }
                }
            }
            cmbGroup.SelectedIndex = 0;
        }

        /// <summary>先写回模型，再校验必填。</summary>
        private void BtnOk_Click(object sender, RoutedEventArgs e)
        {
            BaseMetal.Grade = txtGrade.Text.Trim();

            var sel = cmbGroup.SelectedItem as GroupItem;
            if (sel == null)
            {
                MessageBox.Show("请选择分类分组。若下拉里没有想要的组，请先到「分类分组」页新增一个。",
                    "提示", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
            BaseMetal.GroupId = sel.Id;
            BaseMetal.CategoryCode = sel.CategoryCode;
            BaseMetal.GroupCode = sel.GroupCode;

            BaseMetal.Standard = txtStandard.Text.Trim();
            BaseMetal.Uns = txtUns.Text.Trim();

            double ts;
            if (double.TryParse(txtTensile.Text.Trim(), out ts)) BaseMetal.TensileStrengthMin = ts;
            else BaseMetal.TensileStrengthMin = null;

            BaseMetal.Remarks = txtRemarks.Text.Trim();

            if (string.IsNullOrEmpty(BaseMetal.Grade))
            {
                MessageBox.Show("请填写材料牌号！", "提示", MessageBoxButton.OK, MessageBoxImage.Warning);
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
