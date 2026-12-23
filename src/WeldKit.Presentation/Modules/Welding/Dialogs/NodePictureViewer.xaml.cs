using System;
using System.IO;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;

namespace WeldKit.Presentation.Modules.Welding.Dialogs
{
    /// <summary>
    /// 节点图 / 标准示意图原尺寸查看器（2026-11-30，2026-12-16 通用化）。
    ///
    /// <para>焊缝弹窗右栏只有 320 宽，预览缩到约 190px —— 节点图上全是坡口尺寸标注和引线，
    /// 那个尺寸根本认不出来。双击预览或点「看大图」开这个窗口：默认适应窗口、可放大到 600%、
    /// 按住左键拖动平移、双击复位 100%。</para>
    ///
    /// <para>图片用主窗已经解码并 <c>Freeze()</c> 过的 <see cref="ImageSource"/> 传进来，
    /// 不在这里重新读共享盘（再读一次既要等网络，又会多一份内存）。</para>
    /// </summary>
    public partial class NodePictureViewer : Window
    {
        private const double MinScale = 0.1;
        private const double MaxScale = 6.0;

        private double _scale = 1.0;
        private bool _dragging;
        private Point _dragStart;
        private Point _offsetStart;
        private readonly string _titlePrefix;

        public NodePictureViewer(string relativePath, ImageSource image)
            : this(image, "节点图",
                   string.IsNullOrEmpty(relativePath) ? "" : Path.GetFileName(relativePath),
                   relativePath)
        {
        }

        /// <summary>
        /// 通用图片查看器（2026-12-16 起标准数据页的示意图也走这里）：顶栏文字、窗口标题前缀由调用方给，
        /// 不再写死「节点图」，也不要求传入本地文件路径（示意图是 pack 资源）。
        /// </summary>
        public NodePictureViewer(ImageSource image, string titlePrefix, string headerText, string headerToolTip = null)
        {
            InitializeComponent();
            _titlePrefix = titlePrefix ?? "";
            SetImage(image, headerText, headerToolTip);

            // Loaded 时 Viewport 还是 0，排到布局完成后再算"适应窗口"
            Loaded += (s, e) => Dispatcher.BeginInvoke(
                new Action(FitToWindow), System.Windows.Threading.DispatcherPriority.Loaded);
        }

        /// <summary>当前显示的图（标准数据页用它判断要不要换图，避免重复双击把缩放复位）。</summary>
        public ImageSource CurrentImage
        {
            get { return ViewerImage.Source; }
        }

        /// <summary>
        /// 换图 / 换标题（非模态窗口复用）：标准数据页换了型式后再双击，同一窗口更新为新图并按窗口重新适应。
        /// </summary>
        public void SetImage(ImageSource image, string headerText, string headerToolTip = null)
        {
            string header = headerText ?? "";
            PathText.Text = header;
            PathText.ToolTip = headerToolTip ?? header;
            Title = string.IsNullOrEmpty(header) ? _titlePrefix : _titlePrefix + " - " + header;
            ViewerImage.Source = image;
            if (IsLoaded) FitToWindow();
        }

        /// <summary>只缩小不放大：比窗口小的图按 1:1 显示，省得糊成一片。</summary>
        private void FitToWindow()
        {
            var src = ViewerImage.Source;
            if (src == null) return;

            double vw = Scroller.ViewportWidth - 24;
            double vh = Scroller.ViewportHeight - 24;
            if (vw <= 0 || vh <= 0 || src.Width <= 0 || src.Height <= 0) return;

            _scale = Math.Min(1.0, Math.Min(vw / src.Width, vh / src.Height));
            ApplyScale();
            Scroller.ScrollToHome();
        }

        private void ApplyScale()
        {
            ViewerImage.LayoutTransform = new ScaleTransform(_scale, _scale);
            ZoomText.Text = string.Format("{0:0}%", _scale * 100);
        }

        private void Fit_Click(object sender, RoutedEventArgs e)
        {
            FitToWindow();
        }

        private void Actual_Click(object sender, RoutedEventArgs e)
        {
            _scale = 1.0;
            ApplyScale();
            Scroller.ScrollToHome();
        }

        private void Scroller_PreviewMouseWheel(object sender, MouseWheelEventArgs e)
        {
            double factor = e.Delta > 0 ? 1.15 : 1 / 1.15;
            double next = Math.Min(MaxScale, Math.Max(MinScale, _scale * factor));
            if (Math.Abs(next - _scale) > 0.0001)
            {
                _scale = next;
                ApplyScale();
            }
            e.Handled = true;   // 别让 ScrollViewer 再按滚轮滚一屏
        }

        private void Scroller_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (e.ClickCount == 2)      // 双击复位到 100%
            {
                _scale = 1.0;
                ApplyScale();
                e.Handled = true;
                return;
            }
            _dragging = true;
            _dragStart = e.GetPosition(Scroller);
            _offsetStart = new Point(Scroller.HorizontalOffset, Scroller.VerticalOffset);
            Scroller.CaptureMouse();
            Scroller.Cursor = Cursors.SizeAll;
        }

        private void Scroller_PreviewMouseLeftButtonUp(object sender, MouseButtonEventArgs e)
        {
            if (!_dragging) return;
            _dragging = false;
            Scroller.ReleaseMouseCapture();
            Scroller.Cursor = Cursors.Arrow;
        }

        private void Scroller_PreviewMouseMove(object sender, MouseEventArgs e)
        {
            if (!_dragging) return;
            Point p = e.GetPosition(Scroller);
            Scroller.ScrollToHorizontalOffset(_offsetStart.X - (p.X - _dragStart.X));
            Scroller.ScrollToVerticalOffset(_offsetStart.Y - (p.Y - _dragStart.Y));
        }
    }
}
