using System;
using System.Collections.Generic;
using System.IO;
using WeldKit.Application.Abstractions;
using WeldKit.Application.Abstractions.Wpq;
using WeldKit.Infrastructure.Settings;

namespace WeldKit.Infrastructure.Wpq
{
    /// <summary>
    /// 接头简图图片存储：统一存放在「根目录\Sketches\{subFolder}\」下，
    /// 数据库仅保存相对路径（<c>Sketches\pqr\xxx.png</c>），运行时再解析为绝对路径。
    /// 仅允许 jpg/jpeg/png 格式（不使用 GDI 绘制，直接存储用户提供的图片）。
    /// <para>
    /// 2026-10-23：从 <c>Domain/Wpq/Rules/SketchStorage</c> 迁到这里——
    /// 文件复制/删除/存在判断是**技术设施**，Domain 应保持零 IO；业务侧通过
    /// <see cref="ISketchStorage"/> 端口访问。
    /// </para>
    /// <para>
    /// <b>根目录换过两次，别想当然</b>：
    /// ① 原参考实现 用程序基目录（AppDomain.BaseDirectory）—— 全组共享，因为大家跑同一个安装目录；
    /// ② WeldKit 改 ClickOnce 发布，程序目录随版本号变化、升级即被替换，于是改到 %APPDATA%\WeldKit ——
    ///    图不丢了，但变成「每人一份」，别人打开同一条共享库里的 PQR 看不到图（2026-11-13 用户确认这是问题）；
    /// ③ 现在改为 <b>WeldKit_Wpq.db 所在目录</b>（2026-11-13）：库在共享盘，图就落在同目录 Sketches 下，天然共享。
    /// ②③ 之间库里存的相对路径格式（<c>Sketches\xx\文件名</c>）完全一致，所以老数据不用迁移 ——
    /// <see cref="Resolve"/> / <see cref="Delete"/> 在找不到时会回退到 ② 的 %APPDATA% 目录。
    /// </para>
    /// </summary>
    public sealed class SketchStorage : ISketchStorage
    {
        private readonly ISettingsStore _settings;

        /// <summary>无设置来源时用（测试 / 降级）：根目录 = %APPDATA%\WeldKit。</summary>
        public SketchStorage() : this(null) { }

        public SketchStorage(ISettingsStore settings)
        {
            _settings = settings;
        }

        /// <summary>2026-11-13 之前的老根目录。保留仅用于**读取**老图（不在此目录新建文件）。</summary>
        public static string DefaultLegacyRoot
        {
            get
            {
                return Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                    "WeldKit");
            }
        }

        /// <summary>测试用：替换老根目录，避免用例碰用户真实的 %APPDATA%。</summary>
        internal string LegacyRootOverride { get; set; }

        private string LegacyRoot
        {
            get { return LegacyRootOverride ?? DefaultLegacyRoot; }
        }

        /// <summary>简图根目录 —— WeldKit_Wpq.db 所在目录；拿不到库路径时退回 %APPDATA%\WeldKit。</summary>
        public string Root
        {
            get
            {
                if (_settings != null)
                {
                    string dbPath = null;
                    try { dbPath = _settings.Get(FileSettingsStore.WpqDbPathKey); }
                    catch (Exception) { /* 配置读不出来就退回老目录，别因为简图把弹窗拖崩 */ }

                    if (!string.IsNullOrWhiteSpace(dbPath))
                    {
                        try
                        {
                            string dir = Path.GetDirectoryName(dbPath);
                            if (!string.IsNullOrWhiteSpace(dir)) return dir;
                        }
                        catch (ArgumentException) { }
                    }
                }
                return LegacyRoot;
            }
        }

        /// <summary>简图存放目录（根目录下 Sketches）。</summary>
        public string BaseDir { get { return Path.Combine(Root, "Sketches"); } }

        /// <summary>将源图片复制到 Sketches/{subFolder}/，返回相对路径；仅允许 jpg/jpeg/png；失败返回 null</summary>
        public string Store(string sourcePath, string subFolder)
        {
            if (string.IsNullOrWhiteSpace(sourcePath) || !File.Exists(sourcePath)) return null;
            string ext = Path.GetExtension(sourcePath).ToLowerInvariant();
            if (ext != ".jpg" && ext != ".jpeg" && ext != ".png") return null;

            try
            {
                string dir = Path.Combine(BaseDir, subFolder);
                Directory.CreateDirectory(dir);
                string fileName = Guid.NewGuid().ToString("N") + ext;
                File.Copy(sourcePath, Path.Combine(dir, fileName), true);
                return Path.Combine("Sketches", subFolder, fileName);
            }
            catch (IOException) { return null; }                   // 共享盘断开 / 磁盘满 / 文件被占用
            catch (UnauthorizedAccessException) { return null; }    // 目录只读（共享盘权限）
            catch (NotSupportedException) { return null; }
        }

        /// <summary>将存储的相对/绝对路径解析为存在时返回绝对路径，否则返回 null</summary>
        public string Resolve(string storedPath)
        {
            if (string.IsNullOrWhiteSpace(storedPath)) return null;

            string full = ResolveIn(Root, storedPath);
            if (full != null) return full;

            // 2026-11-13 之前存的图在本机 %APPDATA%\WeldKit 下：新根找不到就回去找一遍，
            // 否则老记录的简图会集体「消失」，而且不报错 —— 最难查的那种。
            if (!string.Equals(Root, LegacyRoot, StringComparison.OrdinalIgnoreCase))
                return ResolveIn(LegacyRoot, storedPath);

            return null;
        }

        private static string ResolveIn(string root, string storedPath)
        {
            try
            {
                string full = Path.IsPathRooted(storedPath)
                    ? storedPath
                    : Path.Combine(root, storedPath);
                return File.Exists(full) ? full : null;
            }
            catch (ArgumentException) { return null; }
            catch (NotSupportedException) { return null; }
        }

        /// <summary>删除已存储的图片文件（替换、清除、删记录时调用，忽略失败；新老两处根目录都删）</summary>
        public void Delete(string storedPath)
        {
            if (string.IsNullOrWhiteSpace(storedPath)) return;

            DeleteIn(Root, storedPath);
            if (!string.Equals(Root, LegacyRoot, StringComparison.OrdinalIgnoreCase))
                DeleteIn(LegacyRoot, storedPath);
        }

        private static void DeleteIn(string root, string storedPath)
        {
            try
            {
                string full = Path.IsPathRooted(storedPath)
                    ? storedPath
                    : Path.Combine(root, storedPath);
                if (File.Exists(full)) File.Delete(full);
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            catch (ArgumentException) { }
        }

        /// <summary>
        /// 列出 Sketches 下所有已存图片（供「清理无主简图」扫描）。
        /// 只扫一层子目录 —— 存的时候就是 Sketches/{pqr|pwps}/文件，不再往下递归。
        /// </summary>
        public IReadOnlyList<StoredSketchFile> ListStored()
        {
            var list = new List<StoredSketchFile>();
            Collect(BaseDir, list);
            return list;
        }

        private static void Collect(string baseDir, List<StoredSketchFile> list)
        {
            try
            {
                if (!Directory.Exists(baseDir)) return;

                foreach (string sub in Directory.GetDirectories(baseDir))
                {
                    foreach (string file in Directory.GetFiles(sub))
                    {
                        var info = new FileInfo(file);
                        list.Add(new StoredSketchFile
                        {
                            RelativePath = Path.Combine("Sketches", Path.GetFileName(sub), info.Name),
                            SizeBytes = info.Length,
                            LastWriteUtc = info.LastWriteTimeUtc
                        });
                    }
                }

                // 直接放在 Sketches 根下的（老版本或手工拷进来的）也算，否则永远扫不到、也删不掉
                foreach (string file in Directory.GetFiles(baseDir))
                {
                    var info = new FileInfo(file);
                    list.Add(new StoredSketchFile
                    {
                        RelativePath = Path.Combine("Sketches", info.Name),
                        SizeBytes = info.Length,
                        LastWriteUtc = info.LastWriteTimeUtc
                    });
                }
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
    }
}
