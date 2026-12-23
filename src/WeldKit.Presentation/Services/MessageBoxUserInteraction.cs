using System;
using System.Windows;
using System.Windows.Threading;
using WeldKit.Application.Abstractions;
using WeldKit.Domain.Logging;
using WpfApplication = System.Windows.Application;

namespace WeldKit.Presentation.Services
{
    /// <summary>
    /// IUserInteraction 的 WPF 实现。后台线程调用时统一 marshal 到 UI 线程（WPF 窗口要求 STA）。
    /// </summary>
    public sealed class MessageBoxUserInteraction : IUserInteraction
    {
        public void Inform(string title, string message)
        {
            Invoke(() =>
            {
                FileLog.Info(title + " | " + message);
                MessageBox.Show(message ?? string.Empty, title ?? "WeldKit", MessageBoxButton.OK, MessageBoxImage.Information);
            });
        }

        public void Warn(string title, string message)
        {
            Invoke(() =>
            {
                FileLog.Warn(title + " | " + message);
                MessageBox.Show(message ?? string.Empty, title ?? "WeldKit", MessageBoxButton.OK, MessageBoxImage.Warning);
            });
        }

        public void Error(string title, string message)
        {
            Invoke(() =>
            {
                FileLog.Error(title + " | " + message);
                MessageBox.Show(message ?? string.Empty, title ?? "WeldKit", MessageBoxButton.OK, MessageBoxImage.Error);
            });
        }

        public bool Confirm(string title, string message)
        {
            return Invoke(() =>
            {
                bool yes = MessageBox.Show(message ?? string.Empty, title ?? "WeldKit",
                    MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes;
                FileLog.Info("CONFIRM[" + (yes ? "是" : "否") + "] " + title + " | " + message);
                return yes;
            });
        }

        private static T Invoke<T>(Func<T> func)
        {
            Dispatcher dispatcher = WpfApplication.Current != null ? WpfApplication.Current.Dispatcher : null;
            if (dispatcher == null || dispatcher.CheckAccess())
            {
                return func();
            }
            return (T)dispatcher.Invoke(func);
        }

        private static void Invoke(Action action)
        {
            Invoke<object>(() => { action(); return null; });
        }
    }
}
