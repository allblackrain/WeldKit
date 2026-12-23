using System;
using System.Collections.Generic;
using WeldKit.Application.Abstractions;
using WeldKit.Application.Abstractions.WelderCert;
using WeldKit.Application.Welding;
using WeldKit.Domain.WelderCert.Rules;
using WeldKit.Presentation.Modules;

namespace WeldKit.Presentation.Modules.WelderCert
{
    /// <summary>
    /// 焊工资格管理模块 —— 复刻自 TSG Z6002 参考实现（TSG Z6002—2026 特种设备焊接操作人员考核细则）。
    ///
    /// 原版为 .NET Framework 4.8 WinForms；此处按原版界面与控件在 WPF 中重建：
    /// 五个 Tab（仪表盘 / 焊工管理 / 资格查询 / 考试项目构建器 / 覆盖规则速查）+ 四个对话框。
    /// 业务规则（代号生成 / 八维覆盖判定 / 牌号反查）为原版逐行移植，库沿用独立的 WeldKit_WelderCert.db。
    /// </summary>
    public sealed class WelderCertModule : IModule
    {
        private readonly IWelderCertRepository _repo;
        private readonly WelderQualificationService _qual;

        public WelderCertModule(IWelderCertRepository repo,
                                WelderQualificationService qual)
        {
            if (repo == null) throw new ArgumentNullException("repo");
            if (qual == null) throw new ArgumentNullException("qual");
            _repo = repo;
            _qual = qual;
        }

        public string ModuleName { get { return "焊工资格管理"; } }

        public int Order { get { return 34; } }

        public string Description
        {
            get { return "TSG Z6002-2026"; }
        }

        public object CreateMainView()
        {
            // 保险：代号生成/分组下拉依赖 WelderCertReference 的参考表（表A-1~A-5）。
            // 正常情况下组合根已在启动时 Configure 过，这里再确保一次（幂等），
            // 避免未走启动流程时（如测试/工具）下拉与分组复选静默为空。
            WelderCertReference.Configure((IWelderCertReferenceData)_repo);

            // 焊工资格库路径已固定为共享盘（见 FileSettingsStore.WelderCertDbPathDefault），
            // 界面不展示路径、不提供切换入口、也不提供"打开所在文件夹"按钮。
            var view = new WelderCertMainView(BuildTabs());
            return view;
        }

        /// <summary>五个 Tab（顺序与原版一致）。</summary>
        private List<WelderCertMainView.TabDef> BuildTabs()
        {
            return new List<WelderCertMainView.TabDef>
            {
                new WelderCertMainView.TabDef
                {
                    Header = "📊 仪表盘",
                    Factory = () => new DashboardTab(_repo)
                },
                new WelderCertMainView.TabDef
                {
                    Header = "👷 焊工管理",
                    Factory = () => new WeldersTab(_repo)
                },
                new WelderCertMainView.TabDef
                {
                    Header = "🔍 资格查询",
                    Factory = () => new QueryTab(_repo, _qual)
                },
                new WelderCertMainView.TabDef
                {
                    Header = "🔧 考试项目构建器",
                    Factory = () => new BuilderTab(_repo, _qual)
                },
                new WelderCertMainView.TabDef
                {
                    Header = "📖 覆盖规则速查",
                    Factory = () => new CoverageTab()
                }
            };
        }

    }
}
