using System.Collections.Generic;
using System.Data;
using WeldKit.Domain.Wpq.Models;

namespace WeldKit.Application.Abstractions.Wpq
{
    /// <summary>
    /// 焊接工艺评定报告 PQR（表G.2 / 附录C / 附录E / 附录D）端口（按 NB/T 47014-2023 实现 的同名仓储，方法签名逐一对应）。
    /// 数据契约保持原版的 DataTable / 强类型模型，确保界面看到的列与值与原版完全一致。
    /// <para>
    /// 附录E 换热管-管板评定**也在这张表里**（<see cref="Pqr.IsTubeSheet"/> = true，
    /// 接头形式仍记「角接」），表G.2 没有的栏目在 <see cref="PqrTubeSheet"/>（`pqr_tube_sheet`）。
    /// 所以没有单独的"附录E 仓储"：查、增、改、删都走本端口。
    /// </para>
    /// </summary>
    public interface IWpqPqrRepository
    {
        /// <summary>当前数据库文件路径（并入 WeldKit 主库）。</summary>
        string DbPath { get; }

        DataTable GetAll();
        /// <summary>
        /// 所有记录引用的接头简图相对路径（非空）。「清理无主简图」用它算差集 ——
        /// 故意不带整行：扫描只关心这一列，拉几百行业务列没有意义。
        /// </summary>
        IEnumerable<string> GetAllSketchPaths();
        /// <summary>
        /// 统一评定台账：第6/7章 PQR（含附录E） + 附录F 螺柱焊，
        /// 带 <c>rec_src</c>（pqr/stud）与 <c>is_tube_sheet</c> 用于界面按类型分派操作。
        /// </summary>
        DataTable GetLedger();
        DataTable GetByResult(string result);
        Pqr GetById(int id);
        int Insert(Pqr p);
        void Update(Pqr p);
        /// <summary>附录D：更新复合板覆层适用范围（覆层母材厚度 + 覆层焊缝金属厚度两组，D.2.2）。</summary>
        /// <param name="preserveCladBase">true = 保留库里手填的覆层母材两列，只自动重算焊缝金属两列（台账手填优先）。</param>
        void UpdateCladThicknessRange(int id, double? min, double? max,
            double? weldMin = null, double? weldMax = null, bool preserveCladBase = false);
        void UpdateSurfacingMinThickness(int id, double? value);
        void UpdateResult(int id, string result, string approvedBy);
        /// <summary>
        /// 写入厚度适用范围（母材那一组）。上限为 null 表示「上限不限」。
        /// 焊缝金属范围列 2026-11-09 删除，角接母材那组可省（6.1.5.5 默认不限）。
        /// </summary>
        void UpdateQualificationRange(int id, double btMin, double? btMax,
            double? butteringMin = null, double? filletBaseMin = null, double? filletBaseMax = null);
        /// <summary>整体重写某 PQR 的「每种焊接方法的厚度覆盖范围」子表（台账评定合格时用）。</summary>
        void SaveMethodRanges(int pqrId, System.Collections.Generic.List<Domain.Wpq.Models.PqrMethodRange> ranges);
        DataTable Search(string keyword);
        DataTable GetQualifiedPqrs();
        List<Pqr> GetQualifiedPqrModels();
        void Delete(int id);
        DataTable GetProcesses(int pqrId);
        void SaveProcesses(int pqrId, System.Collections.Generic.List<PqrProcess> processes);

        // ===== 附录E 换热管-管板（同一张 pqr 表，专属栏目在 pqr_tube_sheet） =====

        /// <summary>读附录E 专属栏目；该记录没有子表行时返回 null。</summary>
        PqrTubeSheet GetTubeSheet(int pqrId);

        /// <summary>全部已合格的附录E 评定（含子表与工艺参数），供覆盖查询与 E.5.1.1 判定。</summary>
        List<Pqr> GetQualifiedTubeSheetPqrs();

        /// <summary>E.5.1：更新附录E 的评定适用范围（换热管壁厚上下限、孔桥宽度下限）。</summary>
        void UpdateTubeSheetQualificationRange(int id, double? tubeMin, double? tubeMax, double? bwMin);

        // ===== 附录F 螺柱电弧焊（同一张 pqr 表，专属栏目在 pqr_stud_weld） =====

        /// <summary>读附录F 专属栏目；该记录没有子表行时返回 null。</summary>
        PqrStudWeld GetStudWeld(int pqrId);

        /// <summary>
        /// 全部已合格的附录F 评定。2026-11-27 起数据在 pqr + pqr_stud_weld，
        /// 返回的列名沿用原 stud_weld_pqr 的写法（底板/螺柱用 base_plate_* / stud_* 别名），
        /// 让覆盖查询的判定逻辑不必改动。
        /// </summary>
        System.Data.DataTable GetQualifiedStudWeld();
    }
}
