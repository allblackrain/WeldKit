using System;
using System.Text;
using System.Windows;
using WeldKit.Application.Abstractions;
using WeldKit.Application.Abstractions.Welding;
using WeldKit.Application.Abstractions.WelderCert;
using WeldKit.Application.Abstractions.Wpq;
using WeldKit.Application.Welding;
using WeldKit.Application.Wpq;
using WeldKit.Domain.Logging;
using WeldKit.Domain.WelderCert.Rules;
using WeldKit.Infrastructure.Excel;
using WeldKit.Infrastructure.Reporting;
using WeldKit.Infrastructure.Settings;
using WeldKit.Infrastructure.Sqlite;
using WeldKit.Infrastructure.Sqlite.Repositories;
using WeldKit.Infrastructure.Sqlite.WelderCert;
using WeldKit.Infrastructure.Sqlite.Wpq;
using WeldKit.Infrastructure.Wpq;
using WeldKit.Presentation.Modules;
using WeldKit.Presentation.Modules.Welding;
using WeldKit.Presentation.Modules.WelderCert;
using WeldKit.Presentation.Modules.Wpq;
using WeldKit.Presentation.Services;
using WeldKit.Presentation.Shell;
using Microsoft.Extensions.DependencyInjection;
using WpfApplication = System.Windows.Application;

namespace WeldKit.Presentation
{
    /// <summary>组合根：唯一的 DI 装配点。UI 引用 Infrastructure 仅限本文件。</summary>
    public partial class App : WpfApplication
    {
        private IServiceProvider _services;

        public IServiceProvider Services
        {
            get { return _services; }
        }

        private void App_OnStartup(object sender, StartupEventArgs e)
        {
            FileLog.Info("========== WeldKit 启动 ==========");

            DispatcherUnhandledException += (s, args) =>
            {
                FileLog.Error("UI 线程未处理异常：" + args.Exception.Message, args.Exception);
                MessageBox.Show(args.Exception.Message, "WeldKit 未处理异常",
                    MessageBoxButton.OK, MessageBoxImage.Error);
                args.Handled = true;
            };
            AppDomain.CurrentDomain.UnhandledException += (s, args) =>
            {
                var ex = args.ExceptionObject as Exception;
                FileLog.Error("严重未处理异常：" + (ex == null ? "(未知)" : ex.Message), ex);
                MessageBox.Show(ex == null ? "(未知错误)" : ex.Message, "WeldKit 严重错误",
                    MessageBoxButton.OK, MessageBoxImage.Error);
            };

            _services = BuildServices();

            var settings = _services.GetRequiredService<FileSettingsStore>();
            settings.Load();
            settings.EnsureDefaults();
            settings.Save();

            // 三个库逐一就绪：任何一项失败都汇总提醒，不让用户带着半初始化的库进界面
            var errors = new StringBuilder();

            // 焊工资格库（TSG Z6002）：建库 + 标准码表种子
            try
            {
                var welderCertRepo = _services.GetRequiredService<WelderCertRepository>();
                welderCertRepo.EnsureCreatedWithSeed();
                WelderCertReference.Configure(welderCertRepo);
            }
            catch (Exception ex)
            {
                FileLog.Error("焊工资格库就绪失败：" + ex.Message, ex);
                errors.AppendLine("· 焊工资格库：" + ex.Message);
            }

            // 焊接评定库（NB/T 47014-2023）
            try
            {
                var wqDb = _services.GetRequiredService<WpqDatabase>();
                if (!wqDb.EnsureReady())
                {
                    FileLog.Error("焊接评定库就绪失败：" + wqDb.LastError);
                    errors.AppendLine("· 焊接评定库：" + wqDb.LastError);
                }
            }
            catch (Exception ex)
            {
                FileLog.Error("焊接评定库就绪失败：" + ex.Message, ex);
                errors.AppendLine("· 焊接评定库：" + ex.Message);
            }

            // 焊接数据本地库（welds / wps_process / product_info / node_picture_type）
            try
            {
                _services.GetRequiredService<WeldingRepository>().EnsureLocalDb();
            }
            catch (Exception ex)
            {
                FileLog.Error("焊接数据本地库就绪失败：" + ex.Message, ex);
                errors.AppendLine("· 焊接数据本地库：" + ex.Message);
            }

            var shell = new ShellWindow
            {
                DataContext = _services.GetRequiredService<ShellViewModel>()
            };
            MainWindow = shell;
            shell.Show();

            if (errors.Length > 0)
            {
                MessageBox.Show("以下数据库未能初始化，相关功能不可用：\n\n" + errors,
                    "WeldKit 数据库未就绪", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }

        private void App_OnExit(object sender, ExitEventArgs e)
        {
            var settings = _services != null ? _services.GetService<ISettingsStore>() : null;
            settings?.Save();
        }

        /// <summary>服务装配（internal 供组合根集成测试直接验证真实 DI 注册）。</summary>
        internal static IServiceProvider BuildServices()
        {
            var services = new ServiceCollection();

            // 配置与横切
            services.AddSingleton<FileSettingsStore>();
            services.AddSingleton<ISettingsStore>(sp => sp.GetRequiredService<FileSettingsStore>());
            services.AddSingleton<IUserInteraction, MessageBoxUserInteraction>();
            services.AddSingleton<SqliteDatabasePaths>();

            // 通用只读查询端口 + 可选外部过程卡数据源
            services.AddSingleton<ISqliteQueryExecutor, SqliteQueryExecutor>();
            services.AddSingleton<IProcessCardSource>(sp =>
                new LegacyProcessCardSource(() => sp.GetRequiredService<SqliteDatabasePaths>().WeldingDbPath));

            // 焊接数据（Welding）：同时注册具体类供组合根启动初始化使用
            services.AddSingleton<WeldingRepository>();
            services.AddSingleton<IWeldingRepository>(sp => sp.GetRequiredService<WeldingRepository>());
            services.AddSingleton<INodePictureTypeRepository, NodePictureTypeRepository>();
            services.AddSingleton<IWpsExportService, ClosedXmlWpsExporter>();
            services.AddSingleton<WeldingWorkflowService>();
            services.AddSingleton<WeldCollectionService>(sp =>
                new WeldCollectionService(
                    sp.GetRequiredService<ISqliteQueryExecutor>(),
                    () => sp.GetRequiredService<SqliteDatabasePaths>().WeldingDbPath,
                    sp.GetRequiredService<IProcessCardSource>()));

            // 焊工资格（WelderCert / TSG Z6002）
            services.AddSingleton<WelderCertRepository>(sp =>
                new WelderCertRepository(sp.GetRequiredService<SqliteDatabasePaths>().WelderCertDbPath));
            services.AddSingleton<IWelderCertRepository>(sp => sp.GetRequiredService<WelderCertRepository>());
            services.AddSingleton<IWelderCertReferenceData>(sp => sp.GetRequiredService<WelderCertRepository>());
            services.AddSingleton<WelderQualificationService>();

            // 焊接工艺评定（WPQ / NB/T 47014-2023）
            services.AddSingleton<WpqDbFactory>();
            services.AddSingleton<WpqDatabase>();
            services.AddSingleton<IWpqMaterialRepository, MaterialRepository>();
            services.AddSingleton<IWpqWeldingMethodRepository, WeldingMethodRepository>();
            services.AddSingleton<IWpqPwpsRepository, PwpsRepository>();
            services.AddSingleton<IWpqPqrRepository, PqrRepository>();
            services.AddSingleton<IWpqRuleRepository, RuleRepository>();
            services.AddSingleton<IWpqReferenceRepository, ReferenceRepository>();
            services.AddSingleton<PqrApplicabilityService>();
            services.AddSingleton<ISketchStorage, SketchStorage>();
            services.AddSingleton<IWpqReportService>(sp =>
                new WpqReportWriter(sp.GetRequiredService<ISketchStorage>()));
            services.AddSingleton<WpqRecordDeletionService>();
            services.AddSingleton<SketchCleaner>();

            // 模块（IModule 自动发现）
            services.AddSingleton<IModule, WeldingModule>();
            services.AddSingleton<IModule, WelderCertModule>();
            services.AddSingleton<IModule, WpqModule>();
            services.AddSingleton<ShellViewModel>();

            return services.BuildServiceProvider();
        }
    }
}
