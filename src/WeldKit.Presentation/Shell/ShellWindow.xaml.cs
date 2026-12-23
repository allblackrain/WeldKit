using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using WeldKit.Presentation.Modules;

namespace WeldKit.Presentation.Shell
{
    /// <summary>
    /// 主界面（工作台）：展示功能入口卡片，点击弹出对应模块的独立窗口。
    /// 单例策略：每个模块同时只开一个窗口，重复点击激活已开窗口；模块窗口关闭时清理记录。
    ///
    /// <para>模块窗口**不设 Owner**（2026-11-13 用户要求）：设了 Owner 之后 WPF 会把子窗口
    /// 永远压在主界面之上，主界面即使点任务栏回到前台也会被盖住 —— 用户就没法"先切回主界面、
    /// 再点卡片开下一个模块"。去掉 Owner 关系后两者是平等窗口，点任务栏/露在外面的部分
    /// 就能把主界面切到最上层。</para>
    /// </summary>
    public partial class ShellWindow : Window
    {
        /// <summary>已打开的模块窗口（模块名 → 窗口）。</summary>
        private readonly Dictionary<string, Window> _openWindows = new Dictionary<string, Window>();

        public ShellWindow()
        {
            InitializeComponent();
            // 取 ICO 内 256px 帧再缩放到 52×52；直接绑 pack URI 会只解出 16px 帧再放大 → 模糊。
            LogoImage.Source = Services.AppIcon.Load(256);
            Services.AppIcon.Apply(this);
            // 主界面关闭时联动关闭所有模块窗口（没有 Owner 关系，WPF 不会自动关子窗口）
            Closed += (s, args) =>
            {
                foreach (var window in _openWindows.Values.ToArray())
                {
                    window.Close();
                }
                _openWindows.Clear();
            };
            // 主界面最小化/还原时联动模块窗口（同样因为没有 Owner 关系，不联动会留在桌面上）
            StateChanged += (s, e) =>
            {
                foreach (var window in _openWindows.Values)
                {
                    if (WindowState == WindowState.Minimized)
                    {
                        window.WindowState = WindowState.Minimized;
                    }
                    else if (window.WindowState == WindowState.Minimized)
                    {
                        window.WindowState = WindowState.Normal;
                    }
                }
            };
        }

        private void ModuleCard_Click(object sender, RoutedEventArgs e)
        {
            var button = (Button)sender;
            var moduleVm = (ModuleViewModel)button.DataContext;
            OpenModule(moduleVm);
        }

        /// <summary>打开模块窗口：已开则激活，未开则创建（单例）。</summary>
        private void OpenModule(ModuleViewModel moduleVm)
        {
            Window existing;
            if (_openWindows.TryGetValue(moduleVm.ModuleName, out existing))
            {
                // 激活已开窗口（最小化时还原）
                if (existing.WindowState == WindowState.Minimized)
                {
                    existing.WindowState = WindowState.Normal;
                }
                existing.Activate();
                return;
            }

            object content = moduleVm.Content;       // 每次打开新建视图（关闭即销毁，再打开为空白界面）
            var window = new Window
            {
                Title = moduleVm.ModuleName + " - WeldKit",
                Content = content,
                Width = 1180,
                Height = 760,
                WindowStartupLocation = WindowStartupLocation.CenterScreen,
                MinWidth = 860,
                MinHeight = 560
                // 故意不设 Owner：见类注释（设了之后主界面就切不到最上层）
            };
            // 页面里有未保存的改动时，由视图自己拦一次（如焊接数据页）
            window.Closing += (s, args) =>
            {
                var guard = content as IConfirmClose;
                if (guard != null && !guard.ConfirmClose())
                {
                    args.Cancel = true;
                }
            };
            window.Closed += (s, args) => _openWindows.Remove(moduleVm.ModuleName);

            Services.AppIcon.Apply(window);
            _openWindows[moduleVm.ModuleName] = window;
            window.Show();
        }
    }
}
