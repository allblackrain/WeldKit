using System;
using System.Collections.Generic;
using System.Text;
using WeldKit.Domain.WelderCert.Models;

namespace WeldKit.Domain.WelderCert.Rules
{
    public class CodeBuilderService
    {
        // ===== 以下参考表数据源统一取自参考数据端口（表 A-1~A-5）=====
        // 原版直连 DatabaseService 读取并 Lazy 缓存；WeldKit 为四层架构，Domain 不得做 IO，
        // 故改为经 WelderCertReference 注入（由基础设施层从 SQLite 装载，
        // 修改种子数据 SeedData 即可全界面同步）。

        /// <summary>焊接方法代号 (表A-1)</summary>
        public static Dictionary<string, string> WeldMethods { get { return WelderCertReference.WeldMethods; } }

        /// <summary>金属材料类别 (表A-2)</summary>
        public static Dictionary<string, string> MaterialCategories { get { return WelderCertReference.MaterialCategories; } }

        /// <summary>试件位置代号 (表A-4)。同名代号（板/管，如 2G）保留首个，仅用于预览描述；
        /// 出码器下拉位置另用保留板/管两条目的取数方式。</summary>
        public static Dictionary<string, string> TestPiecePositions { get { return WelderCertReference.TestPiecePositions; } }

        /// <summary>填充金属类别 (表A-3)</summary>
        public static Dictionary<string, string> FillerMetalCategories { get { return WelderCertReference.FillerMetalCategories; } }

        /// <summary>焊接工艺因素代号 (表A-5)</summary>
        public static Dictionary<string, string> WeldingProcessFactors { get { return WelderCertReference.WeldingProcessFactors; } }

        /// <summary>焊接工艺因数代号 → 自动化级别(手工焊/机动焊/自动焊/摩擦焊)，供下拉按操作类型分组</summary>
        public static Dictionary<string, string> WeldingProcessFactorLevels { get { return WelderCertReference.WeldingProcessFactorLevels; } }

        /// <summary>
        /// 生成手工焊焊工操作技能考试项目代号
        /// 格式: ①-②-③-④/⑤-⑥-⑦（④为空时作 ①-②-③-⑤-⑥-⑦）
        /// </summary>
        public static string BuildManualWelderCode(TestProjectCode code)
        {
            var sb = new StringBuilder();

            // ① 焊接方法代号（堆焊: 方法后加 (NS/NM+试件母材厚度)）
            string methodPart = code.WeldMethod;
            if (!string.IsNullOrEmpty(code.StackType))
                methodPart += "(" + code.StackType + code.StackThickness + ")";
            sb.Append(methodPart);

            // ② 金属材料类别代号
            if (!string.IsNullOrEmpty(code.MaterialCategory))
                sb.Append("-").Append(code.MaterialCategory);

            // ③ 试件位置代号
            string posPart = code.TestPiecePosition;
            if (code.HasBacking)
                posPart += "(K)";
            sb.Append("-").Append(posPart);

            // ④ 焊缝金属厚度
            if (!string.IsNullOrEmpty(code.WeldMetalThickness))
                sb.Append("-").Append(code.WeldMetalThickness);

            // ⑤ 外径：若④（焊缝金属厚度）存在则④/⑤用"/"；否则③/⑤用"-"
            if (!string.IsNullOrEmpty(code.OuterDiameter))
                sb.Append(string.IsNullOrEmpty(code.WeldMetalThickness) ? "-" : "/").Append(code.OuterDiameter);

            // ⑥ 填充金属类别代号
            if (!string.IsNullOrEmpty(code.FillerMetalCategory))
                sb.Append("-").Append(code.FillerMetalCategory);

            // ⑦ 焊接工艺因素代号
            if (!string.IsNullOrEmpty(code.WeldingProcessFactor))
                sb.Append("-").Append(code.WeldingProcessFactor);

            return sb.ToString();
        }

        /// <summary>
        /// 生成机动焊/自动焊焊工操作技能考试项目代号
        /// 格式: ①-②-③
        /// </summary>
        public static string BuildMachineWelderCode(TestProjectCode code)
        {
            var sb = new StringBuilder();

            // ① 焊接方法代号（堆焊: 方法后加 (NS/NM+试件母材厚度)）
            string methodPart = code.WeldMethod;
            if (!string.IsNullOrEmpty(code.StackType))
                methodPart += "(" + code.StackType + code.StackThickness + ")";
            sb.Append(methodPart);

            // ② 试件位置代号
            string posPart = code.TestPiecePosition;
            if (code.HasBacking)
                posPart += "(K)";
            sb.Append("-").Append(posPart);

            // ③ 焊接工艺因素代号
            if (!string.IsNullOrEmpty(code.WeldingProcessFactor))
                sb.Append("-").Append(code.WeldingProcessFactor);

            return sb.ToString();
        }

        /// <summary>
        /// 根据操作类型生成考试项目代号
        /// </summary>
        public static string BuildCode(TestProjectCode code)
        {
            if (code.OperatorType == "手工焊")
                return BuildManualWelderCode(code);
            else
                return BuildMachineWelderCode(code);
        }

        /// <summary>
        /// 解析考试项目代号
        /// </summary>
        public static TestProjectCode ParseCode(string code)
        {
            if (string.IsNullOrEmpty(code)) return null;

            var result = new TestProjectCode();
            var parts = code.Split('-');

            if (parts.Length >= 1)
            {
                // 解析焊接方法（含堆焊 (NS/NM+母材厚度)）
                string method = parts[0];
                int bp = method.IndexOf('(');
                int ep = method.IndexOf(')');
                if (bp >= 0 && ep > bp)
                {
                    string inner = method.Substring(bp + 1, ep - bp - 1);
                    if (inner.StartsWith("NS")) result.StackType = "NS";
                    else if (inner.StartsWith("NM")) result.StackType = "NM";
                    if (inner.Length > 2) result.StackThickness = inner.Substring(2);
                    method = method.Substring(0, bp);
                }
                result.WeldMethod = method;
            }

            if (code.Contains("(K)"))
                result.HasBacking = true;

            return result;
        }

        /// <summary>
        /// 生成推荐考试代号
        /// </summary>
        public static List<string> GenerateRecommendedCodes(string weldMethod, string operatorType)
        {
            var recommendations = new List<string>();

            if (operatorType == "手工焊")
            {
                // 推荐常见组合
                var positions = new[] { "6G", "5G", "2G", "1G" };
                var materials = new[] { "FeⅠ", "FeⅡ", "FeⅢ", "FeⅣ" };
                var fillers = new[] { "Fef3J", "Fef3", "Fef1", "FefS" };

                foreach (var pos in positions)
                {
                    foreach (var mat in materials)
                    {
                        foreach (var filler in fillers)
                        {
                            var code = new TestProjectCode
                            {
                                WeldMethod = weldMethod,
                                MaterialCategory = mat,
                                TestPiecePosition = pos,
                                HasBacking = false,
                                WeldMetalThickness = "t≥12",
                                FillerMetalCategory = filler,
                                OperatorType = operatorType
                            };
                            recommendations.Add(BuildManualWelderCode(code));
                        }
                    }
                }
            }
            else
            {
                var positions = new[] { "6G", "5G", "2G", "1G" };
                foreach (var pos in positions)
                {
                    var code = new TestProjectCode
                    {
                        WeldMethod = weldMethod,
                        TestPiecePosition = pos,
                        HasBacking = false,
                        WeldingProcessFactor = "06",
                        OperatorType = operatorType
                    };
                    recommendations.Add(BuildMachineWelderCode(code));
                }
            }

            return recommendations;
        }
    }
}
