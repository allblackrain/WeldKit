using System;
using Microsoft.Data.Sqlite;
using System.IO;
using WeldKit.Infrastructure.Sqlite;
using WeldKit.Domain.Wpq.Reference;

namespace WeldKit.Infrastructure.Sqlite.Wpq
{
    /// <summary>
    /// 焊接评定数据库结构（NB/T 47014-2023）。
    /// <para>
    /// **一次建库到位**：只有「建表脚本 + 一次性播种」两段（基础数据、规则库、参考数据同一事务写），
    /// 不再有 ALTER 补列 / 删列 / 表重建这类逐次叠加的迁移补丁。
    /// 老库（旧 参考实现 结构，缺 buttering_*/subsequent_* 等列）不再原地升级 ——
    /// 删掉 `WeldKit_Wpq.db` 让程序重建即可，基础数据会自动重新播种。
    /// </para>
    /// <para>
    /// **加字段的规矩**：只改建表脚本（`CREATE TABLE IF NOT EXISTS`），不写 ALTER 补丁；
    /// 库结构不对就删库重建。`SchemaVersion` 开发阶段固定为 1，见其注释。
    /// </para>
    /// </summary>
    public static class WpqSchema
    {
        /// <summary>
        /// 结构版本（写在 `PRAGMA user_version`）。
        /// <para>
        /// **固定 1，不随结构变更递增**：程序没有任何升级路径，也没有版本分支，
        /// 这个号只用于「人肉核对 + 测试断言」，不参与判定。
        /// 结构一变就直接删掉库文件让程序按当前脚本重建即可（2026-11-05 用户定）。
        /// </para>
        /// </summary>
        public const int SchemaVersion = 1;

        /// <summary>
        /// 表名与界面对齐的一次性改名（2026-11-07 用户要求）。旧名 → 新名：
        /// 界面「填充金属牌号表 / 填充金属类别 / 母材牌号 / 分类分组」。
        ///
        /// <para><b>为什么这次破例写迁移</b>：日常结构变更的规矩仍是「删库重建」，
        /// 但 WeldKit_Wpq.db 在共享盘、多人写，且里面有 85 行标准分类目录、324 行母材牌号、
        /// 以及各人录的 pWPS/PQR 业务数据 —— 删不掉。若只改建表脚本不改旧库，
        /// `CREATE TABLE IF NOT EXISTS` 会安静地再建一组空表，播种判断看
        /// `welding_methods` 有行就直接跳过，结果是「旧数据还在旧表里、新表全空」，
        /// 而且不报任何错。这是必须堵掉的静默分裂。</para>
        ///
        /// <para>只在「旧名存在 且 新名不存在」时 RENAME；两者都在（半迁移状态）时
        /// 视为异常，直接抛错让人介入，绝不猜哪边是对的。SQLite 的 RENAME 会自动
        /// 改写其他表的 REFERENCES 和索引归属，数据原封不动。</para>
        /// </summary>
        private static readonly string[][] LegacyTableRenames =
        {
            new[] { "filler_metals",          "filler_metal_categories" },
            new[] { "filler_metal_aliases",   "filler_metal_grades" },
            new[] { "base_metals",            "base_metal_grades" },
            new[] { "base_metal_groups",      "base_metal_class_groups" }
        };

        /// <summary>
        /// 旧索引名。SQLite 的 `ALTER TABLE ... RENAME TO` **不会**改索引名，
        /// 旧库里会留下 `idx_filler_metals_*` 这种带着旧表名的索引；
        /// 建表脚本用的是新名，`CREATE INDEX IF NOT EXISTS` 会再建一份同列的重复索引。
        /// 迁移时先 DROP 掉旧名，让建表脚本以新名重建 —— 索引是可重建的派生数据，
        /// 删了不丢任何东西，也省得共享库与新装库的索引名长期对不上。
        /// </summary>
        private static readonly string[] LegacyIndexNames =
        {
            "idx_bmg_category",
            "idx_base_metals_group",
            "idx_base_metals_grade",
            "idx_filler_metals_classification",
            "idx_filler_metals_type"
        };

        /// <summary>
        /// 幂等补列（2026-11-27 起，**全文唯一一处 ALTER**）。
        /// 目前三处：`pqr_tube_sheet` / `pwps_tube_sheet` 的 `coupon_type`（试件类别 E.2）、
        /// `pqr` / `pwps` 的 `is_stud_weld`（附录F 标识）。
        ///
        /// <para><b>为什么破例写 ALTER</b>：类注释定的规矩是「加字段只改建表脚本，
        /// 库结构不对就删库重建」。但 `WeldKit_Wpq.db` 在共享盘、里面是各人录的 pWPS/PQR 业务数据，
        /// 删不掉；更要紧的是用户随时可能拿同目录的 `.bak-*` 回滚库文件 —— 一滚回加列前的版本，
        /// `PqrRepository.GetLedger()` 里的 `ts.coupon_type` / `pqr.is_stud_weld`
        /// 就会报 no such column，整个评定台账直接打不开。</para>
        ///
        /// <para>只执行 `ADD COLUMN`（带默认值，存量行自动回填），不动任何已有列与数据；
        /// 已存在则跳过，重复执行无副作用。走 <see cref="SqliteWriteGuard"/> 取写锁，
        /// 避免和别人的保存并发撞 BUSY。</para>
        /// </summary>
        private static void EnsureAddedColumns(SqliteConnection conn)
        {
            var pending = new System.Collections.Generic.List<string>();
            foreach (var table in new[] { "pqr_tube_sheet", "pwps_tube_sheet" })
            {
                if (!HasColumn(conn, table, "coupon_type"))
                    pending.Add("ALTER TABLE " + table + " ADD COLUMN coupon_type TEXT DEFAULT '模拟组件'");
            }
            if (!HasColumn(conn, "pqr", "is_stud_weld"))
                pending.Add("ALTER TABLE pqr ADD COLUMN is_stud_weld INTEGER DEFAULT 0");
            if (!HasColumn(conn, "pwps", "is_stud_weld"))
                pending.Add("ALTER TABLE pwps ADD COLUMN is_stud_weld INTEGER DEFAULT 0");

            if (pending.Count == 0) return;

            SqliteWriteGuard.Execute(conn, tran =>
            {
                foreach (var sql in pending)
                {
                    using (var cmd = conn.CreateCommand())
                    {
                        cmd.Transaction = tran;
                        cmd.CommandText = sql;
                        cmd.ExecuteNonQuery();
                    }
                }
                return 0;
            });
        }

        /// <summary>表里有没有这一列（PRAGMA table_info 的第 2 列是列名）。</summary>
        private static bool HasColumn(SqliteConnection conn, string table, string column)
        {
            using (var cmd = conn.CreateCommand())
            {
                cmd.CommandText = "PRAGMA table_info(" + table + ")";
                using (var reader = cmd.ExecuteReader())
                {
                    while (reader.Read())
                    {
                        if (string.Equals(Convert.ToString(reader.GetValue(1)), column,
                                StringComparison.OrdinalIgnoreCase))
                            return true;
                    }
                }
            }
            return false;
        }

        /// <summary>
        /// 建库前的表名迁移。返回是否执行过改名（供日志/测试用）。
        /// 放在建表脚本**之前**：否则 `CREATE TABLE IF NOT EXISTS 新名` 会先把新表建出来。
        /// </summary>
        private static void RenameLegacyTables(SqliteConnection conn)
        {
            using (var cmd = conn.CreateCommand())
            {
                foreach (var pair in LegacyTableRenames)
                {
                    string oldName = pair[0], newName = pair[1];
                    cmd.CommandText = "SELECT COUNT(*) FROM sqlite_master WHERE type='table' AND name IN (@old, @new)";
                    cmd.Parameters.Clear();
                    cmd.Parameters.AddWithValue("@old", oldName);
                    cmd.Parameters.AddWithValue("@new", newName);
                    long n = Convert.ToInt64(cmd.ExecuteScalar());

                    if (n == 2)
                        throw new InvalidOperationException(
                            "WeldKit_Wpq.db 表名迁移处于半完成状态（" + oldName + " 与 " + newName + " 同时存在），"
                            + "无法判断哪份是有效数据，请人工核对后再启动。");

                    if (n == 0) continue;   // 全新库：没有旧表也没有新表，等建表脚本创建

                    // n == 1：需要确认存在的那个是旧名，否则说明新表已建好，无需迁移
                    cmd.CommandText = "SELECT COUNT(*) FROM sqlite_master WHERE type='table' AND name=@old";
                    cmd.Parameters.Clear();
                    cmd.Parameters.AddWithValue("@old", oldName);
                    if (Convert.ToInt64(cmd.ExecuteScalar()) == 0) continue;

                    cmd.CommandText = "ALTER TABLE \"" + oldName + "\" RENAME TO \"" + newName + "\"";
                    cmd.Parameters.Clear();
                    cmd.ExecuteNonQuery();

                    // 只在这次真做了改名时清理旧索引；全新库不走这里
                    foreach (string idx in LegacyIndexNames)
                    {
                        cmd.CommandText = "DROP INDEX IF EXISTS \"" + idx + "\"";
                        cmd.ExecuteNonQuery();
                    }
                }
            }
        }

        /// <summary>
        /// 建表 + 基础数据播种（幂等，可重复调用）。
        /// 库连接由调用方提供——焊接评定数据存在独立库 WeldKit_Wpq.db（原并入主库的写法已随主库退役），
        /// 不再自建程序目录下的 welding_qms.db。
        /// </summary>
        public static void Initialize(SqliteConnection conn)
        {
            // 只做四件事：旧表名迁移（一次性）+ 建表（CREATE TABLE IF NOT EXISTS）+ 一次性播种
            // + 幂等补列（唯一的破例，只 ADD COLUMN，见 EnsureAddedColumns 注释）。
            RenameLegacyTables(conn);
            //
            // **除 EnsureAddedColumns 外不写 ALTER 补列/删列补丁、不做「结构不符自动重建」**（2026-11-05 用户定）：
            // 开发阶段结构一变，直接删掉库文件让程序按当前脚本重建即可。
            // 库里有旧结构时会在运行时报 no such column —— 那时就是该删库了，
            // 比一套永远不同步的迁移代码更容易判断。
            using (var cmd = conn.CreateCommand())
            {
                cmd.CommandText = GetCreateTablesScript();
                cmd.ExecuteNonQuery();
            }

            // 唯一一处「加列」补丁，说明见方法注释
            EnsureAddedColumns(conn);

            // 检查是否需要初始化基础数据。WeldKit_Wpq.db 现已迁到共享盘、多人可写，
            // 用 BEGIN IMMEDIATE 把"COUNT + 首次播种"整体串行化（防并发重复播种），
            // 遇 SQLITE_BUSY 自动退避重试。
            // 2026-10-23 修正：播种**必须复用这里的事务**（SeedBaseData 不再自己开事务）——
            // 之前 SeedBaseData 内部又 BeginTransaction 一次，SQLite 不支持嵌套事务，
            // 抛 "SqliteConnection does not support nested transactions."，
            // 异常一路冒到 EnsureReady 的 catch 被吞掉，库会停在"半初始化"状态。
            // 一次性播种：库为空时把「基础数据 + 规则库」在一个事务里写完。
            // 不再有"哪几张表先建、哪几张表后补"的补丁式逻辑——结构与种子是一整套，
            // 改了就直接删库重建（见类注释）。
            SqliteWriteGuard.Execute(conn, tran =>
            {
                if (CountRows(conn, tran, "welding_methods") > 0) return;
                SeedBaseData(conn, tran);
                SeedRules(conn, tran);
                SeedReferenceData(conn, tran);
            });


            // 参考数据显示名同步（2026-11-13：热处理状态按用户口径改名）。
            // 播种只在空库执行，已有库里 short_name 还是旧名，所以按 code 覆盖一次；
            // 不增删行、重复执行无害；code 不在参考数据里的自定义行不动。
            SqliteWriteGuard.Execute(conn, tran =>
            {
                foreach (var p in WpqReferenceData.PwhtStates)
                {
                    using (var cmd = CreateCommand(conn, tran))
                    {
                        cmd.CommandText = @"UPDATE pwht_states SET name=@n, short_name=@s, note=@o
                                            WHERE code=@c
                                              AND (IFNULL(name,'')<>@n OR IFNULL(short_name,'')<>@s OR IFNULL(note,'')<>IFNULL(@o,''))";
                        cmd.Parameters.AddWithValue("@c", p.Code);
                        cmd.Parameters.AddWithValue("@n", p.Name ?? "");
                        cmd.Parameters.AddWithValue("@s", p.ShortName ?? "");
                        cmd.Parameters.AddWithValue("@o", (object)p.Note ?? DBNull.Value);
                        cmd.ExecuteNonQuery();
                    }
                }
            });

            // 记录结构版本（仅作标记，不参与任何分支；测试用它断言脚本与库一致）。
            using (var ver = conn.CreateCommand())
            {
                ver.CommandText = "PRAGMA user_version = " + SchemaVersion;
                ver.ExecuteNonQuery();
            }
        }



        /// <summary>统计行数（用于"库是否为空"的一次性播种判断）。</summary>
        private static long CountRows(SqliteConnection conn, SqliteTransaction tran, string table)
        {
            using (var cmd = CreateCommand(conn, tran))
            {
                cmd.CommandText = "SELECT COUNT(*) FROM " + table;
                return Convert.ToInt64(cmd.ExecuteScalar());
            }
        }

        /// <summary>建一个**已绑定事务**的命令（播种阶段统一在外层 BEGIN IMMEDIATE 事务里执行）。</summary>
        private static SqliteCommand CreateCommand(SqliteConnection conn, SqliteTransaction tran)
        {
            var cmd = conn.CreateCommand();
            if (tran != null)
            {
                cmd.Transaction = tran;
            }
            return cmd;
        }

        private static string GetCreateTablesScript()
        {
            return @"
-- =============================================
-- NB/T 47014-2023 焊接工艺评定管理系统 数据库结构
-- =============================================

-- 1. 母材分类分组表 (对应标准表1)
-- 1. 母材分类分组表（NB/T 47014-2023 表1 的「类别号 + 组别号」这一层）
-- 2026-11-06 从 base_metal_grades 拆出来：类别/组别是**分类**，牌号是**实例**。
-- 拆之前同一组别的 48 个牌号把 'Fe-1' / 'Fe-1-2' 各抄 48 遍，改一处漏 47 处；
-- 判定又只认这两个码（6.1.2 母材覆盖：类别相同/组别相同），抄错直接导致覆盖误判。
-- 组别号在非铁基里只有一组，规范写法是「—」（Al-1 / Cu-2 / Ti-1 等都没有细分）。
CREATE TABLE IF NOT EXISTS base_metal_class_groups (
    id INTEGER PRIMARY KEY AUTOINCREMENT,
    category_code TEXT NOT NULL,            -- 类别号 (Fe-1, Fe-8, Al-1, Ti-1, Cu-1, Ni-1, Zr-3 等)
    group_code TEXT NOT NULL,               -- 组别号 (Fe-1-1, Fe-1-2, Fe-8-1；无细分记 '—')
    remarks TEXT,
    is_active INTEGER DEFAULT 1,
    created_at TEXT DEFAULT (datetime('now','localtime')),
    updated_at TEXT DEFAULT (datetime('now','localtime')),
    UNIQUE (category_code, group_code)      -- 同一「类别+组别」只能有一行，否则牌号会分散到两条同义记录
);

CREATE INDEX IF NOT EXISTS idx_base_metal_class_groups_category ON base_metal_class_groups(category_code);

-- 1b. 母材牌号表（表1 的「牌号 + 标准 + UNS + σb下限」这一层）
-- 类别/组别不再冗余存在这里：一个牌号属于哪个组，看 group_id。
-- 同一牌号出现在两个组是**正常情况**（如 SF310 既在 Fe-8-1 又在 Fe-8-2，取决于交货状态），
-- 所以不加 UNIQUE(grade)，两张行各自指向自己的组。
CREATE TABLE IF NOT EXISTS base_metal_grades (
    id INTEGER PRIMARY KEY AUTOINCREMENT,
    grade TEXT NOT NULL,                    -- 材料牌号/钢号
    group_id INTEGER NOT NULL REFERENCES base_metal_class_groups(id),  -- 所属类别/组别
    standard TEXT,                          -- 材料标准
    uns TEXT,                               -- UNS代号（部分牌号有，如 S30400）
    tensile_strength_min REAL,              -- 抗拉强度下限值 MPa（用于表13 冲击试验合格指标计算）

    remarks TEXT,
    is_active INTEGER DEFAULT 1,
    created_at TEXT DEFAULT (datetime('now','localtime')),
    updated_at TEXT DEFAULT (datetime('now','localtime'))
);

CREATE INDEX IF NOT EXISTS idx_base_metal_grades_group ON base_metal_grades(group_id);
CREATE INDEX IF NOT EXISTS idx_base_metal_grades_grade ON base_metal_grades(grade);

-- 2. 填充金属分类表 (对应标准表2~表4)
-- **纯分类目录**：一行 = 一个分类代号（FeT-1-1 / FeS-1-2 / FeMSG-1-1 …）。
-- 2026-11-06 删掉 grade 列：它从建库起就是空串（InsertFillerMetalSeed 里写死空串），
-- 具体牌号/型号统一由 filler_metal_grades 维护 —— 一列永远为空、却让人以为这里该填牌号，
-- 是典型的假字段（新建 PQR 存不下时还容易把它当线索查半天）。
CREATE TABLE IF NOT EXISTS filler_metal_categories (
    id INTEGER PRIMARY KEY AUTOINCREMENT,
    classification_code TEXT NOT NULL,      -- 分类代号 (FeT-1-1, FeS-1-2, FeMSG-1-1 等)
    filler_type TEXT NOT NULL,              -- 填充金属类型: 焊条/焊丝/焊丝-焊剂组合/填充丝
    standard TEXT,                          -- 适用标准
    tensile_strength_min REAL,              -- 熔敷金属抗拉强度下限值 MPa（6.1.3.1 高强代低强）
    applicable_base_metal_category TEXT,    -- 适用母材类别号
    classification_basis TEXT,              -- 分类依据/说明 (标准表2~表4)
    -- 2026-11-06 删掉 impact_energy_j 与 remarks：两列 85 行**全是空值**。
    -- 冲击吸收能量指标是**牌号级**属性，判定（6.1.3.3）读的是 filler_metal_grade_standards.impact_energy_j
    -- （2026-11-16 起在规格明细表；之前直接挂在 filler_metal_grades 上，一个牌号只能有一个值）；
    -- 备注与 classification_basis 语义重叠，而实际只有后者被播种、被显示。
    is_active INTEGER DEFAULT 1,
    created_at TEXT DEFAULT (datetime('now','localtime')),
    updated_at TEXT DEFAULT (datetime('now','localtime'))
);

CREATE INDEX IF NOT EXISTS idx_filler_metal_categories_classification ON filler_metal_categories(classification_code);
CREATE INDEX IF NOT EXISTS idx_filler_metal_categories_type ON filler_metal_categories(filler_type);

-- 2.1 填充金属牌号表 (商业牌号 → 分类代号)
-- 用户维护时直接填分类代号；解析时按商业牌号或**明细里的标准型号**精确匹配，直接采用 classification_code。
-- 不再使用通配型号模板正则推导。
-- 2026-11-11：列 alias 改名为 grade，C# 类/属性/仓储方法同步改名（FillerMetalGrade / Grade）。
-- 2026-11-16：标准 / 标准型号 / 冲击功 移到明细表（先叫 filler_metal_grade_specs，同日更名 filler_metal_grade_standards），
--   本表只留**牌号级**属性。原因：一个牌号往往对应多套标准与多个冲击试验条件（J507 = GB/T 5117 E5015
--   也是 AWS A5.1 E7015；冲击可能是 -20℃/47J 与 -46℃/27J 两组），一行塞不下。牌号级属性（分类代号/药皮/焊剂）
--   保持一份，避免「同一牌号多行、改一处漏一行」——6.1.3 比的是分类代号字符串全等，改漏那行会静默判成不覆盖。
-- 2026-11-16 二次调整（用户要求）：**grade 允许为空**。厂内不少焊材只有标准型号（GB/T 5117 E5015）而没有
--   商业牌号，强制填牌号会逼人编一个假名字。留空时靠明细里的 standard_model 识别，列表页显示型号兜底。
--   唯一性相应从列上的 UNIQUE 改成**部分唯一索引**（见下）——空值不参与唯一约束，否则第二条空牌号必撞；
--   而且界面上留空存的是空串而不是 NULL，光靠 SQLite「多个 NULL 互不相同」的特性不足以放行。
-- 开发阶段库内是测试数据，**不做迁移**：旧库删掉，让程序按本脚本重建即可（回到「删库重建」默认做法）。
CREATE TABLE IF NOT EXISTS filler_metal_grades (
    id INTEGER PRIMARY KEY AUTOINCREMENT,
    grade TEXT,                             -- 商业牌号(如 J507、ER50-6、H08A+HJ431)。**可空**：没有商业牌号时留空，靠明细里的标准型号识别
    classification_code TEXT,               -- 分类代号(用户直接填写, 如 FeT-1-2)，解析时直接采用
    filler_type TEXT,                       -- 类型(可选, 便于展示)
    coating_type TEXT,                      -- 药皮类型(仅焊条)：碱性/低氢钠型/低氢钾型=碱性；钛型/钛钙型/金红石/氧化铁型/纤维素型=酸性。6.1.3.3 判「碱性→非碱性」
    flux_method TEXT,                       -- 焊剂制造方法(熔炼焊剂/烧结焊剂；仅埋弧焊焊丝-焊剂组合)。6.1.3.4
    remarks TEXT
);

-- 商业牌号唯一，但**空值不参与**：部分索引只覆盖 trim 后非空的值，
-- 所以「多条没有商业牌号的焊材」是合法的，而重复录入同一个 J507 仍会被拒（界面已有 UNIQUE 冲突提示）。
CREATE UNIQUE INDEX IF NOT EXISTS ux_filler_metal_grades_grade
    ON filler_metal_grades(grade) WHERE grade IS NOT NULL AND TRIM(grade) <> '';

-- 2.2 填充金属牌号标准型号表 (一个牌号 N 条：标准 / 标准型号)
-- 叫 standards 而不是 specs：「规格」在本项目里已是**焊材尺寸**的专名
--   （pqr/pwps.filler_metal_spec = φ4.0、界面「焊材规格(mm)」），叫 specs 会被读成「这个牌号有哪些直径」。
-- **只管「这串字是谁」**：录入 PQR/pWPS 敲 E5015 或 J507 都解析到本牌号、拿同一个分类代号。
CREATE TABLE IF NOT EXISTS filler_metal_grade_standards (
    id INTEGER PRIMARY KEY AUTOINCREMENT,
    grade_id INTEGER NOT NULL,              -- 所属牌号 filler_metal_grades.id
    standard TEXT,                          -- 适用标准(如 GB/T 5117、AWS A5.1)
    standard_model TEXT,                    -- 标准型号(如 E5015、E7015)；解析牌号时与商业牌号一起作匹配键
    sort_order INTEGER DEFAULT 0,           -- 录入顺序
    FOREIGN KEY(grade_id) REFERENCES filler_metal_grades(id) ON DELETE CASCADE
);

CREATE INDEX IF NOT EXISTS idx_filler_metal_grade_standards_grade ON filler_metal_grade_standards(grade_id);
CREATE INDEX IF NOT EXISTS idx_filler_metal_grade_standards_model ON filler_metal_grade_standards(standard_model);

-- 2.3 填充金属牌号冲击条件表 (一个牌号 M 组：试验温度 / 冲击吸收能量)
-- **与 standards 平级，不挂在某个标准型号下**（2026-11-16 用户明确）：
--   冲击是**熔敷金属本身的属性** —— J507 的熔敷金属既能过 -20℃/47J 也能过 -46℃/27J，
--   跟按 GB/T 5117 叫 E5015 还是按 AWS A5.1 叫 E7015 没有对应关系。
--   早先把「标准/型号」与「温度/冲击功」塞同一行，隐含「一个型号对一组条件」的错误前提 ——
--   一个型号有三组冲击条件就得重复录三遍型号，改一次漏两次。
-- 6.1.3.3 的比较值取该牌号全部条件里的**最低冲击功**（FillerMetalGrade.LowestImpactEnergyJ）。
CREATE TABLE IF NOT EXISTS filler_metal_grade_impacts (
    id INTEGER PRIMARY KEY AUTOINCREMENT,
    grade_id INTEGER NOT NULL,              -- 所属牌号 filler_metal_grades.id（与 standards 同一层）
    test_temperature REAL,                  -- 冲击试验温度 ℃(如 -20、-46；0 是有效值，不能当未填)
    impact_energy_j REAL,                   -- 冲击吸收能量 KV2/J(如 27、47)
    sort_order INTEGER DEFAULT 0,           -- 录入顺序
    FOREIGN KEY(grade_id) REFERENCES filler_metal_grades(id) ON DELETE CASCADE
);

CREATE INDEX IF NOT EXISTS idx_filler_metal_grade_impacts_grade ON filler_metal_grade_impacts(grade_id);


-- 3. 焊接方法表 (对应标准5.1.1)
CREATE TABLE IF NOT EXISTS welding_methods (
    id INTEGER PRIMARY KEY AUTOINCREMENT,
    name TEXT NOT NULL,                     -- 焊接方法中文名称
    abbreviation TEXT NOT NULL UNIQUE,      -- 英文缩写代号
    description TEXT,                       -- 分类说明
    applicable_to_butt_weld INTEGER DEFAULT 1,
    applicable_to_fillet_weld INTEGER DEFAULT 1,
    applicable_to_surfacing INTEGER DEFAULT 1,
    applicable_to_stud_weld INTEGER DEFAULT 0,
    is_active INTEGER DEFAULT 1,
    created_at TEXT DEFAULT (datetime('now','localtime'))
);

-- 4. 预焊接工艺规程(pWPS)表 (对应标准表G.1)
CREATE TABLE IF NOT EXISTS pwps (
    id INTEGER PRIMARY KEY AUTOINCREMENT,
    pwps_no TEXT NOT NULL UNIQUE,           -- pWPS编号
    create_date TEXT NOT NULL,              -- 编制日期
    created_by TEXT,                        -- 编制人
    reviewed_by TEXT,                       -- 审核人
    review_date TEXT,                       -- 审核日期（2026-11-09 补：报告签字栏不再印 ____）
    approved_by TEXT,                       -- 批准人
    approval_date TEXT,                     -- 批准日期

    -- 焊接方法
    -- 三个「引用资料库」的 id 一律**可空**（2026-11-06）：表单里牌号是自由文本，
    -- 用户录库里没有的新钢号/新焊材是正常需求。更关键的是填充金属 —— 主表 filler_metal_categories
    -- 播种时 grade 留空（纯分类目录），具体牌号在 filler_metal_grades 维护，而别名表
    -- **没有指向 filler_metal_categories 的列**，所以别名命中时代码只能给 Id=0；0 号记录不存在，
    -- 旧实现在这里挂外键就会当场拒（`FOREIGN KEY constraint failed`，新建 PQR 存不下）。
    -- 现在匹配不上/别名命中都存 NULL：牌号/类别号/组别号本来就已冗余存在本表，判定只读这些列。
    welding_method_id INTEGER,
    welding_method_name TEXT,
    mechanization_level TEXT,               -- 手工/机动/自动

    -- 焊接接头
    joint_type TEXT NOT NULL,               -- 对接/角接/堆焊（**不含**「换热管-管板」：那是评定对象，不是接头形式）
    is_tube_sheet INTEGER DEFAULT 0,        -- 1=这条规程用于附录E 换热管-管板（接头形式仍记「角接」）
    is_stud_weld INTEGER DEFAULT 0,         -- 1=这条规程用于附录F 螺柱电弧焊（详见 pwps_stud_weld）
    groove_type TEXT,                       -- 坡口形式
    groove_angle REAL,                      -- 坡口角度
    root_gap REAL,                          -- 根部间隙
    root_face REAL,                         -- 钝边
    has_backing INTEGER DEFAULT 0,          -- 是否有衬垫
    backing_material TEXT,                  -- 衬垫材料
    joint_sketch_path TEXT,                 -- 接头简图

    -- 接头变体 / 带堆焊隔离层的对接焊缝（附录C，归入第6章对接评定）
    -- 2026-11-13 用户要求：删「隔离层焊接方法 / 隔离层填充金属 / 隔离层热输入 / 后续焊缝热输入」，
    -- 与 PQR 同步；隔离层只留厚度 δc 与焊后热处理。
    joint_variant TEXT DEFAULT '普通',      -- 普通/带堆焊隔离层
    buttering_thickness REAL,               -- 隔离层厚度 δc
    buttering_pwht_required INTEGER DEFAULT 0,
    buttering_pwht_temperature TEXT,      -- 原文，可存 620±20（2026-11-13 由 REAL 改）
    buttering_pwht_hold_time REAL,
    subsequent_weld_position TEXT,

    -- 母材1（板填厚度、管填外径×壁厚，用不到的留 NULL）
    base_metal1_id INTEGER,
    base_metal1_grade TEXT,
    base_metal1_category TEXT,
    base_metal1_group TEXT,
    base_metal1_standard TEXT,
    base_metal1_thickness REAL,
    base_metal1_outer_diameter REAL,        -- 母材1 为管/换热管时的外径
    base_metal1_wall_thickness REAL,        -- 母材1 为管/换热管时的壁厚
    base_metal1_other TEXT,                 -- 母材1「其他」

    -- 母材2（与母材1 字段完全对称）
    base_metal2_id INTEGER,
    base_metal2_grade TEXT,
    base_metal2_category TEXT,
    base_metal2_group TEXT,
    base_metal2_standard TEXT,
    base_metal2_thickness REAL,
    base_metal2_outer_diameter REAL,        -- 母材2 为管/换热管时的外径（原 pipe_outer_diameter）
    base_metal2_wall_thickness REAL,        -- 母材2 为管/换热管时的壁厚（原 pipe_wall_thickness）
    base_metal2_other TEXT,                 -- 母材2「其他」

    -- 填充金属
    filler_metal_id INTEGER,
    filler_metal_grade TEXT,
    filler_metal_classification TEXT,
    filler_metal_standard TEXT,               -- 一个牌号的全部标准，按录入顺序「、」拼接（2026-11-17）
    filler_metal_standard_model TEXT,         -- 标准型号（E5015/E7015…），与上面同序同分隔
    filler_metal_type TEXT,
    filler_metal_spec TEXT,                     -- 焊材规格按原文存：φ4.0（焊条/焊丝）/ 50×0.4（焊带）
    flux_grade TEXT,
    filler_metal_other TEXT,                -- 填充金属「其他」

    -- 预热及后热
    min_preheat_temp REAL,                  -- 最小预热温度
    max_interpass_temp REAL,                -- 最大道间温度
    postheat_temp REAL,                     -- 后热温度
    postheat_hold_time REAL,                -- 后热保温时间

    -- 焊后热处理
    pwht_category INTEGER DEFAULT 0,        -- PWHT类别 (0=无,1~5对应标准分类)
    pwht_temperature TEXT,                 -- 原文，可存 620±20（2026-11-13 由 REAL 改）
    pwht_hold_time REAL,

    -- 焊接位置
    butt_weld_position TEXT,                -- 对接焊缝位置
    fillet_weld_position TEXT,              -- 角焊缝位置
    welding_direction TEXT,                 -- 焊接方向

    -- 保护气体
    shielding_gas_type TEXT,
    shielding_gas_mix_ratio TEXT,
    shielding_gas_flow TEXT,             -- 2026-11-27 由 REAL 改 TEXT：现场记「11-15」这种范围
    tailing_gas_type TEXT,
    tailing_gas_flow TEXT,               -- 同上
    tailing_gas_mix_ratio TEXT,          -- 尾部保护气体配比
    backing_gas_type TEXT,
    backing_gas_flow TEXT,               -- 同上
    backing_gas_mix_ratio TEXT,           -- 背面保护气体配比



    -- 技术措施（顺序与表G.1 技术措施栏一致）
    is_weaving INTEGER DEFAULT 0,
    weaving_params TEXT,
    cleaning_method TEXT,
    back_gouging_method TEXT,
    is_single_pass_per_side INTEGER,       -- 1=每面单道焊 0=多道焊 NULL=未记录（三态，勿加 DEFAULT）
    -- 2026-11-12：is_single_wire INTEGER DEFAULT 1 → single_wire_mode TEXT。
    -- 焊条电弧焊既不是单丝也不是多丝，布尔列必须二选一 → 焊条焊被记成「单丝焊」，表5 T-09 误判。
    -- 现在留空 = 该条不涉及，判定转「待确认」。
    single_wire_mode TEXT,
    contact_tip_to_work_distance REAL,
    is_peening INTEGER DEFAULT 0,
    tube_to_tubesheet_connection TEXT,     -- 换热管与管板的连接方式（焊接/胀接/胀焊并用）
    tube_to_tubesheet_cleaning TEXT,       -- 换热管与管板接头的清理方法
    has_metal_insert INTEGER DEFAULT 0,    -- 预置金属衬套 1有/0无
    metal_insert_shape_size TEXT,          -- 预置金属衬套的形状与尺寸
    other_measures TEXT,

    -- 评定条件：决定表6/表7 算出什么厚度范围。
    -- 2026-11-05 从 PQR 侧同步过来 —— 原先只在 PQR 有，导致 pWPS 的「适用于焊件厚度范围」
    -- 只能凭记忆手填。pWPS 侧的含义是「目标焊件的要求」（打算焊的件有没有>13mm 焊道、
    -- 要不要做冲击），PQR 侧是「试件的事实」，两者各存一份不算重复：评定时要拿产品的
    -- 要求去对评定的覆盖，这正是 pWPS 存在的意义。
    bend_test_type TEXT DEFAULT '横向弯曲',   -- 弯曲试验类型: 横向弯曲/纵向弯曲（决定走表6 还是表7）
    has_impact_test INTEGER DEFAULT 0,        -- 是否规定进行冲击试验（6.1.5.2 母材厚度下限修正）
    has_pass_over_13mm INTEGER DEFAULT 0,     -- 是否有焊道厚度>13mm（表9 序号1：母材厚度上限收紧为 1.1T）
    table8_case INTEGER DEFAULT 0,            -- 表8 情形（6.1.5.3: 0不适用/1打底单评/2部分焊透/3返修补焊/4不等厚对接）

    -- 隔离层评定最小厚度(C.7)
    qualified_buttering_thickness_min REAL,  -- 隔离层评定最小厚度(C.7)

    -- 适用厚度范围（结论，2026-11-06 加回，口径与 11-05 那版不同）：
    -- 11-05 删的是「子表汇总镜像」——那时 dgv 里的逐方法范围是唯一事实，结论区只是抄一遍。
    -- 现在结论区有了**手填入口**（用户明确要求：适用范围要能按实际意图写，而不只是表6/表7 算出来的），
    -- 于是它不再是镜像，而是一份独立结论，必须落库：
    -- · 自动值 = 各方法行范围的并集（下限取最小、上限取最大）；
    -- · 手改过 → qualified_range_manual=1，保存/评定都不再覆盖（与 PQR 同一约定）；
    -- · 2026-11-08 起结论区只写母材范围；2026-11-09 起焊缝金属范围列全部删除
    --   （界面/报告都不再输出，逐方法明细在 pwps_method_range 里各算各的）。
    qualified_base_metal_thickness_min REAL,
    qualified_base_metal_thickness_max REAL,
    -- 角焊缝那一组（6.1.5.5：对接试件评定合格的工艺用于焊件角焊缝，焊件厚度不限）
    qualified_fillet_base_metal_thickness_min REAL,
    qualified_fillet_base_metal_thickness_max REAL,
    -- 1 = 结论区被手工改过：自动重算不再覆盖它（0/NULL = 按表6/表7 自动值）
    qualified_range_manual INTEGER DEFAULT 0,

    -- 耐蚀堆焊（第7章）
    -- 2026-11-13 用户要求：与 PQR 同步，只保留「堆焊层评定最小厚度」，其余堆焊录入项连同列删除。
    -- 堆焊层厚度改在 pwps_method_range 里按方法填。

    -- 附录D 不锈钢-钢复合板（覆层/基层厚度分别计算，D.2.2）
    is_clad_plate INTEGER DEFAULT 0,                    -- 是否复合板(D.2.1)
    clad_strength_participates INTEGER DEFAULT 0,       -- 覆层是否参与强度计算：1 参与(D.2) / 0 不参与(D.3，默认)
    -- 2026-11-13 删 clad_layer_grade / _category / _thickness 三列：
    -- 复合板勾上后**母材2 就是覆层板**（base_metal2_* 的牌号/类别/组别/厚度即覆层），
    -- 两处各存一份必然出现「填了一处、判定读另一处」的空洞。覆层厚度 T1 = base_metal2_thickness。
    -- 覆层厚度适用范围两列已于 2026-11-05 删除：pWPS 的厚度范围一律由
    -- pwps_method_range 逐行算出（层别=覆层的那一行就是覆层范围），主表不再存一份镜像。
    -- 逐方法焊缝金属厚度仍落在那一行（weld_metal_thickness + clad_layer_side='覆层'）；
    -- 试件覆层焊缝金属厚度本身不再单独录，就是母材2 厚度 T1。
    weld_order TEXT,                                    -- 焊接顺序：先焊基层/先焊覆层(D.2.3)；非复合板 NULL
    -- 2026-11-09：与 PQR 对称补齐的附带适用范围（覆层 / 堆焊），由统一算法写入。
    -- 母材1 厚度即基层厚度；覆层厚度 T1 就是 base_metal2_thickness。
    -- 覆层焊缝金属厚度不再单独存（2026-11-17 用户定）：覆层那条焊缝的金属厚度就是覆层厚度 T1，
    -- 与母材2 厚度共用同一处录入（base_metal2_thickness）。派生范围仍按表6/表7 单独算。
    surfacing_min_thickness REAL,            -- 评定最小厚度 b（7.3.2 / D.2.3 a）
    qualified_clad_thickness_min REAL,       -- 覆层母材厚度适用范围
    qualified_clad_thickness_max REAL,
    qualified_clad_weld_metal_thickness_min REAL,
    qualified_clad_weld_metal_thickness_max REAL,
    qualified_surfacing_thickness_min REAL,  -- 评定最小堆焊层厚度



    -- 状态
    status TEXT DEFAULT '草稿',
    remarks TEXT,
    inspection_requirements TEXT,           -- 检验要求及执行标准（表尾大段文字）

    created_at TEXT DEFAULT (datetime('now','localtime')),
    updated_at TEXT DEFAULT (datetime('now','localtime')),

    FOREIGN KEY (welding_method_id) REFERENCES welding_methods(id),
    FOREIGN KEY (base_metal1_id) REFERENCES base_metal_grades(id),
    FOREIGN KEY (base_metal2_id) REFERENCES base_metal_grades(id),
    FOREIGN KEY (filler_metal_id) REFERENCES filler_metal_categories(id)
);

CREATE INDEX IF NOT EXISTS idx_pwps_no ON pwps(pwps_no);
CREATE INDEX IF NOT EXISTS idx_pwps_status ON pwps(status);

-- 4.1 pWPS 焊接工艺参数子表（表G.1 按焊层/焊道的工艺参数表，支持一个pWPS用多种焊接方法、一个方法用多种焊材）
CREATE TABLE IF NOT EXISTS pwps_process (
    id INTEGER PRIMARY KEY AUTOINCREMENT,
    pwps_id INTEGER NOT NULL,
    seq INTEGER NOT NULL DEFAULT 0,            -- 顺序
    weld_layer TEXT,                           -- 焊层
    weld_pass TEXT,                            -- 焊道
    welding_method_id INTEGER,
    welding_method_name TEXT,
    mechanization_level TEXT,
    filler_metal_id INTEGER,
    filler_metal_grade TEXT,
    filler_metal_classification TEXT,
    filler_metal_standard TEXT,               -- 一个牌号的全部标准，按录入顺序「、」拼接（2026-11-17）
    filler_metal_standard_model TEXT,         -- 标准型号（E5015/E7015…），与上面同序同分隔
    filler_metal_type TEXT,
    filler_metal_spec TEXT,                     -- 焊材规格按原文存：φ4.0（焊条/焊丝）/ 50×0.4（焊带）
    flux_grade TEXT,
    current_type TEXT,                         -- 电源种类及极性
    welding_current_min REAL,
    welding_current_max REAL,
    welding_current_base_min REAL,              -- 电流基值下限 (A)，脉冲焊才填；非脉冲留空（2026-11-13）
    welding_current_base_max REAL,              -- 电流基值上限 (A)
    arc_voltage_min REAL,
    arc_voltage_max REAL,
    welding_speed_min REAL,
    welding_speed_max REAL,
    heat_input REAL,                           -- 最大热输入 kJ/cm
    tungsten_type TEXT,
    tungsten_diameter REAL,
    nozzle_diameter REAL,
    metal_transfer_mode TEXT,
    contact_tip_to_work_distance REAL,
    FOREIGN KEY (pwps_id) REFERENCES pwps(id)
);

-- 4.2 pWPS 每种焊接方法的适用厚度范围（表G.1：多种焊接方法应分别列出其母材/焊缝金属厚度范围）
CREATE TABLE IF NOT EXISTS pwps_method_range (
    id INTEGER PRIMARY KEY AUTOINCREMENT,
    pwps_id INTEGER NOT NULL,
    seq INTEGER NOT NULL DEFAULT 0,
    welding_method_id INTEGER,
    welding_method_name TEXT,
    -- 填充金属类别号（2026-11-05 新增）：同一种焊接方法用了两种类别填充金属时
    -- （典型：不锈钢-钢复合板，基层 Fe-1、覆层 FeT-8，都是 SMAW），必须分行记 ——
    -- 表5「改变填充金属类别」是重要因素，覆盖范围按类别分别成立，合成一行就说不清。
    filler_metal_classification TEXT,
    -- 层别（2026-11-05 新增）：基层 / 覆层 / NULL（不分层）。
    -- 复合板两条焊缝的母材厚度不同（基层 T2、覆层 T1），范围必须各按自己的厚度算；
    -- 这一列只负责「用主表哪一个厚度」，厚度本身仍只存一处（母材1厚度、覆层厚度 T1）。
    clad_layer_side TEXT,
    -- 该方法的焊缝金属厚度 (mm)：表6/表7 的输入。多方法时每种方法分到的厚度不同
    -- （打底 3mm + 填充 20mm），所以这个数必须按方法存，不能用主表那个总数。
    weld_metal_thickness REAL,
    -- 由上面两项 + 主表母材厚度算出的适用厚度范围
    base_metal_thickness_min REAL,
    base_metal_thickness_max REAL,
    weld_metal_thickness_min REAL,
    weld_metal_thickness_max REAL,
    -- 2026-11-12：范围允许手改。1 = 人改过，保存/重算都不覆盖这一行；
    -- 0 = 仍按表6/表7 自动算。与 pwps.qualified_range_manual 同一条约定。
    range_manual INTEGER NOT NULL DEFAULT 0,
    remarks TEXT,
    FOREIGN KEY (pwps_id) REFERENCES pwps(id)
);

CREATE INDEX IF NOT EXISTS idx_pwps_method_range ON pwps_method_range(pwps_id);
CREATE INDEX IF NOT EXISTS idx_pwpsproc_pwps ON pwps_process(pwps_id);

-- 4.3 附录E 换热管-管板 pWPS 专属参数（1:1 子表）
-- 为什么单独一张表：主表 pwps 是表G.1 的通用栏，附录E 的管板/换热管/管孔/孔桥/焊脚高度 l
-- 属于另一套接头形态（角接 + 单V 坡口），塞进主表会与第6章的 base_metal2_outer_diameter 等混淆，
-- 也会让主表那条上百列的 INSERT 更难维护。未填的列 = 未记录 → 判定时转「待确认」，不要默认 0。
CREATE TABLE IF NOT EXISTS pwps_tube_sheet (
    id INTEGER PRIMARY KEY AUTOINCREMENT,
    -- 2026-11-12 加 id 代理主键；1:1 关系改由 UNIQUE 保证（原先是 pwps_id 直接做 PRIMARY KEY）
    pwps_id INTEGER NOT NULL UNIQUE,
    -- 只放表G.1 **没有**的栏目。母材、管径壁厚、坡口角度、预热道间、清理、位置、方向、道数
    -- 一律复用 pwps 主表；电流种类与电流值走 pwps_process —— 同一事实不在两处存。
    -- 未填 = NULL = 未记录（判定转「待确认」），不要默认 0。
    coupon_type TEXT DEFAULT '模拟组件',        -- 试件类别 (E.2)，2026-11-27 加；与 pqr_tube_sheet 同口径
    groove_depth REAL,                          -- 坡口深度 (mm)，E.5.1.1 d)
    bridge_width REAL,                          -- 孔桥宽度 B (mm)，E.5.3
    weld_height_l REAL,                         -- 设计要求的焊脚高度 l (mm)，E.5.1.1 c)
    -- 评定范围（E.5.1.2：由换热管公称壁厚算，上限 NULL = 不限）；
    -- 与 pqr_tube_sheet 同列名同口径：pWPS 侧是「设计拟采用的范围」，PQR 侧是「评定得出的范围」。
    qualified_tube_wall_thickness_min REAL,
    qualified_tube_wall_thickness_max REAL,
    -- 孔桥宽度：pWPS 侧与 PQR 侧是同一条 E.5.1.3 不等式的两端，方向刻意相反 ——
    -- PQR 的试件 B 已知，结论是产品 Bn >= B/1.1（下限，见 pqr_tube_sheet）；
    -- pWPS 的设计 Bn 已知，结论是试件 B 必须 <= 1.1Bn（上限，就是这一列）。
    -- 填了它，焊工才知道试件孔桥要做到多窄。
    qualified_bridge_width_max REAL,
    -- 2026-11-05 删：tube_projection / tube_recess / tube_hole_diameter /
    -- tube_hole_pitch / tube_hole_pattern。这五项是**管子与管板的零件几何**，
    -- 不是表G.1 的工艺栏目，E.5.1.1 的 16 条重新评定因素也不含它们 ——
    -- 留在 pWPS 上只会让编制规程的人被迫先量零件尺寸。试件的实测值仍记在
    -- pqr_tube_sheet（那是评定记录该有的内容）。
    FOREIGN KEY (pwps_id) REFERENCES pwps(id) ON DELETE CASCADE
);

-- 4.4 附录F 螺柱电弧焊 pWPS 专属参数（1:1 子表，2026-11-27）
-- 与 4.3 pwps_tube_sheet 同构：规程主体仍在 pwps 主表，靠 pwps.is_stud_weld 标识。
-- 底板 = 母材1、螺柱材料 = 母材2（直径记 base_metal2_outer_diameter）、
-- 焊接电流/电弧电压 = pwps_process 第一行、预热/清理/保护气种类 = 主表。
-- 本表只放表G.1 没有的：螺柱规格端部、焊接时间/提升高度、焊枪瓷环、保护气流量、拟做试件信息。
-- **不含 F.4 检验结论与 F.5 适用类别** —— 那是评定做出来之后才有的结果，留在 pqr_stud_weld。
-- 与 pqr_stud_weld 的列名刻意保持一致（前者记「拟用」，后者记「实际/结果」）。
CREATE TABLE IF NOT EXISTS pwps_stud_weld (
    id INTEGER PRIMARY KEY AUTOINCREMENT,
    pwps_id INTEGER NOT NULL UNIQUE,

    -- 螺柱 (F.2.2)
    stud_length REAL,                           -- 螺柱长度 (mm)
    stud_end_shape TEXT,                        -- 端部形式
    has_thread INTEGER DEFAULT 0,               -- 是否带螺纹
    thread_spec TEXT,                           -- 螺纹规格

    -- 焊接参数（电流/电压在 pwps_process 第一行）
    welding_time REAL,                          -- 焊接时间 (s)
    lift_height REAL,                           -- 提升高度 (mm)
    welding_gun_model TEXT,
    ferrule_model TEXT,
    shielding_gas TEXT,
    shielding_gas_flow TEXT,                    -- 文本：可存「11-15」范围（2026-11-27 全库口径）

    -- 拟做试件 (F.3)
    total_stud_count INTEGER,                   -- 标准要求 10 或 15，NULL = 未记录
    is_for_insulation INTEGER DEFAULT 0,

    FOREIGN KEY (pwps_id) REFERENCES pwps(id) ON DELETE CASCADE
);

-- 5. 焊接工艺评定报告(PQR)表 (对应标准表G.2)
CREATE TABLE IF NOT EXISTS pqr (
    id INTEGER PRIMARY KEY AUTOINCREMENT,
    pqr_no TEXT NOT NULL UNIQUE,            -- PQR编号
    pwps_id INTEGER,                        -- 关联pWPS
    pwps_no TEXT,
    welding_date TEXT NOT NULL,             -- 焊接日期
    welder_name TEXT,                       -- 焊工姓名
    welder_id_no TEXT,                      -- 焊工编号

    -- 引用资料库的四个 id 可空（2026-11-06，理由见 pwps 同名位置）：
    -- 母材牌号、填充金属牌号在表单里是自由文本，匹配不上资料库时写 NULL 而不是 0 ——
    -- 0 号记录不存在，会被外键当场拒掉（新建 PQR 存不下就是这么来的）。
    welding_method_id INTEGER,
    welding_method_name TEXT,
    mechanization_level TEXT,
    joint_type TEXT NOT NULL,               -- 对接/角接/堆焊（附录E 仍记「角接」，另用 is_tube_sheet 标识）
    is_tube_sheet INTEGER DEFAULT 0,        -- 1=附录E 换热管-管板评定（详见 pqr_tube_sheet）
    is_stud_weld INTEGER DEFAULT 0,         -- 1=附录F 螺柱电弧焊评定（详见 pqr_stud_weld，2026-11-27）

    -- 母材1 / 母材2（与 pwps 侧完全对称：表G.2 母材栏是 牌号/标准/厚度/管外径/管壁厚/其他）
    -- thickness 是**评定厚度**（表6/表7 的输入，NOT NULL）；管件时与 wall_thickness 同值，
    -- 由界面在壁厚框填写时一并写入 thickness —— 判定只认 thickness，wall_thickness 只作记录，
    -- 避免「库里两个厚度、判定只读一个」这种对不上的情况。
    base_metal1_id INTEGER,
    base_metal1_grade TEXT,
    base_metal1_category TEXT,
    base_metal1_group TEXT,
    base_metal1_standard TEXT,
    base_metal1_thickness REAL NOT NULL,
    base_metal1_outer_diameter REAL,        -- 母材1 为管/换热管时的外径（板件留 NULL）
    base_metal1_wall_thickness REAL,        -- 母材1 为管/换热管时的壁厚（与 pwps 侧同列名）
    base_metal1_other TEXT,                 -- 母材1「其他」

    base_metal2_id INTEGER,
    base_metal2_grade TEXT,
    base_metal2_category TEXT,
    base_metal2_group TEXT,
    base_metal2_standard TEXT,
    base_metal2_thickness REAL,
    base_metal2_outer_diameter REAL,        -- 母材2 为管/换热管时的外径（原 pipe_outer_diameter）
    base_metal2_wall_thickness REAL,        -- 母材2 为管/换热管时的壁厚
    base_metal2_other TEXT,                 -- 母材2「其他」

    -- 填充金属
    filler_metal_id INTEGER,
    filler_metal_grade TEXT,
    filler_metal_classification TEXT,
    filler_metal_standard TEXT,               -- 一个牌号的全部标准，按录入顺序「、」拼接（2026-11-17）
    filler_metal_standard_model TEXT,         -- 标准型号（E5015/E7015…），与上面同序同分隔
    filler_metal_type TEXT,
    filler_metal_spec TEXT,                     -- 焊材规格按原文存：φ4.0（焊条/焊丝）/ 50×0.4（焊带）
    flux_grade TEXT,
    filler_metal_other TEXT,                -- 填充金属「其他」（表G.2 填充金属栏末项）
    weld_metal_thickness REAL NOT NULL,     -- 焊缝金属厚度

    -- 预热及后热(实测值)
    actual_preheat_temp REAL,
    actual_max_interpass_temp REAL,
    actual_postheat_temp REAL,
    actual_postheat_hold_time REAL,

    -- 焊后热处理(实测值)
    pwht_category INTEGER DEFAULT 0,
    actual_pwht_temperature TEXT,          -- 原文，可存 620±20（2026-11-13 由 REAL 改）
    actual_pwht_hold_time REAL,

    -- 焊接位置
    butt_weld_position TEXT,
    fillet_weld_position TEXT,
    welding_direction TEXT,

    -- 保护气体
    shielding_gas_type TEXT,
    shielding_gas_mix_ratio TEXT,
    shielding_gas_flow TEXT,             -- 2026-11-27 由 REAL 改 TEXT：现场记「11-15」这种范围
    tailing_gas_type TEXT,
    tailing_gas_flow TEXT,               -- 同上
    tailing_gas_mix_ratio TEXT,          -- 尾部保护气体配比
    backing_gas_type TEXT,
    backing_gas_flow TEXT,               -- 同上
    backing_gas_mix_ratio TEXT,           -- 背面保护气体配比



    -- 技术措施
    is_weaving INTEGER DEFAULT 0,
    weaving_params TEXT,
    cleaning_method TEXT,
    back_gouging_method TEXT,
    is_single_pass_per_side INTEGER,       -- 1=每面单道焊 0=多道焊 NULL=未记录（三态，勿加 DEFAULT）
    -- 2026-11-12：is_single_wire INTEGER DEFAULT 1 → single_wire_mode TEXT。
    -- 焊条电弧焊既不是单丝也不是多丝，布尔列必须二选一 → 焊条焊被记成「单丝焊」，表5 T-09 误判。
    -- 现在留空 = 该条不涉及，判定转「待确认」。
    single_wire_mode TEXT,
    contact_tip_to_work_distance REAL,
    is_peening INTEGER DEFAULT 0,
    other_measures TEXT,
    tube_to_tubesheet_connection TEXT,       -- 换热管与管板连接方式（焊接/胀接/胀焊并用，表G.2 技术措施）
    tube_to_tubesheet_cleaning TEXT,         -- 换热管与管板接头的清理方法（表G.2 技术措施）
    has_metal_insert INTEGER DEFAULT 0,      -- 预置金属衬套：1 有 / 0 无
    metal_insert_shape_size TEXT,            -- 预置金属衬套的形状与尺寸
    bend_test_type TEXT DEFAULT '横向弯曲',  -- 弯曲试验类型: 横向弯曲/纵向弯曲 (表6/表7 厚度覆盖范围)；界面在「试验结果→弯曲试验」一行左格录
    has_impact_test INTEGER DEFAULT 0,       -- 是否规定进行冲击试验 (6.1.5.2 母材厚度下限修正)；由 impact_test_result 有无推导，界面不再单独勾选
    has_pass_over_13mm INTEGER DEFAULT 0,    -- 试件是否存在>13mm的焊道 (表9 序号1：母材厚度上限 1.1T)
    table8_case INTEGER DEFAULT 0,           -- 表8 情形 (6.1.5.3: 0不适用/1打底单评/2部分焊透/3返修补焊/4不等厚对接)

    -- 评定结果（签字栏：编制/审核/批准三环节 + 第三方检验，都在 PQR 弹窗「基本信息」页录入）
    -- 2026-11-09 上午曾把 third_party_inspector 当死列删掉，同日下午按用户要求恢复并补上日期：
    -- 标准表G.2 签字栏本来就有第三方检验这一格，缺的是录入入口和日期，不是这一栏本身。
    result TEXT DEFAULT '待定',             -- 合格/不合格/待定
    remarks TEXT,
    prepared_by TEXT,
    prepared_date TEXT,
    review_date TEXT,
    reviewed_by TEXT,
    approval_date TEXT,
    approved_by TEXT,
    third_party_inspector TEXT,             -- 第三方检验（监检）单位/人员
    third_party_inspection_date TEXT,       -- 第三方检验日期

    -- 评定厚度范围
    -- 【对接焊缝】表6/表7 算出的母材厚度范围（0 或 NULL 表示「不限」）。
    -- 焊缝金属范围列 2026-11-09 删除：结论区与报告只写母材，逐方法明细在 pqr_method_range。
    qualified_base_metal_thickness_min REAL,
    qualified_base_metal_thickness_max REAL,
    -- 【角焊缝】6.1.5.5：「对接焊缝试件评定合格的焊接工艺用于焊件角焊缝时，焊件厚度
    -- （母材厚度和焊缝金属厚度）的有效范围不限」。所以一份对接 PQR 的适用范围天然有两组：
    -- 对接按表6/表7，角接恒为「不限」。以前只存对接那一组，报告上就缺了角焊缝这一行。
    qualified_fillet_base_metal_thickness_min REAL,
    qualified_fillet_base_metal_thickness_max REAL,
    -- 「这八个数是手工填的」（2026-11-06）：1 = 手填优先，台账点「评定合格」时**不再重算覆盖**；
    -- 0 = 空着由系统按表6/表7 算。这条标记是为了让「手改」这件事活得比一次保存长 ——
    -- 否则下次点合格又会被标准值悄悄冲掉，用户改多少次都白改。
    qualified_range_manual INTEGER DEFAULT 0,

    -- 力学性能与金相试验：**只记试验报告编号**（2026-11-12 简化）。
    -- 公司入库的评定都是合格评定，结论不必存；逐件试样的数值/日期也不入库，
    -- 详情留在纸质/PDF 报告里，靠编号回查。2026-11-13 删掉
    -- surfacing_chemical_analysis_report_no（连同界面上的化学成分报告编号录入项）。
    tensile_test_report_no TEXT,              -- 拉伸试验报告编号
    bend_test_report_no TEXT,                 -- 弯曲试验报告编号（类型见 bend_test_type）
    impact_test_report_no TEXT,               -- 冲击试验报告编号；有编号即视为规定进行（6.1.5.2）
    macro_test_report_no TEXT,                -- 金相试验（宏观）报告编号
    micro_test_report_no TEXT,                -- 金相检验（微观/其他）报告编号

    -- NDT检测结果
    vt_result TEXT,
    pt_result TEXT,
    mt_result TEXT,
    ut_result TEXT,
    rt_result TEXT,

    joint_sketch_path TEXT,                   -- 接头简图(存储图片相对路径)

    -- 耐蚀堆焊（第7章）
    -- 2026-11-13 用户要求：只保留「堆焊层评定最小厚度」与结论值。其余堆焊录入项
    -- （试件形式 / 层数 / 宽度 / 试件堆焊层厚度 / 附加填充金属 / 侧弯与缺陷值 / 化学成分报告 /
    --  耐蚀性能 / 送粉与等离子参数等 22 项）连同列一起删除，pWPS 同步。
    -- 堆焊层的厚度改在 pqr_method_range 里按每种焊接方法填（堆焊行），不再单开一格。
    surfacing_min_thickness REAL,                       -- 堆焊层评定最小厚度 mm(7.3.2)
    qualified_surfacing_thickness_min REAL,             -- 评定最小堆焊层厚度(7.3.2 结论值)

    -- 附录D 不锈钢-钢复合板（覆层/基层厚度分别计算，D.2.2）
    is_clad_plate INTEGER DEFAULT 0,                    -- 是否以复合板制备试件(D.2.1)
    clad_strength_participates INTEGER DEFAULT 0,       -- 覆层是否参与强度计算：1 参与(D.2) / 0 不参与(D.3，默认)
    -- 2026-11-13 删 clad_layer_grade / _category / _thickness 三列（同 pWPS）：
    -- 复合板勾上后母材2 就是覆层板，覆层牌号/类别/厚度一律读 base_metal2_*。
    -- 2026-11-17：clad_weld_metal_thickness 已删 —— 覆层焊缝金属厚度就是覆层厚度 T1（母材2 厚度）。
    -- 下面两组派生范围仍按表6/表7 由 T1 算，报告照常打印。
    qualified_clad_thickness_min REAL,                  -- 覆层厚度适用范围下限(D.2.2)
    qualified_clad_thickness_max REAL,                  -- 覆层厚度适用范围上限
    -- 覆层焊缝金属厚度适用范围（表6/表7 由覆层厚度 T1 = base_metal2_thickness 算）。
    -- 基层那组 2026-11-09 删列后改从 pqr_method_range 基层行读；D.2.2 要求基层/覆层分别给出。
    qualified_clad_weld_metal_thickness_min REAL,
    qualified_clad_weld_metal_thickness_max REAL,
    weld_order TEXT,                                    -- 焊接顺序：先焊基层/先焊覆层(D.2.3)；非复合板 NULL
    -- 接头细分与坡口
    has_backing INTEGER DEFAULT 0,                      -- 是否带衬垫
    backing_material TEXT,                              -- 衬垫材料（表G.2 接头栏）
    groove_type TEXT,                                   -- 坡口形式（表G.2；旧版本漏建，J-01 取不到评定侧值）
    groove_angle REAL,                                  -- 坡口角度 °
    root_gap REAL,                                      -- 根部间隙 mm
    root_face REAL,                                     -- 钝边 mm
    joint_variant TEXT DEFAULT '普通',                    -- 接头形式细分（普通/带衬垫…）

    -- 附录C 隔离层(buttering)——原 buttering_weld_pqr 表并入
    -- 2026-11-13 用户要求：删「隔离层焊接方法 / 隔离层填充金属 / 隔离层热输入」三组列，
    -- 隔离层只留厚度 δc 与焊后热处理；方法/填充金属沿用主表，热输入不再记录。
    buttering_thickness REAL,                           -- 隔离层厚度
    buttering_pwht_required INTEGER DEFAULT 0,
    buttering_pwht_temperature TEXT,      -- 原文，可存 620±20（2026-11-13 由 REAL 改）
    buttering_pwht_hold_time REAL,
    qualified_buttering_thickness_min REAL,             -- 隔离层厚度适用范围下限

    -- 后续焊接(subsequent)——同一接头多工艺串联
    -- 2026-11-13：删 subsequent_heat_input（后续焊缝热输入），其余保留。
    subsequent_weld_method_id INTEGER,
    subsequent_weld_method_name TEXT,
    subsequent_filler_metal_id INTEGER,
    subsequent_filler_metal_grade TEXT,
    subsequent_filler_metal_classification TEXT,
    subsequent_weld_metal_thickness REAL,
    subsequent_weld_position TEXT,

    created_at TEXT DEFAULT (datetime('now','localtime')),
    updated_at TEXT DEFAULT (datetime('now','localtime')),

    FOREIGN KEY (pwps_id) REFERENCES pwps(id),
    FOREIGN KEY (welding_method_id) REFERENCES welding_methods(id),
    FOREIGN KEY (base_metal1_id) REFERENCES base_metal_grades(id),
    FOREIGN KEY (base_metal2_id) REFERENCES base_metal_grades(id),
    FOREIGN KEY (filler_metal_id) REFERENCES filler_metal_categories(id)
);

CREATE INDEX IF NOT EXISTS idx_pqr_no ON pqr(pqr_no);
CREATE INDEX IF NOT EXISTS idx_pqr_pwps ON pqr(pwps_id);
CREATE INDEX IF NOT EXISTS idx_pqr_result ON pqr(result);

-- 5.0 附录E 换热管-管板评定专属栏目（1:1，pqr.is_tube_sheet = 1 时才有意义）
-- 只放**表G.2 没有**的栏目：母材（管板=母材1、换热管=母材2）、管子规格（换热管外径/壁厚走
-- pqr.pipe_*）、坡口角度/钝边/间隙、电流电压速度（走 pqr_process）、预热道间、位置方向道数、
-- 清理方法、焊工日期、外观/渗透结果（pqr.vt_result / pt_result）一律复用主表
-- —— 同一事实不在两处存，与 pWPS 侧 pwps_tube_sheet 同一条口径。
-- 也不放「试件类别/预置填充金属/根部自熔/焊前胀接」：本厂按 GB/T 151 固定用模拟组件，
-- 后三项工艺上不涉及（判定器标「本厂不涉及」），留空字段只会让人猜该填什么。
CREATE TABLE IF NOT EXISTS pqr_tube_sheet (
    id INTEGER PRIMARY KEY AUTOINCREMENT,
    -- 2026-11-12 加 id 代理主键；1:1 关系改由 UNIQUE 保证（原先是 pqr_id 直接做 PRIMARY KEY）
    pqr_id INTEGER NOT NULL UNIQUE,

    -- 试件类别 (E.2)：角焊缝试件 / 对接焊缝试件 / 模拟组件。
    -- 2026-11-27 加列（用户要求留余地：将来未必只用模拟组件）。
    -- 默认「模拟组件」既是本厂现状，也让存量行在 ADD COLUMN 时自动回填、显示不变。
    coupon_type TEXT DEFAULT '模拟组件',

    -- 接头尺寸（表G.2 只有坡口角度/钝边/间隙，没有深度与孔桥）
    groove_depth REAL,                          -- 坡口深度 (mm)，E.5.1.1 d)
    bridge_width REAL,                          -- 评定试件孔桥宽度 B (mm)
    -- 2026-11-06 删除零件几何七列（tube_projection / tube_recess / tube_hole_diameter /
    -- tube_hole_pitch / tube_hole_pattern / simulated_weld_count / tube_layout_sketch_path）：
    -- 描述的是管板这个零件，不是焊接工艺；判定与报告都只用坡口深度/孔桥/焊脚。

    -- 焊脚高度 l (E.5.1.1 c) / E.5.4.5)：设计要求的 l，接头尺寸行录入
    min_fillet_leg_size_required REAL,          -- 设计要求的焊脚尺寸 l (mm) —— 不另立 weld_height_l

    -- 2026-11-12 删除检验细项七列 + 金相四列 + 实测焊脚三项
    -- （fillet_leg_sizes / min_fillet_leg_size_measured / is_fillet_leg_size_qualified /
    --   has_crack / has_porosity / has_tube_inner_melting / has_tube_end_burn_through /
    --   weld_overlap / undercut_depth / undercut_ratio /
    --   macro_result / is_root_penetrated / has_lack_of_fusion / arc_strike_inspection_no）：
    -- 本厂入库的评定都是合格评定，逐项检验结论没有入库价值；判定只用坡口深度、孔桥、焊脚高度。
    -- 详情留在纸质/PDF 报告，将来真要逐项记再重建。

    -- 评定适用范围 (E.5.1)
    qualified_tube_wall_thickness_min REAL,
    qualified_tube_wall_thickness_max REAL,
    -- 孔桥宽度适用范围（E.5.1.3）：2026-11-12 按用户口径改为**上限** = 1.1 × 试件孔桥 B。
    -- 旧列 qualified_bridge_width_min（= B/1.1 的下限）已删除，两者不是同一个量，
    -- 不要按「改名」理解 —— 是方向反转，判定也从「产品孔桥不够宽」改成「产品孔桥超上限」。
    qualified_bridge_width_max REAL,

    FOREIGN KEY (pqr_id) REFERENCES pqr(id) ON DELETE CASCADE
);

-- 附录F 螺柱电弧焊专属栏目（2026-11-27，与 pqr_tube_sheet 同构的 1:1 子表）
-- 起因：原先附录F 自建 stud_weld_pqr 主表（50 列），与 pqr 主表大段重复；
-- 而厂里没有螺柱焊评定业务、界面上也没有录入入口（PqrView.AddStud 无调用点），
-- 实际是一张永远为空的表。改成「pqr 主表 + is_stud_weld 标识 + 本子表」后：
--   底板母材 = 母材1、螺柱材料 = 母材2（直径记 base_metal2_outer_diameter）、
--   焊接电流/电弧电压 = pqr_process 第一行、焊后热处理与评定结果 = 主表。
-- 只有表G.2 没有的栏目进本表（螺柱规格端部、焊接时间/提升高度、焊枪瓷环、试件信息、F.4 检验、F.5 适用类别）。
-- pWPS 侧同名子表见 4.4 `pwps_stud_weld`（只放宽到「拟采用」的工艺与试件参数，
-- 不含 F.4 检验结论与 F.5 适用类别，那些是评定结果）。
CREATE TABLE IF NOT EXISTS pqr_stud_weld (
    id INTEGER PRIMARY KEY AUTOINCREMENT,
    pqr_id INTEGER NOT NULL UNIQUE,

    -- 螺柱 (F.2.2)：牌号/类别走主表 base_metal2_*，直径记 base_metal2_outer_diameter
    stud_length REAL,                           -- 螺柱长度 (mm)
    stud_end_shape TEXT,                        -- 端部形式
    has_thread INTEGER DEFAULT 0,               -- 有螺纹 → 做扭转试验；无螺纹 → 做拉伸试验
    thread_spec TEXT,

    -- 焊接参数（电流/电压在 pqr_process 第一行，这里只放它没有的）
    welding_time REAL,                          -- 焊接时间 (s)
    lift_height REAL,                           -- 提升高度 (mm)
    welding_gun_model TEXT,
    ferrule_model TEXT,
    shielding_gas TEXT,
    shielding_gas_flow TEXT,                    -- 文本：可存「11-15」范围（2026-11-27 全库口径）

    -- 试件信息 (F.3)
    total_stud_count INTEGER,                   -- 标准要求 10 或 15，NULL = 未记录
    is_for_insulation INTEGER DEFAULT 0,

    -- F.4.1 锤击/折弯试验（5 个螺柱）
    bend_test_result TEXT,
    bend_test_pass_count INTEGER,
    bend_angle REAL,

    -- F.4.2 扭转试验（有螺纹，5 个螺柱）
    torque_test_result TEXT,
    torque_test_pass_count INTEGER,
    torque_test_values TEXT,                    -- JSON：各螺柱实测扭矩
    required_torque REAL,                       -- 规定最低扭矩（表F.1/F.2）

    -- F.4.2 拉伸试验（无螺纹，5 个螺柱）
    tensile_test_result TEXT,
    tensile_test_pass_count INTEGER,
    measured_fracture_strength REAL,
    required_fracture_strength REAL,

    -- F.4.3 宏观检验（底板非 Fe-1 时，5 个螺柱）
    macro_required INTEGER DEFAULT 0,
    macro_test_result TEXT,
    macro_test_pass_count INTEGER,

    -- F.5 评定适用范围
    qualified_base_plate_categories TEXT,       -- JSON：适用的底板母材类别组合
    qualified_stud_categories TEXT,             -- JSON：适用的螺柱材料类别

    FOREIGN KEY (pqr_id) REFERENCES pqr(id) ON DELETE CASCADE
);
CREATE TABLE IF NOT EXISTS pqr_process (
    id INTEGER PRIMARY KEY AUTOINCREMENT,
    pqr_id INTEGER NOT NULL,
    seq INTEGER NOT NULL DEFAULT 0,
    weld_layer TEXT,
    weld_pass TEXT,
    welding_method_id INTEGER,
    welding_method_name TEXT,
    mechanization_level TEXT,
    filler_metal_id INTEGER,
    filler_metal_grade TEXT,
    filler_metal_classification TEXT,
    filler_metal_standard TEXT,               -- 一个牌号的全部标准，按录入顺序「、」拼接（2026-11-17）
    filler_metal_standard_model TEXT,         -- 标准型号（E5015/E7015…），与上面同序同分隔
    filler_metal_type TEXT,
    filler_metal_spec TEXT,                     -- 焊材规格按原文存：φ4.0（焊条/焊丝）/ 50×0.4（焊带）
    flux_grade TEXT,
    current_type TEXT,                         -- 电源种类及极性
    -- 电流/电压/速度 2026-11-06 由单值改范围（对齐 pwps_process 的同名组）：
    -- 表G.2 的这几栏本来就写范围；判定一律取上限，口径写在 PqrProcess.Representative*。
    welding_current_min REAL,
    welding_current_max REAL,
    welding_current_base_min REAL,              -- 电流基值下限 (A)，脉冲焊才填；非脉冲留空（2026-11-13）
    welding_current_base_max REAL,              -- 电流基值上限 (A)
    arc_voltage_min REAL,
    arc_voltage_max REAL,
    welding_speed_min REAL,
    welding_speed_max REAL,
    heat_input REAL,                    -- 最大热输入 kJ/cm（只记上限）
    tungsten_type TEXT,
    tungsten_diameter REAL,
    nozzle_diameter REAL,
    metal_transfer_mode TEXT,
    contact_tip_to_work_distance REAL,
    FOREIGN KEY (pqr_id) REFERENCES pqr(id)
);
CREATE INDEX IF NOT EXISTS idx_pqrproc_pqr ON pqr_process(pqr_id);

-- PQR 每种焊接方法的厚度覆盖范围（2026-11-06 新增，结构与 pwps_method_range 完全一致）。
-- 为什么 PQR 也要这张表：一个试件用多种方法时，各方法分到的焊缝金属厚度不同，
-- 表6/表7 算出的覆盖范围也不同；只写主表那一组，报告上分不清哪种方法覆盖到多厚。
-- 层别（clad_layer_side）只对复合板有意义：基层按 pqr.base_metal1_thickness、
-- 覆层按 pqr.base_metal2_thickness（母材2 = 覆层板），厚度本身仍只存主表一处。
-- range_manual（2026-11-13）与 pwps_method_range 同名同义：1 = 四列范围是人手填的，
-- 保存/评定合格/按评定条件重算都跳过这一行（手填优先）。
CREATE TABLE IF NOT EXISTS pqr_method_range (
    id INTEGER PRIMARY KEY AUTOINCREMENT,
    pqr_id INTEGER NOT NULL,
    seq INTEGER NOT NULL DEFAULT 0,
    welding_method_id INTEGER,
    welding_method_name TEXT,
    filler_metal_classification TEXT,
    clad_layer_side TEXT,
    weld_metal_thickness REAL,
    base_metal_thickness_min REAL,
    base_metal_thickness_max REAL,
    weld_metal_thickness_min REAL,
    weld_metal_thickness_max REAL,
    -- 1 = 人改过范围，保存与「按评定条件重算」都跳过这一行（2026-11-13，与 pwps_method_range 同名同义）
    range_manual INTEGER DEFAULT 0,
    remarks TEXT,
    FOREIGN KEY (pqr_id) REFERENCES pqr(id)
);

CREATE INDEX IF NOT EXISTS idx_pqr_method_range ON pqr_method_range(pqr_id);

-- 7. （已删除）试验结果明细表 test_results：2026-11-12 移除。
--    公司入库的评定都是合格评定，逐件试样的数值/日期没有入库价值，
--    检验结果只记「试验报告编号」（主表 *_test_report_no 列）+ 无损检测结论，详情留在纸质/PDF 报告里。
--    若将来要记逐件详情，再按需重建该表。

-- 8. （已删除）原版 welders 焊工信息表：2026-10-28 移除
--    与本程序「焊工资格管理」模块（WeldKit_WelderCert.db 的 Welders + WeldingQualifications）职责重复，
--    且本库的这张表在生产代码里零读零写、零数据（PQR 的焊工信息走 pqr.welder_name 文本列）。
--    —— 焊工资格的唯一权威数据源是 WeldKit_WelderCert.db。

-- 9. 操作日志表（保留：设计用于关键动作留痕，功能待接）
CREATE TABLE IF NOT EXISTS operation_logs (
    id INTEGER PRIMARY KEY AUTOINCREMENT,
    operation_time TEXT DEFAULT (datetime('now','localtime')),
    operator TEXT,
    operation_type TEXT,                    -- 新增/修改/删除/审核/批准
    target_table TEXT,
    target_id INTEGER,
    target_no TEXT,
    details TEXT,
    ip_address TEXT
);

-- 10. 带堆焊隔离层的对接焊缝（附录C）已合并进第6章对接焊缝评定：
--     其数据统一存放在 pqr 表，joint_type='对接' 且 joint_variant='带堆焊隔离层'，
--     相关隔离层/后续焊缝字段以 buttering_*/subsequent_* 列直接建在 pqr 表结构里。
--     2026-11-05 起结构变更一律「改建表脚本 + 删库重建」，Initialize() 里没有迁移补列步骤。

-- 11. 换热管与管板焊接工艺评定（附录E）已并入 pqr：
--     数据存放在 pqr 表，joint_type='角接' 且 is_tube_sheet=1；
--     表G.2 没有的附录E 专属栏目（管孔/孔桥宽度/焊脚/金相细项）存 pqr_tube_sheet（见 5.0），
--     母材、管子规格、坡口、参数、预热道间、位置方向道数一律复用 pqr / pqr_process。
--     原独立表 tube_to_tubesheet_pqr 已删除（两套字段名说同一件事，改一处漏一处）。

-- 12. 螺柱电弧焊（附录F）2026-11-27 并入 pqr：
--     数据存放在 pqr 表，is_stud_weld=1（与附录E 的 is_tube_sheet 同构）；
--     表G.2 没有的附录F 专属栏目（螺柱端部/焊接时间/试件信息/F.4 检验/F.5 适用类别）
--     存 pqr_stud_weld（见上面 5.0 之后的建表语句）。
--     原独立表 stud_weld_pqr 已删除：与 pqr 主表大段重复，且厂内无此业务、界面无录入入口，长期为空表。

-- =============================================
-- 13. 规则库（数据即规则：表5 / 表15 等专用评定因素）
-- =============================================

-- 13.1 规则集
CREATE TABLE IF NOT EXISTS rule_set (
    id INTEGER PRIMARY KEY AUTOINCREMENT,
    rule_code TEXT NOT NULL UNIQUE,          -- TB5 / TB15
    name TEXT NOT NULL,
    clause_no TEXT,
    std_code TEXT DEFAULT 'NB/T 47014-2023'
);

-- 13.2 规则用焊接方法元数据
CREATE TABLE IF NOT EXISTS rule_process (
    id INTEGER PRIMARY KEY AUTOINCREMENT,
    abbr TEXT NOT NULL UNIQUE,
    name_cn TEXT NOT NULL,
    is_table5 INTEGER DEFAULT 0,             -- 表5 是否列出该方法
    is_table15 INTEGER DEFAULT 0,            -- 表15 是否列出该方法
    sort_no INTEGER DEFAULT 0
);

-- 13.3 因素定义（标准原文；2026-11-09 删掉表达式驱动判定的 7 个预留列）
CREATE TABLE IF NOT EXISTS rule_factor (
    id INTEGER PRIMARY KEY AUTOINCREMENT,
    rule_code TEXT NOT NULL,
    factor_code TEXT NOT NULL,               -- J-01 / S-01
    category TEXT NOT NULL,                  -- 接头/填充金属/…
    name_text TEXT NOT NULL,                 -- 标准原文
    sort_no INTEGER DEFAULT 0,
    is_active INTEGER DEFAULT 1,
    UNIQUE(rule_code, factor_code)
);
CREATE INDEX IF NOT EXISTS idx_rule_factor ON rule_factor(rule_code, category);

-- 13.4 因素 × 焊接方法（重要/补加/次要/表15需重评）
-- ============ 参考数据（下拉与显示用；PQR/pWPS 仍存值快照，不做外键） ============
-- 焊后热处理状态：code 即 pqr/pwps.pwht_category 的取值（0~5，标准 5.1.4）
CREATE TABLE IF NOT EXISTS pwht_states (
    id INTEGER PRIMARY KEY AUTOINCREMENT,
    code INTEGER NOT NULL UNIQUE,
    name TEXT NOT NULL,                     -- 标准表述（长）
    short_name TEXT,                        -- 下拉/列表用短名
    note TEXT,
    sort_no INTEGER NOT NULL DEFAULT 0,
    is_active INTEGER NOT NULL DEFAULT 1
);

-- 焊接位置：code 即录入文本（1G/2G/1F…）
CREATE TABLE IF NOT EXISTS weld_positions (
    id INTEGER PRIMARY KEY AUTOINCREMENT,
    code TEXT NOT NULL UNIQUE,
    name TEXT NOT NULL,                     -- 平焊/横焊/立焊/仰焊…
    group_name TEXT,                        -- 对接 / 角接 / 管板
    note TEXT,
    sort_no INTEGER NOT NULL DEFAULT 0,
    is_active INTEGER NOT NULL DEFAULT 1
);

-- 坡口形式：code 即界面下拉与录入文本（V形 / 单边V形 / X形…）
CREATE TABLE IF NOT EXISTS groove_types (
    id INTEGER PRIMARY KEY AUTOINCREMENT,
    code TEXT NOT NULL UNIQUE,
    name TEXT,
    sort_no INTEGER NOT NULL DEFAULT 0,
    is_active INTEGER NOT NULL DEFAULT 1
);

-- 保护气体：code 即录入文本（Ar/CO2/Ar+CO2…），与 WpqTextNormalizer 的归一结果一致
CREATE TABLE IF NOT EXISTS shielding_gases (
    id INTEGER PRIMARY KEY AUTOINCREMENT,
    code TEXT NOT NULL UNIQUE,
    name TEXT NOT NULL,                     -- 氩气/二氧化碳…
    gas_kind TEXT,                          -- 单一 / 混合
    standard TEXT,                          -- GB/T 4842、GB/T 39255…
    sort_no INTEGER NOT NULL DEFAULT 0,
    is_active INTEGER NOT NULL DEFAULT 1
);

CREATE TABLE IF NOT EXISTS rule_factor_process (
    id INTEGER PRIMARY KEY AUTOINCREMENT,
    rule_code TEXT NOT NULL,
    factor_code TEXT NOT NULL,
    process_abbr TEXT NOT NULL,
    level TEXT NOT NULL,                     -- important / supplementary / secondary / review
    -- 标准中同一因素对同一方法可同时列为重要与补加（判定取严），故唯一键必须含 level
    UNIQUE(rule_code, factor_code, process_abbr, level)
);
CREATE INDEX IF NOT EXISTS idx_rule_fp ON rule_factor_process(rule_code, process_abbr);
";
        }

        // 注：填充金属牌号表（filler_metal_grades）**只在空库播种一次**（2026-11-16 用户提供初始叫法）。
        // 2026-10-29 曾定"不播种"，理由是牌号是厂内自维护的主数据 —— 但厂内常用牌号是固定的那一批，
        // 每次新建库都要手敲 18 条不现实。现在改为：空库时写入这批初始行，之后由用户在界面上增删改，
        // 播种不会再跑（判断条件是 welding_methods 表为空），所以**用户改过/删过的不会被悄悄覆盖或补回**。
        // 注意这批数据**没有标准型号与冲击条件**（用户只给了 6 列），所以 6.1.3.3 的冲击功比较
        // 暂时取不到值 → 焊件要求冲击时结论为「待人工确认」；需要精确判定就得在牌号弹窗的「冲击条件」页补。

        /// <summary>
        /// 填充金属牌号的**初始叫法**（2026-11-16 厂家提供，18 条）。
        /// 每行 6 字段：grade(牌号/厂内叫法), classification_code(分类代号),
        /// filler_type(类型), coating_type(药皮类型), flux_method(焊剂制造方法), remarks(备注)。
        ///
        /// <para>这里的 grade 是**厂内习惯叫法**，不一定是商业牌号 —— 牌号表的唯一用途就是
        /// 「输入的一串字 → 分类代号」的翻译，不校验它是不是注册牌号，所以厂内叫法照样能查到，
        /// 只要录入 PQR/pWPS 时写的是同一串字（大小写不敏感，首尾空格忽略，中间空格敏感）。</para>
        /// </summary>
        private static readonly string[][] FillerMetalGradeSeed = new string[][]
        {
            // grade, classification_code, filler_type, coating_type, flux_method, remarks
            new[]{ "ER50-6",            "FeS-1-2",   "焊丝",         "",   "",       "" },
            new[]{ "ER308",             "FeS-8",     "焊丝",         "",   "",       "" },
            new[]{ "ER308L",            "FeS-8",     "焊丝",         "",   "",       "" },
            new[]{ "ER309",             "FeS-8",     "焊丝",         "",   "",       "" },
            new[]{ "ER316L",            "FeS-8",     "焊丝",         "",   "",       "" },
            new[]{ "ER55-Ni3",          "FeS-1-2",   "焊丝",         "",   "",       "" },
            new[]{ "ER55-B2",           "FeS-1-2",   "焊丝",         "",   "",       "" },
            new[]{ "H10Mn2/SJ101",      "FeMSG-1-2", "焊丝-焊剂组合", "",   "烧结焊剂", "" },
            new[]{ "H08CrMoC/SJ110",    "FeMSG-1-2", "焊丝-焊剂组合", "",   "烧结焊剂", "" },
            new[]{ "ER308/SJ601",       "FeMSG-8",   "焊丝-焊剂组合", "",   "烧结焊剂", "" },
            new[]{ "J507",              "FeT-1-2",   "焊条",         "碱性", "",       "" },
            new[]{ "R307C",             "FeT-1-3",   "焊条",         "碱性", "",       "" },
            new[]{ "A102",              "FeT-8",     "焊条",         "金红石", "",     "" },
            new[]{ "A302",              "FeT-8",     "焊条",         "金红石", "",     "" },
            new[]{ "A002",              "FeT-8",     "焊条",         "金红石", "",     "" },
            new[]{ "A022",              "FeT-8",     "焊条",         "金红石", "",     "" },
            new[]{ "A042",              "FeT-8",     "焊条",         "金红石", "",     "" },
            new[]{ "A062",              "FeT-8",     "焊条",         "金红石", "",     "" }
        };

        /// <summary>
        /// 写一条初始牌号。空字符串一律存 NULL（与 <c>MaterialRepository.GradeOrNull</c> 同一口径）——
        /// 药皮/焊剂"没有值"和"值是空串"在判定里行为不同，统一成 NULL 最省心。
        /// </summary>
        private static void InsertFillerMetalGradeSeed(SqliteConnection conn, SqliteTransaction tran, string[] g)
        {
            using (var cmd = CreateCommand(conn, tran))
            {
                cmd.CommandText = @"INSERT INTO filler_metal_grades
                                        (grade, classification_code, filler_type, coating_type, flux_method, remarks)
                                    VALUES (@g,@c,@t,@coat,@flux,@rem)";
                cmd.Parameters.AddWithValue("@g", g[0]);
                cmd.Parameters.AddWithValue("@c", g[1]);
                cmd.Parameters.AddWithValue("@t", g[2]);
                cmd.Parameters.AddWithValue("@coat", SeedText(g[3]));
                cmd.Parameters.AddWithValue("@flux", SeedText(g[4]));
                cmd.Parameters.AddWithValue("@rem", SeedText(g[5]));
                cmd.ExecuteNonQuery();
            }
        }

        /// <summary>播种用：空串/纯空白 → NULL。</summary>
        private static object SeedText(string s)
        {
            return string.IsNullOrWhiteSpace(s) ? (object)DBNull.Value : s.Trim();
        }

        /// <summary>
        /// 填充金属分类目录 (NB/T 47014-2023 表2~表4)。
        /// 每行 6 字段：classification_code(分类代号), filler_type(类型), standard(适用标准),
        /// tensile_strength_min(熔敷金属抗拉强度下限 MPa，可空),
        /// applicable_base_metal_category(适用母材类别号，可空), classification_basis(分类依据/说明)。
        ///
        /// <para>2026-11-06 从 8 字段减到 6：原来的首列「标准型号模板」（E43xx、E50xx 这种带通配的写法）
        /// 只有已删除的"通配正则推分类代号"逻辑会读，别名表改为直接填分类代号后它就没有读者了；
        /// 第 6 列「药皮类型」从播种起恒为空（药皮/焊剂/冲击功都属于**牌号级**属性，
        /// 维护在 filler_metal_grades），留着只会让人以为这里该填。</para>
        /// </summary>
        private static readonly string[][] FillerMetalCatalog = new string[][]
        {
            // 焊条 (FeT)
            new[]{ "FeT-1-1","焊条","NB/T 47018.2","430","Fe-1","熔敷金属抗拉强度≥430MPa,用于焊接Fe-1-1组的E43 系列焊条" },
            new[]{ "FeT-1-2","焊条","NB/T 47018.2","490","Fe-1","熔敷金属抗拉强度≥490MPa,用于焊接Fe-1-2组的E50 系列焊条" },
            new[]{ "FeT-1-3","焊条","NB/T 47018.2","550","Fe-1","熔敷金属抗拉强度≥550MPa,用于焊接Fe-1-3组的E55 系列焊条" },
            new[]{ "FeT-1-4","焊条","NB/T 47018.2","590","Fe-1","熔敷金属抗拉强度≥590MPa,用于焊接Fe-1-4组的E59 系列焊条" },
            new[]{ "FeT-2","焊条","","","Fe-2","一" },
            new[]{ "FeT-3-1","焊条","NB/T 47018.2","","Fe-3","熔敷金属公称成分与Fe-3-1组钢材类似,用于焊接Fe-3-1 组的耐热钢焊条" },
            new[]{ "FeT-3-2","焊条","NB/T 47018.2","","Fe-3","熔敷金属公称成分与Fe-3-2组钢材类似,用于焊接Fe-3-2 组的焊条" },
            new[]{ "FeT-3-3","焊条","NB/T 47018.2","","Fe-3","熔敷金属公称成分与Fe-3-3组钢材类似,用于焊接Fe-3-3 组的焊条" },
            new[]{ "FeT-4","焊条","NB/T 47018.2","","Fe-4","熔敷金属公称成分与Fe-4类钢材类似,用于焊接Fe-4类 钢的耐热钢焊条" },
            new[]{ "FeT-5A","焊条","NB/T 47018.2","","Fe-5A","熔敷金属公称成分与Fe-5A类钢材类似,用于焊接Fe-5A 类钢的耐热钢焊条" },
            new[]{ "FeT-5B","焊条","NB/T 47018.2","","Fe-5B","熔敷金属公称成分与Fe-5B类钢材类似,用于焊接Fe-5B 类钢的耐热钢焊条" },
            new[]{ "FeT-5C","焊条","NB/T 47018.2","","Fe-5C","熔敷金属公称成分与Fe-5C类钢材类似,用于焊接Fe-5C 类钢的耐热钢焊条" },
            new[]{ "FeT-6","焊条","NB/T 47018.2","","Fe-6","熔敷金属为马氏体组织的不锈钢焊条" },
            new[]{ "FeT-7","焊条","","","Fe-7","熔敷金属为铁素体组织的不锈钢焊条" },
            new[]{ "FeT-8","焊条","NB/T 47018.2","","Fe-8","熔敷金属为奥氏体组织的不锈钢焊条" },
            new[]{ "FeT-9B","焊条","NB/T 47018.2","","Fe-9B","熔敷金属Ni公称成分与Fe-9B相当,用于焊接Fe-9B类 钢的焊条" },
            new[]{ "FeT-10I","焊条","","","Fe-10I","熔敷金属公称成分与Fe-10I相类似,用于焊接Fe-10I类 钢的不锈钢焊条" },
            new[]{ "FeT-10H","焊条","NB/T 47018.2","","Fe-10H","熔敷金属为奥氏体-铁素体组织的不锈钢焊条" },
            // 铜焊条 (CuT)
            new[]{ "CuT-1","焊条","GB/T 3670","","Cu-1","纯铜类焊条" },
            new[]{ "CuT-2","焊条","GB/T 3670","","Cu-2","青铜类的铜锡合金焊条" },
            new[]{ "CuT-3","焊条","GB/T 3670","","Cu-3","青铜类的铜硅合金焊条" },
            new[]{ "CuT-4","焊条","GB/T 3670","","Cu-4","白铜类的铜镍合金焊条" },
            new[]{ "CuT-6","焊条","GB/T 3670","","Cu-6","青铜类的铜铝合金焊条" },
            new[]{ "CuT-7","焊条","GB/T 3670","","Cu-7","青铜类的铜镍铝合金焊条" },
            // 镍焊条 (NiT)
            new[]{ "NiT-1","焊条","GB/T 13814","","Ni-1","纯镍焊条" },
            new[]{ "NiT-2","焊条","GB/T 13814","","Ni-2","镍铜合金焊条" },
            new[]{ "NiT-3","焊条","GB/T 13814","","Ni-3","镍基类镍铬铁合金焊条和镍铬钼合金焊条" },
            new[]{ "NiT-4","焊条","GB/T 13814","","Ni-4","镍基类镍钼合金焊条" },
            new[]{ "NiT-5","焊条","GB/T 13814","","Ni-5","铁镍基类镍铬钼合金焊条" },
            // 焊丝 / 填充丝 (FeS)
            new[]{ "FeS-1-1","焊丝","NB/T 47018.3","430","Fe-1","熔敷金属抗拉强度≥430MPa,用于焊接Fe-1-1组的焊 丝、填充丝" },
            new[]{ "FeS-1-2","焊丝","NB/T 47018.3","490","Fe-1","熔敷金属抗拉强度≥490MPa,用于焊接Fe-1-2组的焊 丝、填充丝" },
            new[]{ "FeS-1-3","焊丝","NB/T 47018.3","550","Fe-1","熔敷金属抗拉强度≥550MPa,用于焊接Fe-1-3组的焊 丝、填充丝" },
            new[]{ "FeS-1-4","焊丝","NB/T 47018.3","590","Fe-1","熔敷金属抗拉强度≥590MPa,用于焊接Fe-1-4组的焊 丝、填充丝" },
            new[]{ "FeS-2","焊丝","","","Fe-2","一" },
            new[]{ "FeS-3-1","焊丝","NB/T 47018.3","","Fe-3","熔敷金属公称成分与Fe-3-1组钢材类似,用于焊接 Fe-3-1组钢的焊丝、填充丝" },
            new[]{ "FeS-3-2","焊丝","NB/T 47018.3","","Fe-3","熔敷金属公称成分与Fe-3-2组钢材类似,用于焊接 Fe-3-2组钢的钢焊丝、填充丝" },
            new[]{ "FeS-3-3","焊丝","NB/T 47018.3","","Fe-3","熔敷金属公称成分与Fe-3-3组钢材类似,用于焊接 Fe-3-3组钢的焊丝、填充丝" },
            new[]{ "FeS-4","焊丝","NB/T 47018.3","","Fe-4","熔敷金属公称成分与Fe-4类钢材类似,用于焊接Fe-4 类钢的焊丝、填充丝" },
            new[]{ "FeS-5A","焊丝","NB/T 47018.3","","Fe-5A","熔敷金属公称成分与Fe-5A类钢材类似,用于焊接 Fe-5A类钢的焊丝、填充丝" },
            new[]{ "FeS-5B","焊丝","NB/T 47018.3","","Fe-5B","熔敷金属公称成分与Fe-5B类钢材类似,用于焊接 Fe-5B类钢的焊丝、填充丝" },
            new[]{ "FeS-5C","焊丝","NB/T 47018.3","","Fe-5C","熔敷金属公称成分与Fe-5C类钢材类似,用于焊接 Fe-5C类钢的焊丝、填充丝" },
            new[]{ "FeS-6","焊丝","NB/T 47018.3","","Fe-6","熔敷金属为马氏体组织的不锈钢焊丝、填充丝" },
            new[]{ "FeS-7","焊丝","","","Fe-7","熔敷金属为铁素体组织的不锈钢焊丝、填充丝" },
            new[]{ "FeS-8","焊丝","NB/T 47018.3","","Fe-8","熔敷金属为奥氏体组织的不锈钢焊丝、填充丝" },
            new[]{ "FeS-9B","焊丝","NB/T 47018.3","","Fe-9B","熔敷金属Ni公称成分与Fe-9B相当,用于焊接Fe-9B 类钢的焊丝、填充丝" },
            new[]{ "FeS-10I","焊丝","","","Fe-10I","熔敷金属公称成分与Fe-10I相类似,用于焊接Fe-10I 类钢的不锈钢焊丝、填充丝" },
            new[]{ "FeS-10H","焊丝","NB/T 47018.3","","Fe-10H","熔敷金属为奥氏体-铁素体组织的不锈钢焊丝、填充丝" },
            // 铝焊丝 (AlS)
            new[]{ "AlS-1","焊丝","NB/T 47018.6","","Al-1","纯铝焊丝和填充丝" },
            new[]{ "AlS-2","焊丝","NB/T 47018.6","","Al-2","铝镁焊丝和填充丝" },
            new[]{ "AlS-3","焊丝","NB/T 47018.6","","Al-3","铝硅焊丝和填充丝" },
            // 钛焊丝 (TiS)
            new[]{ "TiS-1","焊丝","NB/T 47018.7","","Ti-1","纯钛焊丝和填充丝" },
            new[]{ "TiS-2","焊丝","NB/T 47018.7","","Ti-2","公称成分为Ti-Pd的焊丝和填充丝" },
            new[]{ "TiS-4","焊丝","NB/T 47018.7","","Ti-2","公称成分为Ti-0.3Mo-0.8Ni的焊丝和填充丝" },
            // 锆焊丝 (ZrS)
            new[]{ "ZrS-3","焊丝","NB/T 47018.8","","Zr-3","Zr+Hf不小于99.0%的焊丝和填充丝" },
            new[]{ "ZrS-5","焊丝","NB/T 47018.8","","Zr-5","Zr+Hf不小于95.5%的焊丝和填充丝" },
            // 铜焊丝 (CuS)
            new[]{ "CuS-1","焊丝","GB/T 9460","","Cu-1","纯铜类焊丝和填充丝" },
            new[]{ "CuS-2","焊丝","GB/T 9460","","Cu-2","青铜类的铜锡合金焊丝和填充丝" },
            new[]{ "CuS-3","焊丝","GB/T 9460","","Cu-3","青铜类的铜硅合金焊丝和填充丝" },
            new[]{ "CuS-4","焊丝","GB/T 9460","","Cu-4","白铜类的铜镍合金焊丝和填充丝" },
            new[]{ "CuS-6","焊丝","GB/T 9460","","Cu-6","青铜类的铜铝合金焊丝和填充丝" },
            new[]{ "CuS-7","焊丝","GB/T 9460","","Cu-7","青铜类的铜镍铝合金焊丝和填充丝" },
            // 镍焊丝 (NiS)
            new[]{ "NiS-1","焊丝","GB/T 15620","","Ni-1","纯镍焊丝和填充丝" },
            new[]{ "NiS-2","焊丝","GB/T 15620","","Ni-2","镍铜合金焊丝和填充丝" },
            new[]{ "NiS-3","焊丝","GB/T 15620","","Ni-3","镍基类镍铬钼合金和镍铬铁合金焊丝及填充丝" },
            new[]{ "NiS-4","焊丝","GB/T 15620","","Ni-4","镍基类镍钼合金焊丝和填充丝" },
            new[]{ "NiS-5","焊丝","GB/T 15620","","Ni-5","铁镍基类镍铬钼合金和镍铬铁合金焊丝及填充丝" },
            // 埋弧焊焊丝-焊剂组合 (FeMSG)
            new[]{ "FeMSG-1-1","焊丝-焊剂组合","NB/T 47018.4","430","Fe-1","熔敷金属抗拉强度≥430MPa,用于焊接Fe-1-1组的埋弧 焊焊丝-焊剂组合" },
            new[]{ "FeMSG-1-2","焊丝-焊剂组合","NB/T 47018.4","490","Fe-1","熔敷金属抗拉强度≥490MPa,用于焊接Fe-1-2组的埋弧 焊焊丝-焊剂组合" },
            new[]{ "FeMSG-1-3","焊丝-焊剂组合","NB/T 47018.4","550","Fe-1","熔敷金属抗拉强度≥550MPa,用于焊接Fe-1-3组的埋弧 焊焊丝-焊剂组合" },
            new[]{ "FeMSG-1-4","焊丝-焊剂组合","NB/T 47018.4","590","Fe-1","熔敷金属抗拉强度≥590MPa,用于焊接Fe-1-4组的埋弧 焊焊丝-焊剂组合" },
            new[]{ "FeMSG-2","焊丝-焊剂组合","","","Fe-2","一" },
            new[]{ "FeMSG-3-1","焊丝-焊剂组合","NB/T 47018.4","","Fe-3","熔敷金属公称成分与Fe-3-1组钢材类似,用于焊接Fe-3-1 组钢的埋弧焊焊丝-焊剂组合" },
            new[]{ "FeMSG-3-2","焊丝-焊剂组合","NB/T 47018.4","","Fe-3","熔敷金属公称成分与Fe-3-2组钢材类似,用于焊接Fe-3-2 组钢的埋弧焊焊丝-焊剂组合" },
            new[]{ "FeMSG-3-3","焊丝-焊剂组合","NB/T 47018.4","","Fe-3","熔敷金属公称成分与Fe-3-3组钢材类似,用于焊接Fe-3-3 组钢的埋弧焊焊丝" },
            new[]{ "FeMSG-4","焊丝-焊剂组合","NB/T 47018.4","","Fe-4","熔敷金属公称成分与Fe-4类钢材类似,用于焊接Fe-4类 钢的埋弧焊焊丝-焊剂组合" },
            new[]{ "FeMSG-5A","焊丝-焊剂组合","NB/T 47018.4","","Fe-5A","熔敷金属公称成分与Fe-5A类钢材类似,用于焊接Fe-5A 类钢的埋弧焊焊丝-焊剂组合" },
            new[]{ "FeMSG-5B","焊丝-焊剂组合","NB/T 47018.4","","Fe-5B","熔敷金属公称成分与Fe-5B类钢材类似,用于焊接Fe-5B 类钢的埋弧焊焊丝-焊剂组合" },
            new[]{ "FeMSG-5C","焊丝-焊剂组合","NB/T 47018.4","","Fe-5C","熔敷金属公称成分与Fe-5C类钢材类似,用于焊接Fe-5C 类钢的埋弧焊焊丝-焊剂组合" },
            new[]{ "FeMSG-6","焊丝-焊剂组合","NB/T 47018.4","","Fe-6","熔敷金属为马氏体组织的不锈钢埋弧焊焊丝-焊剂组合" },
            new[]{ "FeMSG-7","焊丝-焊剂组合","NB/T 47018.4","","Fe-7","熔敷金属为铁素体组织的不锈钢埋弧焊焊丝-焊剂组合" },
            new[]{ "FeMSG-8","焊丝-焊剂组合","NB/T 47018.4","","Fe-8","熔敷金属为奥氏体组织的不锈钢埋弧焊焊丝-焊剂组合" },
            new[]{ "FeMSG-9B","焊丝-焊剂组合","NB/T 47018.4","","Fe-9B","熔敷金属Ni公称成分与Fe-9B相当,用于焊接Fe-9B 类钢的焊丝-焊剂组合" },
            new[]{ "FeMSG-10I","焊丝-焊剂组合","","","Fe-10I","熔敷金属公称成分与Fe-10I相类似,用于焊接Fe-10I 类钢的不锈钢埋弧焊焊丝-焊剂组合" },
            new[]{ "FeMSG-10H","焊丝-焊剂组合","NB/T 47018.4","","Fe-10H","熔敷金属为奥氏体-铁素体双相组织的不锈钢埋弧焊 焊丝-焊剂组合" },
            new[]{ "FeMSG-11A","焊丝-焊剂组合","NB/T 47018.4","","Ni-3","熔敷金属为奥氏体的镍基合金埋弧焊焊丝-焊剂组合" },
        };

        private static void InsertFillerMetalSeed(SqliteConnection conn, SqliteTransaction tran, string[] f)   // tran 可为 null
        {
            using (var cmd = CreateCommand(conn, tran))
            {
                cmd.CommandText = @"INSERT INTO filler_metal_categories (classification_code, filler_type, standard, tensile_strength_min, applicable_base_metal_category, classification_basis)
                                    VALUES (@c,@t,@s,@ts,@cat,@basis)";
                // 2026-11-06 删掉 grade 列：填充金属主表就是纯分类目录，具体牌号/型号统一在 filler_metal_grades 维护。
                // 同一天数组从 8 列减到 6 列（首列「型号模板」与「药皮类型」都去掉了），下标整体前移。
                // 药皮类型/焊剂制造方法/冲击功都是**牌号级**属性，维护在 filler_metal_grades；本表不再有这两列。
                cmd.Parameters.AddWithValue("@c", f[0]);
                cmd.Parameters.AddWithValue("@t", f[1]);
                cmd.Parameters.AddWithValue("@s", f[2]);
                cmd.Parameters.AddWithValue("@ts", string.IsNullOrEmpty(f[3]) ? (object)DBNull.Value : Convert.ToDouble(f[3]));
                cmd.Parameters.AddWithValue("@cat", string.IsNullOrEmpty(f[4]) ? (object)DBNull.Value : f[4]);
                cmd.Parameters.AddWithValue("@basis", f[5]);
                cmd.ExecuteNonQuery();
            }
        }

        /// <summary>
        /// 播种基础数据（标准 5.1.1 / 表1 / 表2~表4 / 牌号别名）。
        /// <para>
        /// 2026-10-23：事务由调用方（<see cref="SqliteWriteGuard"/> 的 BEGIN IMMEDIATE）提供，
        /// 本方法**不再自己开事务**——SQLite 不支持嵌套事务，自己开会被拒
        /// （"SqliteConnection does not support nested transactions."），
        /// 那样会导致播种失败、且后续的列迁移全部不执行。
        /// </para>
        /// </summary>
        private static readonly string[][] RuleSetSeed =
        {
            new[]{ "TB5",  "表5 各种焊接方法的专用焊接工艺评定因素", "5.2 / 表5" },
            new[]{ "TB15", "表15 各种焊接方法的堆焊工艺评定因素", "7.1.2 / 表15" },
        };

        private static readonly string[][] RuleProcessSeed =
        {
            new[]{ "OFW", "气焊", "1", "1", "10" },
            new[]{ "SMAW", "焊条电弧焊", "1", "1", "20" },
            new[]{ "SAW", "埋弧焊", "1", "1", "30" },
            new[]{ "GMAW", "熔化极气体保护焊(含药芯焊丝电弧焊FCAW)", "1", "1", "40" },
            new[]{ "GTAW", "钨极气体保护焊", "1", "1", "50" },
            new[]{ "PAW", "等离子弧焊", "1", "1", "60" },
            new[]{ "EGW", "气电立焊", "1", "0", "70" },
            new[]{ "ESW", "电渣焊", "0", "1", "75" },
            new[]{ "SW", "螺柱电弧焊", "1", "0", "80" },
            new[]{ "FRW", "摩擦焊", "1", "0", "90" },
            new[]{ "EBW", "电子束焊", "1", "0", "100" },
        };

        /// <summary>规则因素定义：rule_code, factor_code, 类别, 标准原文, 排序。</summary>
        private static readonly string[][] RuleFactorSeed =
        {
            new[]{ "TB5", "J-01", "接头", "1）改变坡口形式", "10" },
            new[]{ "TB5", "J-02", "接头", "2）增加或取消衬垫", "20" },
            new[]{ "TB5", "J-03", "接头", "3）改变衬垫的公称成分", "30" },
            new[]{ "TB5", "J-04", "接头", "4）增大坡口根部间隙", "40" },
            new[]{ "TB5", "J-05", "接头", "5）减小坡口根部间隙", "50" },
            new[]{ "TB5", "J-06", "接头", "6）取消单面焊时的衬垫", "60" },
            new[]{ "TB5", "J-07", "接头", "7）增加或取消非金属或非熔化的焊接熔池金属成形块（或焊缝背面成形块）", "70" },
            new[]{ "TB5", "J-08", "接头", "8）增加或取消衬垫或锁底焊缝", "80" },
            new[]{ "TB5", "J-09", "接头", "9）增加衬垫，或改变衬垫的公称成分", "90" },
            new[]{ "TB5", "J-10", "接头", "10）改变螺柱焊端部的尺寸和形状", "100" },
            new[]{ "TB5", "J-11", "接头", "11）改变电弧保护套圈型号或焊剂型号", "110" },
            new[]{ "TB5", "J-12", "接头", "12）两工件端部焊接平面与旋转轴线夹角变化大于评定值±10°", "120" },
            new[]{ "TB5", "J-13", "接头", "13）焊接接头横截面积的变化大于评定值10%，或两工件相焊处，从实心截面改变为空心截面，或反之", "130" },
            new[]{ "TB5", "J-14", "接头", "14）管-管相焊处的外径变化超出评定试件±10%", "140" },
            new[]{ "TB5", "F-01", "填充金属", "1）焊丝或填充丝", "150" },
            new[]{ "TB5", "F-02", "填充金属", "2）改变混合焊剂的混合比例", "160" },
            new[]{ "TB5", "F-03", "填充金属", "3）增加或取消填充金属", "170" },
            new[]{ "TB5", "F-04", "填充金属", "4）添加或取消附加的填充丝，与评定值比，填充金属体积改变超过10%", "180" },
            new[]{ "TB5", "F-05", "填充金属", "5）实心焊丝、药芯焊丝、金属粉之间变更", "190" },
            new[]{ "TB5", "F-06", "填充金属", "6）增加或取消可熔性嵌条", "200" },
            new[]{ "TB5", "P-01", "焊接位置", "1）与评定试件相比，改变焊接位置", "210" },
            new[]{ "TB5", "P-02", "焊接位置", "2）立缝反面清根露出正面合格的焊缝金属时，根部焊道向上或向下", "220" },
            new[]{ "TB5", "P-03", "焊接位置", "*3）从评定合格的焊接位置改变为向上立焊", "230" },
            new[]{ "TB5", "H-01", "预热、后热", "1）预热温度比已评定合格值降低55 ℃以上", "240" },
            new[]{ "TB5", "H-02", "预热、后热", "*2）道间最高温度比经评定记录值高55 ℃以上", "250" },
            new[]{ "TB5", "H-03", "预热、后热", "3）施焊结束后至焊后热处理前，改变后热温度和保温时间", "260" },
            new[]{ "TB5", "G-01", "气体", "1）改变可燃气体种类", "270" },
            new[]{ "TB5", "G-02", "气体", "2）改变气体保护方式（如真空、惰性气体等）", "280" },
            new[]{ "TB5", "G-03", "气体", "3）改变单一保护气体种类；改变混合保护配比超出GB/T 39255 公称值制备公差；从单一保护气体改用混合保护气体或反之；增加或取消保护气体", "290" },
            new[]{ "TB5", "G-04", "气体", "4）当类别号为Fe-10I、Ti-1、Ti-2、Zr-3、Zr-5、Ni-1～Ni-5时，取消焊缝背面保护气体，或背面保护气从惰性气体改变为混合气体，或背面保护气体流量比评定值减少 10%或更多", "300" },
            new[]{ "TB5", "G-05", "气体", "5）当焊接Fe-10I、Ti-1、Ti-2、Zr-3、Zr-5类材料时，取消尾部保护气体；尾部保护气从惰性气体改变为混合气体；或尾部保护气体流量比评定值减少 10%或更多", "310" },
            new[]{ "TB5", "G-06", "气体", "6）改变离子气和保护气体的组成", "320" },
            new[]{ "TB5", "G-07", "气体", "7）保护气体流量改变超出规定范围", "330" },
            new[]{ "TB5", "G-08", "气体", "8）除 4）外增加或取消背面保护气体，改变背面保护气体规定的流量和组成", "340" },
            new[]{ "TB5", "E-01", "电特性", "1）改变电流种类或极性", "350" },
            new[]{ "TB5", "E-02", "电特性", "*2）增加热输入或单位长度焊道的熔敷金属体积超过评定合格值", "360" },
            new[]{ "TB5", "E-03", "电特性", "3）改变焊接电流范围，除焊条电弧焊、钨极气体保护焊外改变电弧电压范围", "370" },
            new[]{ "TB5", "E-04", "电特性", "4）在直流电源上叠加或取消脉冲电流", "380" },
            new[]{ "TB5", "E-05", "电特性", "5）钨极的种类或直径", "390" },
            new[]{ "TB5", "E-06", "电特性", "6）从粗滴过渡、喷射过渡或脉冲过渡改变为短路过渡，或反之", "400" },
            new[]{ "TB5", "E-07", "电特性", "7）与评定值相比，改变电弧时间超过±0.1 s", "410" },
            new[]{ "TB5", "E-08", "电特性", "8）与评定值相比，改变电流超过±10%", "420" },
            new[]{ "TB5", "E-09", "电特性", "9）改变焊接电源类型", "430" },
            new[]{ "TB5", "E-10", "电特性", "10）电子束电流改变超过评定值±5%；电子束电压改变超过评定值±2%；焊接速度改变 超 过 评 定 值±2%；电子束焦点电流改变超过评定值±5%", "440" },
            new[]{ "TB5", "E-11", "电特性", "11）电子枪至工件距离改变超过评定值±5%；振荡幅度或宽度改变超过评定值±20%；电子束脉动频率相对评定值发生改变", "450" },
            new[]{ "TB5", "T-01", "技术措施", "1）从氧化焰改为还原焰，或反之", "460" },
            new[]{ "TB5", "T-02", "技术措施", "2）左焊法或右焊法", "470" },
            new[]{ "TB5", "T-03", "技术措施", "3）不摆动焊或摆动焊", "480" },
            new[]{ "TB5", "T-04", "技术措施", "4）改变焊前清理和层间清理方法", "490" },
            new[]{ "TB5", "T-05", "技术措施", "5）改变清根方法", "500" },
            new[]{ "TB5", "T-06", "技术措施", "6）机动焊、自动焊时，改变电极（焊丝、钨极）摆动幅度、频率和两端停留时间", "510" },
            new[]{ "TB5", "T-07", "技术措施", "7）改变导电嘴至工件的距离", "520" },
            new[]{ "TB5", "T-08", "技术措施", "*8）由每面多道焊改为每面单道焊", "530" },
            new[]{ "TB5", "T-09", "技术措施", "*9）机动焊、自动焊时，单丝焊改为多丝焊，或反之", "540" },
            new[]{ "TB5", "T-10", "技术措施", "10）机动焊、自动焊时，改变电极间距", "550" },
            new[]{ "TB5", "T-11", "技术措施", "11）从手工焊改为机动焊、自动焊，或反之", "560" },
            new[]{ "TB5", "T-12", "技术措施", "12）有无锤击焊缝", "570" },
            new[]{ "TB5", "T-13", "技术措施", "13）嘴孔、喷嘴尺寸", "580" },
            new[]{ "TB5", "T-14", "技术措施", "14）改变螺柱焊枪型号；与评定变化值相比，提升高度变化超过0.8 mm", "590" },
            new[]{ "TB5", "T-15", "技术措施", "15）与评定值相比，工件外表面线速度变化量大于评定值±10%", "600" },
            new[]{ "TB5", "T-16", "技术措施", "16）顶锻压力变化量大于评定值±10%", "610" },
            new[]{ "TB5", "T-17", "技术措施", "17）转动能量变化量大于评定值±10%", "620" },
            new[]{ "TB5", "T-18", "技术措施", "18）顶锻变形量变化量大于评定值±10%", "630" },
            new[]{ "TB5", "T-19", "技术措施", "19）填丝焊改为小孔焊，或反之", "640" },
            new[]{ "TB5", "T-20", "技术措施", "20）对于纯钛、钛合金和锆、锆合金，在密封室内焊接，改变为密封室外焊接", "650" },
            new[]{ "TB5", "T-21", "技术措施", "21）改变射束流轴线对工件的角度；改变焊接设备的类型；真空焊接环境压力增加超过评定值；灯丝种类、大小或外型的任何改变", "660" },
            new[]{ "TB5", "T-22", "技术措施", "22）增加饰面焊道；改变焊接设备的类型；单面焊改为双面焊，或反之", "670" },
            new[]{ "TB15", "S-01", "堆焊层厚度", "堆焊层规定厚度低于已评定最小厚度", "680" },
            new[]{ "TB15", "S-02", "母材", "改变基层材料的类别号", "690" },
            new[]{ "TB15", "S-03", "堆焊用填充金属", "1）增加或取消堆焊用附加填充金属", "700" },
            new[]{ "TB15", "S-04", "堆焊用填充金属", "2）堆焊用附加填充金属体积改变超过10%", "710" },
            new[]{ "TB15", "S-05", "堆焊用填充金属", "3）增加或取消堆焊用填充金属", "720" },
            new[]{ "TB15", "S-06", "堆焊用填充金属", "4）堆焊用填充金属在实芯焊丝、药芯焊丝、金属粉之间变更", "730" },
            new[]{ "TB15", "S-07", "堆焊用填充金属", "5）与评定值相比，送粉速率改变超过10%", "740" },
            new[]{ "TB15", "S-08", "堆焊用填充金属", "6）与评定值相比，金属粉粒度大小范围改变超过5%", "750" },
            new[]{ "TB15", "S-09", "堆焊用填充金属", "7）从均质粉改变为机械混合粉，或反之", "760" },
            new[]{ "TB15", "S-10", "堆焊用填充金属", "8）变更焊材标准型号（变更为同化学成分分类中含碳量较低的除外）", "770" },
            new[]{ "TB15", "S-11", "焊接位置", "除横焊、立焊、仰焊位置的评定各都适用于平焊位置外，改变评定合格的焊接位置", "780" },
            new[]{ "TB15", "S-12", "预热", "预热温度比评定值降低 55 ℃以上，或超过评定记录的最高层间温度", "790" },
            new[]{ "TB15", "S-13", "焊后热处理", "改变焊后热处理类别（耐蚀面层焊后热处理态改变为焊态除外），或在焊后热处理保温温度下的总时间增加超过评定值的25%", "800" },
            new[]{ "TB15", "S-14", "气体", "1）改变单一保护气体种类；从单一保护气体改变为混合保护气体，或反之；混合保护气体超出 GB/T39255 规定的公称值的制备公差范围；增加或取消保护气体［等离子弧焊按序号2）］", "810" },
            new[]{ "TB15", "S-15", "气体", "2）等离子弧气体、保护气体、送粉气体改变其单一气体类别，或改变为混合气体；从混合气体改变为单一气体；与评定值相比，等离子弧气体、送粉气体的流量变化超过10%", "820" },
            new[]{ "TB15", "S-16", "电特性", "1）变更电流的种类或极性", "830" },
            new[]{ "TB15", "S-17", "电特性", "2）堆焊首层时，焊接热输入或单位长度焊道内熔敷金属的体积增加超过评定值的10%", "840" },
            new[]{ "TB15", "S-18", "电特性", "3）与评定值相比，作用于填充丝的功率变化超过10%", "850" },
            new[]{ "TB15", "S-19", "电特性", "4）与评定值相比，等离子弧电流值或电压值变化超过10%", "860" },
            new[]{ "TB15", "S-20", "电特性", "5）堆焊首层时，堆焊电流比评定值超过10%", "870" },
            new[]{ "TB15", "S-21", "技术措施", "1）多层堆焊变更为单层堆焊，或反之", "880" },
            new[]{ "TB15", "S-22", "技术措施", "2）取消焊接熔池磁场控制", "890" },
            new[]{ "TB15", "S-23", "技术措施", "3）变更同一熔池的电极（焊丝）数量", "900" },
            new[]{ "TB15", "S-24", "技术措施", "4）与评定值相比，焊接速度范围变化超过15%", "910" },
            new[]{ "TB15", "S-25", "技术措施", "5）增加或取消等离子弧焊矩的摆动；从简谐摆动改变为等速摆动，或反之；与评定值相比，摆幅变化超过10%", "920" },
            new[]{ "TB15", "S-26", "技术措施", "6）压缩电弧从转移型变更为非转移型，或反之", "930" },
            new[]{ "TB15", "S-27", "技术措施", "7）等离子枪压缩电弧嘴孔直径改变", "940" },
            new[]{ "TB15", "S-28", "技术措施", "8）改变填充丝送入熔池部位（如通过焊矩中心，在焊矩前沿、尾部、侧边）", "950" },
        };

        /// <summary>因素×方法矩阵：rule_code, factor_code, 方法缩写, 级别。</summary>
        private static readonly string[][] RuleMatrixSeed =
        {
            new[]{ "TB5", "J-01", "EBW", "important" },
            new[]{ "TB5", "J-01", "PAW", "supplementary" },
            new[]{ "TB5", "J-01", "EGW", "supplementary" },
            new[]{ "TB5", "J-01", "OFW", "secondary" },
            new[]{ "TB5", "J-01", "SMAW", "secondary" },
            new[]{ "TB5", "J-01", "SAW", "secondary" },
            new[]{ "TB5", "J-01", "GMAW", "secondary" },
            new[]{ "TB5", "J-01", "GTAW", "secondary" },
            new[]{ "TB5", "J-01", "PAW", "secondary" },
            new[]{ "TB5", "J-01", "EGW", "secondary" },
            new[]{ "TB5", "J-02", "EBW", "important" },
            new[]{ "TB5", "J-02", "OFW", "secondary" },
            new[]{ "TB5", "J-03", "OFW", "secondary" },
            new[]{ "TB5", "J-04", "EBW", "important" },
            new[]{ "TB5", "J-04", "EGW", "supplementary" },
            new[]{ "TB5", "J-04", "OFW", "secondary" },
            new[]{ "TB5", "J-04", "SMAW", "secondary" },
            new[]{ "TB5", "J-04", "SAW", "secondary" },
            new[]{ "TB5", "J-04", "GMAW", "secondary" },
            new[]{ "TB5", "J-04", "GTAW", "secondary" },
            new[]{ "TB5", "J-04", "PAW", "secondary" },
            new[]{ "TB5", "J-04", "EGW", "secondary" },
            new[]{ "TB5", "J-05", "OFW", "secondary" },
            new[]{ "TB5", "J-05", "SMAW", "secondary" },
            new[]{ "TB5", "J-05", "SAW", "secondary" },
            new[]{ "TB5", "J-05", "GMAW", "secondary" },
            new[]{ "TB5", "J-05", "GTAW", "secondary" },
            new[]{ "TB5", "J-05", "PAW", "secondary" },
            new[]{ "TB5", "J-05", "EGW", "secondary" },
            new[]{ "TB5", "J-05", "EBW", "secondary" },
            new[]{ "TB5", "J-06", "SMAW", "secondary" },
            new[]{ "TB5", "J-06", "SAW", "secondary" },
            new[]{ "TB5", "J-06", "GMAW", "secondary" },
            new[]{ "TB5", "J-07", "EGW", "important" },
            new[]{ "TB5", "J-07", "EBW", "important" },
            new[]{ "TB5", "J-07", "SMAW", "secondary" },
            new[]{ "TB5", "J-07", "SAW", "secondary" },
            new[]{ "TB5", "J-07", "GMAW", "secondary" },
            new[]{ "TB5", "J-07", "GTAW", "secondary" },
            new[]{ "TB5", "J-07", "PAW", "secondary" },
            new[]{ "TB5", "J-08", "OFW", "important" },
            new[]{ "TB5", "J-08", "SMAW", "important" },
            new[]{ "TB5", "J-08", "SAW", "important" },
            new[]{ "TB5", "J-08", "GMAW", "important" },
            new[]{ "TB5", "J-08", "GTAW", "important" },
            new[]{ "TB5", "J-08", "PAW", "important" },
            new[]{ "TB5", "J-08", "EGW", "important" },
            new[]{ "TB5", "J-08", "SW", "important" },
            new[]{ "TB5", "J-08", "FRW", "important" },
            new[]{ "TB5", "J-08", "EBW", "important" },
            new[]{ "TB5", "J-08", "SMAW", "secondary" },
            new[]{ "TB5", "J-08", "SAW", "secondary" },
            new[]{ "TB5", "J-08", "GMAW", "secondary" },
            new[]{ "TB5", "J-08", "GTAW", "secondary" },
            new[]{ "TB5", "J-08", "PAW", "secondary" },
            new[]{ "TB5", "J-09", "EBW", "important" },
            new[]{ "TB5", "J-09", "GTAW", "secondary" },
            new[]{ "TB5", "J-09", "PAW", "secondary" },
            new[]{ "TB5", "J-10", "SW", "important" },
            new[]{ "TB5", "J-11", "SW", "important" },
            new[]{ "TB5", "J-12", "FRW", "important" },
            new[]{ "TB5", "J-13", "FRW", "important" },
            new[]{ "TB5", "J-14", "FRW", "important" },
            new[]{ "TB5", "F-01", "EBW", "important" },
            new[]{ "TB5", "F-01", "OFW", "secondary" },
            new[]{ "TB5", "F-01", "SMAW", "secondary" },
            new[]{ "TB5", "F-01", "SAW", "secondary" },
            new[]{ "TB5", "F-01", "GMAW", "secondary" },
            new[]{ "TB5", "F-01", "GTAW", "secondary" },
            new[]{ "TB5", "F-01", "PAW", "secondary" },
            new[]{ "TB5", "F-01", "EGW", "secondary" },
            new[]{ "TB5", "F-02", "SAW", "important" },
            new[]{ "TB5", "F-03", "GTAW", "important" },
            new[]{ "TB5", "F-03", "PAW", "important" },
            new[]{ "TB5", "F-03", "EBW", "important" },
            new[]{ "TB5", "F-04", "SAW", "important" },
            new[]{ "TB5", "F-04", "GMAW", "important" },
            new[]{ "TB5", "F-05", "GMAW", "important" },
            new[]{ "TB5", "F-05", "GTAW", "important" },
            new[]{ "TB5", "F-05", "PAW", "important" },
            new[]{ "TB5", "F-05", "EGW", "important" },
            new[]{ "TB5", "F-06", "GTAW", "secondary" },
            new[]{ "TB5", "F-06", "PAW", "secondary" },
            new[]{ "TB5", "P-01", "SW", "important" },
            new[]{ "TB5", "P-01", "OFW", "secondary" },
            new[]{ "TB5", "P-01", "SMAW", "secondary" },
            new[]{ "TB5", "P-01", "SAW", "secondary" },
            new[]{ "TB5", "P-01", "GMAW", "secondary" },
            new[]{ "TB5", "P-01", "GTAW", "secondary" },
            new[]{ "TB5", "P-01", "PAW", "secondary" },
            new[]{ "TB5", "P-02", "SMAW", "secondary" },
            new[]{ "TB5", "P-02", "GMAW", "secondary" },
            new[]{ "TB5", "P-02", "GTAW", "secondary" },
            new[]{ "TB5", "P-02", "PAW", "secondary" },
            new[]{ "TB5", "P-03", "SMAW", "supplementary" },
            new[]{ "TB5", "P-03", "GMAW", "supplementary" },
            new[]{ "TB5", "P-03", "GTAW", "supplementary" },
            new[]{ "TB5", "P-03", "PAW", "supplementary" },
            new[]{ "TB5", "H-01", "SMAW", "important" },
            new[]{ "TB5", "H-01", "SAW", "important" },
            new[]{ "TB5", "H-01", "GMAW", "important" },
            new[]{ "TB5", "H-01", "GTAW", "important" },
            new[]{ "TB5", "H-01", "PAW", "important" },
            new[]{ "TB5", "H-01", "EGW", "important" },
            new[]{ "TB5", "H-01", "SW", "important" },
            new[]{ "TB5", "H-01", "FRW", "important" },
            new[]{ "TB5", "H-01", "EBW", "important" },
            new[]{ "TB5", "H-01", "OFW", "secondary" },
            new[]{ "TB5", "H-02", "SMAW", "supplementary" },
            new[]{ "TB5", "H-02", "SAW", "supplementary" },
            new[]{ "TB5", "H-02", "GMAW", "supplementary" },
            new[]{ "TB5", "H-02", "GTAW", "supplementary" },
            new[]{ "TB5", "H-02", "PAW", "supplementary" },
            new[]{ "TB5", "H-03", "SMAW", "secondary" },
            new[]{ "TB5", "H-03", "SAW", "secondary" },
            new[]{ "TB5", "H-03", "GMAW", "secondary" },
            new[]{ "TB5", "G-01", "OFW", "important" },
            new[]{ "TB5", "G-02", "FRW", "important" },
            new[]{ "TB5", "G-02", "EBW", "important" },
            new[]{ "TB5", "G-03", "GMAW", "important" },
            new[]{ "TB5", "G-03", "GTAW", "important" },
            new[]{ "TB5", "G-03", "EGW", "important" },
            new[]{ "TB5", "G-03", "SW", "important" },
            new[]{ "TB5", "G-04", "GMAW", "important" },
            new[]{ "TB5", "G-04", "GTAW", "important" },
            new[]{ "TB5", "G-04", "PAW", "important" },
            new[]{ "TB5", "G-05", "GMAW", "important" },
            new[]{ "TB5", "G-05", "GTAW", "important" },
            new[]{ "TB5", "G-05", "PAW", "important" },
            new[]{ "TB5", "G-06", "PAW", "important" },
            new[]{ "TB5", "G-07", "GMAW", "secondary" },
            new[]{ "TB5", "G-07", "GTAW", "secondary" },
            new[]{ "TB5", "G-07", "EGW", "secondary" },
            new[]{ "TB5", "G-08", "GMAW", "secondary" },
            new[]{ "TB5", "G-08", "GTAW", "secondary" },
            new[]{ "TB5", "G-08", "PAW", "secondary" },
            new[]{ "TB5", "E-01", "SMAW", "important" },
            new[]{ "TB5", "E-01", "SMAW", "supplementary" },
            new[]{ "TB5", "E-01", "SAW", "supplementary" },
            new[]{ "TB5", "E-01", "GMAW", "supplementary" },
            new[]{ "TB5", "E-01", "GTAW", "supplementary" },
            new[]{ "TB5", "E-01", "PAW", "supplementary" },
            new[]{ "TB5", "E-01", "EGW", "supplementary" },
            new[]{ "TB5", "E-01", "SW", "supplementary" },
            new[]{ "TB5", "E-01", "SAW", "secondary" },
            new[]{ "TB5", "E-01", "GMAW", "secondary" },
            new[]{ "TB5", "E-01", "GTAW", "secondary" },
            new[]{ "TB5", "E-01", "PAW", "secondary" },
            new[]{ "TB5", "E-01", "SW", "secondary" },
            new[]{ "TB5", "E-02", "SMAW", "supplementary" },
            new[]{ "TB5", "E-02", "SAW", "supplementary" },
            new[]{ "TB5", "E-02", "GMAW", "supplementary" },
            new[]{ "TB5", "E-02", "GTAW", "supplementary" },
            new[]{ "TB5", "E-02", "PAW", "supplementary" },
            new[]{ "TB5", "E-02", "EGW", "supplementary" },
            new[]{ "TB5", "E-03", "SMAW", "secondary" },
            new[]{ "TB5", "E-03", "SAW", "secondary" },
            new[]{ "TB5", "E-03", "GMAW", "secondary" },
            new[]{ "TB5", "E-03", "GTAW", "secondary" },
            new[]{ "TB5", "E-03", "PAW", "secondary" },
            new[]{ "TB5", "E-03", "EGW", "secondary" },
            new[]{ "TB5", "E-04", "GTAW", "secondary" },
            new[]{ "TB5", "E-05", "GTAW", "secondary" },
            new[]{ "TB5", "E-05", "PAW", "secondary" },
            new[]{ "TB5", "E-06", "GMAW", "important" },
            new[]{ "TB5", "E-07", "SW", "important" },
            new[]{ "TB5", "E-08", "SW", "important" },
            new[]{ "TB5", "E-09", "SW", "important" },
            new[]{ "TB5", "E-10", "EBW", "important" },
            new[]{ "TB5", "E-11", "EBW", "important" },
            new[]{ "TB5", "T-01", "OFW", "secondary" },
            new[]{ "TB5", "T-02", "OFW", "secondary" },
            new[]{ "TB5", "T-03", "OFW", "secondary" },
            new[]{ "TB5", "T-03", "SMAW", "secondary" },
            new[]{ "TB5", "T-03", "SAW", "secondary" },
            new[]{ "TB5", "T-03", "GMAW", "secondary" },
            new[]{ "TB5", "T-03", "GTAW", "secondary" },
            new[]{ "TB5", "T-03", "PAW", "secondary" },
            new[]{ "TB5", "T-04", "OFW", "secondary" },
            new[]{ "TB5", "T-04", "SMAW", "secondary" },
            new[]{ "TB5", "T-04", "SAW", "secondary" },
            new[]{ "TB5", "T-04", "GMAW", "secondary" },
            new[]{ "TB5", "T-04", "GTAW", "secondary" },
            new[]{ "TB5", "T-04", "PAW", "secondary" },
            new[]{ "TB5", "T-04", "EGW", "secondary" },
            new[]{ "TB5", "T-04", "EBW", "secondary" },
            new[]{ "TB5", "T-05", "SMAW", "secondary" },
            new[]{ "TB5", "T-05", "SAW", "secondary" },
            new[]{ "TB5", "T-05", "GMAW", "secondary" },
            new[]{ "TB5", "T-05", "GTAW", "secondary" },
            new[]{ "TB5", "T-05", "PAW", "secondary" },
            new[]{ "TB5", "T-06", "EBW", "important" },
            new[]{ "TB5", "T-06", "SAW", "secondary" },
            new[]{ "TB5", "T-06", "GMAW", "secondary" },
            new[]{ "TB5", "T-06", "GTAW", "secondary" },
            new[]{ "TB5", "T-06", "PAW", "secondary" },
            new[]{ "TB5", "T-06", "EGW", "secondary" },
            new[]{ "TB5", "T-07", "SAW", "secondary" },
            new[]{ "TB5", "T-07", "GMAW", "secondary" },
            new[]{ "TB5", "T-07", "EGW", "secondary" },
            new[]{ "TB5", "T-08", "SMAW", "supplementary" },
            new[]{ "TB5", "T-08", "SAW", "supplementary" },
            new[]{ "TB5", "T-08", "GMAW", "supplementary" },
            new[]{ "TB5", "T-08", "GTAW", "supplementary" },
            new[]{ "TB5", "T-08", "PAW", "supplementary" },
            new[]{ "TB5", "T-08", "SMAW", "secondary" },
            new[]{ "TB5", "T-08", "SAW", "secondary" },
            new[]{ "TB5", "T-08", "GMAW", "secondary" },
            new[]{ "TB5", "T-08", "GTAW", "secondary" },
            new[]{ "TB5", "T-08", "PAW", "secondary" },
            new[]{ "TB5", "T-09", "SAW", "supplementary" },
            new[]{ "TB5", "T-09", "GMAW", "supplementary" },
            new[]{ "TB5", "T-09", "GTAW", "supplementary" },
            new[]{ "TB5", "T-09", "PAW", "supplementary" },
            new[]{ "TB5", "T-09", "EGW", "supplementary" },
            new[]{ "TB5", "T-09", "SAW", "secondary" },
            new[]{ "TB5", "T-09", "GMAW", "secondary" },
            new[]{ "TB5", "T-09", "GTAW", "secondary" },
            new[]{ "TB5", "T-09", "PAW", "secondary" },
            new[]{ "TB5", "T-10", "SAW", "secondary" },
            new[]{ "TB5", "T-10", "GMAW", "secondary" },
            new[]{ "TB5", "T-10", "GTAW", "secondary" },
            new[]{ "TB5", "T-10", "PAW", "secondary" },
            new[]{ "TB5", "T-10", "EGW", "secondary" },
            new[]{ "TB5", "T-11", "SMAW", "secondary" },
            new[]{ "TB5", "T-11", "SAW", "secondary" },
            new[]{ "TB5", "T-11", "GMAW", "secondary" },
            new[]{ "TB5", "T-11", "GTAW", "secondary" },
            new[]{ "TB5", "T-12", "OFW", "secondary" },
            new[]{ "TB5", "T-12", "SMAW", "secondary" },
            new[]{ "TB5", "T-12", "SAW", "secondary" },
            new[]{ "TB5", "T-12", "GMAW", "secondary" },
            new[]{ "TB5", "T-12", "GTAW", "secondary" },
            new[]{ "TB5", "T-12", "PAW", "secondary" },
            new[]{ "TB5", "T-12", "EGW", "secondary" },
            new[]{ "TB5", "T-13", "GMAW", "secondary" },
            new[]{ "TB5", "T-13", "GTAW", "secondary" },
            new[]{ "TB5", "T-13", "PAW", "secondary" },
            new[]{ "TB5", "T-14", "SW", "important" },
            new[]{ "TB5", "T-15", "FRW", "important" },
            new[]{ "TB5", "T-16", "FRW", "important" },
            new[]{ "TB5", "T-17", "FRW", "important" },
            new[]{ "TB5", "T-18", "FRW", "important" },
            new[]{ "TB5", "T-19", "PAW", "important" },
            new[]{ "TB5", "T-20", "GTAW", "important" },
            new[]{ "TB5", "T-20", "PAW", "important" },
            new[]{ "TB5", "T-20", "EBW", "important" },
            new[]{ "TB5", "T-21", "EBW", "important" },
            new[]{ "TB5", "T-22", "EBW", "important" },
            new[]{ "TB15", "S-01", "SMAW", "review" },
            new[]{ "TB15", "S-01", "SAW", "review" },
            new[]{ "TB15", "S-01", "GMAW", "review" },
            new[]{ "TB15", "S-01", "GTAW", "review" },
            new[]{ "TB15", "S-01", "ESW", "review" },
            new[]{ "TB15", "S-01", "PAW", "review" },
            new[]{ "TB15", "S-02", "SMAW", "review" },
            new[]{ "TB15", "S-02", "SAW", "review" },
            new[]{ "TB15", "S-02", "GMAW", "review" },
            new[]{ "TB15", "S-02", "GTAW", "review" },
            new[]{ "TB15", "S-02", "ESW", "review" },
            new[]{ "TB15", "S-02", "PAW", "review" },
            new[]{ "TB15", "S-03", "SAW", "review" },
            new[]{ "TB15", "S-03", "GMAW", "review" },
            new[]{ "TB15", "S-03", "ESW", "review" },
            new[]{ "TB15", "S-04", "SAW", "review" },
            new[]{ "TB15", "S-04", "GMAW", "review" },
            new[]{ "TB15", "S-04", "ESW", "review" },
            new[]{ "TB15", "S-05", "GTAW", "review" },
            new[]{ "TB15", "S-05", "PAW", "review" },
            new[]{ "TB15", "S-06", "GMAW", "review" },
            new[]{ "TB15", "S-06", "GTAW", "review" },
            new[]{ "TB15", "S-06", "PAW", "review" },
            new[]{ "TB15", "S-07", "PAW", "review" },
            new[]{ "TB15", "S-08", "PAW", "review" },
            new[]{ "TB15", "S-09", "PAW", "review" },
            new[]{ "TB15", "S-10", "SMAW", "review" },
            new[]{ "TB15", "S-10", "SAW", "review" },
            new[]{ "TB15", "S-10", "GMAW", "review" },
            new[]{ "TB15", "S-10", "GTAW", "review" },
            new[]{ "TB15", "S-10", "ESW", "review" },
            new[]{ "TB15", "S-10", "PAW", "review" },
            new[]{ "TB15", "S-11", "SMAW", "review" },
            new[]{ "TB15", "S-11", "SAW", "review" },
            new[]{ "TB15", "S-11", "GMAW", "review" },
            new[]{ "TB15", "S-11", "GTAW", "review" },
            new[]{ "TB15", "S-11", "ESW", "review" },
            new[]{ "TB15", "S-11", "PAW", "review" },
            new[]{ "TB15", "S-12", "SMAW", "review" },
            new[]{ "TB15", "S-12", "SAW", "review" },
            new[]{ "TB15", "S-12", "GMAW", "review" },
            new[]{ "TB15", "S-12", "GTAW", "review" },
            new[]{ "TB15", "S-12", "ESW", "review" },
            new[]{ "TB15", "S-12", "PAW", "review" },
            new[]{ "TB15", "S-13", "SMAW", "review" },
            new[]{ "TB15", "S-13", "SAW", "review" },
            new[]{ "TB15", "S-13", "GMAW", "review" },
            new[]{ "TB15", "S-13", "GTAW", "review" },
            new[]{ "TB15", "S-13", "ESW", "review" },
            new[]{ "TB15", "S-13", "PAW", "review" },
            new[]{ "TB15", "S-14", "GMAW", "review" },
            new[]{ "TB15", "S-14", "GTAW", "review" },
            new[]{ "TB15", "S-15", "PAW", "review" },
            new[]{ "TB15", "S-16", "SMAW", "review" },
            new[]{ "TB15", "S-16", "SAW", "review" },
            new[]{ "TB15", "S-16", "GMAW", "review" },
            new[]{ "TB15", "S-16", "GTAW", "review" },
            new[]{ "TB15", "S-16", "ESW", "review" },
            new[]{ "TB15", "S-16", "PAW", "review" },
            new[]{ "TB15", "S-17", "SAW", "review" },
            new[]{ "TB15", "S-17", "GMAW", "review" },
            new[]{ "TB15", "S-17", "GTAW", "review" },
            new[]{ "TB15", "S-17", "ESW", "review" },
            new[]{ "TB15", "S-18", "GTAW", "review" },
            new[]{ "TB15", "S-18", "PAW", "review" },
            new[]{ "TB15", "S-19", "PAW", "review" },
            new[]{ "TB15", "S-20", "SMAW", "review" },
            new[]{ "TB15", "S-20", "GTAW", "review" },
            new[]{ "TB15", "S-20", "PAW", "review" },
            new[]{ "TB15", "S-21", "SMAW", "review" },
            new[]{ "TB15", "S-21", "SAW", "review" },
            new[]{ "TB15", "S-21", "GMAW", "review" },
            new[]{ "TB15", "S-21", "GTAW", "review" },
            new[]{ "TB15", "S-21", "ESW", "review" },
            new[]{ "TB15", "S-21", "PAW", "review" },
            new[]{ "TB15", "S-22", "SAW", "review" },
            new[]{ "TB15", "S-22", "ESW", "review" },
            new[]{ "TB15", "S-23", "SAW", "review" },
            new[]{ "TB15", "S-23", "GMAW", "review" },
            new[]{ "TB15", "S-23", "ESW", "review" },
            new[]{ "TB15", "S-24", "PAW", "review" },
            new[]{ "TB15", "S-25", "PAW", "review" },
            new[]{ "TB15", "S-26", "PAW", "review" },
            new[]{ "TB15", "S-27", "PAW", "review" },
            new[]{ "TB15", "S-28", "PAW", "review" },
        };

        /// <summary>规则库（表5/表15 专用评定因素）播种。只由 <see cref="Initialize"/> 的首次播种调用。</summary>
        private static void SeedRules(SqliteConnection conn, SqliteTransaction tran)
        {
            InsertRows(conn, tran,
                "INSERT INTO rule_set (rule_code,name,clause_no) VALUES (@a,@b,@c)", RuleSetSeed);
            InsertRows(conn, tran,
                "INSERT INTO rule_process (abbr,name_cn,is_table5,is_table15,sort_no) VALUES (@a,@b,@c,@d,@e)", RuleProcessSeed);
            InsertRows(conn, tran,
                "INSERT INTO rule_factor (rule_code,factor_code,category,name_text,sort_no) VALUES (@a,@b,@c,@d,@e)", RuleFactorSeed);
            InsertRows(conn, tran,
                "INSERT INTO rule_factor_process (rule_code,factor_code,process_abbr,level) VALUES (@a,@b,@c,@d)", RuleMatrixSeed);
        }

        /// <summary>
        /// 参考数据播种：热处理状态 / 焊接位置 / 保护气体。
        /// 直接遍历 Domain 的 <see cref="WpqReferenceData"/>，不在 SQL 里另抄一份名单。
        /// </summary>
        private static void SeedReferenceData(SqliteConnection conn, SqliteTransaction tran)
        {
            int i = 0;
            foreach (var p in WpqReferenceData.PwhtStates)
            {
                using (var cmd = CreateCommand(conn, tran))
                {
                    cmd.CommandText = "INSERT INTO pwht_states (code,name,short_name,note,sort_no) VALUES (@c,@n,@s,@o,@k)";
                    cmd.Parameters.AddWithValue("@c", p.Code);
                    cmd.Parameters.AddWithValue("@n", p.Name);
                    cmd.Parameters.AddWithValue("@s", (object)p.ShortName ?? DBNull.Value);
                    cmd.Parameters.AddWithValue("@o", (object)p.Note ?? DBNull.Value);
                    cmd.Parameters.AddWithValue("@k", (i += 10));
                    cmd.ExecuteNonQuery();
                }
            }

            foreach (var w in WpqReferenceData.WeldPositions)
            {
                using (var cmd = CreateCommand(conn, tran))
                {
                    cmd.CommandText = "INSERT INTO weld_positions (code,name,group_name,note,sort_no) VALUES (@c,@n,@g,@o,@k)";
                    cmd.Parameters.AddWithValue("@c", w.Code);
                    cmd.Parameters.AddWithValue("@n", w.Name);
                    cmd.Parameters.AddWithValue("@g", (object)w.Group ?? DBNull.Value);
                    cmd.Parameters.AddWithValue("@o", (object)w.Note ?? DBNull.Value);
                    cmd.Parameters.AddWithValue("@k", w.SortNo);
                    cmd.ExecuteNonQuery();
                }
            }

            i = 0;
            foreach (var g in WpqReferenceData.GrooveTypes)
            {
                using (var cmd = CreateCommand(conn, tran))
                {
                    cmd.CommandText = "INSERT INTO groove_types (code,name,sort_no) VALUES (@c,@n,@k)";
                    cmd.Parameters.AddWithValue("@c", g.Code);
                    cmd.Parameters.AddWithValue("@n", (object)g.Name ?? DBNull.Value);
                    cmd.Parameters.AddWithValue("@k", (i += 10));
                    cmd.ExecuteNonQuery();
                }
            }

            i = 0;
            foreach (var g in WpqReferenceData.ShieldingGases)
            {
                using (var cmd = CreateCommand(conn, tran))
                {
                    cmd.CommandText = "INSERT INTO shielding_gases (code,name,gas_kind,standard,sort_no) VALUES (@c,@n,@k,@s,@o)";
                    cmd.Parameters.AddWithValue("@c", g.Code);
                    cmd.Parameters.AddWithValue("@n", g.Name);
                    cmd.Parameters.AddWithValue("@k", (object)g.Kind ?? DBNull.Value);
                    cmd.Parameters.AddWithValue("@s", (object)g.Standard ?? DBNull.Value);
                    cmd.Parameters.AddWithValue("@o", (i += 10));
                    cmd.ExecuteNonQuery();
                }
            }
        }

        /// <summary>按二维字符串数组批量插行（列名固定 @a..@f）。</summary>
        private static void InsertRows(SqliteConnection conn, SqliteTransaction tran, string sql, string[][] rows)
        {
            string[] names = { "@a", "@b", "@c", "@d", "@e", "@f" };
            foreach (var row in rows)
            {
                using (var cmd = CreateCommand(conn, tran))
                {
                    cmd.CommandText = sql;
                    for (int i = 0; i < row.Length; i++)
                        cmd.Parameters.AddWithValue(names[i], row[i]);
                    cmd.ExecuteNonQuery();
                }
            }
        }

        private static void SeedBaseData(SqliteConnection conn, SqliteTransaction tran)
        {
                // 插入焊接方法 (标准5.1.1)
                string[] methods = {
                    "('气焊','OFW','气焊方法',1,1,1,0)",
                    "('焊条电弧焊','SMAW','焊条电弧焊方法',1,1,1,0)",
                    "('埋弧焊','SAW','埋弧焊方法',1,1,1,0)",
                    "('钨极气体保护焊','GTAW','TIG焊方法',1,1,1,0)",
                    "('熔化极气体保护焊','GMAW','MIG/MAG焊方法(含药芯焊丝电弧焊FCAW)',1,1,1,0)",
                    "('电渣焊','ESW','电渣焊方法',1,1,0,0)",
                    "('等离子弧焊','PAW','等离子弧焊方法',1,1,1,0)",
                    "('摩擦焊','FRW','摩擦焊方法',1,0,0,0)",
                    "('气电立焊','EGW','气电立焊方法',1,0,0,0)",
                    "('螺柱电弧焊','SW','螺柱电弧焊方法',0,0,0,1)",
                    "('电子束焊','EBW','电子束焊方法',1,0,0,0)"
                };

                foreach (var m in methods)
                {
                    using (var cmd = CreateCommand(conn, tran))
                    {
                        cmd.CommandText = $"INSERT INTO welding_methods (name, abbreviation, description, applicable_to_butt_weld, applicable_to_fillet_weld, applicable_to_surfacing, applicable_to_stud_weld) VALUES {m}";
                        cmd.ExecuteNonQuery();
                    }
                }

                // 插入常用母材(标准表1 - 主要类别示例)
                // 字段顺序: grade, category_code, group_code, standard, tensile_strength_min, uns
                // 说明: uns 为 UNS/统一数字代号；国产碳钢、低合金钢（GB 独有牌号）无对应代号时置 NULL
                string[] baseMetals = {
                    "('10','Fe-1','Fe-1-1','GB/T 699，GB/T 711，GB/T 3087，GB/T 6479，GB/T 8163，GB/T 9948，NB/T 47019.2',NULL,NULL)",
                    "('15','Fe-1','Fe-1-1','GB/T 711，GB/T 13237',NULL,NULL)",
                    "('20','Fe-1','Fe-1-1','GB/T 699，GB/T 711，GB/T 3087，GB/T 6479，GB/T 8163，GB/T 9948，GB/T 13237，NB/T 47008，NB/T 47019.2',NULL,NULL)",
                    "('20G','Fe-1','Fe-1-1','GB/T 5310',NULL,NULL)",
                    "('Q195','Fe-1','Fe-1-1','GB/T 700，GB/T 3091',NULL,NULL)",
                    "('Q215A','Fe-1','Fe-1-1','GB/T 700，GB/T 3091，GB/T 3274',NULL,NULL)",
                    "('Q215B','Fe-1','Fe-1-1','GB/T 700，GB/T 3091，GB/T 3274',NULL,NULL)",
                    "('Q235AF','Fe-1','Fe-1-1','G/TT 700，GB/T 3274',NULL,NULL)",
                    "('Q235A','Fe-1','Fe-1-1','GB/T 700，GB/T 3091，GB/T 3274',NULL,NULL)",
                    "('Q235B','Fe-1','Fe-1-1','GB/T 700，GB/T 3091，GB/T 3274',NULL,NULL)",
                    "('Q235C','Fe-1','Fe-1-1','GB/T 700，GB/T 3274',NULL,NULL)",
                    "('Q235D','Fe-1','Fe-1-1','GB/T 700，GB/T 3274',NULL,NULL)",
                    "('Q245R','Fe-1','Fe-1-1','GB/T 713',NULL,NULL)",
                    "('Q275A','Fe-1','Fe-1-1','GB/T 700',NULL,NULL)",
                    "('Q275B','Fe-1','Fe-1-1','GB/T 700',NULL,NULL)",
                    "('10MnG','Fe-1','Fe-1-1','GB/T 18984',NULL,NULL)",
                    "('20MnG','Fe-1','Fe-1-1','GB/T 5310',NULL,NULL)",
                    "('L175/A25','Fe-1','Fe-1-1','GB/T 9711',NULL,NULL)",
                    "('L175P/A25P','Fe-1','Fe-1-1','GB/T 9711',NULL,NULL)",
                    "('L210/A','Fe-1','Fe-1-1','GB/T 9711',NULL,NULL)",
                    "('L245/B','Fe-1','Fe-1-1','GB/T 9711',NULL,NULL)",
                    "('L245N/BN','Fe-1','Fe-1-1','GB/T 9711',NULL,NULL)",
                    "('L245R/ BR','Fe-1','Fe-1-1','GB/T 9711',NULL,NULL)",
                    "('L245Q/BQ','Fe-1','Fe-1-1','GB/T 9711',NULL,NULL)",
                    "('L245M/BM','Fe-1','Fe-1-1','GB/T 9711',NULL,NULL)",
                    "('L290','Fe-1','Fe-1-1','GB/T 9711，GB/T 29168.2，GB/T 34275',NULL,NULL)",
                    "('L290N','Fe-1','Fe-1-1','GB/T 9711，GB/T 34275',NULL,NULL)",
                    "('L290Q','Fe-1','Fe-1-1','GB/T 9711，GB/T 34275',NULL,NULL)",
                    "('L290M','Fe-1','Fe-1-1','GB/T 9711，GB/T 34275',NULL,NULL)",
                    "('F290','Fe-1','Fe-1-1','GB/T 29168.3',NULL,NULL)",
                    "('WCA','Fe-1','Fe-1-1','GB/T 12229',NULL,NULL)",
                    "('ZG 200-400','Fe-1','Fe-1-1','GB/T 11352',NULL,NULL)",
                    "('CF370','Fe-1','Fe-1-1','GB/T 13401',NULL,NULL)",
                    "('CF415','Fe-1','Fe-1-1','GB/T 13401',NULL,NULL)",
                    "('CF415K','Fe-1','Fe-1-1','GB/T 13401',NULL,NULL)",
                    "('LF415K1','Fe-1','Fe-1-1','GB/T 13401',NULL,NULL)",
                    "('LF415K2','Fe-1','Fe-1-1','GB/T 13401',NULL,NULL)",
                    "('25','Fe-1','Fe-1-2','GB/T 699，GB/T 12228',NULL,NULL)",
                    "('Q345R','Fe-1','Fe-1-2','GB/T 713',NULL,NULL)",
                    "('Q345A','Fe-1','Fe-1-2','GB/T 3091，GB/T 8163',NULL,NULL)",
                    "('Q345B','Fe-1','Fe-1-2','GB/T 3091，GB/T 6479，GB/T 8163，NB/T 47019.2',NULL,NULL)",
                    "('Q345C','Fe-1','Fe-1-2','GB/T 6479，GB/T 8163，NB/T 47019.2',NULL,NULL)",
                    "('Q345D','Fe-1','Fe-1-2','GB/T 6479，GB/T 8163，NB/T 47019.2',NULL,NULL)",
                    "('Q345E','Fe-1','Fe-1-2','GB/T 6479，GB/T 8163',NULL,NULL)",
                    "('GB/SA 516 Gr70','Fe-1','Fe-1-2','GB/T 150.2',NULL,NULL)",
                    "('GB/SA 537 Cl1','Fe-1','Fe-1-2','GB/T 150.2',NULL,NULL)",
                    "('Q355B','Fe-1','Fe-1-2','GB/T 1591',NULL,NULL)",
                    "('Q355C','Fe-1','Fe-1-2','GB/T 1591',NULL,NULL)",
                    "('Q355D','Fe-1','Fe-1-2','GB/T 1591',NULL,NULL)",
                    "('09MnD','Fe-1','Fe-1-2','GB/T 150.2',NULL,NULL)",
                    "('16Mn','Fe-1','Fe-1-2','NB/T 47008',NULL,NULL)",
                    "('25MnG','Fe-1','Fe-1-2','GB/T 5310',NULL,NULL)",
                    "('16MnD','Fe-1','Fe-1-2','NB/T 47009',NULL,NULL)",
                    "('16MnDR','Fe-1','Fe-1-2','GB/T 3531',NULL,NULL)",
                    "('16MnDG','Fe-1','Fe-1-2','GB/T 18984',NULL,NULL)",
                    "('15MnNiDR','Fe-1','Fe-1-2','GB/T 3531',NULL,NULL)",
                    "('09Mn2VDG','Fe-1','Fe-1-2','GB/T 18984',NULL,NULL)",
                    "('09MnNiDR','Fe-1','Fe-1-2','GB/T 3531',NULL,NULL)",
                    "('09MnNiD','Fe-1','Fe-1-2','NB/T 47009',NULL,NULL)",
                    "('Q390A','Fe-1','Fe-1-2','GB/T 8163',NULL,NULL)",
                    "('Q390B','Fe-1','Fe-1-2','GB/T 1591，GB/T 8163',NULL,NULL)",
                    "('Q390C','Fe-1','Fe-1-2','GB/T 1591，GB/T 8163',NULL,NULL)",
                    "('Q390D','Fe-1','Fe-1-2','GB/T 1591，GB/T 8163',NULL,NULL)",
                    "('Q390E','Fe-1','Fe-1-2','GB/T 1591，GB/T 8163',NULL,NULL)",
                    "('L320','Fe-1','Fe-1-2','GB/T 9711，GB/T 29168.2',NULL,NULL)",
                    "('L320N','Fe-1','Fe-1-2','GB/T 9711',NULL,NULL)",
                    "('L320Q','Fe-1','Fe-1-2','GB/T 9711',NULL,NULL)",
                    "('L320M','Fe-1','Fe-1-2','GB/T 9711',NULL,NULL)",
                    "('L360','Fe-1','Fe-1-2','GB/T 9711，GB/T 29168.2，GB/T 34275',NULL,NULL)",
                    "('L360N','Fe-1','Fe-1-2','GB/T 9711，GB/T 34275',NULL,NULL)",
                    "('L360Q','Fe-1','Fe-1-2','GB/T 9711，GB/T 34275',NULL,NULL)",
                    "('L360M','Fe-1','Fe-1-2','GB/T 9711，GB/T 34275',NULL,NULL)",
                    "('L390','Fe-1','Fe-1-2','GB/T 9711，GB/T 34275',NULL,NULL)",
                    "('L390N','Fe-1','Fe-1-2','GB/T 9711，GB/T 34275',NULL,NULL)",
                    "('L390Q','Fe-1','Fe-1-2','GB/T 9711，GB/T 34275',NULL,NULL)",
                    "('L390M','Fe-1','Fe-1-2','GB/T 9711，GB/T 34275',NULL,NULL)",
                    "('CF485','Fe-1','Fe-1-2','GB/T 13401',NULL,NULL)",
                    "('CF485K','Fe-1','Fe-1-2','GB/T 13401',NULL,NULL)",
                    "('LF485K2','Fe-1','Fe-1-2','GB/T 13401',NULL,NULL)",
                    "('ZG 230-450','Fe-1','Fe-1-2','GB/T 11352',NULL,NULL)",
                    "('ZG18','Fe-1','Fe-1-2','GB/T 16253',NULL,NULL)",
                    "('WCB','Fe-1','Fe-1-2','GB/T 12229',NULL,NULL)",
                    "('WCC','Fe-1','Fe-1-2','GB/T 12229',NULL,NULL)",
                    "('A105','Fe-1','Fe-1-2','GB/T 12228',NULL,NULL)",
                    "('F360','Fe-1','Fe-1-2','GB/T 29168.3',NULL,NULL)",
                    "('Q370R','Fe-1','Fe-1-3','GB/T 713',NULL,NULL)",
                    "('15MnNiNbDR','Fe-1','Fe-1-3','GB/T 3531',NULL,NULL)",
                    "('Q420R','Fe-1','Fe-1-3','GB/T 713',NULL,NULL)",
                    "('Q420A','Fe-1','Fe-1-3','GB/T 8163',NULL,NULL)",
                    "('Q420B','Fe-1','Fe-1-3','GB/T 1591，GB/T 8163',NULL,NULL)",
                    "('Q420C','Fe-1','Fe-1-3','GB/T 1591，GB/T 8163',NULL,NULL)",
                    "('Q420D','Fe-1','Fe-1-3','GB/T 8163',NULL,NULL)",
                    "('Q420E','Fe-1','Fe-1-3','GB/T 8163',NULL,NULL)",
                    "('Q460C','Fe-1','Fe-1-3','GB/T 1591，GB/T 8163',NULL,NULL)",
                    "('Q460D','Fe-1','Fe-1-3','GB/T 8163',NULL,NULL)",
                    "('Q460E','Fe-1','Fe-1-3','GB/T 8163',NULL,NULL)",
                    "('L415','Fe-1','Fe-1-3','GB/T 9711，GB/T 29168.2，GB/T 34275',NULL,NULL)",
                    "('L415M','Fe-1','Fe-1-3','GB/T 9711，GB/T 34275',NULL,NULL)",
                    "('L415N','Fe-1','Fe-1-3','GB/T 9711，GB/T 34275',NULL,NULL)",
                    "('L415Q','Fe-1','Fe-1-3','GB/T 9711，GB/T 34275',NULL,NULL)",
                    "('L450','Fe-1','Fe-1-3','GB/T 9711，GB/T 29168.2，GB/T 34275',NULL,NULL)",
                    "('L450M','Fe-1','Fe-1-3','GB/T 9711，GB/T 34275',NULL,NULL)",
                    "('L450Q','Fe-1','Fe-1-3','GB/T 9711，GB/T 34275',NULL,NULL)",
                    "('L485','Fe-1','Fe-1-3','GB/T 9711，GB/T 29168.2，GB/T 34275',NULL,NULL)",
                    "('L485M','Fe-1','Fe-1-3','GB/T 9711，GB/T 34275',NULL,NULL)",
                    "('L485Q','Fe-1','Fe-1-3','GB/T 9711，GB/T 34275',NULL,NULL)",
                    "('F415','Fe-1','Fe-1-3','GB/T 29168.3',NULL,NULL)",
                    "('F450','Fe-1','Fe-1-3','GB/T 29168.3',NULL,NULL)",
                    "('F485','Fe-1','Fe-1-3','GB/T 29168.3',NULL,NULL)",
                    "('07MnMoVR','Fe-1','Fe-1-4','GB/T 19189',NULL,NULL)",
                    "('07MnNiVDR','Fe-1','Fe-1-4','GB/T 19189',NULL,NULL)",
                    "('07MnNiMoDR','Fe-1','Fe-1-4','GB/T 19189',NULL,NULL)",
                    "('12MnNiVR','Fe-1','Fe-1-4','GB/T 19189',NULL,NULL)",
                    "('08MnNiMoVD','Fe-1','Fe-1-4','NB/T 47009',NULL,NULL)",
                    "('10Ni3MoVD','Fe-1','Fe-1-4','NB/T 47009',NULL,NULL)",
                    "('L555','Fe-1','Fe-1-4','GB/T 9711，GB/T 29168.2，GB/T 34275',NULL,NULL)",
                    "('L555M','Fe-1','Fe-1-4','GB/T 9711，GB/T 34275',NULL,NULL)",
                    "('L555Q','Fe-1','Fe-1-4','GB/T 9711，GB/T 34275',NULL,NULL)",
                    "('F555','Fe-1','Fe-1-4','GB/T 29168.3',NULL,NULL)",
                    "('15MoG','Fe-3','Fe-3-1','GB/T 5310',NULL,NULL)",
                    "('20MoG','Fe-3','Fe-3-1','GB/T 5310',NULL,NULL)",
                    "('12CrMo','Fe-3','Fe-3-1','GB/T 6479，GB/T 9948，NB/T 47008，NB/T 47019.2',NULL,NULL)",
                    "('12CrMoG','Fe-3','Fe-3-1','GB/T 5310',NULL,NULL)",
                    "('20MnMo','Fe-3','Fe-3-2','NB/T 47008',NULL,NULL)",
                    "('20MnMoD','Fe-3','Fe-3-2','NB/T 47009',NULL,NULL)",
                    "('10MoWVNb','Fe-3','Fe-3-2','GB/T 6479，GB/T 13401',NULL,NULL)",
                    "('12SiMoVNb','Fe-3','Fe-3-2','GB/T 6479',NULL,NULL)",
                    "('13MnNiMoR','Fe-3','Fe-3-3','GB/T 713',NULL,NULL)",
                    "('18MnMoNbR','Fe-3','Fe-3-3','GB/T 713',NULL,NULL)",
                    "('20MnNiMo','Fe-3','Fe-3-3','NB/T 47008',NULL,NULL)",
                    "('20MnMoNb','Fe-3','Fe-3-3','NB/T 47008',NULL,NULL)",
                    "('15NiCuMoNb','Fe-3','Fe-3-3','NB/T 47008',NULL,NULL)",
                    "('15Ni1MnMoNbCu','Fe-3','Fe-3-3','GB',NULL,NULL)",
                    "('09CrCuSb','Fe-4','Fe-4-1','GB/T 150.2，NB/T 47008，NB/T 47019.2，NB/T 47019.3',NULL,NULL)",
                    "('12Cr1Mo','Fe-4','Fe-4-4','GB/T 9948',NULL,NULL)",
                    "('14Cr1Mo','Fe-4','Fe-4-4','NB/T 47008',NULL,NULL)",
                    "('14Cr1MoR','Fe-4','Fe-4-4','GB/T 713',NULL,NULL)",
                    "('15CrMo','Fe-4','Fe-4-4','GB/T 3077，GB/T 6479，GB/T 9948，NB/T 47008，NB/T 47019.2',NULL,NULL)",
                    "('15CrMoG','Fe-4','Fe-4-4','GB/T 5310，NB/T 47019.3',NULL,NULL)",
                    "('15CrMoR','Fe-4','Fe-4-4','GB/T 713，GB/T 13401',NULL,NULL)",
                    "('GB/SA 387 Gr12 Cl2','Fe-4','Fe-4-4','GB/T 150.2',NULL,NULL)",
                    "('ZG 18CrMo','Fe-4','Fe-4-4','GB/T 16253',NULL,NULL)",
                    "('ZG 20CrMo','Fe-4','Fe-4-4','JB/T 9625，JB/T 10087',NULL,NULL)",
                    "('AF11','Fe-4','Fe-4-4','GB/T 13401',NULL,NULL)",
                    "('AF11G','Fe-4','Fe-4-4','GB/T 13401',NULL,NULL)",
                    "('AF12','Fe-4','Fe-4-4','GB/T 13401',NULL,NULL)",
                    "('AF12G','Fe-4','Fe-4-4','GB/T 13401',NULL,NULL)",
                    "('12Cr1MoV','Fe-4','Fe-4-2','GB/T 3077，GB/T 9948，NB/T 47008',NULL,NULL)",
                    "('12Cr1MoVG','Fe-4','Fe-4-4','GB/T 5310，NB/T 47019.3',NULL,NULL)",
                    "('12Cr1MoVR','Fe-4','Fe-4-4','GB/T 713',NULL,NULL)",
                    "('AF14','Fe-4','Fe-4-4','GB/T 13401',NULL,NULL)",
                    "('ZG 15Cr1Mo1V','Fe-4','Fe-4-4','JB/T 9625，JB/T 10087',NULL,NULL)",
                    "('ZG 20CrMoV','Fe-4','Fe-4-4','JB/T 9625，JB/T 10087',NULL,NULL)",
                    "('08Cr2A1Mo','Fe-5A','—','GB/T 150.2，NB/T 47019.2',NULL,NULL)",
                    "('07Cr2A1MoR','Fe-5A','—','GB/T 713',NULL,NULL)",
                    "('12Cr2Mo','Fe-5A','—','GB/T 6479，GB/T 13401，GB/T 9948',NULL,NULL)",
                    "('12Cr2MoG','Fe-5A','—','GB/T 5310，GB/T 13401，NB/T 47019.3',NULL,NULL)",
                    "('12Cr2Mo1','Fe-5A','—','NB/T 47008，NB/T 47019.2',NULL,NULL)",
                    "('12Cr2Mo1R','Fe-5A','—','GB/T 713，GB/T 13401',NULL,NULL)",
                    "('07Cr2MoW2VNbB','Fe-5A','—','GB/T 5310，GB/T 13401，NB/T 47019.3',NULL,NULL)",
                    "('AF22','Fe-5A','—','GB/T 13401',NULL,NULL)",
                    "('AF22G','Fe-5A','—','GB/T 13401',NULL,NULL)",
                    "('ZG 17Cr2Mo','Fe-5A','—','GB/T 16253',NULL,NULL)",
                    "('12Cr5Mo','Fe-5B','Fe-5B-1','GB/T 6479，NB/T 47008',NULL,NULL)",
                    "('12Cr5MoI','Fe-5B','Fe-5B-1','GB/T 9948，NB/T 47019.2',NULL,NULL)",
                    "('12Cr5MoNT','Fe-5B','Fe-5B-1','GB/T 9948，NB/T 47019.2',NULL,NULL)",
                    "('AF5','Fe-5B','Fe-5B-1','GB/T 13401',NULL,NULL)",
                    "('AF5G','Fe-5B','Fe-5B-1','GB/T 13401',NULL,NULL)",
                    "('ZG 16Cr5Mo','Fe-5B','Fe-5B-1','GB/T 16253',NULL,NULL)",
                    "('10Cr9Mo1VNbN','Fe-5B','Fe-5B-2','GB/T 5310，NB/T 47008，NB/T 47019.2',NULL,NULL)",
                    "('10Cr9MoW2VNbBN','Fe-5B','Fe-5B-2','GB/T 5310，NB/T 47008',NULL,NULL)",
                    "('10Cr11MoW2VNbCu1BN','Fe-5B','Fe-5B-2','GB/T 5310',NULL,NULL)",
                    "('11Cr9Mo1W1VNbBN','Fe-5B','Fe-5B-2','GB/T 5310',NULL,NULL)",
                    "('AF91','Fe-5B','Fe-5B-2','GB/T 13401',NULL,NULL)",
                    "('12Cr9MoI','Fe-5B','Fe-5B-3','GB/T 9948，NB/T 47019.2',NULL,NULL)",
                    "('12Cr9MoNT','Fe-5B','Fe-5B-3','GB/T 9948，NB/T 47019.2',NULL,NULL)",
                    "('AF9','Fe-5B','Fe-5B-3','GB/T 13401',NULL,NULL)",
                    "('AF9G','Fe-5B','Fe-5B-3','GB/T 13401',NULL,NULL)",
                    "('12Cr2MoWVTiB','Fe-5C','—','GB/T 5310',NULL,NULL)",
                    "('12Cr3MoVSiTiB','Fe-5C','—','GB/T 5310',NULL,NULL)",
                    "('12Cr2Mo1VR','Fe-5C','—','GB/T 713',NULL,NULL)",
                    "('12Cr2Mo1V','Fe-5C','—','NB/T 47008',NULL,NULL)",
                    "('12Cr3Mo1V','Fe-5C','—','NB/T 47008',NULL,NULL)",
                    "('0Cr13','Fe-6','—','GB/T 3280，GB/T 14976，GB/T 13296',NULL,'S41008')",
                    "('12Cr13','Fe-6','—','GB/T 3280，GB/T 14976',NULL,'S41010')",
                    "('20Cr13','Fe-6','—','GB/T 3280',NULL,'S42020')",
                    "('06Cr13','Fe-7','Fe-7-1','GB/T 24511，NB/T 47010',NULL,'S11306')",
                    "('06Cr13Al','Fe-7','Fe-7-1','GB/T 24511，NB/T 47010',NULL,'S11348')",
                    "('10Cr17','Fe-7','Fe-7-2','GB/T 3280，GB/T 14976，GB/T 13296',NULL,'S11710')",
                    "('019Cr19Mo2NbTi','Fe-7','Fe-7-2','GB/T 24511，GB/T 14976',NULL,'S11972')",
                    "('12Cr18Ni9','Fe-8','Fe-8-1','GB/T 3280，GB/T 12771，GB/T 14976，GB/T 13296，GB/T 24593',NULL,'S30210')",
                    "('022Cr19Ni10','Fe-8','Fe-8-1','GB/T 12771，GB/T 24511，GB/T 24593，GB/T 14976，GB/T 32964，GB/T 13296，NB/T 47010',NULL,'S30403')",
                    "('06Cr19Ni10','Fe-8','Fe-8-1','GB/T 12771，GB/T 24511，GB/T 24593，GB/T 14976，GB/T 32964，GB/T 13296，NB/T 47010',NULL,'S30408')",
                    "('07Cr19Ni10','Fe-8','Fe-8-1','GB/T 5310，GB/T 9948，GB/T 12771，GB/T 13296，GB/T 24511，NB/T 47010',NULL,'S30409')",
                    "('10Cr18Ni9NbCu3BN','Fe-8','Fe-8-1','GB/T 5310',NULL,'S30432')",
                    "('022Cr19Ni10N','Fe-8','Fe-8-1','GB/T 3280，GB/T 12771，GB/T 13296，GB/T 14976，GB/T 24511，GB/T 24593，NB/T 47010',NULL,'S30453')",
                    "('06Cr19Ni10N','Fe-8','Fe-8-1','GB/T 3280，GB/T 12771，GB/T 13296，GB/T 14976，GB/T 24511，GB/T 24593，NB/T 47010',NULL,'S30458')",
                    "('06Cr19Ni9NbN','Fe-8','Fe-8-1','GB/T 3280，GB/T 14976，GB/T 24511',NULL,'S30478')",
                    "('015Cr20Ni18Mo6CuN','Fe-8','Fe-8-1','GB/T 3280，GB/T 4237，GB/T 12771，GB/T 24511，NB/T 47010',NULL,'S31252')",
                    "('022Cr17Ni12Mo2','Fe-8','Fe-8-1','GB/T 3280，GB/T 12771，GB/T 24511，GB/T 24593，GB/T 14976，GB/T 9948，GB/T 32964，GB/T 13296，NB/T 47010',NULL,'S31603')",
                    "('06Cr17Ni12Mo2','Fe-8','Fe-8-1','GB/T 3280，GB/T 12771，GB/T 13296，GB/T 13401，GB/T 14976，GB/T 24511，GB/T 24593，GB/T 32964，NB/T 47010',NULL,'S31608')",
                    "('07Cr17Ni12Mo2','Fe-8','Fe-8-1','GB/T 3280，GB/T4237，GB/T 12771，GB/T 13296，GB/T 14976，GB/T 24511，NB/T 47010',NULL,'S31609')",
                    "('022Cr17Ni12Mo2N','Fe-8','Fe-8-1','GB/T 3280，GB/T 4237，GB/T 12771，GB/T 24511，GB/T 24593，GB/T 13296，GB/T 14976，NB/T 47010',NULL,'S31653')",
                    "('06Cr17Ni12Mo2N','Fe-8','Fe-8-1','GB/T 3280，GB/T 4237，GB/T 12771，GB/T 13296，GB/T 14976，GB/T 24511，GB/T 24593，NB/T 47010',NULL,'S31658')",
                    "('06Cr17Ni12Mo2Ti ','Fe-8','Fe-8-1','GB/T 3280，GB/T 4237，GB/T 12771，GB/T 14976，GB/T 13296，GB/T 24511，GB/T 24593，NB/T 47010',NULL,'S31668')",
                    "('022Cr18Ni14Mo2Cu2','Fe-8','Fe-8-1','GB/T 13296，GB/T 14976',NULL,'S31683')",
                    "('06Cr18Ni12Mo2Cu2','Fe-8','Fe-8-1','GB/T 3280，GB/T 4237，GB/T 13296，GB/T 14976',NULL,'S31688')",
                    "('022Cr19Ni13Mo3','Fe-8','Fe-8-1','GB/T 3280，GB/T 4237，GB/T 24511，GB/T 14976，GB/T 13296，GB/T 24593，NB/T 47010',NULL,'S31703')",
                    "('06Cr19Ni13Mo3','Fe-8','Fe-8-1','GB/T 3280，GB/T 4237，GB/T 24511，GB/T 14976，GB/T 13296，GB/T 24593',NULL,'S31708')",
                    "('06Cr18Ni11Ti','Fe-8','Fe-8-1','GB/T 3280，GB/T 12771，GB/T 24511，GB/T 24593，GB/T 14976，GB/T 32964，GB/T 13296，NB/T 47010',NULL,'S32168')",
                    "('07Cr19Ni11Ti','Fe-8','Fe-8-1','GB/T 3280，GB/T 4237，GB/T 5310，GB/T 12771，GB/T 14976，GB/T 13296，GB/T 9948，GB/T 24511，NB/T 47010',NULL,'S32169')",
                    "('06Cr18Ni11Nb','Fe-8','Fe-8-1','GB/T 3280，GB/T 4237，GB/T 24511，GB/T 14976，GB/T 12771，GB/T 32964，GB/T 13296，GB/T 24593，NB/T 47010',NULL,'S34778')",
                    "('07Cr18Ni11Nb','Fe-8','Fe-8-1','GB/T 3280，GB/T 4237，GB/T 5310，GB/T 12771，GB/T 14976，GB/T 13296，GB/T 24511，GB/T 24593，GB/T 9948，NB/T 47010',NULL,'S34779')",
                    "('06Cr18Ni13Si4','Fe-8','Fe-8-1','GB/T 13296',NULL,'S38148')",
                    "('015Cr21Ni26Mo5Cu2','Fe-8','Fe-8-1','GB/T 24511，NB/T 47010',NULL,'S39042')",
                    "('08Cr18Ni11NbFG','Fe-8','Fe-8-1','GB/T 5310',NULL,NULL)",
                    "('CF3','Fe-8','Fe-8-1','GB/T 12230',NULL,NULL)",
                    "('CF3M','Fe-8','Fe-8-1','GB/T 12230',NULL,NULL)",
                    "('CF8','Fe-8','Fe-8-1','GB/T 12230',NULL,NULL)",
                    "('CF8M','Fe-8','Fe-8-1','GB/T 12230',NULL,NULL)",
                    "('CF8C','Fe-8','Fe-8-1','GB/T 12230',NULL,NULL)",
                    "('SF304','Fe-8','Fe-8-1','GB/T 13401',NULL,NULL)",
                    "('SF304L','Fe-8','Fe-8-1','GB/T 13401',NULL,NULL)",
                    "('SF304H','Fe-8','Fe-8-1','GB/T 13401',NULL,NULL)",
                    "('SF310','Fe-8','Fe-8-1','GB/T 13401',NULL,NULL)",
                    "('SF316','Fe-8','Fe-8-1','GB/T 13401',NULL,NULL)",
                    "('SF316L','Fe-8','Fe-8-1','GB/T 13401',NULL,NULL)",
                    "('SF316H','Fe-8','Fe-8-1','GB/T 13401',NULL,NULL)",
                    "('SF321','Fe-8','Fe-8-1','GB/T 13401',NULL,NULL)",
                    "('SF321H','Fe-8','Fe-8-1','GB/T 13401',NULL,NULL)",
                    "('SF347','Fe-8','Fe-8-1','GB/T 13401',NULL,NULL)",
                    "('SF347H','Fe-8','Fe-8-1','GB/T 13401',NULL,NULL)",
                    "('06Cr23Ni13','Fe-8','Fe-8-2','GB/T 3280，GB/T 4237，GB/T 12771，GB/T 13296，GB/T 14976，GB/T 24511，GB/T 24593',NULL,'S30908')",
                    "('16Cr23Ni13','Fe-8','Fe-8-2','GB/T 13296',NULL,'S30920')",
                    "('06Cr25Ni20','Fe-8','Fe-8-2','GB/T 3280，GB/T 4237，GB/T 12771，GB/T 13296，GB/T 14976，GB/T 24511，GB/T 24593，NB/T 47010',NULL,'S31008')",
                    "('07Cr25Ni21','Fe-8','Fe-8-2','GB/T 5310',NULL,'S31009')",
                    "('20Cr25Ni20','Fe-8','Fe-8-2','GB/T 13296',NULL,'S31020')",
                    "('07Cr25Ni21NbN','Fe-8','Fe-8-2','GB/T 5310',NULL,'S31042')",
                    "('SF310','Fe-8','Fe-8-2','GB/T 13401',NULL,NULL)",
                    "('08Ni3DR','Fe-9B','—','GB/T 3531',NULL,NULL)",
                    "('08Ni3D','Fe-9B','—','NB/T 47009',NULL,NULL)",
                    "('06Ni3MoDG','Fe-9B','—','GB/T 18984',NULL,NULL)",
                    "('LF450K3','Fe-9B','—','GB/T 13401',NULL,NULL)",
                    "('ZG 012Ni4','Fe-9B','—','GB/T 16253',NULL,NULL)",
                    "('008Cr27Mo','Fe-10I','—','GB/T 13296',NULL,'S12791')",
                    "('022Cr19Ni5Mo3Si2N','Fe-10H','—','GB/T 21832，GB/T 21833，GB/T 24511，NB/T 47010',NULL,'S21953')",
                    "('022Cr21Ni3Mo2N','Fe-10H','—','GB/T 24511',NULL,'S22153')",
                    "('022Cr22Ni5Mo3N','Fe-10H','—','GB/T 21832，GB/T 21833，GB/T 24511，NB/T 47010',NULL,'S22253')",
                    "('022Cr23Ni5Mo3N','Fe-10H','—','GB/T 21832，GB/T 21833，GB/T 24511，NB/T 47010',NULL,'S22053')",
                    "('03Cr22Mn5Ni2MoCuN','Fe-10H','—','GB/T 24511',NULL,'S22294')",
                    "('022Cr23Ni4MoCuN','Fe-10H','—','GB/T 21832，GB/T 21833，GB/T 24511，NB/T 47010',NULL,'S23043')",
                    "('022Cr25Ni7Mo4N','Fe-10H','—','GB/T 21832，GB/T 21833，GB/T 24511，NB/T 47010',NULL,'S25073')",
                    "('03Cr25Ni6Mo3Cu2N','Fe-10H','—','GB/T 21832，GB/T 21833，GB/T 24511，NB/T 47010',NULL,'S25554')",
                    "('SF2225','Fe-10H','—','GB/T 13401',NULL,NULL)",
                    "('SF2205','Fe-10H','—','GB/T 13401',NULL,NULL)",
                    "('SF2507','Fe-10H','—','GB/T 13401',NULL,NULL)",
                    "('06Ni9DR','Fe-11A','—','GB/T 3531',NULL,NULL)",
                    "('06Ni9D','Fe-11A','—','NB/T 47009',NULL,NULL)",
                    "('06Ni9DG','Fe-11A','—','GB/T 18984',NULL,NULL)",
                    "('LF680K4','Fe-11A','—','GB/T 13401',NULL,NULL)",
                    "('1050A','Al-1','—','GB/T 3880.2，GB/T 4437.1，GB/T 6892，GB/T 6893，NB/T 47029',NULL,NULL)",
                    "('1060','Al-1','—','GB/T 3880.2，GB/T 4437.1，GB/T 6892，GB/T 6893，GB/T 38512',NULL,NULL)",
                    "('1200','Al-1','—','GB/T 3880.2，GB/T 4437.1，GB/T 6892，GB/T 6893',NULL,NULL)",
                    "('3003','Al-1','—','GB/T 3880.2，GB/T 4437.1，GB/T 6892，GB/T 6893，GB/T 38512，NB/T 47029',NULL,NULL)",
                    "('3004','Al-2','—','GB/T 3880.2',NULL,NULL)",
                    "('5052','Al-2','—','GB/T 3880.2，GB/T 4437.1，GB/T 6892，GB/T 6893',NULL,NULL)",
                    "('5454','Al-2','—','GB/T 3880，GB/T 4437.1，GB/T 6892，GB/T 38106',NULL,NULL)",
                    "('5A03','Al-2','—','GB/T 3880.2，GB/T 4437.1，GB/T 6892，GB/T 6893',NULL,NULL)",
                    "('6061','Al-3','—','GB/T 3880，GB/T 4437.1，GB/T 6892，GB/T 6893，GB/T 38106，GB/T 38512，NB/T 47029',NULL,NULL)",
                    "('6063','Al-3','—','GB/T 3880，GB/T 4437.1，GB/T 6892，GB/T 6893，GB/T 38512',NULL,NULL)",
                    "('6A02','Al-3','—','GB/T 3880.2，GB/T 4437.1，GB/T 6892，GB/T 6893',NULL,NULL)",
                    "('5083','Al-5','—','GB/T 3880.2，GB/T 4437.1，GB/T 6892，GB/T 6893，GB/T 38106，GB/T 38512，NB/T 47029',NULL,NULL)",
                    "('5086','Al-5','—','GB/T 3880.2，GB/T 4437.1，GB/T 6892，GB/T 38512',NULL,NULL)",
                    "('5A05','Al-5','—','GB/T 3880.2，GB/T 4437.1，GB/T 6892，GB/T 6893',NULL,NULL)",
                    "('TA0','Ti-1','—','GB/T 2965，GB/T 3620.1，GB/T 3621',NULL,NULL)",
                    "('TA1','Ti-1','—','GB/T 2965，GB/T 3620.1，GB/T 3621，GB/T 3624，GB/T 3625，GB/T 14845，GB/T 16598',NULL,NULL)",
                    "('TA1G','Ti-1','—','GB/T 3620.1，GB/T 3621',NULL,NULL)",
                    "('ZTi1','Ti-1','—','GB/T 6614',NULL,NULL)",
                    "('ZTi2','Ti-1','—','GB/T 6614',NULL,NULL)",
                    "('TA2','Ti-1','—','GB/T 2965，GB/T 3620.1，GB/T 3621，GB/T 3624，GB/T 3625，GB/T 16598',NULL,NULL)",
                    "('TA2G','Ti-1','—','GB/T 3620.1，GB/T 3621',NULL,NULL)",
                    "('TA7','Ti-1','—','GB/T 2965，GB/T 3620.1，GB/T 3621，GB/T 16598',NULL,NULL)",
                    "('TA8','Ti-1','—','GB/T 2965，GB/T 3620.1，GB/T 3621，GB/T 3624',NULL,NULL)",
                    "('TA9','Ti-1','—','GB/T 2965，GB/T 3620.1，GB/T 3621，GB/T 3624，GB/T 3625，GB/T 16598',NULL,NULL)",
                    "('TA3','Ti-2','—','GB/T 2965，GB/T 3620.1，GB/T 3621，GB/T 3624，GB/T 3625，GB/T 16598',NULL,NULL)",
                    "('TA3G','Ti-2','—','GB/T 3620.1，GB/T 3621',NULL,NULL)",
                    "('TA4','Ti-2','—','GB/T 2965，GB/T 16598',NULL,NULL)",
                    "('TA4G','Ti-2','—','GB/T 3620.1，GB/T 3621',NULL,NULL)",
                    "('TA10','Ti-2','—','GB/T 2965，GB/T 3620.1，GB/T 3621，GB/T 3624，GB/T 3625，GB/T 16598',NULL,NULL)",
                    "('Zr-3','Zr-3','—','GB/T 8769，GB/T 21183，GB/T 26283，YS/T 753',NULL,NULL)",
                    "('R60702','Zr-3','—','GB/T 30568',NULL,NULL)",
                    "('Zr-5','Zr-5','—','GB/T 8769，GB/T 21183，GB/T 26283，YS/T 753',NULL,NULL)",
                    "('R60705','Zr-5','—','GB/T 30568',NULL,NULL)",
                    "('T2','Cu-1','—','GB/T 1527，GB/T 2040，GB/T 4423，GB/T 17791',NULL,NULL)",
                    "('TP1','Cu-1','—','GB/T 1527，GB/T 2040，GB/T 17791',NULL,NULL)",
                    "('TP2','Cu-1','—','GB/T 1527，GB/T 2040，GB/T 4423，GB/T 17791',NULL,NULL)",
                    "('TU2','Cu-1','—','GB/T 1527，GB/T 2040，GB/T 4423，GB/T 17791',NULL,NULL)",
                    "('H62','Cu-2','—','GB/T 1527，GB/T 4423，GB/T 2040',NULL,NULL)",
                    "('HSn62-1','Cu-2','—','GB/T 1527，GB/T 4423，GB/T 2040',NULL,NULL)",
                    "('HSn70-1','Cu-2','—','GB/T 1527，GB/T 4423，GB/T 8890',NULL,NULL)",
                    "('HA177-2','Cu-2','—','GB/T 8890',NULL,NULL)",
                    "('QSi3-1','Cu-3','—','GB/T 2040，GB/T 4423',NULL,NULL)",
                    "('B19','Cu-4','—','GB/T 2040',NULL,NULL)",
                    "('BFe10-1-1','Cu-4','—','GB/T 1527，GB/T 2040，GB/T 8890',NULL,NULL)",
                    "('BFe30-1-1','Cu-4','—','GB/T 1527，GB/T 2040，GB/T 4423，GB/T 8890',NULL,NULL)",
                    "('QAl 5','Cu-5','—','GB/T 2040',NULL,NULL)",
                    "('QAl 9-4','Cu-5','—','GB/T 2040，GB/T 4423',NULL,NULL)",
                    "('ZCuAl 10Fe3','Cu-5','—','GB/T 1176',NULL,NULL)",
                    "('N5','Ni-1','—','GB/T 2054，GB/T 2882，GB/T 4435，NB/T 47028，NB/T 47046，NB/T 47047',NULL,NULL)",
                    "('N6','Ni-1','—','GB/T 2054，GB/T 2882，GB/T 4435',NULL,NULL)",
                    "('N7','Ni-1','—','GB/T 2054，GB/T 2882，GB/T 4435，NB/T 47028，NB/T 47046，NB/T 47047',NULL,NULL)",
                    "('NCu30','Ni-2','—','GB/T 2054，GB/T 2882，GB/T 4435，NB/T 47028，NB/T 47046，NB/T 47047',NULL,NULL)",
                    "('NS3102','Ni-3','—','GB/T 2054，GB/T 2882，GB/T 15008，GB/T 30059，NB/T 47028，NB/T 47046，NB/T 47047',NULL,'N06600')",
                    "('NS3105','Ni-3','—','GB/T 15008，GB/T 30059，NB/T 47046，NB/T 47047',NULL,'N06690')",
                    "('NS3304','Ni-3','—','GB/T 2054，GB/T 15008，NB/T 47028，NB/T 47046，NB/T 47047',NULL,'N10276')",
                    "('NS3305','Ni-3','—','GB/T 15008，NB/T 47046',NULL,'N06455')",
                    "('NS3306','Ni-3','—','GB/T 2054，GB/T 15008，NB/T 47028，NB/T 47046，NB/T 47047',NULL,'N06625')",
                    "('NS3201','Ni-4','—','GB/T 15008，NB/T 47046',NULL,'N10001')",
                    "('NS3202','Ni-4','—','GB/T 15008，NB/T 47046，NB/T 47047',NULL,'N10665')",
                    "('NS1101','Ni-5','—','GB/T 2054，GB/T 15008，GB/T 30059，NB/T 47028，NB/T 47046，NB/T 47047',NULL,'N08800')",
                    "('NS1102','Ni-5','—','GB/T 2054，GB/T 15008，GB/T 30059，NB/T 47028，NB/T 47046，NB/T 47047',NULL,'N08810')",
                    "('NS1402','Ni-5','—','GB/T 2054，GB/T 15008，GB/T 30059，NB/T 47028，NB/T 47046，NB/T 47047',NULL,'N08825')",
                    "('NS1403','Ni-5','—','GB/T 15008，NB/T 47028，NB/T 47046，NB/T 47047',NULL,'N08020')"
                };

                // 母材拆成「分类分组 + 牌号」两张表后（2026-11-06），这 321 行字面量**原样不动**：
                // 先灌进临时表，由它去重生成分类分组，再把牌号挂到 group_id 上。
                // 不把字面量重排成"组 → 牌号列表"，是因为那份数据是照着表1 一行行抄的，
                // (类别,组别) 在每行都写了一次；重排一次就等于重新抄一遍 321 行，抄错没人发现。
                // 临时表只活在这个连接里，播完即删，不进库结构。
                using (var cmd = CreateCommand(conn, tran))
                {
                    cmd.CommandText = @"CREATE TEMP TABLE _bm_seed (
                        grade TEXT, category_code TEXT, group_code TEXT,
                        standard TEXT, tensile_strength_min REAL, uns TEXT)";
                    cmd.ExecuteNonQuery();
                }

                foreach (var bm in baseMetals)
                {
                    using (var cmd = CreateCommand(conn, tran))
                    {
                        cmd.CommandText = $"INSERT INTO _bm_seed VALUES {bm}";
                        cmd.ExecuteNonQuery();
                    }
                }

                using (var cmd = CreateCommand(conn, tran))
                {
                    // 去重生成「类别/组别」这一层（42 组）。
                    // **按 MIN(rowid) 排序 = 每组第一次出现的顺序**，也就是表1 的抄写顺序：
                    // 分类分组页按 id 显示，排序靠的就是这个 id。不用裸 DISTINCT 是因为
                    // 它当前虽然也是首次出现顺序，但那是实现细节（换成哈希去重就变字典序，
                    // 于是 Fe-10H 会插到 Fe-1 和 Fe-3 之间）。这里多写一个 ORDER BY 把它钉死。
                    cmd.CommandText = @"INSERT INTO base_metal_class_groups (category_code, group_code)
                                        SELECT category_code, group_code FROM _bm_seed
                                        GROUP BY category_code, group_code
                                        ORDER BY MIN(rowid)";
                    cmd.ExecuteNonQuery();

                    // 牌号挂到组上
                    cmd.CommandText = @"INSERT INTO base_metal_grades (grade, group_id, standard, tensile_strength_min, uns)
                                        SELECT s.grade, g.id, s.standard, s.tensile_strength_min, s.uns
                                        FROM _bm_seed s
                                        JOIN base_metal_class_groups g
                                          ON g.category_code = s.category_code AND g.group_code = s.group_code";
                    cmd.ExecuteNonQuery();

                    cmd.CommandText = "DROP TABLE _bm_seed";
                    cmd.ExecuteNonQuery();
                }

                // 插入填充金属分类目录 (NB/T 47014-2023 表2~表4 完整分类)
                foreach (var f in FillerMetalCatalog)
                    InsertFillerMetalSeed(conn, tran, f);

                // 插入厂内常用填充金属牌号的初始叫法（2026-11-16，18 条；只建空库时写一次）
                foreach (var g in FillerMetalGradeSeed)
                    InsertFillerMetalGradeSeed(conn, tran, g);

                // 事务由调用方的 BEGIN IMMEDIATE 统一提交（不嵌套开事务）
        }
    }
}
