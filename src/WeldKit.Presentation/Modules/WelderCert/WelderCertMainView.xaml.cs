using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;

namespace WeldKit.Presentation.Modules.WelderCert
{
    /// <summary>
    /// 焊工资格模块主壳 —— 复刻原 TSG Z6002 参考实现 的 MainForm：
    /// 顶部标题条（仅显示系统名称，不展示库路径）+ 五个 Tab：
    /// 📊 仪表盘 / 👷 焊工管理 / 🔍 资格查询 / 🔧 考试项目构建器 / 📖 覆盖规则速查。
    ///
    /// 焊工资格库路径已固定为共享盘（见 FileSettingsStore.WelderCertDbPathDefault），
    /// 自 2026-10-12 起不再提供"切换数据库路径"入口，也不展示路径文本
    /// （路径全员一致且不可改，界面唯有系统名称，无需显示）。
    ///
    /// Tab 内容按需创建（首次切到该页才构造），与原版「切换时刷新」的体验一致，
    /// 同时避免启动时一次性构造全部页面。
    /// </summary>
    public sealed partial class WelderCertMainView : UserControl
    {
        /// <summary>一个 Tab：标题 + 内容工厂 + 可选刷新回调。</summary>
        public sealed class TabDef
        {
            public string Header { get; set; }
            public Func<FrameworkElement> Factory { get; set; }
        }

        private readonly List<TabDef> _defs;
        private readonly Dictionary<int, FrameworkElement> _created = new Dictionary<int, FrameworkElement>();

        public WelderCertMainView(IEnumerable<TabDef> tabs)
        {
            if (tabs == null) throw new ArgumentNullException("tabs");
            _defs = new List<TabDef>(tabs);
            InitializeComponent();

            foreach (var d in _defs)
            {
                tabControl.Items.Add(new TabItem { Header = d.Header });
            }

            tabControl.SelectionChanged += TabControl_SelectionChanged;
            tabControl.SelectedIndex = 0;
            EnsureContent(0);
        }

        private void TabControl_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            // SelectionChanged 是冒泡路由事件；子控件（ComboBox/ListBox 等）的选择变化
            // 也会冒泡到 TabControl。必须只处理 TabControl 自身的 Tab 切换，否则刷新数据时
            // 设置 ComboBox 选中项会导致无限递归（StackOverflow）。
            if (e.Source != tabControl) return;
            EnsureContent(tabControl.SelectedIndex);
        }

        /// <summary>首次选中时创建内容；已创建且实现 IRefreshable 的页面在再次切回时刷新。</summary>
        private void EnsureContent(int index)
        {
            if (index < 0 || index >= _defs.Count) return;
            var tab = tabControl.Items[index] as TabItem;
            if (tab == null) return;

            if (!_created.TryGetValue(index, out var content))
            {
                content = _defs[index].Factory();
                _created[index] = content;
                tab.Content = content;
                return;
            }

            var refreshable = content as IRefreshable;
            if (refreshable != null)
            {
                refreshable.RefreshData();
            }
        }

        /// <summary>刷新当前 Tab（供外层在数据变更后调用）。</summary>
        public void RefreshCurrent()
        {
            EnsureContent(tabControl.SelectedIndex);
        }

        /// <summary>刷新全部已创建 Tab（焊工/资格增删改后仪表盘等需同步）。</summary>
        public void RefreshAllCreated()
        {
            foreach (var kv in _created)
            {
                var refreshable = kv.Value as IRefreshable;
                if (refreshable != null) refreshable.RefreshData();
            }
        }
    }

    /// <summary>可由主壳刷新的页面。</summary>
    public interface IRefreshable
    {
        void RefreshData();
    }

    /// <summary>未实现页面的占位（开发期可见，不会静默空白）。</summary>
    public sealed class WcPlaceholderPage : UserControl
    {
        public WcPlaceholderPage(string title, string note)
        {
            var stack = new StackPanel
            {
                Margin = new Thickness(24),
                VerticalAlignment = VerticalAlignment.Center,
                HorizontalAlignment = HorizontalAlignment.Center
            };
            stack.Children.Add(new TextBlock
            {
                Text = title,
                FontSize = 22,
                FontWeight = FontWeights.Bold,
                Foreground = new System.Windows.Media.SolidColorBrush(
                    System.Windows.Media.Color.FromRgb(0x12, 0x3B, 0x5C)),
                HorizontalAlignment = HorizontalAlignment.Center
            });
            stack.Children.Add(new TextBlock
            {
                Text = note,
                Margin = new Thickness(0, 12, 0, 0),
                FontSize = 13,
                Foreground = new System.Windows.Media.SolidColorBrush(
                    System.Windows.Media.Color.FromRgb(0x6B, 0x6B, 0x7B)),
                HorizontalAlignment = HorizontalAlignment.Center,
                TextWrapping = TextWrapping.Wrap
            });
            Content = stack;
        }
    }
}
