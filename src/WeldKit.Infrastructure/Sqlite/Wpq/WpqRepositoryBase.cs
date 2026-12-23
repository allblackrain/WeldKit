using System;
using System.Collections.Generic;
using System.Data;
using Microsoft.Data.Sqlite;
using WeldKit.Infrastructure.Sqlite;

namespace WeldKit.Infrastructure.Sqlite.Wpq
{
    /// <summary>
    /// 焊接评定（NB/T 47014-2023，按 NB/T 47014-2023 实现）仓储基类。
    ///
    /// 与原参考实现 的差异（部署适配，非业务逻辑变更）：
    /// 原版 BaseRepository 从静态 DatabaseInitializer.ConnectionString 取连接串，
    /// 库文件固定在程序基目录 welding_qms.db。WeldKit 已按需求把焊接评定数据**并入主库**
    /// （WeldKit_Wpq.db，由 WpqDbFactory 统一管理），故连接改由工厂创建。
    /// 其余（PRAGMA foreign_keys 开启、事务包裹、取值辅助）与原版逐行一致。
    ///
    /// 另一处适配：原版用 SQLiteDataAdapter.Fill 填充 DataTable，
    /// Microsoft.Data.Sqlite 无该类型，改用 SqliteDataReader + DataTable.Load
    /// （已实测两者语义一致：空结果集仍建列、类型保持、重名列自动加后缀）。
    /// </summary>
    public abstract class WpqRepositoryBase
    {
        private readonly WpqDbFactory _factory;

        protected WpqRepositoryBase(WpqDbFactory factory)
        {
            if (factory == null)
            {
                throw new ArgumentNullException("factory");
            }
            _factory = factory;
        }

        /// <summary>当前数据库文件路径（供界面显示与诊断）。</summary>
        public string DbPath
        {
            get { return _factory.DbPath; }
        }

        protected SqliteConnection CreateConnection()
        {
            var conn = (SqliteConnection)_factory.CreateOpenConnection();

            // SQLite 的外键约束默认是关闭的，且该开关是“连接级”的，
            // 必须对每个新连接显式打开，否则建表时声明的 FOREIGN KEY 形同虚设
            // （删除主记录时不会校验也不会级联子表引用，容易残留孤儿数据）。
            using (var pragma = conn.CreateCommand())
            {
                pragma.CommandText = "PRAGMA foreign_keys = ON;";
                pragma.ExecuteNonQuery();
            }
            return conn;
        }

        /// <summary>
        /// 在单个连接 + 事务内执行一组写操作：任一操作抛异常则整体回滚。
        /// 用于「主表 + 子表」这类必须原子的多表写入，避免中途失败留下半截数据
        /// （旧实现为“先整表 DELETE 子表、再逐条 INSERT”，失败时旧数据已丢失且无法恢复）。
        /// <para>WeldKit_Wpq.db 现已迁到共享盘、多人可写：改用 <see cref="SqliteWriteGuard"/> 的
        /// BEGIN IMMEDIATE 串行化写、遇 SQLITE_BUSY 自动退避重试，避免 SMB 上抢锁失败。
        /// work 内通过 <c>ExecuteNonQuery(conn, tran, ...)</c> 等辅助方法把命令绑到本事务。</para>
        /// </summary>
        protected void ExecuteInTransaction(Action<SqliteConnection, SqliteTransaction> work)
        {
            using (var conn = CreateConnection())
            {
                SqliteWriteGuard.Execute(conn, tran => work(conn, tran));
            }
        }

        // ===== 以下三个重载复用调用方传入的连接/事务（供 ExecuteInTransaction 内部使用）=====
        // tran 为 null 时等价于在 conn 上直接执行（不参与事务）。

        protected int ExecuteNonQuery(SqliteConnection conn, SqliteTransaction tran, string sql,
            Dictionary<string, object> parameters = null)
        {
            using (var cmd = conn.CreateCommand())
            {
                if (tran != null) cmd.Transaction = tran;
                cmd.CommandText = sql;
                if (parameters != null)
                {
                    foreach (var p in parameters)
                        cmd.Parameters.AddWithValue(p.Key, p.Value ?? DBNull.Value);
                }
                return cmd.ExecuteNonQuery();
            }
        }

        protected object ExecuteScalar(SqliteConnection conn, SqliteTransaction tran, string sql,
            Dictionary<string, object> parameters = null)
        {
            using (var cmd = conn.CreateCommand())
            {
                if (tran != null) cmd.Transaction = tran;
                cmd.CommandText = sql;
                if (parameters != null)
                {
                    foreach (var p in parameters)
                        cmd.Parameters.AddWithValue(p.Key, p.Value ?? DBNull.Value);
                }
                return cmd.ExecuteScalar();
            }
        }

        protected DataTable ExecuteQuery(SqliteConnection conn, SqliteTransaction tran, string sql,
            Dictionary<string, object> parameters = null)
        {
            var dt = new DataTable();
            using (var cmd = conn.CreateCommand())
            {
                if (tran != null) cmd.Transaction = tran;
                cmd.CommandText = sql;
                if (parameters != null)
                {
                    foreach (var p in parameters)
                        cmd.Parameters.AddWithValue(p.Key, p.Value ?? DBNull.Value);
                }
                FillDataTable(cmd, dt);
            }
            return dt;
        }

        // ===== 原有的“单次操作、独立连接”版本，保持向后兼容 =====

        protected int ExecuteNonQuery(string sql, Dictionary<string, object> parameters = null)
        {
            using (var conn = CreateConnection())
            using (var cmd = conn.CreateCommand())
            {
                cmd.CommandText = sql;
                if (parameters != null)
                {
                    foreach (var p in parameters)
                    {
                        cmd.Parameters.AddWithValue(p.Key, p.Value ?? DBNull.Value);
                    }
                }
                return cmd.ExecuteNonQuery();
            }
        }

        protected object ExecuteScalar(string sql, Dictionary<string, object> parameters = null)
        {
            using (var conn = CreateConnection())
            using (var cmd = conn.CreateCommand())
            {
                cmd.CommandText = sql;
                if (parameters != null)
                {
                    foreach (var p in parameters)
                    {
                        cmd.Parameters.AddWithValue(p.Key, p.Value ?? DBNull.Value);
                    }
                }
                return cmd.ExecuteScalar();
            }
        }

        protected DataTable ExecuteQuery(string sql, Dictionary<string, object> parameters = null)
        {
            var dt = new DataTable();
            using (var conn = CreateConnection())
            using (var cmd = conn.CreateCommand())
            {
                cmd.CommandText = sql;
                if (parameters != null)
                {
                    foreach (var p in parameters)
                    {
                        cmd.Parameters.AddWithValue(p.Key, p.Value ?? DBNull.Value);
                    }
                }
                FillDataTable(cmd, dt);
            }
            return dt;
        }

        /// <summary>
        /// 三态布尔 → SQLite 参数值：true → 1、false → 0、**null → NULL**。
        ///
        /// 不能写成 <c>v ? 1 : 0</c>：那会把"未记录"落成"明确否"，判定器再也分不出来
        /// （表5 T-08、附录E E.5.1.1 k) 都靠这个区别决定"需重评"还是"待确认"）。
        /// </summary>
        protected static object TriState(bool? v)
        {
            return v.HasValue ? (object)(v.Value ? 1 : 0) : DBNull.Value;
        }

        /// <summary>NULL 与 0 必须分开：NULL = 未记录（判定转待确认），0 = 明确"否"。</summary>
        protected static bool? GetNullableBool(object value)
        {
            if (value == null || value == DBNull.Value) return null;
            return Convert.ToInt32(value) != 0;
        }

        /// <summary>
        /// 「引用资料库的主键」→ SQLite 参数值：<b>0 或负数一律写 NULL</b>，不要写 0。
        ///
        /// 表里 base_metal1_id / filler_metal_id / welding_method_id 是对资料库的外键，
        /// 但 0 在这套数据里是**「没对上资料库某一行」的哨兵值**，不是真实主键：
        /// · 填充金属主表 `filler_metal_categories.grade` 播种为空串（它是纯分类目录，85 行按牌号一条也匹配不上）；
        /// · 具体牌号在 `filler_metal_grades` 里维护，而那张表**没有指向 filler_metal_categories 的列**
        ///   （它自己的 id 是别名的主键，不是填充金属的），所以别名命中时
        ///   <c>MaterialRepository.ResolveFillerInputSingle</c> 只能写死 <c>Id = 0</c>；
        /// · 母材/方法牌号是自由文本，用户录库里没有的新钢号是正常需求，解析结果也是 0。
        /// 旧实现把这个 0 直接写进外键列 —— 0 号记录不存在，新建 PQR 保存当场报
        /// `FOREIGN KEY constraint failed`，连草稿都存不下。牌号/类别号/组别号本来已冗余存主表，
        /// 判定只读那些列，`_id` 只是"能对上资料库哪一行"的线索，对不上就该是 NULL。
        /// </summary>
        protected static object RefId(int? id)
        {
            return id.HasValue && id.Value > 0 ? (object)id.Value : DBNull.Value;
        }

        /// <summary>空串/不可解析一律返回 null——签署日期没填不等于"1900 年"。</summary>
        protected static DateTime? ParseDateOrNull(string text)
        {
            if (string.IsNullOrWhiteSpace(text)) return null;
            DateTime d;
            return DateTime.TryParse(text, out d) ? (DateTime?)d : null;
        }

        /// <summary>
        /// 空串/纯空白 → NULL。用于「留空 = 未记录」的文本列（如 single_wire_mode）：
        /// 存空串会让 <c>IS NULL</c> 查不到，判定器又多一种"看起来有值其实是空"的状态。
        /// </summary>
        protected static object TextOrNull(string text)
        {
            return string.IsNullOrWhiteSpace(text) ? (object)DBNull.Value : text.Trim();
        }

        /// <summary>
        /// 把查询结果填入 DataTable。语义等价于原版的 SQLiteDataAdapter.Fill：
        /// 空结果集仍建立列、列类型取自结果集、重名列自动追加后缀（x、x1 …）。
        /// </summary>
        protected static void FillDataTable(SqliteCommand cmd, DataTable dt)
        {
            using (var reader = cmd.ExecuteReader())
            {
                dt.Load(reader);
            }
        }

        /// <summary>
        /// 与 <see cref="ExecuteQuery"/> 等价，但**不继承结果集的主键元数据**（手工建列 + 逐行 Add）。
        ///
        /// 用途：UNION 合并多表。三张表的自增 id 都从 1 开始，<c>DataTable.Load</c> 会把驱动报告的
        /// 键信息变成唯一约束，合并后立刻抛 "Failed to enable constraints. One or more rows contain
        /// values violating non-null, unique, or foreign-key constraints."（PQR 台账踩过）。
        /// 手工填充只建列不建约束，重名列仍按 Load 的惯例追加 x、x1… 后缀。
        ///
        /// 列类型**不看驱动报告的类型**：UNION 里某分支写 `NULL AS bridge_width` 时，
        /// Microsoft.Data.Sqlite 会把它报成 BLOB，照此建列后另一分支的 12.0 就塞不进 byte[] 列
        /// （InvalidCastException: Byte[] to IConvertible）。改为先把行全部取出来，
        /// 用每列**第一个非 DBNull 值**的运行时类型建列；全是 NULL 的列退化为 object。
        /// </summary>
        protected DataTable ExecuteQueryUnconstrained(string sql, Dictionary<string, object> parameters = null)
        {
            var dt = new DataTable();
            using (var conn = CreateConnection())
            using (var cmd = conn.CreateCommand())
            {
                cmd.CommandText = sql;
                if (parameters != null)
                {
                    foreach (var p in parameters)
                        cmd.Parameters.AddWithValue(p.Key, p.Value ?? DBNull.Value);
                }

                using (var reader = cmd.ExecuteReader())
                {
                    int count = reader.FieldCount;
                    var names = new string[count];
                    for (int i = 0; i < count; i++)
                    {
                        string name = reader.GetName(i);
                        string unique = name;
                        int suffix = 0;
                        while (Array.IndexOf(names, unique, 0, i) >= 0)
                            unique = name + (suffix++ == 0 ? "x" : "x" + suffix);
                        names[i] = unique;
                    }

                    var rows = new List<object[]>();
                    while (reader.Read())
                    {
                        var values = new object[count];
                        reader.GetValues(values);
                        rows.Add(values);
                    }

                    for (int i = 0; i < count; i++)
                    {
                        Type type = typeof(object);
                        foreach (var row in rows)
                        {
                            object v = row[i];
                            if (v != null && v != DBNull.Value) { type = v.GetType(); break; }
                        }
                        dt.Columns.Add(names[i], type);
                    }

                    foreach (var row in rows)
                        dt.Rows.Add(row);
                }
            }
            return dt;
        }

        protected string GetString(object value)
        {
            // 用 Convert.ToString 而不是 (string) 强转：2026-11-13 热处理温度由 REAL 改 TEXT 后，
            // 旧库里那些列仍可能存着 REAL（SQLite 是弱类型，声明 TEXT 也放得进数字），
            // 强转会 InvalidCastException。数字转成 "620" 读出来语义不变。
            return value == DBNull.Value ? null : Convert.ToString(value);
        }

        protected double? GetDouble(object value)
        {
            return value == DBNull.Value ? (double?)null : Convert.ToDouble(value);
        }

        protected int? GetInt(object value)
        {
            return value == DBNull.Value ? (int?)null : Convert.ToInt32(value);
        }

        protected bool GetBool(object value)
        {
            return value != DBNull.Value && Convert.ToInt32(value) == 1;
        }
    }
}
