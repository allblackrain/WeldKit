using System.Data;

namespace WeldKit.Application.Abstractions.Wpq
{
    /// <summary>
    /// 参考数据查询（焊后热处理状态 / 焊接位置 / 保护气体）。
    /// 三张表只作「下拉来源 + 显示文字」，PQR/pWPS 存的仍是值快照（代码或文本），不做外键。
    /// </summary>
    public interface IWpqReferenceRepository
    {
        /// <summary>焊后热处理状态（按 code 升序，code 即 `pwht_category` 取值）。</summary>
        DataTable GetPwhtStates();

        /// <summary>焊接位置；<paramref name="group"/> 传 null/空返回全部，否则按「对接/角接/管板」过滤。</summary>
        DataTable GetWeldPositions(string group = null);

        /// <summary>保护气体（按 sort_no 升序）。</summary>
        DataTable GetShieldingGases();

        /// <summary>坡口形式（按 sort_no 升序）。</summary>
        DataTable GetGrooveTypes();
    }
}
