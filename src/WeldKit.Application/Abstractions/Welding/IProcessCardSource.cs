using System.Collections.Generic;
using WeldKit.Domain.Models;

namespace WeldKit.Application.Abstractions.Welding
{
    /// <summary>
    /// 可选的外部过程卡数据源（「从工艺卡收集焊缝」用）。
    /// 独立部署 WeldKit 时无过程卡表，实现返回空集合即可；
    /// 需要收集功能时可将本实现指向含 mbom / pressure_card_row / nozzle_card_row 的 WorkHub 本地库。
    /// </summary>
    public interface IProcessCardSource
    {
        List<PressureCardRow> LoadPressure(string productNo);

        Dictionary<string, List<NozzleCardRow>> LoadNozzle(string productNo);
    }
}
