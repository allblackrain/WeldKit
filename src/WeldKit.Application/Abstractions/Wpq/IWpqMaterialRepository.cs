using System.Collections.Generic;
using System.Data;
using WeldKit.Domain.Wpq.Models;

namespace WeldKit.Application.Abstractions.Wpq
{
    /// <summary>
    /// 母材/填充金属/牌号别名（表1~表4） 端口（按 NB/T 47014-2023 实现 的同名仓储，方法签名逐一对应）。
    /// 数据契约保持原版的 DataTable / 强类型模型，确保界面看到的列与值与原版完全一致。
    /// </summary>
    public interface IWpqMaterialRepository
    {
        /// <summary>当前数据库文件路径（并入 WeldKit 主库）。</summary>
        string DbPath { get; }

        DataTable GetAllBaseMetals();
        DataTable SearchBaseMetals(string keyword);
        BaseMetal ResolveBaseMetal(string input);
        string StripRomanNumeralSuffix(string grade);
        BaseMetal GetBaseMetalById(int id);
        int InsertBaseMetal(BaseMetal bm);
        void UpdateBaseMetal(BaseMetal bm);
        void DeleteBaseMetal(int id);
        DataTable GetDistinctCategories();
        DataTable GetGroupsByCategory(string category);

        // === 母材分类分组（2026-11-06 从 base_metal_grades 拆成独立表）===
        /// <summary>全部分类分组，按 id（= 播种顺序 / 标准表1 顺序）排；不含统计列。</summary>
        DataTable GetAllBaseMetalGroups();
        DataTable SearchBaseMetalGroups(string keyword);
        BaseMetalGroup GetBaseMetalGroupById(int id);
        int InsertBaseMetalGroup(BaseMetalGroup g);
        void UpdateBaseMetalGroup(BaseMetalGroup g);
        /// <summary>删除（软删）分组；组下还有启用中的牌号时抛 InvalidOperationException。</summary>
        void DeleteBaseMetalGroup(int id);
        int CountBaseMetalsInGroup(int groupId);
        double GetFillerTensileStrengthByClassification(string classificationCode);
        DataTable GetAllFillerMetals();
        DataTable SearchFillerMetals(string keyword);
        FillerMetal GetFillerMetalById(int id);
        int InsertFillerMetal(FillerMetal fm);
        void UpdateFillerMetal(FillerMetal fm);
        void DeleteFillerMetal(int id);
        DataTable GetFillerMetalsByType(string fillerType);
        DataTable GetFillerMetalsByBaseMetalCategory(string category);
        FillerMetal ResolveFillerMetal(string input);
        FillerMetal ResolveFillerInput(string input);
        DataTable GetAllFillerMetalGrades();
        DataTable SearchFillerMetalGrades(string keyword);
        FillerMetalGrade GetFillerMetalGradeById(int id);
        FillerMetalGrade GetFillerMetalGradeByGrade(string gradeOrModel);
        int InsertFillerMetalGrade(FillerMetalGrade a);
        void UpdateFillerMetalGrade(FillerMetalGrade a);
        void DeleteFillerMetalGrade(int id);
    }
}
