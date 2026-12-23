using System.Windows;
using System.Windows.Controls;

namespace WeldKit.Presentation.Modules.Welding.Dialogs
{
    /// <summary>
    /// 「焊接参数」输入窗（2026-11-27 由页面内遮罩层改为独立 <see cref="Window"/>）。
    ///
    /// <para>只做呈现与动作转发，参数校验、三级级联（评定 → 方法 → 焊材）、落库全部留在
    /// WeldingView。三个下拉的 SelectionChanged 也由 WeldingView 挂到本窗口的
    /// 公开字段上（PqrCombo / MethodCombo / FillerBrandCombo），因为处理逻辑要用那边的状态。</para>
    ///
    /// <para><b>关闭</b>同 <see cref="WeldDataDialog"/>：不放「关闭」按钮，标题栏 × 即真正 Close，
    /// 下次打开由 WeldingView 重建；只有「← 焊缝数据」互跳是 Hide（内容要留着）。</para>
    /// </summary>
    public partial class WeldParamDialog : Window
    {
        /// <summary>标题右侧「当前焊缝：xxx」显示的编号，由 WeldingView 同步。</summary>
        public static readonly DependencyProperty CurrentWeldNoProperty =
            DependencyProperty.Register(
                "CurrentWeldNo", typeof(string), typeof(WeldParamDialog),
                new PropertyMetadata(string.Empty));

        public WeldParamDialog()
        {
            InitializeComponent();
        }

        public string CurrentWeldNo
        {
            get { return (string)GetValue(CurrentWeldNoProperty); }
            set { SetValue(CurrentWeldNoProperty, value); }
        }

        /// <summary>「← 焊缝数据」：不关闭，切回焊缝弹窗。</summary>
        public event RoutedEventHandler GotoWeldRequested;

        /// <summary>「添加数据」：提交后留在窗口，接着录下一条焊道。</summary>
        public event RoutedEventHandler AddRequested;

        /// <summary>「添加数据并关闭」：提交后收弹窗回列表。</summary>
        public event RoutedEventHandler AddAndCloseRequested;

        /// <summary>「清除焊接数据」。</summary>
        public event RoutedEventHandler ClearInputRequested;

        /// <summary>「推荐焊接评定」。</summary>
        public event RoutedEventHandler RecommendRequested;

        /// <summary>「生成焊工代号」。</summary>
        public event RoutedEventHandler GenWelderRequested;

        private void RaiseGotoWeld(object sender, RoutedEventArgs e)
        {
            var handler = GotoWeldRequested;
            if (handler != null) handler(this, e);
        }

        private void RaiseAdd(object sender, RoutedEventArgs e)
        {
            var handler = AddRequested;
            if (handler != null) handler(this, e);
        }

        private void RaiseAddAndClose(object sender, RoutedEventArgs e)
        {
            var handler = AddAndCloseRequested;
            if (handler != null) handler(this, e);
        }

        private void RaiseClearInput(object sender, RoutedEventArgs e)
        {
            var handler = ClearInputRequested;
            if (handler != null) handler(this, e);
        }

        private void RaiseRecommend(object sender, RoutedEventArgs e)
        {
            var handler = RecommendRequested;
            if (handler != null) handler(this, e);
        }

        private void RaiseGenWelder(object sender, RoutedEventArgs e)
        {
            var handler = GenWelderRequested;
            if (handler != null) handler(this, e);
        }
    }
}
