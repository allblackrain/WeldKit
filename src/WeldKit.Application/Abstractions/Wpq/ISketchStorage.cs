using System.Collections.Generic;

namespace WeldKit.Application.Abstractions.Wpq
{
    /// <summary>
    /// 接头简图存储端口：图片文件落在「简图根目录\Sketches\{子目录}\」，库里只存相对路径。
    /// <para>
    /// 2026-10-23：原 <c>Domain/Wpq/Rules/SketchStorage</c> 做了文件 IO（复制/删除/存在判断），
    /// 属于技术设施不该待在 Domain；拆成「端口在 Application、实现在 Infrastructure」，
    /// Domain 侧保持零 IO。
    /// </para>
    /// <para>
    /// 2026-11-13：根目录由「本机 %APPDATA%\WeldKit」改为 **WeldKit_Wpq.db 所在目录**。
    /// 原因：库里存的是全组共享的评定数据，图却锁在录入那台机器上 —— 别人打开同一条 PQR
    /// 简图区空白、打印报告也没图，而且不报错。库在共享盘（默认
    /// <c>WeldKit_Wpq.db 所在目录（可配置到共享目录）</c>），图跟着落在同目录的 <c>Sketches\</c>，
    /// 天然共享。旧图（仍在 %APPDATA%\WeldKit\Sketches 下）由实现负责回退解析，不会突然看不见。
    /// </para>
    /// </summary>
    public interface ISketchStorage
    {
        /// <summary>简图根目录 —— WeldKit_Wpq.db 所在目录；拿不到库路径时退回 %APPDATA%\WeldKit。</summary>
        string Root { get; }

        /// <summary>简图存放目录（根目录下 Sketches）。</summary>
        string BaseDir { get; }

        /// <summary>
        /// 把源图片复制到 Sketches/{subFolder}/，返回相对路径（<c>Sketches\pqr\xxx.png</c>）。
        /// 仅允许 jpg/jpeg/png；目录不可写（共享盘断开 / 无权限）或源文件不存在时返回 null，不抛异常。
        /// </summary>
        string Store(string sourcePath, string subFolder);

        /// <summary>把存储的相对/绝对路径解析为绝对路径；文件不存在返回 null（含旧版 %APPDATA% 回退）。</summary>
        string Resolve(string storedPath);

        /// <summary>删除已存储的图片文件（替换、清除、删记录时调用，忽略失败；两处根目录都试）。</summary>
        void Delete(string storedPath);

        /// <summary>
        /// 列出 Sketches 目录下所有已存图片（相对路径 / 大小 / 修改时间），供「清理无主简图」扫描。
        /// 目录不存在时返回空列表。
        /// </summary>
        IReadOnlyList<StoredSketchFile> ListStored();
    }
}
