using System;
using Microsoft.Data.Sqlite;
using WeldKit.Domain.Logging;

namespace WeldKit.Infrastructure.Sqlite.Wpq
{
    /// <summary>
    /// 焊接评定库（<c>WeldKit_Wpq.db</c>）的就绪入口：建表 + 基础数据种子（幂等）。
    ///
    /// <para><b>结构变更怎么办</b>（2026-11-05 用户定）：**直接删掉库文件**，程序下次启动会按当前
    /// 建表脚本重建并重新播种基础数据。程序不写 ALTER 补丁，也不做「结构不符自动备份重建」——
    /// 开发阶段结构天天变，那套逻辑只会变成另一份需要维护、且永远慢一拍的代码。
    /// 库是旧结构时的表现是运行时报 <c>no such column</c>，看到这个错就说明该删库了。</para>
    ///
    /// <para><b>唯一例外：表名改名</b>（2026-11-07）。共享盘上的 WeldKit_Wpq.db 删不掉，
    /// 所以 <see cref="WpqSchema"/> 里有一段一次性「旧表名 → 新表名」的 RENAME 迁移，
    /// 只处理四张基础数据表，不碰列结构。除此之外仍不写迁移补丁。</para>
    ///
    /// <para><b>演进说明</b>：焊接评定的表最初并入主库 <c>gs.d2m.db</c>，与 BOM 规则等应用表混放；
    /// 后按「按域分库」拆为独立库（沿用 <c>WeldKit_WelderCert.db</c> 的模式）。搬迁早已完成 ——
    /// 随着 <c>gs.d2m.db</c> 在 2026-10-12 退役，当年那段「启动时从主库搬遗留表」的代码也一并删除，
    /// 程序不再读写该库。</para>
    ///
    /// <para>程序现在只用四个库：<c>WeldKit_Welding.db</c>（标准资料）、<c>WeldKit_Welding.db</c>（项目数据）、
    /// <c>WeldKit_Wpq.db</c>（焊接评定）、<c>WeldKit_WelderCert.db</c>（焊工资格）。</para>
    /// </summary>
    public sealed class WpqDatabase
    {
        private readonly WpqDbFactory _factory;

        public WpqDatabase(WpqDbFactory factory)
        {
            if (factory == null)
            {
                throw new ArgumentNullException("factory");
            }
            _factory = factory;
        }

        /// <summary>本模块库文件路径。</summary>
        public string DbPath
        {
            get { return _factory.DbPath; }
        }

        /// <summary>就绪失败的原因（成功时为 null），给界面层直接展示。</summary>
        public string LastError { get; private set; }

        /// <summary>
        /// 建表 + 基础数据播种（幂等，可每次启动调用）。
        ///
        /// <para>WeldKit_Wpq.db 在目录可能不可写，故整体不抛异常：数据库路径不可达 / 目录不可写时只记警告并返回 false，
        /// 不能因此进不了主界面。</para>
        /// </summary>
        /// <returns>是否就绪。</returns>
        public bool EnsureReady()
        {
            LastError = null;
            try
            {
                Initialize();
                FileLog.Info("焊接评定库就绪：" + DbPath);
                return true;
            }
            catch (Exception ex)
            {
                // 把异常类型与消息都记全：只写「多为数据库路径不可达」会把真实的代码缺陷掩盖掉。
                LastError = "焊接评定库无法打开或初始化：" + ex.Message;
                FileLog.Warn("焊接评定库就绪失败（WeldKit_Wpq.db）：" + ex.GetType().Name + "：" + ex.Message
                             + " —— 若非数据库路径不可达，请检查建表/播种逻辑（库可能停在半初始化状态）");
                return false;
            }
        }

        /// <summary>打开库并建表/播种。</summary>
        private void Initialize()
        {
            SqliteDatabasePaths.EnsureDbFile(DbPath);
            using (var conn = (SqliteConnection)_factory.CreateOpenConnection())
            {
                WpqSchema.Initialize(conn);
            }
        }
    }
}
