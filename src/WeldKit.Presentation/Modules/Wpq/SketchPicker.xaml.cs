using System;
using System.Windows;
using System.Windows.Controls;
using WeldKit.Application.Abstractions.Wpq;
// WeldKit.Presentation 命名空间与 WPF Application 同名，UI 内用别名
using WpfApplication = System.Windows.Application;
using System.Windows.Media.Imaging;
using WeldKit.Domain.Wpq.Rules;

namespace WeldKit.Presentation.Modules.Wpq
{
    /// <summary>
    /// 接头简图选择器 —— 复刻原参考实现 的 Controls/SketchPicker：
    /// 以图片(jpg/png)形式存储接头简图，不使用 GDI 绘制。
    /// 选择图片后仅在 <see cref="Commit"/> 时复制到 Sketches/{subFolder}/ 并返回相对路径。
    /// </summary>
    public sealed partial class SketchPicker : UserControl
    {
        /// <summary>本次会话新选的源文件（尚未落库）。</summary>
        private string _pickedSource;
        /// <summary>已落库的相对路径（来自数据库或已 Commit）。</summary>
        private string _storedRelative;

        /// <summary>
        /// 本次选的图还没落盘 —— <see cref="Commit"/> 里 Store 返回 null 时会出现
        /// （共享盘断开 / 目录无写权限 / 选了非 jpg-png）。保存后据此提示用户，
        /// 否则界面上预览已经是新图、库里还是旧路径，人以为存上了。
        /// </summary>
        public bool HasPendingPick { get { return !string.IsNullOrEmpty(_pickedSource); } }

        /// <summary>简图存放目录 —— 提示"图没存到哪"时给用户看，省得他猜。</summary>
        public string StorageDir { get { return Sketches.BaseDir; } }

        /// <summary>
        /// 简图存储服务（2026-10-23：SketchStorage 挪到 Infrastructure，界面层经端口取用）。
        /// 本控件在 XAML 里被实例化、无法走构造注入，故从组合根的服务容器解析。
        /// </summary>
        private static ISketchStorage Sketches
        {
            get
            {
                var app = WpfApplication.Current as App;
                var svc = app != null ? app.Services.GetService(typeof(ISketchStorage)) as ISketchStorage : null;
                if (svc == null)
                {
                    throw new InvalidOperationException("未注册 ISketchStorage 服务（简图存储）。");
                }
                return svc;
            }
        }

        public SketchPicker()
        {
            InitializeComponent();
        }

        /// <summary>对应原 Pick()：打开文件对话框选图，仅 jpg/jpeg/png。</summary>
        private void BtnPick_Click(object sender, RoutedEventArgs e)
        {
            var ofd = new Microsoft.Win32.OpenFileDialog
            {
                Filter = "图片文件 (*.jpg;*.jpeg;*.png)|*.jpg;*.jpeg;*.png",
                Title = "选择接头简图"
            };
            if (ofd.ShowDialog() != true) return;

            try
            {
                pic.Source = LoadBitmap(ofd.FileName);
                _pickedSource = ofd.FileName;
            }
            catch
            {
                MessageBox.Show("无法加载该图片文件，请选择有效的 jpg/png 图片。", "错误",
                    MessageBoxButton.OK, MessageBoxImage.Error);
                _pickedSource = null;
            }
        }

        /// <summary>加载已有的接头简图（来自数据库存储的相对/绝对路径）。</summary>
        public void LoadExisting(string storedPath)
        {
            _storedRelative = storedPath;
            _pickedSource = null;
            var full = Sketches.Resolve(storedPath);
            if (full != null)
            {
                try { pic.Source = LoadBitmap(full); return; }
                catch { }
            }
            pic.Source = null;
        }

        /// <summary>
        /// 将本次选择的图片落库（复制到 Sketches/{subFolder}/），返回相对路径；
        /// 未选择则返回已存路径或 null。
        /// </summary>
        public string Commit(string subFolder)
        {
            if (!string.IsNullOrEmpty(_pickedSource))
            {
                var rel = Sketches.Store(_pickedSource, subFolder);
                if (rel != null)
                {
                    // 若之前有旧图且已被替换，删除旧文件避免残留
                    if (!string.IsNullOrEmpty(_storedRelative) && _storedRelative != rel)
                        Sketches.Delete(_storedRelative);
                    _storedRelative = rel;
                    _pickedSource = null;
                }
            }
            return _storedRelative;
        }

        /// <summary>对应原 ClearImage()：清除预览并删除已落库的图片文件。</summary>
        public void ClearImage()
        {
            if (!string.IsNullOrEmpty(_storedRelative))
                Sketches.Delete(_storedRelative);
            _pickedSource = null;
            _storedRelative = null;
            pic.Source = null;
        }

        private void BtnClear_Click(object sender, RoutedEventArgs e)
        {
            ClearImage();
        }

        /// <summary>以 OnLoad 方式读取图片，避免文件被长期占用（后续替换/清除需要删除文件）。</summary>
        private static BitmapImage LoadBitmap(string path)
        {
            var bmp = new BitmapImage();
            bmp.BeginInit();
            bmp.CacheOption = BitmapCacheOption.OnLoad;
            bmp.UriSource = new Uri(path, UriKind.Absolute);
            bmp.EndInit();
            bmp.Freeze();
            return bmp;
        }
    }
}
