using System;
using System.IO;
using WeldKit.Infrastructure.Sqlite.Project;
using Microsoft.Data.Sqlite;
using Xunit;

namespace WeldKit.Tests
{
    /// <summary>
    /// 「是/否」四列归一（2026-11-30）：老库存中文，新库/迁移后存 1/0/NULL。
    /// 这类迁移最容易"看起来改了、其实没跑"，所以用真库跑一次。
    /// </summary>
    public class WeldingYesNoMigrationTests
    {
        [Fact]
        public void Initialize_ConvertsChineseYesNoToOneZeroNull()
        {
            string path = Path.Combine(Path.GetTempPath(), "d2m_yesno_" + Guid.NewGuid().ToString("N") + ".db");
            try
            {
                using (var conn = new SqliteConnection("Data Source=" + path))
                {
                    conn.Open();

                    // 老库形态：四列 TEXT，值 "是"/"否"/空
                    Exec(conn, @"CREATE TABLE ""welds"" (
                        id                INTEGER PRIMARY KEY AUTOINCREMENT,
                        product_no        TEXT NOT NULL DEFAULT '',
                        wps_id            INTEGER,
                        weld_no           TEXT,
                        heat_treatment    TEXT,
                        rt                TEXT,
                        ut                TEXT,
                        mt                TEXT,
                        pt                TEXT,
                        isolation_layer   TEXT,
                        corrosion_layer   TEXT,
                        impact_test       TEXT,
                        is_clad           INTEGER NOT NULL DEFAULT 0,
                        clad_grade        TEXT,
                        clad_thickness    REAL,
                        node_picture_code TEXT NOT NULL DEFAULT '',
                        node_picture      TEXT NOT NULL DEFAULT '');");
                    Exec(conn, @"INSERT INTO ""welds""
                        (weld_no, heat_treatment, isolation_layer, corrosion_layer, impact_test, rt)
                        VALUES ('A1', '是', '否', '', '是', '100% II级');");

                    WeldLocalSchema.Initialize(conn);

                    using (var cmd = conn.CreateCommand())
                    {
                        cmd.CommandText = @"SELECT heat_treatment, isolation_layer, corrosion_layer, impact_test,
                                                   rt_ratio, rt_level
                                            FROM ""welds"" WHERE weld_no = 'A1';";
                        using (var r = cmd.ExecuteReader())
                        {
                            Assert.True(r.Read());
                            Assert.Equal(1, Convert.ToInt32(r.GetValue(0)));   // 是 → 1
                            Assert.Equal(0, Convert.ToInt32(r.GetValue(1)));   // 否 → 0
                            Assert.True(r.IsDBNull(2));                        // 空 → NULL
                            Assert.Equal(1, Convert.ToInt32(r.GetValue(3)));   // 是 → 1
                            // 无损检测单列 "100% II级" 拆成两列
                            Assert.Equal("100%", r.GetString(4));
                            Assert.Equal("II级", r.GetString(5));
                        }
                    }

                    // 旧单列应该被删掉，只留 *_ratio / *_level
                    using (var cmd = conn.CreateCommand())
                    {
                        cmd.CommandText = @"PRAGMA table_info(""welds"");";
                        var cols = new System.Collections.Generic.HashSet<string>();
                        using (var r = cmd.ExecuteReader())
                            while (r.Read()) cols.Add(Convert.ToString(r.GetValue(1)));
                        Assert.DoesNotContain("rt", cols);
                        Assert.DoesNotContain("ut", cols);
                        Assert.Contains("rt_ratio", cols);
                        Assert.Contains("rt_level", cols);
                    }

                    // 幂等：再跑一次不应该把 1/0 改坏
                    WeldLocalSchema.Initialize(conn);
                    using (var cmd = conn.CreateCommand())
                    {
                        cmd.CommandText = @"SELECT heat_treatment, isolation_layer, corrosion_layer
                                            FROM ""welds"" WHERE weld_no = 'A1';";
                        using (var r = cmd.ExecuteReader())
                        {
                            Assert.True(r.Read());
                            Assert.Equal(1, Convert.ToInt32(r.GetValue(0)));
                            Assert.Equal(0, Convert.ToInt32(r.GetValue(1)));
                            Assert.True(r.IsDBNull(2));
                        }
                    }
                }
            }
            finally
            {
                TryDelete(path);
            }
        }

        [Fact]
        public void Initialize_PascalCaseLegacyTable_RebuildsAndSplitsNdt()
        {
            string path = Path.Combine(Path.GetTempPath(), "d2m_pascal_" + Guid.NewGuid().ToString("N") + ".db");
            try
            {
                using (var conn = new SqliteConnection("Data Source=" + path))
                {
                    conn.Open();

                    // 2026-11-26 之前的库：表名已经是 welds，业务列是 PascalCase，
                    // 但分区键/外键那两列当时已经是 snake_case（建表脚本的索引会先用到它们，
                    // 名字对不上就会在重建之前炸掉）。
                    Exec(conn, @"CREATE TABLE ""welds"" (
                        ""Id""            INTEGER PRIMARY KEY AUTOINCREMENT,
                        ""product_no""    TEXT,
                        ""wps_id""        INTEGER,
                        ""WeldNo""        TEXT,
                        ""RT""            TEXT,
                        ""UT""            TEXT,
                        ""MT""            TEXT,
                        ""PT""            TEXT,
                        ""ImpactTest""    TEXT);");
                    Exec(conn, @"INSERT INTO ""welds"" (""product_no"", ""WeldNo"", ""RT"", ""UT"", ""MT"", ""PT"", ""ImpactTest"")
                        VALUES ('P1', 'A1', '100% II级', '20% III级', '100% I级', '', '是');");

                    WeldLocalSchema.Initialize(conn);

                    using (var cmd = conn.CreateCommand())
                    {
                        cmd.CommandText = @"SELECT rt_ratio, rt_level, ut_ratio, ut_level,
                                                   mt_ratio, mt_level, pt_ratio, pt_level, impact_test
                                            FROM ""welds"" WHERE weld_no = 'A1';";
                        using (var r = cmd.ExecuteReader())
                        {
                            Assert.True(r.Read());
                            Assert.Equal("100%", r.GetString(0));
                            Assert.Equal("II级", r.GetString(1));
                            Assert.Equal("20%", r.GetString(2));
                            Assert.Equal("III级", r.GetString(3));
                            Assert.Equal("100%", r.GetString(4));
                            Assert.Equal("I级", r.GetString(5));
                            Assert.Equal("", r.GetString(6));      // 空串 → 两列都空
                            Assert.Equal("", r.GetString(7));
                            Assert.Equal(1, Convert.ToInt32(r.GetValue(8)));
                        }
                    }
                }
            }
            finally
            {
                TryDelete(path);
            }
        }

        private static void Exec(SqliteConnection conn, string sql)
        {
            using (var cmd = conn.CreateCommand())
            {
                cmd.CommandText = sql;
                cmd.ExecuteNonQuery();
            }
        }

        private static void TryDelete(string path)
        {
            try
            {
                if (File.Exists(path)) File.Delete(path);
            }
            catch
            {
                // 临时文件删不掉不影响结论
            }
        }
    }
}
