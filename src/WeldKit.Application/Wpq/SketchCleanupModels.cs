using System;
using System.Collections.Generic;

namespace WeldKit.Application.Wpq
{
    /// <summary>扫描出来的一个无主简图（库里有记录引用不到它）。</summary>
    public sealed class OrphanSketch
    {
        /// <summary>库里存的那种相对路径，形如 <c>Sketches\pqr\a1b2.png</c>。</summary>
        public string RelativePath { get; set; }

        public long SizeBytes { get; set; }

        public DateTime LastWriteUtc { get; set; }

        /// <summary>给界面显示用的大小（KB / MB）。</summary>
        public string SizeText
        {
            get
            {
                if (SizeBytes >= 1024 * 1024) return (SizeBytes / 1024.0 / 1024.0).ToString("0.##") + " MB";
                return Math.Max(1, (long)Math.Ceiling(SizeBytes / 1024.0)) + " KB";
            }
        }
    }

    /// <summary>「清理无主简图」的扫描结果。</summary>
    public sealed class SketchScanResult
    {
        public SketchScanResult()
        {
            Orphans = new List<OrphanSketch>();
        }

        /// <summary>磁盘上 Sketches 里的文件总数（含被引用的）。</summary>
        public int FileCount { get; set; }

        /// <summary>库里被引用到的路径条数（PQR + pWPS 合计，含在别的机器上录的）。</summary>
        public int ReferencedCount { get; set; }

        /// <summary>无主文件（可以删的）。</summary>
        public IReadOnlyList<OrphanSketch> Orphans { get; set; }

        /// <summary>无主文件合计字节数。</summary>
        public long OrphanBytes { get; set; }

        /// <summary>扫描的是哪个目录（提示里要显示，用户才知道共享盘通没通）。</summary>
        public string BaseDir { get; set; }
    }
}
