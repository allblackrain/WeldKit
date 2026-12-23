using System;
using System.Threading;
using Microsoft.Data.Sqlite;

namespace WeldKit.Infrastructure.Sqlite
{
    /// <summary>
    /// 共享库（网络盘上的 <c>Mpp_Core.db</c> / <c>WeldKit_Welding.db</c>）**写操作防护**。
    ///
    /// <para>背景：这些库放在共享盘上，多客户端可能同时写（维护工艺规则、物料类别、
    /// 播种标准表）。SQLite 全库只有一把写锁，且其文件锁在 SMB 上不完全可靠——
    /// 并发写既可能拿到 <c>SQLITE_BUSY</c>，也可能因锁失效导致库文件损坏。
    /// <c>WeldKit_Welding.db</c> 装着 19 张标准数据表（法兰/鞍座等），损坏后重建成本高。</para>
    ///
    /// <para>本类做两点防护：</para>
    /// <list type="number">
    /// <item><b>BEGIN IMMEDIATE</b>：事务开始即取写锁，而非等到第一条写语句才升级锁。
    /// 这既避免"读后升级写"造成的死锁，又把「先查询再插入」整体串行化，
    /// 消除 check-then-act 竞态（该库的映射表没有唯一约束，无法靠 INSERT OR IGNORE 兜底）。</item>
    /// <item><b>BUSY/LOCKED 重试</b>：网络盘上锁释放存在延迟，线性退避重试比直接失败更合适。</item>
    /// </list>
    ///
    /// <para>注意：用于**可配置到共享目录的库**——<c>WeldKit_Welding.db</c>（标准资料）以及自 2026-10-12 起
    /// 也迁到共享盘的 <c>WeldKit_Wpq.db</c> / <c>WeldKit_WelderCert.db</c>（多人可写，会踩 check-then-act 竞态）。
    /// 本地单机库 <c>WeldKit_Welding.db</c> 是个人电脑单写，无需此机制。</para>
    /// </summary>
    internal static class SqliteWriteGuard
    {
        private const int SqliteBusy = 5;
        private const int SqliteLocked = 6;

        /// <summary>默认重试次数（含首次），退避 150/300/450ms。</summary>
        public const int DefaultAttempts = 4;

        /// <summary>在 BEGIN IMMEDIATE 事务中执行写操作，遇锁竞争自动重试。</summary>
        public static T Execute<T>(SqliteConnection conn, Func<SqliteTransaction, T> work,
            int maxAttempts = DefaultAttempts)
        {
            if (conn == null)
            {
                throw new ArgumentNullException("conn");
            }
            if (work == null)
            {
                throw new ArgumentNullException("work");
            }

            for (int attempt = 1; ; attempt++)
            {
                try
                {
                    // deferred: false → BEGIN IMMEDIATE（取写锁）
                    using (var tran = conn.BeginTransaction(deferred: false))
                    {
                        T result = work(tran);
                        tran.Commit();
                        return result;
                    }
                }
                catch (SqliteException ex)
                    when ((ex.SqliteErrorCode == SqliteBusy || ex.SqliteErrorCode == SqliteLocked)
                          && attempt < maxAttempts)
                {
                    Thread.Sleep(150 * attempt);
                }
            }
        }

        /// <summary>在 BEGIN IMMEDIATE 事务中执行写操作（无返回值），遇锁竞争自动重试。</summary>
        public static void Execute(SqliteConnection conn, Action<SqliteTransaction> work,
            int maxAttempts = DefaultAttempts)
        {
            Execute<object>(conn, tran => { work(tran); return null; }, maxAttempts);
        }
    }
}
