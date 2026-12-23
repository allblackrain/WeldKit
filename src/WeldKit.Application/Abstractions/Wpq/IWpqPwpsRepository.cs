using System.Collections.Generic;
using System.Data;
using WeldKit.Domain.Wpq.Models;

namespace WeldKit.Application.Abstractions.Wpq
{
    /// <summary>
    /// 预焊接工艺规程 pWPS（表G.1） 端口（按 NB/T 47014-2023 实现 的同名仓储，方法签名逐一对应）。
    /// 数据契约保持原版的 DataTable / 强类型模型，确保界面看到的列与值与原版完全一致。
    /// </summary>
    public interface IWpqPwpsRepository
    {
        /// <summary>当前数据库文件路径（并入 WeldKit 主库）。</summary>
        string DbPath { get; }

        DataTable GetAll();
        /// <summary>所有记录引用的接头简图相对路径（非空），供「清理无主简图」算差集。</summary>
        IEnumerable<string> GetAllSketchPaths();
        DataTable GetByStatus(string status);
        Pwps GetById(int id);
        Pwps GetByNo(string pwpsNo);
        int Insert(Pwps p);
        void Update(Pwps p);
        void UpdateStatus(int id, string status);
        void Delete(int id);
        DataTable GetProcesses(int pwpsId);
        DataTable GetMethodRanges(int pwpsId);
        /// <summary>附录E 换热管-管板专属参数（没有记录返回 null）。</summary>
        Domain.Wpq.Models.PwpsTubeSheet GetTubeSheet(int pwpsId);
        /// <summary>附录F 螺柱电弧焊专属参数（没有记录返回 null）。</summary>
        Domain.Wpq.Models.PwpsStudWeld GetStudWeld(int pwpsId);
        void SaveMethodRanges(int pwpsId, System.Collections.Generic.List<PwpsMethodRange> ranges);
        void SaveProcesses(int pwpsId, System.Collections.Generic.List<PwpsProcess> processes);
        DataTable Search(string keyword);
    }
}
