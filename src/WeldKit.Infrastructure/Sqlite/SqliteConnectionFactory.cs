using System;
using System.Data;
using Microsoft.Data.Sqlite;
using WeldKit.Application.Abstractions;

namespace WeldKit.Infrastructure.Sqlite
{
    /// <summary>
    /// SQLite 连接工厂：连接串来自 <see cref="ISettingsStore"/>（「设置键 + 默认路径」）。
    ///
    /// 各域的库请派生一个子类（见 <c>WpqDbFactory</c>），这样 DI 能按类型区分多个库，
    /// 仓储只需换注入类型即可。
    /// <para>
    /// 原「主库 <c>gs.d2m.db</c>」语义已随该库一同退役（2026-10-12）：程序现在只用
    /// <c>WeldKit_Welding.db</c> / <c>WeldKit_Welding.db</c> / <c>WeldKit_Wpq.db</c> / <c>WeldKit_WelderCert.db</c>。
    /// </para>
    /// </summary>
    public class SqliteConnectionFactory
    {
        private readonly ISettingsStore _settings;
        private readonly string _pathKey;
        private readonly string _defaultPath;

        /// <summary>指定设置键与默认路径的工厂。</summary>
        public SqliteConnectionFactory(ISettingsStore settings, string pathKey, string defaultPath)
        {
            if (settings == null)
            {
                throw new ArgumentNullException("settings");
            }
            if (string.IsNullOrEmpty(pathKey))
            {
                throw new ArgumentNullException("pathKey");
            }
            _settings = settings;
            _pathKey = pathKey;
            _defaultPath = defaultPath;
        }

        /// <summary>当前数据库文件路径。</summary>
        public string DbPath
        {
            get { return _settings.Get(_pathKey) ?? _defaultPath; }
        }

        /// <summary>创建打开状态的新连接（调用方负责 Dispose）。</summary>
        public IDbConnection CreateOpenConnection()
        {
            var conn = new SqliteConnection(BuildConnectionString());
            conn.Open();
            return conn;
        }

        public string BuildConnectionString()
        {
            // 本工厂只服务焊接评定库（WeldKit_Wpq.db），已随 WeldKit_WelderCert.db 一同迁到共享盘（2026-10-12）。
            // 故连接串同样加超时、禁连接池（与 SqliteDatabasePaths.ShareDbConnStr 一致），
            // 缓解 SMB 上建连慢与文件锁不可靠。
            return new SqliteConnectionStringBuilder
            {
                DataSource = DbPath,
                DefaultTimeout = 30,
                Pooling = false
            }.ToString();
        }
    }
}
