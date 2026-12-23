using System;
using System.IO;
using System.Linq;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;
using WeldKit.Application.Abstractions.Welding;
using WeldKit.Application.Welding;
using WeldKit.Domain.WelderCert.Rules;
using WeldKit.Infrastructure.Settings;
using WeldKit.Infrastructure.Sqlite;
using WeldKit.Infrastructure.Sqlite.Repositories;
using WeldKit.Infrastructure.Sqlite.WelderCert;
using WeldKit.Infrastructure.Sqlite.Wpq;
using WeldKit.Presentation;
using WeldKit.Presentation.Modules;
using Xunit;

namespace WeldKit.Tests
{
    /// <summary>
    /// 组合根集成测试：复现 App_OnStartup 的数据库初始化与 DI 解析路径，
    /// 守护「目录缺失 / 0 字节坏库 / 服务未注册」三类曾导致启动失败的问题。
    /// </summary>
    public class CompositionRootTests
    {
        [Fact]
        public void Startup_InitializesAllDatabasesAndResolvesEveryModule()
        {
            string originalAppData = Environment.GetEnvironmentVariable("APPDATA");
            string temp = Path.Combine(Path.GetTempPath(), "WeldKit_RootTest_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(temp);
            try
            {
                Environment.SetEnvironmentVariable("APPDATA", temp);
                var services = App.BuildServices();

                var settings = services.GetRequiredService<FileSettingsStore>();
                settings.Load();
                settings.EnsureDefaults();
                settings.Save();

                var certRepo = services.GetRequiredService<WelderCertRepository>();
                certRepo.EnsureCreatedWithSeed();
                WelderCertReference.Configure(certRepo);

                var wqDb = services.GetRequiredService<WpqDatabase>();
                Assert.True(wqDb.EnsureReady(), wqDb.LastError);

                var weldingRepo = services.GetRequiredService<WeldingRepository>();
                weldingRepo.EnsureLocalDb();

                // 三个库都真实落盘且不为空
                foreach (var path in new[]
                {
                    services.GetRequiredService<SqliteDatabasePaths>().WeldingDbPath,
                    services.GetRequiredService<SqliteDatabasePaths>().WelderCertDbPath,
                    wqDb.DbPath
                })
                {
                    Assert.True(File.Exists(path), "数据库未创建：" + path);
                    Assert.True(new FileInfo(path).Length > 0, "数据库为空文件：" + path);
                }

                // 关键查询不报 no such table
                Assert.Empty(certRepo.GetAllWelders());
                Assert.NotNull(services.GetRequiredService<WeldKit.Application.Abstractions.Wpq.IWpqWeldingMethodRepository>().GetAll());
                Assert.Equal(90, services.GetRequiredService<INodePictureTypeRepository>().LoadAll().Count);

                // 焊缝收集在空库下给出提示而不是抛异常
                var collection = services.GetRequiredService<WeldCollectionService>();
                var outcome = collection.Collect("TEST-001");
                Assert.NotNull(outcome);
                Assert.NotEmpty(outcome.Notes);

                // 三个模块都能从真实容器解析
                var modules = services.GetServices<IModule>().ToArray();
                Assert.Equal(3, modules.Length);
                Assert.Contains(modules, m => m.ModuleName == "焊接数据");
                Assert.Contains(modules, m => m.ModuleName == "焊工资格管理");

                // 冒烟：把 0 字节坏库修复能力也验证一遍
                SqliteConnection.ClearAllPools();
                File.WriteAllBytes(wqDb.DbPath, Array.Empty<byte>());
                Assert.True(wqDb.EnsureReady(), wqDb.LastError);
                Assert.True(new FileInfo(wqDb.DbPath).Length > 0);
            }
            finally
            {
                SqliteConnection.ClearAllPools();
                Environment.SetEnvironmentVariable("APPDATA", originalAppData);
                if (Directory.Exists(temp)) Directory.Delete(temp, true);
            }
        }
    }
}
