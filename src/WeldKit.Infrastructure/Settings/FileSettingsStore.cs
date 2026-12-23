using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using WeldKit.Application.Abstractions;

namespace WeldKit.Infrastructure.Settings
{
    /// <summary>
    /// 基于文件的设置存储（key=value 行格式，UTF-8）。
    /// 默认位置：%APPDATA%\WeldKit\settings.ini
    /// </summary>
    public sealed class FileSettingsStore : ISettingsStore
    {
        private readonly string _filePath;
        private readonly Dictionary<string, string> _values;

        public FileSettingsStore()
            : this(Path.Combine(GetAppDataDir(), "settings.ini"))
        {
        }

        public FileSettingsStore(string filePath)
        {
            if (string.IsNullOrEmpty(filePath))
            {
                throw new ArgumentException("文件路径不能为空", "filePath");
            }

            _filePath = filePath;
            _values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        }

        public string Get(string key)
        {
            string value;
            return _values.TryGetValue(key, out value) ? value : null;
        }

        public string Get(string key, string defaultValue)
        {
            string value;
            return _values.TryGetValue(key, out value) && !string.IsNullOrWhiteSpace(value) ? value : defaultValue;
        }

        public void Set(string key, string value)
        {
            _values[key] = value;
        }

        public void Save()
        {
            var dir = Path.GetDirectoryName(_filePath);
            if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
            {
                Directory.CreateDirectory(dir);
            }

            var lines = _values
                .OrderBy(kv => kv.Key, StringComparer.OrdinalIgnoreCase)
                .Select(kv => kv.Key + "=" + (kv.Value ?? string.Empty))
                .ToArray();
            File.WriteAllLines(_filePath, lines, System.Text.Encoding.UTF8);
        }

        public void Load()
        {
            _values.Clear();
            if (!File.Exists(_filePath))
            {
                return;
            }

            foreach (var line in File.ReadAllLines(_filePath))
            {
                var trimmed = line.Trim();
                if (trimmed.Length == 0 || trimmed.StartsWith("#", StringComparison.Ordinal))
                {
                    continue;
                }

                var idx = trimmed.IndexOf('=');
                if (idx <= 0)
                {
                    continue;
                }

                _values[trimmed.Substring(0, idx).Trim()] = trimmed.Substring(idx + 1);
            }
        }

        /// <summary>首次运行时补齐缺省配置；不覆盖用户已设置的值。</summary>
        public void EnsureDefaults()
        {
            SetIfMissing(WeldingDbPathKey, WeldingDbPathDefault);
            SetIfMissing(WelderCertDbPathKey, WelderCertDbPathDefault);
            SetIfMissing(WpqDbPathKey, WpqDbPathDefault);
            SetIfMissing(NodePictureDirKey, NodePictureDirDefault);
        }

        private void SetIfMissing(string key, string defaultValue)
        {
            if (string.IsNullOrWhiteSpace(Get(key)))
            {
                Set(key, defaultValue);
            }
        }

        /// <summary>焊接数据本地库（welds / wps_process / product_info）。</summary>
        public const string WeldingDbPathKey = "Sqlite.WeldingDbPath";

        /// <summary>焊工资格库（TSG Z6002）。</summary>
        public const string WelderCertDbPathKey = "Sqlite.WelderCertDbPath";

        /// <summary>焊接评定库（NB/T 47014-2023）。</summary>
        public const string WpqDbPathKey = "Sqlite.WpqDbPath";

        /// <summary>节点图图库根目录（JointDiagram）。</summary>
        public const string NodePictureDirKey = "Welding.NodePictureDir";

        public static string DatabaseDir
        {
            get { return Path.Combine(GetAppDataDir(), "Database"); }
        }

        public static string WeldingDbPathDefault
        {
            get { return Path.Combine(DatabaseDir, "WeldKit_Welding.db"); }
        }

        public static string WelderCertDbPathDefault
        {
            get { return Path.Combine(DatabaseDir, "WeldKit_WelderCert.db"); }
        }

        public static string WpqDbPathDefault
        {
            get { return Path.Combine(DatabaseDir, "WeldKit_Wpq.db"); }
        }

        public static string NodePictureDirDefault
        {
            get { return Path.Combine(GetAppDataDir(), "JointDiagram"); }
        }

        internal static string GetAppDataDir()
        {
            var baseDir = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
            var dir = Path.Combine(baseDir, "WeldKit");
            if (!Directory.Exists(dir))
            {
                Directory.CreateDirectory(dir);
            }
            var dbDir = Path.Combine(dir, "Database");
            if (!Directory.Exists(dbDir))
            {
                Directory.CreateDirectory(dbDir);
            }
            return dir;
        }
    }
}
