using System;
using System.Collections.Generic;
using System.Data;
using WeldKit.Domain.WelderCert.Models;

namespace WeldKit.Application.Abstractions.WelderCert
{
    /// <summary>
    /// 焊工资格（TSG Z6002—2026）数据端口 —— 复刻自 TSG Z6002 参考实现 的 DatabaseService，
    /// 方法签名逐一对应。数据契约保持原版的强类型模型 / DataTable / KeyValuePair 列表。
    /// </summary>
    public interface IWelderCertRepository
    {
        /// <summary>焊工资格库文件路径。</summary>
        string DbPath { get; }

        /// <summary>切换数据库文件位置（对应原版 SetDbPath）：更新路径并确保表结构存在。</summary>
        void SetDbPath(string path);

        /// <summary>建表 + 基础数据种子（幂等，可每次启动调用）。</summary>
        void EnsureCreatedWithSeed();
        List<Welder> GetAllWelders();
        Welder GetWelderById(int id);
        List<Welder> SearchWelders(string keyword);
        List<Welder> SearchWeldersByCategory(string keyword, string materialCode, string fillerCode);
        int AddWelder(Welder w);
        void UpdateWelder(Welder w);
        void DeleteWelder(int id);
        List<WeldingQualification> GetQualificationsByWelderId(int welderId);
        List<WeldingQualification> GetAllQualifications();
        List<WeldingQualification> SearchQualifications(string weldMethod, string materialCategory, string position, string fillerMetal, string operatorType = null);
        int AddQualification(WeldingQualification q);
        void UpdateQualification(WeldingQualification q);
        void DeleteQualification(int id);
        List<KeyValuePair<string, string>> GetWeldMethods();
        List<KeyValuePair<string, string>> GetMaterialCategories();
        List<KeyValuePair<string, string>> GetTestPiecePositions();
        List<Tuple<string, string, string>> GetTestPiecePositionsWithCategory();
        List<KeyValuePair<string, string>> GetFillerMetalCategories();
        List<KeyValuePair<string, string>> GetWeldingProcessFactors();
        List<KeyValuePair<string, string>> GetWeldingProcessFactorLevels();
        List<MaterialGradeRow> GetAllMaterialGrades();
        List<FillerGradeRow> GetAllFillerMetalGrades();
    }
}
