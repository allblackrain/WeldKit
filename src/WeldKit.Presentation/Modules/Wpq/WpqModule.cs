using System;
using System.Collections.Generic;
using WeldKit.Application.Abstractions.Wpq;
using WeldKit.Application.Wpq;
using WeldKit.Presentation.Modules;

namespace WeldKit.Presentation.Modules.Wpq
{
    /// <summary>
    /// 焊接工艺评定（WPQ，Welding Procedure Qualification）模块 —— 按 NB/T 47014-2023 实现
    /// （NB/T 47014-2023 承压设备焊接工艺评定管理系统）。
    ///
    /// 原版为 .NET Framework 4.8 WinForms；此处按原版界面结构与控件清单在 WPF 中重建，
    /// 业务规则（QualificationCalculator / 表5 / 表15 / 报告生成）为原版逐行移植，
    /// 数据层在独立库 WeldKit_Wpq.db。
    ///
    /// 导航 11 项与原版左侧导航一一对应。
    /// </summary>
    public sealed class WpqModule : IModule
    {
        private readonly IWpqWeldingMethodRepository _methods;
        private readonly IWpqMaterialRepository _materials;
        private readonly IWpqPwpsRepository _pwps;
        private readonly IWpqPqrRepository _pqr;
        /// <summary>评定适用范围查询（评定查询页与焊接数据「推荐焊接评定」共用同一份判定）。</summary>
        private readonly PqrApplicabilityService _query;
        private readonly IWpqReportService _report;
        private readonly ISketchStorage _sketches;
        /// <summary>删记录连带删简图（2026-11-13）：两处视图共用一份，不在界面里各写一遍。</summary>
        private readonly WpqRecordDeletionService _deletion;
        private readonly IWpqRuleRepository _rules;
        private readonly IWpqReferenceRepository _refs;

        public WpqModule(
            IWpqWeldingMethodRepository methods,
            IWpqMaterialRepository materials,
            IWpqPwpsRepository pwps,
            IWpqPqrRepository pqr,
            PqrApplicabilityService query,
            IWpqReportService report,
            ISketchStorage sketches,
            IWpqRuleRepository rules,
            IWpqReferenceRepository refs,
            WpqRecordDeletionService deletion)
        {
            if (methods == null) throw new ArgumentNullException("methods");
            if (materials == null) throw new ArgumentNullException("materials");
            if (pwps == null) throw new ArgumentNullException("pwps");
            if (pqr == null) throw new ArgumentNullException("pqr");
            if (query == null) throw new ArgumentNullException("query");
            if (report == null) throw new ArgumentNullException("report");
            _methods = methods;
            _materials = materials;
            _pwps = pwps;
            _pqr = pqr;
            _query = query;
            _report = report;
            _sketches = sketches ?? throw new ArgumentNullException("sketches");
            _rules = rules ?? throw new ArgumentNullException("rules");
            _refs = refs ?? throw new ArgumentNullException("refs");
            _deletion = deletion ?? throw new ArgumentNullException("deletion");
        }

        /// <summary>模块显示名。WPQ = Welding Procedure Qualification（焊接工艺评定）。</summary>
        public string ModuleName { get { return "焊接工艺评定"; } }

        public int Order { get { return 36; } }

        public string Description
        {
            get { return "NB/T 47014-2023"; }
        }

        public object CreateMainView()
        {
            return new WpqMainView(BuildNavItems());
        }

        /// <summary>导航项（顺序 = 原版左侧导航自上而下）。</summary>
        private List<WpqMainView.NavItem> BuildNavItems()
        {
            return new List<WpqMainView.NavItem>
            {
                new WpqMainView.NavItem
                {
                    Key = "weldmethod", Text = "⚡  焊接方法",
                    Factory = () => new WeldingMethodView(_methods)
                },
                new WpqMainView.NavItem
                {
                    Key = "basemetal", Text = "🔩  母材管理",
                    Factory = () => new BaseMetalView(_materials)
                },
                // 2026-11-06 起「牌号别名」不再单独占导航项：它和「填充金属类别」并成一页两标签
                // （别名是「牌号 → 分类代号」的翻译表，代号本身又必须在那张类别表里存在，
                //  分两处时改代号要跑去另一页看，录别名也看不到有哪些代号可选）
                new WpqMainView.NavItem
                {
                    Key = "filler", Text = "🔧  填充金属",
                    Factory = () => new FillerMetalView(_materials)
                },
                new WpqMainView.NavItem
                {
                    Key = "pwps", Text = "📝  pWPS管理",
                    Factory = () => new PwpsView(_pwps, _materials, _methods, _report, _sketches, _refs, _deletion)
                },
                new WpqMainView.NavItem
                {
                    Key = "pqr", Text = "📄  PQR管理",
                    Factory = () => new PqrView(_pqr, _materials, _methods, _report, _refs, _pwps, _deletion)
                },
                // 附录E / 附录F 不再单独占导航项（2026-11-03）：PQR 页已是三表统一台账，
                // 新建入口在工具栏（➕ 附录E / ➕ 附录F），查看/编辑/评定合格/删除按行来源分派。
                // 另开两个列表页只是把同一批记录重复展示一遍。
                new WpqMainView.NavItem
                {
                    Key = "query", Text = "📊  评定查询",
                    Factory = () => new QualificationQueryView(_materials, _pqr, _methods, _query)
                },
                new WpqMainView.NavItem
                {
                    Key = "rules", Text = "📚  规则库",
                    Factory = () => new RuleBrowserView(_rules)
                },
                new WpqMainView.NavItem
                {
                    Key = "about", Text = "ℹ️  关于系统",
                    Factory = () => new AboutPage()
                }
            };
        }
    }
}
