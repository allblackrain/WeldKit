using System.Collections.Generic;
using System.Data;
using WeldKit.Application.Abstractions.Wpq;

namespace WeldKit.Infrastructure.Sqlite.Wpq
{
    /// <summary>参考数据（热处理状态 / 焊接位置 / 保护气体）读取。表由 `WpqSchema` 一次性播种。</summary>
    public class ReferenceRepository : WpqRepositoryBase, IWpqReferenceRepository
    {
        public ReferenceRepository(WpqDbFactory factory) : base(factory) { }

        public DataTable GetPwhtStates()
        {
            return ExecuteQuery(
                "SELECT code, name, short_name, note FROM pwht_states WHERE is_active=1 ORDER BY code");
        }

        public DataTable GetWeldPositions(string group = null)
        {
            if (string.IsNullOrWhiteSpace(group))
                return ExecuteQuery(
                    "SELECT code, name, group_name, note FROM weld_positions WHERE is_active=1 ORDER BY sort_no, code");

            return ExecuteQuery(
                "SELECT code, name, group_name, note FROM weld_positions WHERE is_active=1 AND group_name=@g ORDER BY sort_no, code",
                new Dictionary<string, object> { { "@g", group.Trim() } });
        }

        public DataTable GetShieldingGases()
        {
            return ExecuteQuery(
                "SELECT code, name, gas_kind, standard FROM shielding_gases WHERE is_active=1 ORDER BY sort_no, code");
        }

        public DataTable GetGrooveTypes()
        {
            return ExecuteQuery(
                "SELECT code, name FROM groove_types WHERE is_active=1 ORDER BY sort_no, code");
        }
    }
}
