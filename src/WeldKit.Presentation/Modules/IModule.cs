using System;

namespace WeldKit.Presentation.Modules
{
    /// <summary>
    /// 功能模块契约。主窗口启动时通过 DI 收集所有 IModule 自动生成功能入口卡片（方案 A）。
    /// 新增模块步骤：新建 Modules/Xxx/ 文件夹 → 实现 IModule → 组合根加一行注册。
    /// 将来如升级为插件目录加载（方案 B），本契约即插件接口，UI 代码不变。
    ///
    /// Description 为默认接口成员（C# 8+）：新模块不实现也能编译，
    /// 实现后主界面卡片在名称下方显示一句话说明。
    /// </summary>
    public interface IModule
    {
        /// <summary>入口显示名。</summary>
        string ModuleName { get; }

        /// <summary>排序（小在前）：工艺过程卡 10 → BOM 管理 20 → 焊接数据 30 → 设置 90。</summary>
        int Order { get; }

        /// <summary>创建模块主页面（UI 元素，延迟创建以加快启动）。</summary>
        object CreateMainView();

        /// <summary>卡片副标题（一句话说明该模块做什么）。空串则不显示。</summary>
        string Description => string.Empty;
    }
}
