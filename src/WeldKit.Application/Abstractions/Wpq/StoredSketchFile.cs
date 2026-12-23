using System;

namespace WeldKit.Application.Abstractions.Wpq
{
    /// <summary>「清理无主简图」扫描出来的一条文件记录。</summary>
    public sealed class StoredSketchFile
    {
        /// <summary>库里存的那种相对路径，形如 <c>Sketches\pqr\a1b2.png</c>（不随根目录变化）。</summary>
        public string RelativePath { get; set; }

        /// <summary>文件字节数（显示"可释放 X MB"用）。</summary>
        public long SizeBytes { get; set; }

        public DateTime LastWriteUtc { get; set; }
    }
}
