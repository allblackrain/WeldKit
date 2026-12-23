using System;
using WeldKit.Application.Abstractions;
using WeldKit.Application.Welding;
using WeldKit.Presentation.Modules;

namespace WeldKit.Presentation.Modules.Welding
{
    /// <summary>焊接功能模块（阶段 3 迁入）。新增模块时：实现 IModule + 组合根注册一行即可出现在导航。</summary>
    public sealed class WeldingModule : IModule
    {
        private readonly WeldingWorkflowService _workflow;
        private readonly WeldCollectionService _collection;
        private readonly IUserInteraction _ui;
        private readonly ISettingsStore _settings;

        public WeldingModule(WeldingWorkflowService workflow, WeldCollectionService collection,
            IUserInteraction ui, ISettingsStore settings)
        {
            _workflow = workflow ?? throw new ArgumentNullException("workflow");
            _collection = collection ?? throw new ArgumentNullException("collection");
            _ui = ui ?? throw new ArgumentNullException("ui");
            _settings = settings ?? throw new ArgumentNullException("settings");
        }

        public string ModuleName { get { return "焊接数据"; } }

        public int Order { get { return 30; } }

        /// <summary>卡片副标题。</summary>
        public string Description
        {
            get { return "PQR 评定与焊接工艺"; }
        }

        public object CreateMainView()
        {
            return new WeldingView(_workflow, _collection, _ui, _settings);
        }
    }
}
