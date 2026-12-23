using System;
using System.IO;
using Microsoft.Data.Sqlite;
using WeldKit.Infrastructure.Settings;
using WeldKit.Infrastructure.Sqlite;
using WeldKit.Infrastructure.Sqlite.Project;
using WeldKit.Infrastructure.Sqlite.Repositories;
using WeldKit.Infrastructure.Sqlite.WelderCert;
using WeldKit.Infrastructure.Sqlite.Wpq;
using Xunit;

namespace WeldKit.Tests
{
    /// <summary>冒烟测试：三个独立库与节点图码表都能在空目录下初始化。</summary>
    public class DatabaseBootstrapTests
    {
        private static string TempDir()
        {
            return Path.Combine(Path.GetTempPath(), "WeldKit_Bootstrap_" + Guid.NewGuid().ToString("N"));
        }

        [Fact]
        public void WeldingDatabase_InitializesAllTables()
        {
            string dir = TempDir();
            Directory.CreateDirectory(dir);
            string path = Path.Combine(dir, "welding.db");
            try
            {
                using (var conn = new SqliteConnection("Data Source=" + path))
                {
                    conn.Open();
                    WeldLocalSchema.Initialize(conn);
                    // 幂等：再跑一次不报错
                    WeldLocalSchema.Initialize(conn);
                    Assert.Equal(1L, Scalar(conn, "SELECT COUNT(*) FROM sqlite_master WHERE type='table' AND name='welds'"));
                    Assert.Equal(1L, Scalar(conn, "SELECT COUNT(*) FROM sqlite_master WHERE type='table' AND name='wps_process'"));
                    Assert.Equal(1L, Scalar(conn, "SELECT COUNT(*) FROM sqlite_master WHERE type='table' AND name='product_info'"));
                }
            }
            finally
            {
                SqliteConnection.ClearAllPools();
                Directory.Delete(dir, true);
            }
        }

        [Fact]
        public void NodePictureTypes_SeedsCatalog()
        {
            string dir = TempDir();
            Directory.CreateDirectory(dir);
            string path = Path.Combine(dir, "welding.db");
            try
            {
                using (var conn = new SqliteConnection("Data Source=" + path))
                {
                    conn.Open();
                    WeldLocalSchema.Initialize(conn);
                }
                var settings = new FileSettingsStore(Path.Combine(dir, "settings.ini"));
                settings.Set(FileSettingsStore.WeldingDbPathKey, path);
                var repo = new NodePictureTypeRepository(new SqliteDatabasePaths(settings));
                Assert.Equal(90, repo.LoadAll().Count);
            }
            finally
            {
                SqliteConnection.ClearAllPools();
                Directory.Delete(dir, true);
            }
        }

        [Fact]
        public void WelderCertDatabase_InitializesWithStandardCodeTables()
        {
            string dir = TempDir();
            Directory.CreateDirectory(dir);
            string path = Path.Combine(dir, "weldercert.db");
            try
            {
                WelderCertSchema.Initialize(path);
                using (var conn = new SqliteConnection("Data Source=" + path))
                {
                    conn.Open();
                    WelderCertSeed.InsertSeedData(conn);
                    Assert.True(Scalar(conn, "SELECT COUNT(*) FROM WeldMethods") > 0);
                    // 开源版不携带内部虚拟焊工与持证清单
                    Assert.Equal(0L, Scalar(conn, "SELECT COUNT(*) FROM Welders"));
                }
            }
            finally
            {
                SqliteConnection.ClearAllPools();
                Directory.Delete(dir, true);
            }
        }

        [Fact]
        public void WpqDatabase_InitializesWithSeedData()
        {
            string dir = TempDir();
            Directory.CreateDirectory(dir);
            string path = Path.Combine(dir, "wpq.db");
            try
            {
                var settings = new FileSettingsStore(Path.Combine(dir, "settings.ini"));
                settings.Set(FileSettingsStore.WpqDbPathKey, path);
                var db = new WpqDatabase(new WpqDbFactory(settings));
                Assert.True(db.EnsureReady(), db.LastError);
                using (var conn = new SqliteConnection("Data Source=" + path))
                {
                    conn.Open();
                    Assert.True(Scalar(conn, "SELECT COUNT(*) FROM welding_methods") > 0);
                    Assert.True(Scalar(conn, "SELECT COUNT(*) FROM base_metal_grades") > 0);
                }
            }
            finally
            {
                SqliteConnection.ClearAllPools();
                Directory.Delete(dir, true);
            }
        }

        private static long Scalar(SqliteConnection conn, string sql)
        {
            using (var cmd = conn.CreateCommand())
            {
                cmd.CommandText = sql;
                return Convert.ToInt64(cmd.ExecuteScalar());
            }
        }
    }
}
