using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using WeldKit.Domain.Models;

namespace WeldKit.Domain.Rules
{
    /// <summary>
    /// 焊接业务规则（原 MppExcelAddIn.Welding.WeldingLogicService 迁移）：
    /// 1. 焊接方法判定
    /// 2. 焊工项目代号生成（TSG Z6002）
    /// 纯逻辑，不读库；原 PQR 7 步过滤推荐已于 2026-11-25 删除（改由 Wpq 的 PqrApplicabilityService 判定）。
    /// </summary>
    public class WeldingLogicService
    {
        #region 焊接方法判定

        /// <summary>
        /// 焊接界面的方法下拉预设候选（按常用程度排序，2026-11-17 用户要求）。
        /// 用户可直接选；推荐评定时若没选，才用 <see cref="DetermineMethod"/> 推导。
        /// </summary>
        public static readonly string[] PresetMethods = { "SMAW", "GTAW", "SAW", "FCAW" };

        /// <summary>
        /// 推荐评定时的方法取值：用户选过就用用户的，没选才按焊缝推导。
        /// </summary>
        public static string ResolveMethodForRecommendation(string selectedMethod, WeldDataModel weld)
        {
            return string.IsNullOrWhiteSpace(selectedMethod)
                ? DetermineMethod(weld) : selectedMethod.Trim();
        }

        /// <summary>
        /// 根据焊缝位置、类别、直径判定默认焊接方法。
        /// </summary>
        public static string DetermineMethod(WeldDataModel weld)
        {
            string cat = weld.GetWeldCategory().ToUpper();
            string position = (weld.Part ?? "").Trim();
            double? diameter = weld.Diameter;

            // Ct（换热管-管板）默认 GTAW。
            // 注意：不能用 cat == "CT"，GetWeldCategory() 对 Ct 返回的是 "C"，
            // 原写法为永远不成立的死代码，导致 Ct 误判为 SMAW。
            if (weld.GetSpecimenType() == "换热管-管板") return "GTAW";

            // C 类 / D 类 / E 类焊缝：SMAW
            if (cat == "C" || cat == "D" || cat == "E") return "SMAW";

            // A / B 类：按位置与直径
            if (cat == "A" || cat == "B")
            {
                if (position == "筒体")
                {
                    if (diameter.HasValue && diameter.Value > 900) return "SAW";
                    return "SMAW";
                }
                if (position == "接管")
                {
                    if (diameter.HasValue && diameter.Value > 400) return "SAW";
                    return "SMAW";
                }
                return "SMAW";
            }

            return "SMAW";
        }

        #endregion

        #region 焊工项目代号生成（TSG Z6002）

        /// <summary>去除牌号后缀（如 16MnIII -> 16Mn，S30408III -> S30408）</summary>
        private static string CleanGrade(string grade)
        {
            if (string.IsNullOrEmpty(grade)) return grade;
            string s = grade.Trim();
            // 去除 I/II/III 等级后缀
            s = Regex.Replace(s, @"\s*(I{1,3}|II|III)\s*$", "", RegexOptions.IgnoreCase);
            return s.Trim();
        }

        /// <summary>
        /// 依据界面数据按 TSG Z6002 生成焊工项目代号字符串。
        /// 只是"待查代号"——是否已有焊工覆盖该需求，由 <c>FilterWelderCodes</c> 查 WeldKit_WelderCert.db 判定。
        /// </summary>
        public static string GenerateWelderCode(
            WeldDataModel weld, string method,
            string material1, string material2,
            Dictionary<string, List<string>> categoryGroups,
            Dictionary<string, List<string>> groupGrades)
        {
            return BuildWelderCode(weld, method, material1, material2, categoryGroups, groupGrades);
        }

        /// <summary>
        /// 生成焊工项目代号字符串。
        /// 手工焊（SMAW/GTAW 且非管头）：①-②-③-④/⑤-⑥-⑦
        /// 自动焊（SAW 埋弧焊 / GTAW 管头）：①-②-③
        /// </summary>
        private static string BuildWelderCode(
            WeldDataModel weld, string method,
            string material1, string material2,
            Dictionary<string, List<string>> categoryGroups,
            Dictionary<string, List<string>> groupGrades)
        {
            method = (method ?? "").Trim().ToUpper();
            string cat = weld.GetWeldCategory().ToUpper();
            // 注意：GetWeldCategory() 对 Ct 返回 "C"，不能用 cat == "CT" 判定，
            // 应依据试件类型（换热管-管板）判定，否则 isCt 恒为 false。
            bool isCt = weld.GetSpecimenType() == "换热管-管板";
            bool isD = cat == "D";

            // 材料类别代号（Fe 类）：根据母材牌号查 group_grade -> category
            string materialCategory = GetMaterialCategory(material1, categoryGroups, groupGrades);
            if (string.IsNullOrEmpty(materialCategory)) materialCategory = "FeII"; // 默认

            // 自动焊（焊机操作工）：埋弧焊 SAW 和换热管-管板 GTAW 管头
            bool isAutomatic = (method == "SAW" && !isCt) || (method == "GTAW" && isCt);
            if (isAutomatic)
            {
                if (method == "SAW")
                    return "SAW-1G(K)-07/09/19";
                if (method == "GTAW" && isCt)
                    return "GTAW-5FG(K)-05/07/09/19";
            }

            // 手工焊：SMAW / GTAW
            if (method == "SMAW" || method == "GTAW")
            {
                // ① 焊接方法代号
                string m = method;
                // ② 金属材料类别代号
                string matCat = materialCategory;
                // ③ 试件位置代号：D 类 5FG(K)，其他 1G(K)
                string position = isD ? "5FG(K)" : "1G(K)";
                // ④ 焊缝金属厚度/外径：12mm 焊接厚度不限
                string thickness = "12";
                // ⑤ 填充金属类别代号（简化，默认 FefS 铁素体-实心/药芯）
                string filler = "FefS";
                // ⑥ 焊接工艺因素代号
                string factors = GetProcessFactors(method, materialCategory);

                string first = m + "-" + matCat + "-" + position + "-" + thickness;
                string second = filler + "-" + factors;
                return first + "/" + second;
            }

            return null;
        }

        /// <summary>
        /// 获取材料类别代号（Fe 分类），如 FeII / FeIV 等。
        /// 根据 category_group/group_grade 将牌号映射为 Fe 类别代号。
        /// </summary>
        private static string GetMaterialCategory(string grade,
            Dictionary<string, List<string>> categoryGroups,
            Dictionary<string, List<string>> groupGrades)
        {
            if (string.IsNullOrEmpty(grade)) return "FeII";
            string cleaned = CleanGrade(grade);
            foreach (var kv in groupGrades)
            {
                if (kv.Value.Any(g => string.Equals(g.Trim(), cleaned, StringComparison.OrdinalIgnoreCase)))
                {
                    foreach (var catKv in categoryGroups)
                    {
                        if (catKv.Value.Contains(kv.Key))
                        {
                            return MapFeCode(catKv.Key);
                        }
                    }
                }
            }
            return "FeII";
        }

        /// <summary>将 Fe 类别映射为 TSG 代号（FeI~FeVIII 等）</summary>
        private static string MapFeCode(string category)
        {
            switch (category)
            {
                case "Fe-1": return "FeI";
                case "Fe-2": return "FeII";
                case "Fe-3": return "FeIII";
                case "Fe-4": return "FeIV";
                case "Fe-5A":
                case "Fe-5B":
                case "Fe-5C": return "FeV";
                case "Fe-6": return "FeVI";
                case "Fe-7": return "FeVII";
                case "Fe-8": return "FeVIII";
                default: return category;
            }
        }

        /// <summary>获取焊接工艺因素代号</summary>
        private static string GetProcessFactors(string method, string materialCategory)
        {
            if (method == "GTAW")
            {
                // 不锈钢 02/10/12；碳钢 02/11/12
                if (materialCategory.Contains("V") && materialCategory != "FeIV") // 大体上不锈钢高类
                    return "02/10/12";
                return "02/11/12";
            }
            // SMAW 等
            return "11";
        }

        #endregion

        #region 工具

        private static string GetVal(Dictionary<string, string> d, string key)
        {
            string v;
            return d != null && d.TryGetValue(key, out v) ? v : "";
        }

        #endregion
    }
}
