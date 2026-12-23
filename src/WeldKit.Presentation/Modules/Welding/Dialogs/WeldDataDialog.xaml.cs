using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace WeldKit.Presentation.Modules.Welding.Dialogs
{
    /// <summary>
    /// 「焊缝数据」输入窗（2026-11-27 由页面内遮罩层改为独立 <see cref="Window"/>）。
    ///
    /// <para>为什么是 Window 而不是页面里的覆盖层：与过程卡、焊工证等模块的输入窗一致 ——
    /// 独立标题栏、可拖动缩放、居中于主窗、Esc/× 能关；覆盖层既挡不住误操作，也没法挪开
    /// 对照后面的列表。</para>
    ///
    /// <para>仍只做呈现与动作转发：数值读写、校验、落库全部留在 WeldingView（它持有
    /// <c>_welds</c> / <c>_activeWeld</c> 等状态）。所以这里把 XAML 里的每个动作都翻译成
    /// 一个对外事件，由 WeldingView 挂上原来的处理方法。</para>
    ///
    /// <para>控件用 x:Name 声明，WPF 生成的是 internal 字段，同程序集内的 WeldingView 可以
    /// 直接 <c>window.WeldNoBox</c> 访问 —— WeldingView 里那 1900 行按控件名读写的代码因此
    /// 一行都不用改，只在那边把转发属性从「面板」改成「窗口实例」。</para>
    ///
    /// <para><b>关闭</b>（2026-11-27 第三次调整）：窗口里**不再放「关闭」按钮**，只用标题栏 ×。
    /// 原先窗体内有两个「关闭」按钮（顶部一个、底部一个），行为是关窗口 —— 与标题栏 × 完全重复，
    /// 用户反馈「点了没用/多余」，一并删掉。</para>
    ///
    /// <para><c>Closing</c> 不拦截，× 即真正 Close；WeldingView 订阅 <c>Closed</c> 把字段置 null，
    /// 下次打开重建。只有「转到焊接参数」是 Hide（切过去看一眼，内容要留着）。</para>
    /// </summary>
    public partial class WeldDataDialog : Window
    {
        public WeldDataDialog()
        {
            InitializeComponent();
        }

        /// <summary>「焊接参数 →」：不关闭，直接切到参数弹窗。</summary>
        public event RoutedEventHandler GotoParamRequested;

        /// <summary>
        /// 「保存焊缝」：把当前这条焊缝（含 <c>node_picture_code</c> / <c>node_picture</c>）写进数据库，
        /// 不关窗口。2026-11-30 加：节点图是焊缝数据的一部分，不能只有回主界面点「保存」才落库。
        /// </summary>
        public event RoutedEventHandler SaveWeldRequested;

        /// <summary>「清除焊缝输入」。</summary>
        public event RoutedEventHandler ClearInputRequested;

        /// <summary>双击预览图：按原尺寸打开查看器（缩略图看不清坡口尺寸标注）。</summary>
        public event RoutedEventHandler NodePictureDoubleClick;

        private void NodeImage_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (e.ClickCount != 2) return;
            var handler = NodePictureDoubleClick;
            if (handler != null) handler(this, e);
        }

        /// <summary>
        /// 预览图按**宽度**铺满，纵向滚动（2026-11-30）。
        ///
        /// <para>不用 XAML 绑定 <c>ViewportWidth</c>：视口尺寸变化与图片替换的时机不同，
        /// 绑定时首帧常拿到 0。这里由 <c>SizeChanged</c> 与图片加载后各调一次。</para>
        ///
        /// <para>竖版节点图如果按"看得全"缩放，宽度只剩 190，坡口标注根本认不出 —— 宁可宽一点、
        /// 上下滚。最多放到原图 2 倍，再大只是把像素拉花，不如开「看大图」。</para>
        /// </summary>
        public void SyncNodeImageWidth()
        {
            double vw = NodePreviewScroller.ViewportWidth;
            if (vw <= 0) return;
            // 扣 28：Image 左右各 4 的 Margin + 纵向滚动条（首次撑出滚动条时 ViewportWidth 会缩，
            // 这里不监听它，留足余量，免得图比视口宽、右边被裁一条）
            double w = vw - 28;
            var src = NodeImage.Source;
            if (src != null && src.Width > 0) w = Math.Min(w, src.Width * 2);
            if (w > 0) NodeImage.Width = w;
        }

        private void NodePreviewScroller_SizeChanged(object sender, SizeChangedEventArgs e)
        {
            SyncNodeImageWidth();
        }

        /// <summary>焊缝编号失焦：重新判族、刷新型式下拉。</summary>
        public event RoutedEventHandler WeldNoLostFocus;

        /// <summary>勾/取消「复合板」。</summary>
        public event RoutedEventHandler CladChanged;

        private void RaiseGotoParam(object sender, RoutedEventArgs e)
        {
            var handler = GotoParamRequested;
            if (handler != null) handler(this, e);
        }

        private void RaiseSaveWeld(object sender, RoutedEventArgs e)
        {
            var handler = SaveWeldRequested;
            if (handler != null) handler(this, e);
        }

        private void RaiseClearInput(object sender, RoutedEventArgs e)
        {
            var handler = ClearInputRequested;
            if (handler != null) handler(this, e);
        }

        private void RaiseWeldNoLostFocus(object sender, RoutedEventArgs e)
        {
            var handler = WeldNoLostFocus;
            if (handler != null) handler(this, e);
        }

        private void RaiseCladChanged(object sender, RoutedEventArgs e)
        {
            var handler = CladChanged;
            if (handler != null) handler(this, e);
        }
    }
}
