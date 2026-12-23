using System.Collections.Generic;
using System.Data;
using WeldKit.Domain.Wpq.Models;

namespace WeldKit.Application.Abstractions.Wpq
{
    /// <summary>
    /// 焊接方法（5.1.1） 端口（按 NB/T 47014-2023 实现 的同名仓储，方法签名逐一对应）。
    /// 数据契约保持原版的 DataTable / 强类型模型，确保界面看到的列与值与原版完全一致。
    /// </summary>
    public interface IWpqWeldingMethodRepository
    {
        /// <summary>当前数据库文件路径（并入 WeldKit 主库）。</summary>
        string DbPath { get; }

        DataTable GetAll();
        WeldingMethod GetById(int id);
        int Insert(WeldingMethod wm);
        void Update(WeldingMethod wm);
    }
}
