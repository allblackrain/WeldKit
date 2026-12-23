using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace WeldKit.Presentation.Modules.Wpq
{
    /// <summary>
    /// 关于系统页 —— 内容取自原参考实现 MainForm 的「关于」弹窗 (btnNavAbout_Click)，
    /// 原版为 MessageBox，这里按页面形式承载，文字与条款一字不差。
    /// </summary>
    public sealed class AboutPage : UserControl
    {
        private const string AboutText =
            "NB/T 47014-2023 承压设备焊接工艺评定管理系统\n\n" +
            "版本：1.1\n" +
            "依据标准：NB/T 47014—2023《承压设备焊接工艺评定》\n\n" +
            "功能模块：\n" +
            "• 母材分类分组管理（表1）\n" +
            "• 填充金属分类管理（表2~表4）\n" +
            "• 焊接方法管理（5.1.1）\n" +
            "• 预焊接工艺规程(pWPS)编制\n" +
            "• 焊接工艺评定报告(PQR)管理\n" +
            "• 焊接工艺规程(WPS)编制\n" +
            "• 评定适用范围自动计算（表6~表9）\n" +
            "• 冲击试验合格指标自动判定（表13）\n" +
            "• 弯曲试验参数自动计算（表12）\n" +
            "• 取样数量自动确定（表10）\n" +
            "• 报告自动生成（附录G格式）\n" +
            "• 带堆焊隔离层的对接焊缝评定（附录C，已并入第6章对接焊缝作为特殊情况）\n" +
            "• 换热管与管板焊接工艺评定（附录E）\n" +
            "• 螺柱电弧焊工艺评定（附录F）";

        public AboutPage()
        {
            var border = new Border { Background = Brushes.White, Padding = new Thickness(24) };
            var stack = new StackPanel { VerticalAlignment = VerticalAlignment.Top };
            stack.Children.Add(new TextBlock
            {
                Text = "关于系统",
                FontSize = 22,
                FontWeight = FontWeights.Bold,
                Foreground = new SolidColorBrush(Color.FromRgb(0x32, 0x32, 0x46)),
                Margin = new Thickness(0, 0, 0, 16)
            });
            var body = new TextBox
            {
                Text = AboutText,
                IsReadOnly = true,
                BorderThickness = new Thickness(0),
                Background = Brushes.Transparent,
                FontFamily = new FontFamily("Microsoft YaHei UI"),
                FontSize = 13,
                TextWrapping = TextWrapping.Wrap,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                IsTabStop = false
            };
            stack.Children.Add(body);
            border.Child = stack;
            Content = border;
        }
    }
}
