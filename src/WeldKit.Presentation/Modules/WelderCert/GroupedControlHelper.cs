using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Controls;

namespace WeldKit.Presentation.Modules.WelderCert
{
    /// <summary>
    /// 分组下拉/分组复选列表中的一项（既可以是分组标题，也可以是子项）。
    /// 对应原项目 <c>Forms/GroupedControls.cs</c> 的 <c>GroupItem</c>。
    /// </summary>
    public sealed class GroupItem
    {
        /// <summary>显示文本。</summary>
        public string Text { get; set; }

        /// <summary>业务值（代号）。分组标题为 null。</summary>
        public string Value { get; set; }

        /// <summary>所属分组标题。</summary>
        public string Group { get; set; }

        /// <summary>是否为分组标题（不可选）。</summary>
        public bool IsGroupHeader { get; set; }

        /// <summary>复选列表用：是否勾选。</summary>
        public bool IsChecked { get; set; }

        /// <summary>是否可选中的叶子项。</summary>
        public bool IsLeaf { get { return !IsGroupHeader; } }

        public override string ToString()
        {
            return Text;
        }
    }

    /// <summary>
    /// 分组下拉 / 分组复选的构建与取值 —— 复刻原项目 <c>GroupedComboBox</c> /
    /// <c>GroupedCheckedListBox</c> 的行为（灰底分组标题 + 缩进子项，子项文本自动去掉与分组重复的前缀）。
    ///
    /// WPF 侧用标准 ComboBox / ListBox + 本助手填充（分组标题通过 ItemContainerStyle 置灰禁用），
    /// 不再自定义控件。
    /// </summary>
    public static class GroupedControlHelper
    {
        /// <summary>构造分组项序列（含分组标题）。</summary>
        /// <param name="items">Code → Name 列表，顺序保持</param>
        /// <param name="groupSelector">分组规则（code, name）→ 分组名</param>
        /// <param name="shortenDisplay">子项文本是否去掉与分组标题重复的前缀</param>
        public static List<GroupItem> Build(
            IEnumerable<KeyValuePair<string, string>> items,
            Func<string, string, string> groupSelector,
            bool shortenDisplay)
        {
            var list = new List<GroupItem>();
            if (items == null) return list;

            // 按分组归集，保持首次出现顺序（与原版一致）
            var groups = new List<string>();
            var map = new Dictionary<string, List<KeyValuePair<string, string>>>();
            foreach (var it in items)
            {
                string g = groupSelector == null ? "其他" : groupSelector(it.Key, it.Value);
                if (g == null) g = "其他";
                if (!map.ContainsKey(g))
                {
                    map[g] = new List<KeyValuePair<string, string>>();
                    groups.Add(g);
                }
                map[g].Add(it);
            }

            foreach (var g in groups)
            {
                list.Add(new GroupItem { Text = g, Group = g, IsGroupHeader = true });
                foreach (var it in map[g])
                {
                    string text = it.Key + " " + it.Value;
                    if (shortenDisplay) text = it.Key + " " + Domain.WelderCert.Rules.CodeGroupHelper.DisplayName(it.Value, g);
                    list.Add(new GroupItem { Text = text, Value = it.Key, Group = g, IsGroupHeader = false });
                }
            }
            return list;
        }

        /// <summary>填充分组下拉框（分组标题不可选）。</summary>
        public static void FillGrouped(
            ComboBox combo,
            IEnumerable<KeyValuePair<string, string>> items,
            Func<string, string, string> groupSelector,
            bool shortenDisplay = false,
            string placeholder = null)
        {
            if (combo == null) return;
            var list = new List<GroupItem>();

            // 与原版一致：最前面保留一个「不限 / 请选择」占位项（value 为 null）
            if (placeholder != null)
            {
                list.Add(new GroupItem { Text = placeholder, Value = null, IsGroupHeader = false });
            }
            list.AddRange(Build(items, groupSelector, shortenDisplay));

            combo.ItemsSource = list;
            combo.SelectedIndex = placeholder != null ? 0 : -1;
        }

        /// <summary>取当前选中项的代号（无选中 / 选中占位项时返回 null）。</summary>
        public static string GetSelectedCode(ComboBox combo)
        {
            if (combo == null) return null;
            var item = combo.SelectedItem as GroupItem;
            return item == null ? null : item.Value;
        }

        /// <summary>按代号回选。</summary>
        public static void SetSelectedCode(ComboBox combo, string code)
        {
            if (combo == null) return;
            var list = combo.ItemsSource as IEnumerable<GroupItem>;
            if (list == null) return;
            foreach (var it in list)
            {
                if (!it.IsGroupHeader && string.Equals(it.Value, code, StringComparison.OrdinalIgnoreCase))
                {
                    combo.SelectedItem = it;
                    return;
                }
            }
        }

        /// <summary>填充分组复选列表（返回构建出的项，供取值）。</summary>
        public static List<GroupItem> FillGroupedChecked(
            ListBox listBox,
            IEnumerable<KeyValuePair<string, string>> items,
            Func<string, string, string> groupSelector,
            bool shortenDisplay = false)
        {
            var list = Build(items, groupSelector, shortenDisplay);
            if (listBox != null) listBox.ItemsSource = list;
            return list;
        }

        /// <summary>取复选列表中已勾选的代号，用 "/" 连接（与 TSG Z6002 代号串写法一致）。</summary>
        public static string GetCheckedCodes(ListBox listBox)
        {
            if (listBox == null) return string.Empty;
            var list = listBox.ItemsSource as IEnumerable<GroupItem>;
            if (list == null) return string.Empty;
            var codes = list.Where(x => !x.IsGroupHeader && x.IsChecked && !string.IsNullOrEmpty(x.Value))
                            .Select(x => x.Value)
                            .ToList();
            return string.Join("/", codes);
        }

        /// <summary>设置已勾选代号（"/" 分隔）。</summary>
        public static void SetCheckedCodes(ListBox listBox, string codes)
        {
            if (listBox == null) return;
            var set = new HashSet<string>(
                (codes ?? string.Empty).Split(new[] { '/', ',', ' ' }, StringSplitOptions.RemoveEmptyEntries),
                StringComparer.OrdinalIgnoreCase);
            var list = listBox.ItemsSource as IEnumerable<GroupItem>;
            if (list == null) return;
            foreach (var it in list)
            {
                if (!it.IsGroupHeader) it.IsChecked = it.Value != null && set.Contains(it.Value);
            }
            listBox.Items.Refresh();
        }

        /// <summary>清空全部勾选。</summary>
        public static void ClearChecked(ListBox listBox)
        {
            if (listBox == null) return;
            var list = listBox.ItemsSource as IEnumerable<GroupItem>;
            if (list == null) return;
            foreach (var it in list) it.IsChecked = false;
            listBox.Items.Refresh();
        }
    }
}
