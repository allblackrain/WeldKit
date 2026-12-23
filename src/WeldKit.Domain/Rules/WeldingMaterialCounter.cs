using System;
using System.Text.RegularExpressions;

namespace WeldKit.Domain.Rules
{
    /// <summary>
    /// 焊材分类与用量计算（原 MppExcelAddIn.Welding.WeldingMaterialCounter 迁移）。
    /// - 焊材分类：按牌号判断属于焊条/焊丝/焊剂。
    /// - 用量：按焊缝类别（A/B/C/D/E/Ct）+ 厚度/直径/长度几何计算金属重量，再除以利用率。
    /// </summary>
    public static class WeldingMaterialCounter
    {
        // 利用率系数
        public const double ElectrodeUtilization = 0.5;   // 焊条
        public const double WireUtilization = 0.9;        // 焊丝
        public const double FluxUtilization = 0.9;        // 焊剂
        private const double Density = 0.00787;           // g/mm^3

        /// <summary>判断焊材类型：Rode(焊条) / Wire(焊丝)。焊剂由独立的 FluxBrand 字段处理。</summary>
        public static string GetMaterialType(string grade)
        {
            if (string.IsNullOrEmpty(grade)) return "Wire";
            string g = grade.Trim();
            // 焊丝类关键字
            if (g.Contains("H08") || g.Contains("H10") || g.Contains("ER") ||
                g.Contains("TIG") || g.Contains("T1") ||
                g.StartsWith("H"))
                return "Wire";
            // 焊条类关键字（E 开头、A 后接数字、含 J 等）
            if (g.StartsWith("E") || Regex.IsMatch(g, @"^A\d") || g.Contains("J") || g.Contains("结"))
                return "Rode";
            // 默认焊丝
            return "Wire";
        }

        /// <summary>按焊缝类别计算金属重量(Kg)：A/B/C/D/E 类</summary>
        public static double ComputeMetalWeight(string weldNo, string method, string thickness, string diameter, string length)
        {
            double weight = 0.0;
            try
            {
                if (Regex.IsMatch(weldNo ?? "", @"A\d+"))
                {
                    double thic = Convert.ToDouble(thickness);
                    double leng = Convert.ToDouble(length);
                    if (thic >= 1 && thic <= 9) weight = thic * thic * Math.Tan(Math.PI * 30 / 180) * leng * Density / 1000;
                    else if (thic >= 10 && thic <= 14) weight = thic * thic * Math.Tan(Math.PI * 35 / 180) * leng * Density / 1000;
                    else if (thic >= 15 && thic <= 23) weight = thic * thic * Math.Tan(Math.PI * 30 / 180) * leng * Density / 1000;
                    else if (thic >= 24 && thic <= 34) weight = thic * thic * Math.Tan(Math.PI * 25 / 180) * leng * Density / 1000;
                }
                else if (Regex.IsMatch(weldNo ?? "", @"B\d+"))
                {
                    double thic = Convert.ToDouble(thickness);
                    double dia = Convert.ToDouble(diameter);
                    if (thic >= 1 && thic <= 9) weight = thic * thic * Math.Tan(Math.PI * 30 / 180) * Math.PI * dia * Density / 1000;
                    else if (thic >= 10 && thic <= 14) weight = thic * thic * Math.Tan(Math.PI * 35 / 180) * Math.PI * dia * Density / 1000;
                    else if (thic >= 15 && thic <= 23) weight = thic * thic * Math.Tan(Math.PI * 30 / 180) * Math.PI * dia * Density / 1000;
                    else if (thic >= 24 && thic <= 34) weight = thic * thic * Math.Tan(Math.PI * 25 / 180) * Math.PI * dia * Density / 1000;
                }
                else if (Regex.IsMatch(weldNo ?? "", @"C\d+"))
                {
                    double thic = Convert.ToDouble(thickness);
                    double dia = Convert.ToDouble(diameter);
                    double leng = Convert.ToDouble(length);
                    weight = (0.5 * thic * thic + 0.5 * thic * leng) * dia * Math.PI * Density / 1000;
                }
                else if (Regex.IsMatch(weldNo ?? "", @"D\d+"))
                {
                    double thic = Convert.ToDouble(thickness);
                    double dia = Convert.ToDouble(diameter);
                    double leng = Convert.ToDouble(length);
                    weight = (0.5 * thic * thic * Math.Tan(Math.PI * 50 / 180) + 0.5 * leng * leng) * dia * Math.PI * Density / 1000;
                }
            }
            catch { weight = 0.0; }
            return weight;
        }

        /// <summary>按焊缝类别计算金属重量(Kg)：Ct 类（管头，length 作为个数）</summary>
        public static double ComputeMetalWeight(string diameter, string length)
        {
            double weight = 0.0;
            try
            {
                double dia = Convert.ToDouble(diameter);
                double leng = Convert.ToDouble(length);
                if (dia < 20) weight = leng / 300;       // φ19 管头，1kg 焊 300 个
                else if (dia > 20 && dia < 30) weight = leng / 200; // φ20 管头，1kg 焊 200 个
            }
            catch { weight = 0.0; }
            return weight;
        }

        /// <summary>计算焊材实际用量(Kg) = 金属重量 / 利用率</summary>
        public static double ComputeConsumption(string type, double metalWeight)
        {
            double util = type == "Rode" ? ElectrodeUtilization : type == "Flux" ? FluxUtilization : WireUtilization;
            return metalWeight / util;
        }
    }
}
