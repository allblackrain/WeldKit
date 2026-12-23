using System;
using System.Globalization;
using System.IO;
using System.Text;

namespace WeldKit.Domain.Logging
{
    /// <summary>
    /// 轻量文件日志：%APPDATA%\WeldKit\logs\yyyy-MM-dd.log，按天一个文件。
    /// 业务流程的开始/结束/异常与用户交互的错误提示落盘，便于事后追溯（不再依赖截图）。
    ///
    /// <para><b>保留期</b> <see cref="RetainDays"/> 天：本次运行第一次写日志时扫一遍目录，
    /// 删掉文件名日期早于保留期的 <c>.log</c>。只认文件名里的日期，手工放进去或改过名的文件不动。</para>
    /// </summary>
    public static class FileLog
    {
        /// <summary>日志保留天数；更早的按天文件在首次写日志时删除。</summary>
        public const int RetainDays = 30;

        private static readonly object Gate = new object();

        /// <summary>本次运行是否已做过清理（每次启动清一次就够，不必每写一行都扫目录）。</summary>
        private static bool _purged;

        /// <summary>日志目录（%APPDATA%\WeldKit\logs）。</summary>
        public static string LogDir
        {
            get
            {
                return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                    "WeldKit", "logs");
            }
        }

        public static void Info(string message)
        {
            Write("INFO", message);
        }

        public static void Warn(string message)
        {
            Write("WARN", message);
        }

        public static void Error(string message)
        {
            Write("ERROR", message);
        }

        public static void Error(string message, Exception ex)
        {
            Write("ERROR", message + " | " + (ex == null ? "(null)" : ex.GetType().Name + ": " + ex.Message
                + (ex.StackTrace == null ? "" : "\n" + ex.StackTrace)));
        }

        private static void Write(string level, string message)
        {
            try
            {
                lock (Gate)
                {
                    Directory.CreateDirectory(LogDir);
                    string path = Path.Combine(LogDir, DateTime.Now.ToString("yyyy-MM-dd") + ".log");
                    var line = new StringBuilder();
                    line.Append(DateTime.Now.ToString("HH:mm:ss.fff"))
                        .Append(" [").Append(level).Append("] ")
                        .Append(message ?? string.Empty)
                        .AppendLine();

                    // FileShare.ReadWrite：用户可能正开着日志文件看，不能因为被占用就写不进去
                    using (var fs = new FileStream(path, FileMode.Append, FileAccess.Write, FileShare.ReadWrite))
                    using (var sw = new StreamWriter(fs, new UTF8Encoding(false)))
                    {
                        sw.Write(line.ToString());
                    }

                    if (!_purged)
                    {
                        _purged = true;
                        PurgeOldFiles();
                    }
                }
            }
            catch
            {
                // 日志失败不影响主流程
            }
        }

        /// <summary>删掉文件名日期早于保留期的日志。任何异常都吞掉，清理失败不影响写日志。</summary>
        private static void PurgeOldFiles()
        {
            try
            {
                foreach (string file in Directory.GetFiles(LogDir, "*.log"))
                {
                    if (IsExpiredLogFile(file, DateTime.Now))
                    {
                        File.Delete(file);
                    }
                }
            }
            catch
            {
                // 清理失败不影响主流程（文件被占用时下次启动再试）
            }
        }

        /// <summary>
        /// 文件名是否属于早于保留期的日志。只认 <c>yyyy-MM-dd</c> 打头的名字，
        /// 手工放进去或改过名的文件一律当"不是日志"返回 false，绝不删。
        /// </summary>
        public static bool IsExpiredLogFile(string fileName, DateTime today)
        {
            string name = Path.GetFileNameWithoutExtension(fileName ?? "");
            if (name.Length < 10) return false;
            DateTime day;
            if (!DateTime.TryParseExact(name.Substring(0, 10), "yyyy-MM-dd",
                    CultureInfo.InvariantCulture, DateTimeStyles.None, out day))
            {
                return false;
            }
            return day < today.Date.AddDays(-RetainDays);
        }
    }
}
