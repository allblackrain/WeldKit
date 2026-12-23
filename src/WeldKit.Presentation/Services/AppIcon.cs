using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace WeldKit.Presentation.Services
{
    /// <summary>
    /// 应用图标加载器（Assets/AppIconResource.ico 编译期作为 WPF Resource 嵌入，内含 16/32/48/256 四帧）。
    ///
    /// 【为什么不能用 BitmapImage 直接加载】
    /// 多帧 ico 用 BitmapImage 加载时只解出第一帧（通常是最小的 16px），
    /// 赋给 Window.Icon 后任务栏会拿到 16px 图标再放大 → 模糊发虚、细节全无。
    /// 必须用 BitmapDecoder 遍历 Frames，按目标像素宽度挑选最合适的一帧。
    ///
    /// 供主窗口与所有模块窗口共用，避免每个 Window 重复写 Icon 赋值。
    /// </summary>
    public static class AppIcon
    {
        /// <summary>pack URI 指向嵌入资源（编译为 WPF Resource，路径不带盘符）。</summary>
        private const string PackUri = "pack://application:,,,/Assets/AppIconResource.ico";

        /// <summary>各用途的目标像素宽度：任务栏 32、标题栏 24、Alt-Tab 32；高分屏由 Windows 再缩放。</summary>
        private const int PreferredPixelWidth = 32;

        private static readonly Dictionary<int, ImageSource> Cache = new Dictionary<int, ImageSource>();

        /// <summary>获取应用图标（按目标宽度选帧 + 缓存）。加载失败返回 null（窗口用默认图标，不影响功能）。</summary>
        public static ImageSource Load(int preferredPixelWidth = PreferredPixelWidth)
        {
            ImageSource cached;
            if (Cache.TryGetValue(preferredPixelWidth, out cached))
            {
                return cached;
            }

            ImageSource source = null;
            try
            {
                source = LoadBestFrame(preferredPixelWidth);
            }
            catch (Exception)
            {
                // 图标缺失/解码失败不应影响程序运行
                source = null;
            }

            Cache[preferredPixelWidth] = source;
            return source;
        }

        /// <summary>解码 ico，按目标宽度选出最合适的帧（优先精确匹配，其次不小于目标的最小帧，最后最大帧）。</summary>
        private static ImageSource LoadBestFrame(int preferredPixelWidth)
        {
            var uri = new Uri(PackUri, UriKind.Absolute);
            var decoder = BitmapDecoder.Create(
                uri,
                BitmapCreateOptions.PreservePixelFormat,
                BitmapCacheOption.OnLoad);

            var frames = decoder.Frames;
            if (frames.Count == 0)
            {
                return null;
            }

            BitmapFrame chosen = frames
                .OrderBy(f => Math.Abs(f.PixelWidth - preferredPixelWidth))
                .First();

            // chosen.Stream 在 OnLoad 缓存模式下可能为 null，
            // 因此走"帧解码为格式副本"的方式产出独立可用的 BitmapSource。
            var bitmap = chosen.Clone();
            bitmap.Freeze();
            return bitmap;
        }

        /// <summary>给窗口设置应用图标（标题栏 / 任务栏 / Alt-Tab）。</summary>
        public static void Apply(Window window)
        {
            if (window == null)
            {
                return;
            }

            var icon = Load();
            if (icon != null)
            {
                window.Icon = icon;
            }
        }
    }
}
