using System;
using System.Collections.Generic;
using WeldKit.Application.Abstractions.Wpq;

namespace WeldKit.Application.Wpq
{
    /// <summary>
    /// 「清理无主简图」：把 Sketches 目录里**没有任何记录引用**的图片找出来（并可删除）。
    ///
    /// <para>
    /// 产生的来源有三个，都堵不住 100%：
    /// ① 删除记录时没删图（2026-11-13 起由 <see cref="WpqRecordDeletionService"/> 补上）；
    /// ② 换图/清除时文件被别的程序占用，删除失败（静默）；
    /// ③ 直接改库、或从别处手工拷图进来。
    /// 所以留一个周期性的扫描兜底，而不是指望"每个入口都记得删"。
    /// </para>
    ///
    /// <para>
    /// 判定口径：文件路径与 <c>pqr.joint_sketch_path</c> / <c>pwps.joint_sketch_path</c> 的集合
    /// 做差集。比较前统一分隔符（<c>/</c> → <c>\</c>）并转小写 —— Windows 不区分大小写，
    /// 手工改过文件名大小写的记录不该被判成无主。**不做前缀模糊匹配**：宁可少删，不能误删。
    /// </para>
    /// </summary>
    public sealed class SketchCleaner
    {
        private readonly IWpqPqrRepository _pqr;
        private readonly IWpqPwpsRepository _pwps;
        private readonly ISketchStorage _sketches;

        public SketchCleaner(IWpqPqrRepository pqr, IWpqPwpsRepository pwps, ISketchStorage sketches)
        {
            _pqr = pqr ?? throw new ArgumentNullException("pqr");
            _pwps = pwps ?? throw new ArgumentNullException("pwps");
            _sketches = sketches ?? throw new ArgumentNullException("sketches");
        }

        /// <summary>扫描，返回无主文件清单（不删任何东西）。</summary>
        public SketchScanResult Scan()
        {
            var result = new SketchScanResult { BaseDir = _sketches.BaseDir };

            var referenced = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (string p in _pqr.GetAllSketchPaths()) AddNormalized(referenced, p);
            foreach (string p in _pwps.GetAllSketchPaths()) AddNormalized(referenced, p);
            result.ReferencedCount = referenced.Count;

            IReadOnlyList<StoredSketchFile> files = _sketches.ListStored();
            result.FileCount = files.Count;

            var orphans = new List<OrphanSketch>();
            long bytes = 0;
            foreach (var f in files)
            {
                string key = Normalize(f.RelativePath);
                if (key == null || referenced.Contains(key)) continue;

                orphans.Add(new OrphanSketch
                {
                    RelativePath = f.RelativePath,
                    SizeBytes = f.SizeBytes,
                    LastWriteUtc = f.LastWriteUtc
                });
                bytes += f.SizeBytes;
            }

            // 大文件排前面：用户一眼看到"删了能省多少"
            orphans.Sort((a, b) => b.SizeBytes.CompareTo(a.SizeBytes));
            result.Orphans = orphans;
            result.OrphanBytes = bytes;
            return result;
        }

        /// <summary>删除指定的无主文件，返回真正删掉的个数（删不掉的计入失败，不抛异常）。</summary>
        public int DeleteOrphans(IEnumerable<OrphanSketch> orphans)
        {
            int n = 0;
            if (orphans == null) return n;

            foreach (var o in orphans)
            {
                if (o == null || string.IsNullOrWhiteSpace(o.RelativePath)) continue;
                _sketches.Delete(o.RelativePath);
                // Delete 是"尽力而为"，用 Resolve 反查才算真删掉了（含两处根目录的回退）
                if (_sketches.Resolve(o.RelativePath) == null) n++;
            }
            return n;
        }

        private static void AddNormalized(HashSet<string> set, string path)
        {
            string key = Normalize(path);
            if (key != null) set.Add(key);
        }

        private static string Normalize(string path)
        {
            if (string.IsNullOrWhiteSpace(path)) return null;
            return path.Replace('/', '\\').Trim().ToLowerInvariant();
        }
    }
}
