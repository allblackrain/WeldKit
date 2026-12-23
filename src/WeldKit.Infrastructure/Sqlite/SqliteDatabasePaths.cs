using System;
using System.IO;
using Microsoft.Data.Sqlite;
using WeldKit.Application.Abstractions;
using WeldKit.Infrastructure.Settings;

namespace WeldKit.Infrastructure.Sqlite
{
    /// <summary>
    /// SQLite 各数据库路径提供器（集中管理，全部可通过 settings.ini 配置）：
    /// - <c>WeldKit_Welding.db</c>：焊缝与焊接参数（按 product_no 分区，本地个人数据）
    /// - <c>WeldKit_WelderCert.db</c>：焊工资格（TSG Z6002）
    /// - <c>WeldKit_Wpq.db</c>：焊接工艺评定（NB/T 47014-2023）
    /// </summary>
    public sealed class SqliteDatabasePaths
    {
        private readonly ISettingsStore _settings;

        public SqliteDatabasePaths(ISettingsStore settings)
        {
            _settings = settings ?? throw new ArgumentNullException("settings");
        }

        public string WeldingDbPath
        {
            get { return _settings.Get(FileSettingsStore.WeldingDbPathKey, FileSettingsStore.WeldingDbPathDefault); }
        }

        public string WelderCertDbPath
        {
            get { return _settings.Get(FileSettingsStore.WelderCertDbPathKey, FileSettingsStore.WelderCertDbPathDefault); }
        }

        public string WpqDbPath
        {
            get { return _settings.Get(FileSettingsStore.WpqDbPathKey, FileSettingsStore.WpqDbPathDefault); }
        }

        public string NodePictureDir
        {
            get { return _settings.Get(FileSettingsStore.NodePictureDirKey, FileSettingsStore.NodePictureDirDefault); }
        }

        /// <summary>
        /// 打开数据库前的统一护栏：确保父目录存在，并删除上次初始化失败留下的 0 字节空壳库
        /// （SQLite 打开空壳库时可能报 Error 14 或后续 no such table，删掉重建即可自愈）。
        /// </summary>
        public static void EnsureDbFile(string path)
        {
            if (string.IsNullOrWhiteSpace(path)) throw new ArgumentException("数据库路径不能为空", "path");
            string dir = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
            {
                Directory.CreateDirectory(dir);
            }
            var info = new FileInfo(path);
            if (info.Exists && info.Length == 0)
            {
                info.Delete();
            }
        }

        /// <summary>共享盘连接串（网络盘：加超时 + 禁连接池）。</summary>
        public static string SharedConnectionString(string path)
        {
            return new SqliteConnectionStringBuilder
            {
                DataSource = path,
                DefaultTimeout = 30,
                Pooling = false
            }.ToString();
        }
    }
}
