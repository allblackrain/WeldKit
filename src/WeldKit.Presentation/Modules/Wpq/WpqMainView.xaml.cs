using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace WeldKit.Presentation.Modules.Wpq
{
    /// <summary>
    /// 焊接评定模块主壳 —— 复刻原参考实现 的 MainForm：
    /// 顶部深色标题条 + 左侧深色导航 + 底部状态栏 + 右侧内容区。
    ///
    /// <para>原版 11 项（自上而下）：焊接方法 → 母材管理 → 牌号别名 → 填充金属 → pWPS管理 →
    /// PQR管理 → WPS管理 → 管与管板评定 → 螺柱焊评定 → 评定查询 → 关于系统。</para>
    ///
    /// <para>当前 8 项（见 WpqModule）：WPS、附录E/F 独立页先后删除；2026-11-06「牌号别名」
    /// 并入「填充金属」页成为第二个标签页，不再是独立导航项。</para>
    /// </summary>
    public sealed partial class WpqMainView : UserControl
    {
        /// <summary>一条导航项：键、显示文字、页面工厂。</summary>
        public sealed class NavItem
        {
            public string Key { get; set; }
            public string Text { get; set; }
            public Func<UserControl> Factory { get; set; }
        }

        private readonly List<NavItem> _items;
        private readonly List<Button> _navButtons = new List<Button>();
        private UserControl _currentPage;
        private NavItem _currentItem;

        public WpqMainView(IEnumerable<NavItem> items)
        {
            if (items == null) throw new ArgumentNullException("items");
            _items = new List<NavItem>(items);
            InitializeComponent();
            BuildNav();
            if (_items.Count > 0)
            {
                // 默认打开导航第一项（「焊接方法」），不特意跳到「评定查询」。
                // 原版默认停在"最后加入导航的那一项"；此处按当前导航顺序固定取第一项。
                Navigate(_items[0]);
            }
        }

        private void BuildNav()
        {
            foreach (var item in _items)
            {
                var btn = new Button
                {
                    Content = item.Text,
                    Style = (Style)FindResource("NavBtn")
                };
                var captured = item;
                btn.Click += (s, e) => Navigate(captured);
                _navButtons.Add(btn);
                pnlNav.Children.Add(btn);
            }
        }

        private void Navigate(NavItem item)
        {
            try
            {
                if (_currentPage != null)
                {
                    pnlContent.Content = null;
                    _currentPage = null;
                }

                _currentPage = item.Factory();
                _currentItem = item;
                pnlContent.Content = _currentPage;

                for (int i = 0; i < _navButtons.Count; i++)
                {
                    bool active = ReferenceEquals(_items[i], item);
                    _navButtons[i].Style = (Style)FindResource(active ? "NavBtnActive" : "NavBtn");
                }

                lblStatus.Text = item.Text;
            }
            catch (Exception ex)
            {
                Domain.Logging.FileLog.Error("焊接评定页面打开失败：" + item.Text, ex);
                MessageBox.Show("打开「" + item.Text + "」失败：\n\n" + ex.Message,
                    "焊接评定管理", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        /// <summary>刷新当前页；页面未实现刷新接口时重开当前页（与原版每次导航都新建子窗体的行为一致）。</summary>
        public void RefreshCurrent()
        {
            if (_currentPage is IRefreshable refreshable)
            {
                refreshable.RefreshData();
                return;
            }
            if (_currentItem != null)
            {
                Navigate(_currentItem);
            }
        }
    }

    /// <summary>可由主壳刷新的页面。</summary>
    public interface IRefreshable
    {
        void RefreshData();
    }

    /// <summary>未实现页面的占位（开发期可见，不会静默空白）。</summary>
    public sealed class PlaceholderPage : UserControl
    {
        public PlaceholderPage(string title, string note)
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
                Foreground = new SolidColorBrush(Color.FromRgb(0x32, 0x32, 0x46)),
                HorizontalAlignment = HorizontalAlignment.Center
            });
            stack.Children.Add(new TextBlock
            {
                Text = note,
                Margin = new Thickness(0, 12, 0, 0),
                FontSize = 13,
                Foreground = new SolidColorBrush(Color.FromRgb(0x6B, 0x6B, 0x7B)),
                HorizontalAlignment = HorizontalAlignment.Center,
                TextWrapping = TextWrapping.Wrap
            });
            Content = stack;
        }
    }
}
