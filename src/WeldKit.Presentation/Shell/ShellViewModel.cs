using System;
using System.Collections.ObjectModel;
using System.Linq;
using WeldKit.Presentation.Modules;

namespace WeldKit.Presentation.Shell
{
    /// <summary>
    /// 导航项视图模型：包装 IModule，主页面每次打开时新建。
    /// 主界面卡片绑定 ModuleName / Description / Order。
    /// </summary>
    public sealed class ModuleViewModel
    {
        public ModuleViewModel(IModule module)
        {
            if (module == null)
            {
                throw new ArgumentNullException("module");
            }
            Module = module;
        }

        public IModule Module { get; }

        public string ModuleName { get { return Module.ModuleName; } }

        public int Order { get { return Module.Order; } }

        /// <summary>卡片副标题（模块未提供时回落为提示语）。</summary>
        public string Description
        {
            get
            {
                string text = Module.Description;
                return string.IsNullOrWhiteSpace(text) ? "点击进入 →" : text;
            }
        }

        /// <summary>
        /// 模块主页面：每次打开模块窗口时新建一个全新实例。
        /// 不缓存 —— 窗口关闭后其内部数据（表格行/路径/状态）随之销毁，
        /// 再次打开即空白界面；已落库数据仍可经界面「载入」取回。
        /// （历史版本曾用 _content 缓存导致关闭再打开数据不清空，属缓存策略不一致。）
        /// </summary>
        public object Content
        {
            get { return Module.CreateMainView(); }
        }
    }

    /// <summary>
    /// 主窗口视图模型：启动时由 DI 收集所有 IModule 自动生成功能入口卡片（方案 A：导航自动发现）。
    /// 主界面只负责展示入口；模块页面在独立窗口中打开（见 ShellWindow.OpenModule）。
    /// </summary>
    public sealed class ShellViewModel
    {
        public ShellViewModel(System.Collections.Generic.IEnumerable<IModule> modules)
        {
            Modules = new ObservableCollection<ModuleViewModel>(
                (modules ?? Enumerable.Empty<IModule>())
                .Select(m => new ModuleViewModel(m))
                .OrderBy(vm => vm.Order));
        }

        public ObservableCollection<ModuleViewModel> Modules { get; }
    }
}