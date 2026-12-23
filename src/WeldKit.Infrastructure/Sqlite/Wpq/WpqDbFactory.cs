using System.IO;
using WeldKit.Application.Abstractions;
using WeldKit.Infrastructure.Settings;

namespace WeldKit.Infrastructure.Sqlite.Wpq
{
    /// <summary>
    /// 焊接评定库（<c>WeldKit_Wpq.db</c>）的连接工厂。
    ///
    /// **按域分库**：焊接评定的表（原 17 张，删掉冗余 welders 后 16 张）原先并入主库 <c>gs.d2m.db</c>，与 BOM 规则等应用表混放，
    /// 导致表名易混（如主库与本地库都有「wps」概念）。现拆为独立库，沿用在
    /// <c>WeldKit_WelderCert.db</c> 上已验证的模式：默认放用户数据目录，可通过设置改到共享盘多人共用。
    ///
    /// 单独派生一个类型（而非复用主库工厂）是为了让 DI 能按类型区分多个库。
    /// </summary>
    public sealed class WpqDbFactory : SqliteConnectionFactory
    {
        public WpqDbFactory(ISettingsStore settings)
            : base(settings,
                   FileSettingsStore.WpqDbPathKey,
                   FileSettingsStore.WpqDbPathDefault)
        {
        }
    }
}
