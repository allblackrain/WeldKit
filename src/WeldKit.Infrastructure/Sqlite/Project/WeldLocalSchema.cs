using System;
using System.Collections.Generic;
using Microsoft.Data.Sqlite;
using WeldKit.Domain.Rules;

namespace WeldKit.Infrastructure.Sqlite.Project
{
    /// <summary>
    /// 焊接数据本地库 WeldKit_Welding.db 的结构定义：product_info / welds / wps_process。
    /// 全部字段为英文 snake_case；建表与旧列名迁移均幂等。
    /// </summary>
    public static class WeldLocalSchema
    {
        /// <summary>旧表名 → 新表名（老库一次性迁移）。</summary>
        private static readonly string[][] LegacyTables =
        {
            new[] { "WeldData", "welds" },
            new[] { "WeldingData", "wps_process" }
        };

        /// 建表语句只能有一份（`Initialize` 与 <see cref="MigrateWeldingColumns"/> 共用）。
        ///
        /// <para>
        /// 2026-11-26 列名从 PascalCase 改 snake_case，与评定库 <c>pqr_process</c>/<c>pwps_process</c>
        /// 同名同义：`weld_layer` / `weld_pass` / `welding_method_name` / `pqr_no` / `filler_metal_grade` /
        /// `welding_current_min` / `arc_voltage_min` / `shielding_gas_type` / `current_type` 等。
        /// 外键 <c>welds.wps_id</c>（→ 产品级 WPS，即 <c>product_info.id</c>）、
        /// <c>wps_process.weld_id</c>（→ <c>welds.id</c>）本期一并落地。
        /// </para>
        /// <para>
        /// **类型差异是刻意的**：评定库的电流/电压/速度是 REAL（工艺规定值），本库是 TEXT
        /// （现场填写，允许 "80~110" 这种范围原文），导出时再拼。
        /// </para>
        /// </summary>
        private const string WeldingTablesDdl = @"
-- 焊接数据两表：2026-11-10 从 WeldingRepository.EnsureTables 收归此处；2026-11-25 表名改 snake_case。
-- 本地库是**生产记录**：与评定库同构但字段用途不同，不砍列（welds 22 个生产字段全留）。
CREATE TABLE IF NOT EXISTS ""welds"" (
    id                  INTEGER PRIMARY KEY AUTOINCREMENT,
    product_no          TEXT    NOT NULL DEFAULT '',
    wps_id              INTEGER,            -- 产品级 WPS 文档 = product_info.id（一个产品一份 WPS）
    weld_no             TEXT,
    part                TEXT,               -- 部件（筒体/接管/管板/吊耳/垫板/隔板）。原列名 Position，
                                            -- 2026-11-12 改名，以免与「焊接位置」(1G/2F) 混淆
    diameter            REAL,
    length              REAL,
    material1           TEXT,
    material2           TEXT,
    plate_thickness1    REAL,
    plate_thickness2    REAL,
    pipe_thickness      REAL,
    foot_height         REAL,
    tube_count          INTEGER,
    -- 四个「是/否」列 2026-11-30 归一为 1=是 / 0=否 / NULL=未填（原 TEXT 存中文的 是 或 否）。
    -- 与同表的 is_clad 统一口径；中文值不参与计算，查询/导出按字符串比也脆。
    heat_treatment      INTEGER,
    -- 无损检测（2026-11-30 拆分量存）：界面是「比例 + 等级」两组下拉，库里也分两列，
    -- 不再压成 100% II级 一个串（少一次拼接/解析往返，能按比例或等级查）。
    rt_ratio            TEXT,               -- RT 比例：20% / 100%
    rt_level            TEXT,               -- RT 等级：II级 / III级
    ut_ratio            TEXT,
    ut_level            TEXT,
    mt_ratio            TEXT,
    mt_level            TEXT,
    pt_ratio            TEXT,
    pt_level            TEXT,
    isolation_layer     INTEGER,            -- 1=有堆焊隔离层
    corrosion_layer     INTEGER,            -- 1=有堆焊耐蚀层
    impact_test         INTEGER,            -- 1=要求冲击试验，喂 6.1.5.2
    is_clad             INTEGER NOT NULL DEFAULT 0,
    clad_grade          TEXT,
    clad_thickness      REAL,
    -- 节点图（2026-11-26）：型式码 + 人工指定图片。
    -- node_picture_code 为空 = 走 v1 命名（ABS4-14-16 那套，存量数据行为不变）；
    -- 有值 = 走 v2「族\型式\参数」新目录（码表在共享库 node_picture_type）。
    -- node_picture 非空 = 人工指定的图片（相对 JointDiagram 根目录），优先于一切自动规则。
    node_picture_code   TEXT    NOT NULL DEFAULT '',
    node_picture        TEXT    NOT NULL DEFAULT '',
    FOREIGN KEY (wps_id) REFERENCES product_info(id) ON DELETE SET NULL
);
CREATE INDEX IF NOT EXISTS idx_welds_product_no ON ""welds""(product_no);
CREATE INDEX IF NOT EXISTS idx_welds_wps_id     ON ""welds""(wps_id);

CREATE TABLE IF NOT EXISTS ""wps_process"" (
    id                        INTEGER PRIMARY KEY AUTOINCREMENT,
    product_no                TEXT    NOT NULL DEFAULT '',
    weld_id                   INTEGER,      -- → welds.id（原列名 WeldDataId）
    weld_no                   TEXT,         -- 冗余存一份，导出时不依赖 join
    weld_layer                TEXT,         -- 层（原 Layer）
    weld_pass                 TEXT,         -- 道（原 Pass）
    welding_method_name       TEXT,         -- 焊接方法（原 Method；库里存中文名，比较前归一成缩写）
    pqr_no                    TEXT,
    welder_code               TEXT,
    filler_metal_grade        TEXT,         -- 焊材牌号（原 FillerBrand）
    filler_metal_spec         TEXT,         -- 焊材规格（原 FillerSpec，原文如 φ4.0）
    flux_grade                TEXT,         -- 焊剂牌号（原 FluxBrand）
    welding_current_min       TEXT,
    welding_current_max       TEXT,
    welding_current_base_min  TEXT,         -- 电流基值（脉冲焊），源 pqr_process.welding_current_base_*
    welding_current_base_max  TEXT,
    arc_voltage_min           TEXT,
    arc_voltage_max           TEXT,
    welding_speed_min         TEXT,
    welding_speed_max         TEXT,
    current_type              TEXT,         -- 电源种类及极性（原 PowerPolarity）
    tungsten_diameter         TEXT,
    shielding_gas_type        TEXT,         -- 保护气体（原 ShieldingGas）
    shielding_gas_flow        TEXT,         -- 气体流量（原 GasFlow）
    FOREIGN KEY (weld_id) REFERENCES ""welds""(id) ON DELETE CASCADE
);
CREATE INDEX IF NOT EXISTS idx_wps_process_product_no ON ""wps_process""(product_no);
CREATE INDEX IF NOT EXISTS idx_wps_process_weld_id    ON ""wps_process""(weld_id);
";

        private static readonly string[] RequiredTables =
        {
            "product_info", "welds", "wps_process"
        };

        public static void Initialize(SqliteConnection conn)
        {
            if (AllTablesPresent(conn))
            {
                MigrateWeldingColumns(conn);
                EnsureWeldingExtraColumns(conn);
                NormalizeNdtColumns(conn);
                NormalizeWeldingFlags(conn);
                return;
            }

            RenameLegacyTables(conn);

            using (var cmd = conn.CreateCommand())
            {
                cmd.CommandText = WeldingTablesDdl + @"
-- 产品信息（原焊接模块的 DeviceData）：一个产品一行。
-- 它同时是各项目表 product_no 分区键的主表，编号/名称/图号/容器类别都查这里。
-- 2026-11-20：扩展字段（指定厂家/背面清根/产品焊接试件）直接建在表里，
-- 全字段一次建齐；开发阶段改列可直接改库或临时补丁，分发时只有这一份完整定义。
-- 探伤要求是多组「部位+方法+比例+级别」，单独一张子表，按产品编号+序号存。
CREATE TABLE IF NOT EXISTS product_info (
    id                  INTEGER PRIMARY KEY AUTOINCREMENT,
    product_no          TEXT NOT NULL DEFAULT '',
    product_name        TEXT,
    drawing_no          TEXT,
    vessel_category     TEXT,
    vendor_carbon       TEXT NOT NULL DEFAULT '',   -- 碳钢板材指定厂家
    vendor_stainless    TEXT NOT NULL DEFAULT '',   -- 不锈钢板材指定厂家
    vendor_forging      TEXT NOT NULL DEFAULT '',   -- 锻件指定厂家
    vendor_tube         TEXT NOT NULL DEFAULT '',   -- 换热管指定厂家（基管领用话术取这里）
    vendor_pipe         TEXT NOT NULL DEFAULT '',   -- 钢管指定厂家
    vendor_head         TEXT NOT NULL DEFAULT '',   -- 封头指定厂家
    vendor_fastener     TEXT NOT NULL DEFAULT '',   -- 紧固件指定厂家
    back_gouging        TEXT NOT NULL DEFAULT '',   -- 背面清根要求（'1'/'0'，仓储读写）
    weld_coupon_shell   TEXT NOT NULL DEFAULT '',   -- 产品焊接试件-壳程
    weld_coupon_tube    TEXT NOT NULL DEFAULT '',   -- 产品焊接试件-管程
    heat_treat_tube     TEXT NOT NULL DEFAULT '',   -- 热处理要求-管程（自由文本）
    heat_treat_shell    TEXT NOT NULL DEFAULT '',   -- 热处理要求-壳程（自由文本）
    heat_treat_bundle   TEXT NOT NULL DEFAULT ''    -- 热处理要求-管束（自由文本）
);
CREATE INDEX IF NOT EXISTS idx_product_info_product_no ON product_info(product_no);
";
                cmd.ExecuteNonQuery();
            }

            MigrateWeldingColumns(conn);
            EnsureWeldingExtraColumns(conn);
            NormalizeNdtColumns(conn);
            NormalizeWeldingFlags(conn);
        }

        /// <summary>旧库列名/标志位迁移（以下方法保持原始口径，幂等）。</summary>
        private static void NormalizeWeldingFlags(SqliteConnection conn)
        {
            if (!TableExists(conn, "welds")) return;
            foreach (var col in new[] { "heat_treatment", "isolation_layer", "corrosion_layer", "impact_test" })
            {
                Execute(conn, "UPDATE \"welds\" SET " + col + " = 1 WHERE TRIM(" + col + ") = '是';", null);
                Execute(conn, "UPDATE \"welds\" SET " + col + " = 0 WHERE TRIM(" + col + ") = '否';", null);
                Execute(conn, "UPDATE \"welds\" SET " + col + " = NULL WHERE TRIM(" + col + ") = '';", null);
            }
        }

        /// <summary>
        /// 补 welds 的"后加列"（幂等）：<c>node_picture_code</c> / <c>node_picture</c>（2026-11-26 节点图 v2）。
        ///
        /// <para>
        /// 列定义仍只在建表脚本 <see cref="WeldingTablesDdl"/> 一处；这里只是给**已存在的库**补列，
        /// 避免为了两个可空文本列去删库丢数据（2026-11-20 口径：开发阶段可打 ALTER 补丁保数据）。
        /// 新库建表时已带这两列，ALTER 不会执行。
        /// </para>
        /// </summary>
        private static void EnsureWeldingExtraColumns(SqliteConnection conn)
        {
            if (!TableExists(conn, "welds"))
            {
                return;
            }
            if (!ColumnExists(conn, "welds", "node_picture_code"))
            {
                Execute(conn, "ALTER TABLE \"welds\" ADD COLUMN node_picture_code TEXT NOT NULL DEFAULT '';", null);
            }
            if (!ColumnExists(conn, "welds", "node_picture"))
            {
                Execute(conn, "ALTER TABLE \"welds\" ADD COLUMN node_picture TEXT NOT NULL DEFAULT '';", null);
            }

            // 无损检测分量列（2026-11-30 由 rt/ut/mt/pt 单列拆开）
            foreach (var col in new[] { "rt_ratio", "rt_level", "ut_ratio", "ut_level",
                                        "mt_ratio", "mt_level", "pt_ratio", "pt_level" })
            {
                if (!ColumnExists(conn, "welds", col))
                {
                    Execute(conn, "ALTER TABLE \"welds\" ADD COLUMN \"" + col + "\" TEXT;", null);
                }
            }
        }

        /// <summary>
        /// 无损检测：把旧的单列 <c>rt</c> / <c>ut</c> / <c>mt</c> / <c>pt</c> 拆到
        /// <c>*_ratio</c> + <c>*_level</c>（2026-11-30，幂等）。
        ///
        /// <para>两条来路都要处理：</para>
        /// <list type="number">
        /// <item>已经是 snake_case 的老库：直接有 <c>rt</c> 列 —— 读完拆开写两列，再把旧列 DROP 掉。</item>
        /// <item>PascalCase 老库：整表重建时 <c>RT</c> 先整串复制进 <c>rt_ratio</c>（见 <c>WeldColumnMap</c>），
        /// 这里再把含空格的值拆成两段。</item>
        /// </list>
        ///
        /// <para>拆的是 "100% II级" / "100%" / "II级" / ""，规则在
        /// <see cref="NonDestructiveTestText"/>（Domain，有单测）。</para>
        /// </summary>
        private static void NormalizeNdtColumns(SqliteConnection conn)
        {
            if (!TableExists(conn, "welds")) return;
            var methods = new[] { "rt", "ut", "mt", "pt" };

            foreach (var m in methods)
            {
                if (!ColumnExists(conn, "welds", m)) continue;
                CopyNdtFromLegacyColumn(conn, m);
                try
                {
                    Execute(conn, "ALTER TABLE \"welds\" DROP COLUMN \"" + m + "\";", null);
                }
                catch
                {
                    // 老 SQLite（<3.35）不支持 DROP COLUMN：旧列留着不影响新列读写，
                    // 下次启动会再做一次幂等拆分，代价可接受。
                }
            }

            // 重建映射留下的整串（形态 2）
            foreach (var m in methods) SplitNdtRatioColumn(conn, m);

            // 补列出来的列没有默认值，迁移后空项会是 NULL；统一成 ''，与旧列"空串"口径一致
            foreach (var m in methods)
            {
                Execute(conn, "UPDATE \"welds\" SET \"" + m + "_ratio\" = IFNULL(\"" + m + "_ratio\", ''), "
                            + "\"" + m + "_level\" = IFNULL(\"" + m + "_level\", '');", null);
            }
        }

        /// <summary>旧单列 → 两个分量列。只读一次、逐行更新。</summary>
        private static void CopyNdtFromLegacyColumn(SqliteConnection conn, string method)
        {
            string ratioCol = method + "_ratio";
            string levelCol = method + "_level";
            if (!ColumnExists(conn, "welds", ratioCol)) return;

            var rows = new List<KeyValuePair<long, string>>();
            using (var cmd = conn.CreateCommand())
            {
                cmd.CommandText = "SELECT id, \"" + method + "\" FROM \"welds\";";
                using (var r = cmd.ExecuteReader())
                {
                    while (r.Read())
                    {
                        rows.Add(new KeyValuePair<long, string>(
                            r.GetInt64(0),
                            r.IsDBNull(1) ? "" : (r.GetValue(1).ToString() ?? "")));
                    }
                }
            }

            foreach (var row in rows)
            {
                string ratio, level;
                NonDestructiveTestText.Split(row.Value, out ratio, out level);
                using (var cmd = conn.CreateCommand())
                {
                    cmd.CommandText = "UPDATE \"welds\" SET \"" + ratioCol + "\"=@r, \"" + levelCol + "\"=@l WHERE id=@id;";
                    cmd.Parameters.AddWithValue("@r", ratio);
                    cmd.Parameters.AddWithValue("@l", level);
                    cmd.Parameters.AddWithValue("@id", row.Key);
                    cmd.ExecuteNonQuery();
                }
            }
        }

        /// <summary>把 <c>*_ratio</c> 里残留的整串（"100% II级"）拆成两段。</summary>
        private static void SplitNdtRatioColumn(SqliteConnection conn, string method)
        {
            string ratioCol = method + "_ratio";
            string levelCol = method + "_level";
            if (!ColumnExists(conn, "welds", ratioCol) || !ColumnExists(conn, "welds", levelCol)) return;

            var rows = new List<KeyValuePair<long, string>>();
            using (var cmd = conn.CreateCommand())
            {
                cmd.CommandText = "SELECT id, \"" + ratioCol + "\" FROM \"welds\" WHERE instr(IFNULL(\"" + ratioCol + "\", ''), ' ') > 0;";
                using (var r = cmd.ExecuteReader())
                {
                    while (r.Read())
                    {
                        rows.Add(new KeyValuePair<long, string>(
                            r.GetInt64(0),
                            r.IsDBNull(1) ? "" : (r.GetValue(1).ToString() ?? "")));
                    }
                }
            }

            foreach (var row in rows)
            {
                string ratio, level;
                NonDestructiveTestText.Split(row.Value, out ratio, out level);
                using (var cmd = conn.CreateCommand())
                {
                    cmd.CommandText = "UPDATE \"welds\" SET \"" + ratioCol + "\"=@r, \"" + levelCol + "\"=@l WHERE id=@id;";
                    cmd.Parameters.AddWithValue("@r", ratio);
                    cmd.Parameters.AddWithValue("@l", level);
                    cmd.Parameters.AddWithValue("@id", row.Key);
                    cmd.ExecuteNonQuery();
                }
            }
        }

        /// <summary>
        /// welds / wps_process 的旧列名 → 新列名。只用于一次性整表重建（SQLite 改不了主键列的大小写）。
        /// </summary>
        private static readonly string[][] WeldColumnMap =
        {
            new[] { "Id", "id" },
            new[] { "product_no", "product_no" },
            new[] { "WeldNo", "weld_no" },
            new[] { "Part", "part" },
            new[] { "Diameter", "diameter" },
            new[] { "Length", "length" },
            new[] { "Material1", "material1" },
            new[] { "Material2", "material2" },
            new[] { "PlateThickness1", "plate_thickness1" },
            new[] { "PlateThickness2", "plate_thickness2" },
            new[] { "PipeThickness", "pipe_thickness" },
            new[] { "FootHeight", "foot_height" },
            new[] { "TubeCount", "tube_count" },
            new[] { "HeatTreatment", "heat_treatment" },
            new[] { "RT", "rt_ratio" },
            new[] { "UT", "ut_ratio" },
            new[] { "MT", "mt_ratio" },
            new[] { "PT", "pt_ratio" },
            new[] { "IsolationLayer", "isolation_layer" },
            new[] { "CorrosionLayer", "corrosion_layer" },
            new[] { "ImpactTest", "impact_test" },
            new[] { "IsClad", "is_clad" },
            new[] { "CladGrade", "clad_grade" },
            new[] { "CladThickness", "clad_thickness" }
        };

        private static readonly string[][] ProcessColumnMap =
        {
            new[] { "Id", "id" },
            new[] { "product_no", "product_no" },
            new[] { "WeldDataId", "weld_id" },
            new[] { "WeldNo", "weld_no" },
            new[] { "Layer", "weld_layer" },
            new[] { "Pass", "weld_pass" },
            new[] { "Method", "welding_method_name" },
            new[] { "PQRNo", "pqr_no" },
            new[] { "WelderCode", "welder_code" },
            new[] { "FillerBrand", "filler_metal_grade" },
            new[] { "FillerSpec", "filler_metal_spec" },
            new[] { "FluxBrand", "flux_grade" },
            new[] { "CurrentMin", "welding_current_min" },
            new[] { "CurrentMax", "welding_current_max" },
            new[] { "CurrentBaseMin", "welding_current_base_min" },
            new[] { "CurrentBaseMax", "welding_current_base_max" },
            new[] { "VoltageMin", "arc_voltage_min" },
            new[] { "VoltageMax", "arc_voltage_max" },
            new[] { "SpeedMin", "welding_speed_min" },
            new[] { "SpeedMax", "welding_speed_max" },
            new[] { "PowerPolarity", "current_type" },
            new[] { "TungstenDiameter", "tungsten_diameter" },
            new[] { "ShieldingGas", "shielding_gas_type" },
            new[] { "GasFlow", "shielding_gas_flow" }
        };

        /// <summary>
        /// 把老的 PascalCase 列名整表重建成 snake_case（**一次**，之后是空操作）。
        ///
        /// <para>
        /// 为什么重建而不是 <c>ALTER TABLE RENAME COLUMN</c>：主键列 <c>Id</c> → <c>id</c> 只是大小写差异，
        /// SQLite 的列名不区分大小写，RENAME 会撞「列已存在」。整表重建顺带把新增的
        /// <c>wps_id</c> / <c>weld_id</c> 外键补上，并把 <c>wps_id</c> 回填成同产品的 product_info.id。
        /// </para>
        /// <para>
        /// 数据不丢：旧表改名 <c>*_legacy</c> → 建新表 → 按列映射复制 → 删旧表，全程一个事务。
        /// 旧表多出来的列（如已删的 PeakMin/PeakMax）自然丢弃。
        /// </para>
        /// </summary>
        private static void MigrateWeldingColumns(SqliteConnection conn)
        {
            if (!ColumnExists(conn, "welds", "WeldNo"))
            {
                return; // 已是新列名（或表还不存在）
            }

            var weldCols = ReadColumns(conn, "welds");
            var procCols = ColumnExists(conn, "wps_process", "WeldDataId") ? ReadColumns(conn, "wps_process") : null;

            using (var tran = conn.BeginTransaction())
            {
                Execute(conn, "ALTER TABLE \"welds\" RENAME TO \"welds_legacy\";", tran);
                Execute(conn, "DROP INDEX IF EXISTS idx_welds_product_no;", tran);
                Execute(conn, "DROP INDEX IF EXISTS idx_welds_wps_id;", tran);
                if (procCols != null)
                {
                    Execute(conn, "ALTER TABLE \"wps_process\" RENAME TO \"wps_process_legacy\";", tran);
                    Execute(conn, "DROP INDEX IF EXISTS idx_wps_process_product_no;", tran);
                    Execute(conn, "DROP INDEX IF EXISTS idx_wps_process_weld_id;", tran);
                }

                Execute(conn, WeldingTablesDdl, tran);
                CopyRows(conn, "welds_legacy", "welds", WeldColumnMap, weldCols, tran);
                if (procCols != null)
                {
                    CopyRows(conn, "wps_process_legacy", "wps_process", ProcessColumnMap, procCols, tran);
                }

                Execute(conn, "DROP TABLE \"welds_legacy\";", tran);
                if (procCols != null)
                {
                    Execute(conn, "DROP TABLE \"wps_process_legacy\";", tran);
                }

                // 补 wps_id：一个产品一份 WPS，就是 product_info 里该编号的那一行
                Execute(conn,
                    "UPDATE \"welds\" SET wps_id = (SELECT p.id FROM product_info p " +
                    "WHERE p.product_no = \"welds\".product_no ORDER BY p.id LIMIT 1) " +
                    "WHERE wps_id IS NULL;", tran);

                tran.Commit();
            }
        }

        /// <summary>按列映射复制行；旧表缺哪列就跳过那一列（老版本库可能没有后加的列）。</summary>
        private static void CopyRows(SqliteConnection conn, string from, string to,
            string[][] map, HashSet<string> existing, SqliteTransaction tran)
        {
            var pairs = new List<string[]>();
            foreach (var p in map)
            {
                if (existing.Contains(p[0])) pairs.Add(p);
            }
            if (pairs.Count == 0) return;

            var dst = new List<string>();
            var src = new List<string>();
            foreach (var p in pairs)
            {
                dst.Add("\"" + p[1] + "\"");
                src.Add("\"" + p[0] + "\"");
            }
            Execute(conn, "INSERT INTO \"" + to + "\" (" + string.Join(", ", dst) + ") SELECT " +
                          string.Join(", ", src) + " FROM \"" + from + "\";", tran);
        }

        private static HashSet<string> ReadColumns(SqliteConnection conn, string table)
        {
            var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            using (var cmd = conn.CreateCommand())
            {
                cmd.CommandText = "PRAGMA table_info(\"" + table + "\")";
                using (var r = cmd.ExecuteReader())
                {
                    while (r.Read())
                    {
                        if (!r.IsDBNull(1)) set.Add(r.GetString(1));
                    }
                }
            }
            return set;
        }

        private static bool ColumnExists(SqliteConnection conn, string table, string column)
        {
            return ReadColumns(conn, table).Contains(column);
        }

        /// <summary>
        /// 所有表都在吗？一次 <c>sqlite_master</c> 查询即可判断，比反复执行
        /// 一堆 CREATE/INDEX 便宜得多。大小写不敏感（SQLite 表名本就不敏感）。
        /// </summary>
        private static bool AllTablesPresent(SqliteConnection conn)
        {
            var present = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            using (var cmd = conn.CreateCommand())
            {
                cmd.CommandText = "SELECT name FROM sqlite_master WHERE type = 'table'";
                using (var reader = cmd.ExecuteReader())
                {
                    while (reader.Read())
                    {
                        present.Add(reader.GetString(0));
                    }
                }
            }
            foreach (string table in RequiredTables)
            {
                if (!present.Contains(table))
                {
                    return false;
                }
            }
            return true;
        }

        /// <summary>
        /// 把旧表名改成新表名（只在本机库里还有旧表时发生，跑过一次之后就是空操作）。
        ///
        /// <para>
        /// **必须先改名再建表**：`CREATE TABLE IF NOT EXISTS` 会先把新表建出来，
        /// 那时旧表还在、数据还在旧表里，再想改名就撞"目标已存在"，用户看到的就是"数据没了"。
        /// </para>
        ///
        /// <para>
        /// 索引会跟着表一起改名（索引本身还挂在表上），但**索引的名字不会变**，
        /// 于是下面按旧名字删掉，交给建表语句按新名字重建 —— 否则库里会同时留着
        /// `idx_mbom_product_no` 和 `idx_process_card_item_product_no` 两份一模一样的索引。
        /// </para>
        /// </summary>
        private static void RenameLegacyTables(SqliteConnection conn)
        {
            foreach (string[] pair in LegacyTables)
            {
                string oldName = pair[0];
                string newName = pair[1];
                if (!TableExists(conn, oldName) || TableExists(conn, newName))
                {
                    continue;
                }
                Execute(conn, "ALTER TABLE \"" + oldName + "\" RENAME TO \"" + newName + "\";");
                Execute(conn, "DROP INDEX IF EXISTS \"idx_" + oldName + "_product_no\";");
                Execute(conn, "DROP INDEX IF EXISTS \"idx_" + oldName + "_part_no\";");
            }
        }

        private static bool TableExists(SqliteConnection conn, string table)
        {
            using (var cmd = conn.CreateCommand())
            {
                cmd.CommandText = "SELECT COUNT(*) FROM sqlite_master WHERE type = 'table' AND name = @name";
                cmd.Parameters.AddWithValue("@name", table);
                return Convert.ToInt64(cmd.ExecuteScalar()) > 0;
            }
        }

        private static void Execute(SqliteConnection conn, string sql, SqliteTransaction tran = null)
        {
            using (var cmd = conn.CreateCommand())
            {
                cmd.CommandText = sql;
                if (tran != null) cmd.Transaction = tran;   // MDS 在连接有活动事务时必须显式挂上
                cmd.ExecuteNonQuery();
            }
        }
    }
}
