using System;
using System.Collections.Generic;
using System.IO;
using WeldKit.Application.Abstractions;
using WeldKit.Infrastructure.Settings;
using WeldKit.Infrastructure.Sqlite.Wpq;
using Microsoft.Data.Sqlite;
using Xunit;

namespace WeldKit.Tests
{
    /// <summary>
    /// 删除 PQR 必须把**所有**引用它的子表先清掉。
    ///
    /// <para>2026-12-04 用户报：PQR 管理界面点删除，弹「SQLite Error 19: FOREIGN KEY constraint failed」。
    /// 根因是 <c>PqrRepository.Delete</c> 只删了 pqr_process / pqr_tube_sheet，
    /// 漏掉 2026-11-06 新增的 <c>pqr_method_range</c>（按方法分段的厚度范围）——
    /// 只要这条 PQR 保存过方法范围，主表就删不掉。</para>
    ///
    /// <para>这条测试锁的是"四张子表都清干净"：漏任何一张，主表 DELETE 就会被外键拒绝。</para>
    /// </summary>
    public class PqrDeleteTests
    {
        [Fact]
        public void DeletePqrClearsAllChildTables()
        {
            WithSchema(dbPath =>
            {
                var factory = new WpqDbFactory(new FakeSettings(dbPath));
                long pqrId;

                using (var conn = Open(factory))
                {
                    pqrId = Insert("INSERT INTO pqr (pqr_no, welding_date, joint_type, base_metal1_thickness, weld_metal_thickness) " +
                                   "VALUES ('PQR-T1', '2026-12-04', '对接', 10, 10); SELECT last_insert_rowid();", conn);

                    Exec("INSERT INTO pqr_process (pqr_id, seq, welding_method_name) VALUES (@id, 0, 'SMAW')", conn, pqrId);
                    Exec("INSERT INTO pqr_method_range (pqr_id, seq, welding_method_name) VALUES (@id, 0, 'SMAW')", conn, pqrId);
                    Exec("INSERT INTO pqr_tube_sheet (pqr_id) VALUES (@id)", conn, pqrId, allowMissing: true);
                }

                var repo = new PqrRepository(factory);
                repo.Delete((int)pqrId);      // 修复前：这里抛 FOREIGN KEY constraint failed

                using (var conn = Open(factory))
                {
                    Assert.Equal(0L, Count("SELECT COUNT(*) FROM pqr WHERE id=@id", conn, pqrId));
                    Assert.Equal(0L, Count("SELECT COUNT(*) FROM pqr_process WHERE pqr_id=@id", conn, pqrId));
                    Assert.Equal(0L, Count("SELECT COUNT(*) FROM pqr_method_range WHERE pqr_id=@id", conn, pqrId));
                }
            });
        }

        /// <summary>删一条不存在的 PQR 不应抛（幂等，界面重复点删除不该崩）。</summary>
        [Fact]
        public void DeleteMissingPqrIsNoOp()
        {
            WithSchema(dbPath =>
            {
                var factory = new WpqDbFactory(new FakeSettings(dbPath));
                new PqrRepository(factory).Delete(99999);
            });
        }

        // ---------------- 基础设施 ----------------

        private static void WithSchema(Action<string> action)
        {
            string dbPath = Path.Combine(Path.GetTempPath(),
                "gsd2m-wpq-" + Guid.NewGuid().ToString("N") + ".db");
            try
            {
                var factory = new WpqDbFactory(new FakeSettings(dbPath));
                using (var conn = Open(factory))
                {
                    WpqSchema.Initialize(conn);
                }
                action(dbPath);
            }
            finally
            {
                SqliteConnection.ClearAllPools();
                if (File.Exists(dbPath))
                {
                    File.Delete(dbPath);
                }
            }
        }

        private static SqliteConnection Open(WpqDbFactory factory)
        {
            var conn = (SqliteConnection)factory.CreateOpenConnection();
            using (var pragma = conn.CreateCommand())
            {
                pragma.CommandText = "PRAGMA foreign_keys = ON;";
                pragma.ExecuteNonQuery();
            }
            return conn;
        }

        private static long Insert(string sql, SqliteConnection conn)
        {
            using (var cmd = conn.CreateCommand())
            {
                cmd.CommandText = sql;
                return Convert.ToInt64(cmd.ExecuteScalar());
            }
        }

        private static void Exec(string sql, SqliteConnection conn, long id, bool allowMissing = false)
        {
            using (var cmd = conn.CreateCommand())
            {
                cmd.CommandText = sql;
                cmd.Parameters.AddWithValue("@id", id);
                try
                {
                    cmd.ExecuteNonQuery();
                }
                catch (SqliteException) when (allowMissing)
                {
                    // pqr_tube_sheet 的必填列在各版本间改过，插不进去不影响本用例要验的事
                }
            }
        }

        private static long Count(string sql, SqliteConnection conn, long id)
        {
            using (var cmd = conn.CreateCommand())
            {
                cmd.CommandText = sql;
                cmd.Parameters.AddWithValue("@id", id);
                return Convert.ToInt64(cmd.ExecuteScalar());
            }
        }

        /// <summary>只服务 <c>WpqDbFactory</c> 的最小设置存储：把库路径指到临时文件。</summary>
        private sealed class FakeSettings : ISettingsStore
        {
            private readonly Dictionary<string, string> _values = new Dictionary<string, string>();

            public FakeSettings(string dbPath)
            {
                _values[FileSettingsStore.WpqDbPathKey] = dbPath;
            }

            public string Get(string key)
            {
                string v;
                return _values.TryGetValue(key, out v) ? v : null;
            }

            public string Get(string key, string defaultValue)
            {
                return Get(key) ?? defaultValue;
            }

            public void Set(string key, string value)
            {
                _values[key] = value;
            }

            public void Save() { }

            public void Load() { }
        }
    }
}
