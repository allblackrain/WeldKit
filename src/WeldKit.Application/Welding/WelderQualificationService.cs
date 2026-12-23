using System;
using System.Collections.Generic;
using WeldKit.Application.Abstractions.WelderCert;
using WeldKit.Domain.WelderCert.Models;
using WeldKit.Domain.WelderCert.Rules;

namespace WeldKit.Application.Welding
{
    /// <summary>
    /// 焊工资格服务（替换原 WeldKit 的 WelderCodeMatcher 五维筛选）：
    /// 改用 TSG Z6002 参考实现 的 TSG Z6002 八维覆盖判定
    /// （焊接方法 ∧ 位置 ∧ 材料 ∧ 厚度 ∧ 外径 ∧ 填充金属 ∧ 堆焊 ∧ 工艺因素）。
    ///
    /// 相比原实现的增强：新增 厚度 / 外径 / 填充金属 / 工艺因素 四个维度，
    /// 并支持牌号反查类别（母材牌号、统一数字代号、焊材型号通配）。
    /// </summary>
    public sealed class WelderQualificationService
    {
        private readonly IWelderCertRepository _repo;

        public WelderQualificationService(IWelderCertRepository repo)
        {
            if (repo == null) throw new ArgumentNullException("repo");
            _repo = repo;
        }

        /// <summary>焊工资格库路径。</summary>
        public string DbPath { get { return _repo.DbPath; } }

        /// <summary>
        /// 按施焊需求筛选满足覆盖条件的焊工资格。
        /// </summary>
        /// <param name="requirement">施焊需求（方法/材料/位置/厚度/外径/填充金属/堆焊/工艺因素）</param>
        /// <param name="operatorType">操作类型：手工焊焊工 / 焊机操作工</param>
        /// <returns>覆盖该需求的资格列表（含焊工姓名）</returns>
        public List<WeldingQualification> FindCoveredQualifications(
            CoverageRequirement requirement, string operatorType)
        {
            var all = _repo.GetAllQualifications();
            if (all == null || all.Count == 0)
            {
                return new List<WeldingQualification>();
            }

            var result = new List<WeldingQualification>();
            foreach (var qual in all)
            {
                if (CoverageRuleService.CheckCoverage(qual, requirement, operatorType))
                {
                    result.Add(qual);
                }
            }
            return result;
        }

        /// <summary>
        /// 按施焊需求筛选，并返回"逐项不通过原因"（与原实现的诊断体验一致）。
        /// </summary>
        public List<QualificationMatchDiagnosis> FindWithDiagnosis(
            CoverageRequirement requirement, string operatorType)
        {
            var list = new List<QualificationMatchDiagnosis>();
            var all = _repo.GetAllQualifications() ?? new List<WeldingQualification>();

            foreach (var qual in all)
            {
                var reasons = new List<string>();

                if (!MethodMatches(qual, requirement)) reasons.Add("焊接方法不匹配");
                if (!CoverageRuleService.CheckPositionCoverage(
                        qual.TestPiecePosition, requirement.Position, requirement.Diameter))
                    reasons.Add("试件位置不覆盖");
                if (!CoverageRuleService.CheckMaterialCoverage(
                        qual.MaterialCategory, requirement.Material, operatorType))
                    reasons.Add("材料类别不覆盖");
                if (!CoverageRuleService.CheckThicknessCoverage(
                        qual.TestPiecePosition, qual.WeldMetalThickness,
                        requirement.Position, requirement.Thickness, operatorType))
                    reasons.Add("厚度不在覆盖范围");
                if (!CoverageRuleService.CheckDiameterCoverage(
                        qual.TestPiecePosition, qual.WeldMetalThickness, qual.OuterDiameter,
                        requirement.Position, requirement.Diameter, operatorType))
                    reasons.Add("外径不在覆盖范围");
                if (!CoverageRuleService.CheckFillerCoverage(
                        qual.FillerMetalCategory, requirement.Filler))
                    reasons.Add("填充金属类别不匹配");
                if (!CoverageRuleService.CheckStackCoverage(
                        qual, requirement.StackType, requirement.Filler, requirement.Method))
                    reasons.Add("堆焊要求不满足");

                list.Add(new QualificationMatchDiagnosis
                {
                    Qualification = qual,
                    Covered = reasons.Count == 0
                              && !CoverageRuleService.NeedsReexamForFactorChange(
                                  qual.WeldingProcessFactor, requirement.Factors, qual.MaterialCategory),
                    RejectReasons = reasons
                });
            }

            return list;
        }

        /// <summary>根据母材牌号（或统一数字代号）反查材料类别。</summary>
        public CategoryRow LookupMaterialCategory(string grade)
        {
            return GradeLookupService.FindMaterial(grade, _repo.GetAllMaterialGrades());
        }

        /// <summary>根据填充金属牌号（或型号）反查类别。</summary>
        public CategoryRow LookupFillerCategory(string grade)
        {
            return GradeLookupService.FindFiller(grade, _repo.GetAllFillerMetalGrades());
        }

        /// <summary>读取全部焊工资格（管理界面列表）。</summary>
        public List<WeldingQualification> GetAllQualifications()
        {
            return _repo.GetAllQualifications() ?? new List<WeldingQualification>();
        }

        /// <summary>读取全部焊工名录（管理界面列表）。</summary>
        public List<Welder> GetAllWelders()
        {
            return _repo.GetAllWelders() ?? new List<Welder>();
        }

        private static bool MethodMatches(WeldingQualification qual, CoverageRequirement req)
        {
            if (req == null || string.IsNullOrWhiteSpace(req.Method))
            {
                return true;    // 未限定方法
            }
            return string.Equals(qual.WeldMethod, req.Method, StringComparison.OrdinalIgnoreCase);
        }
    }

    /// <summary>单条资格的匹配诊断结果。</summary>
    public sealed class QualificationMatchDiagnosis
    {
        public WeldingQualification Qualification { get; set; }

        /// <summary>是否覆盖该需求。</summary>
        public bool Covered { get; set; }

        /// <summary>不通过的原因（为空表示全部通过）。</summary>
        public List<string> RejectReasons { get; set; }
    }
}
