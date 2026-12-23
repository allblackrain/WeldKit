using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using WeldKit.Domain.Models;

namespace WeldKit.Domain.Rules
{
    /// <summary>
    /// 焊工资格代号（TSG Z6002）解析与筛选（原 MppExcelAddIn.Welding.WelderCodeMatcher 迁移）。
    /// 改为纯逻辑：原静态调用 WeldingDbService.LoadZ6002MetalMaterialsGrade() 的便捷入口，
    /// 改为参数注入 gradeCats（牌号→类别映射，由仓储加载）。
    /// </summary>
    public static class WelderCodeMatcher
    {
        /// <summary>解析后的焊工项目代号</summary>
        public class WelderCode
        {
            public string Raw;                  // 原始代号
            public string Method;               // 焊接方法：SMAW/GTAW/SAW/GMAW/FCAW/PAW/OFW
            public bool IsCladding;             // 是否耐蚀堆焊（方法后带 (N厚度)）
            public double CladdingThickness;    // 耐蚀堆焊厚度（N 后的数字）
            public bool IsMechanized;           // true=机动焊/自动焊（无材料类别段）
            public string MaterialCategory;     // 材料类别：FeII / NiIII/FeII / TiII …（机动焊为空）
            public List<string> MaterialCats;   // 拆分后的类别列表（异种钢为多项）
            public string Position;             // 位置代号：1G / 5FG / 2FRG …
            public bool HasBacking;             // 位置带 (K)：带垫板/衬垫
            public double Thickness;            // 焊缝金属厚度（t）
            public double OuterDiameter;        // 外径（无则 0）
            public string FillerMetal;          // 填充金属类别：FefS / Fef3J / Nif3 …
            public string ProcessFactors;       // 工艺因素：02/11/12
            public List<string> FactorList;     // 拆分后的工艺因素列表

            public override string ToString() { return Raw; }
        }

        // ==================== 解析 ====================

        /// <summary>材料类别正则：FeII / NiIII / CuIV / AlI / TiII / ZrI，支持 NiIII/FeII 组合</summary>
        private static readonly Regex MatCatRegex = new Regex(
            @"^(?:(?:Fe|Ni|Cu|Al|Ti|Zr)[IVXivx]+)(?:/(?:(?:Fe|Ni|Cu|Al|Ti|Zr)[IVXivx]+))*$",
            RegexOptions.Compiled);

        /// <summary>
        /// 材料类别归一化：修正库中的常见录入错误。
        /// 已知：welder 表第 17 条 "GTAW-TII-..." 中的 TII 实为 TiII（钛与钛合金）。
        /// 注意：此处必须区分大小写！若用 IgnoreCase，"TiII" 中的小写 i 也会被计入 I{1,4}，
        /// 导致 "TiII" 被错误转成 "TiIII"。只处理纯大写形式 TII / TIII / TIIII。
        /// </summary>
        private static string NormalizeMaterialCat(string cat)
        {
            if (string.IsNullOrEmpty(cat)) return cat;
            string c = cat.Trim();
            var m = Regex.Match(c, @"^T(I{1,4})$");
            if (m.Success) return "Ti" + m.Groups[1].Value;
            return c;
        }

        /// <summary>按顶层 "-" 分割（忽略括号内的 "-"）</summary>
        private static List<string> SplitTop(string code)
        {
            var parts = new List<string>();
            int depth = 0;
            var buf = new StringBuilder();
            foreach (char ch in code)
            {
                if (ch == '(') depth++;
                else if (ch == ')') depth--;
                if (ch == '-' && depth == 0)
                {
                    parts.Add(buf.ToString().Trim());
                    buf.Clear();
                }
                else buf.Append(ch);
            }
            parts.Add(buf.ToString().Trim());
            return parts;
        }

        /// <summary>解析焊工项目代号；无法识别时返回 null</summary>
        public static WelderCode Parse(string raw)
        {
            if (string.IsNullOrWhiteSpace(raw)) return null;
            string code = raw.Trim();
            var parts = SplitTop(code);
            if (parts.Count < 3) return null;

            var wc = new WelderCode { Raw = raw };

            // ---- 第 1 段：焊接方法（含耐蚀堆焊标记）----
            string seg1 = parts[0];
            var mClad = Regex.Match(seg1, @"^([A-Za-z]+)\s*\(\s*N\s*([\d.]+)?\s*\)\s*$", RegexOptions.IgnoreCase);
            if (mClad.Success)
            {
                wc.IsCladding = true;
                wc.Method = mClad.Groups[1].Value.ToUpper();
                double t;
                if (double.TryParse(mClad.Groups[2].Value, NumberStyles.Any, CultureInfo.InvariantCulture, out t))
                    wc.CladdingThickness = t;
            }
            else
            {
                wc.Method = seg1.ToUpper();
            }

            // ---- 判定机动焊/自动焊：第 2 段是材料类别 → 手工焊；是位置 → 机动/自动焊 ----
            string seg2 = NormalizeMaterialCat(parts[1]);
            bool seg2IsMatCat = MatCatRegex.IsMatch(seg2);
            wc.IsMechanized = !seg2IsMatCat;

            int idx = 1;
            if (!wc.IsMechanized)
            {
                wc.MaterialCategory = seg2;
                wc.MaterialCats = seg2.Split('/')
                    .Select(s => NormalizeMaterialCat(s.Trim()))
                    .Where(s => s.Length > 0)
                    .ToList();
                idx = 2;
            }

            // ---- 位置段 ----
            if (idx >= parts.Count) return null;
            string posSeg = parts[idx];
            // 位置可能写作 "1G(K)"、"2G (转动)"、"5FG(K)"
            // 长分支(FRG|FG|RG)必须排在 [GgFf] 之前，否则 "5FG" 会被误判为 "5F"
            var mPos = Regex.Match(posSeg, @"^(\d(?:FRG|FG|RG|[GgFf])(?:X)?)(\s*\(([^)]*)\))?");
            if (!mPos.Success) return null;
            wc.Position = mPos.Groups[1].Value.ToUpper();
            string paren = mPos.Groups[3].Success ? mPos.Groups[3].Value : "";
            wc.HasBacking = paren.IndexOf("K", StringComparison.OrdinalIgnoreCase) >= 0;
            idx++;

            // ---- 厚度 / 外径段（数字，可能 "12" 或 "5/57"）----
            if (idx < parts.Count && Regex.IsMatch(parts[idx], @"^[\d.]+(/[\d.]+)?$"))
            {
                string[] th = parts[idx].Split('/');
                double v;
                if (double.TryParse(th[0], NumberStyles.Any, CultureInfo.InvariantCulture, out v)) wc.Thickness = v;
                if (th.Length > 1 && double.TryParse(th[1], NumberStyles.Any, CultureInfo.InvariantCulture, out v)) wc.OuterDiameter = v;
                idx++;
            }

            // ---- 填充金属类别段（字母+数字组合，如 FefS / Fef3J / Nif3 / CufS4 / TifS1）----
            if (idx < parts.Count && Regex.IsMatch(parts[idx], @"^[A-Za-z]+[\w]*$", RegexOptions.IgnoreCase)
                && !Regex.IsMatch(parts[idx], @"^\d+$"))
            {
                wc.FillerMetal = parts[idx];
                idx++;
            }

            // ---- 工艺因素段（纯数字与斜杠，如 02/11/12）----
            if (idx < parts.Count && Regex.IsMatch(parts[idx], @"^[\d/]+$"))
            {
                wc.ProcessFactors = parts[idx];
                wc.FactorList = parts[idx].Split('/').Where(s => s.Length > 0).ToList();
                idx++;
            }

            return wc;
        }

        // ==================== 需要的试件位置推导 ====================

        /// <summary>
        /// 根据焊缝推导所需的试件位置代号（所需的最低要求位置）。
        /// 类别：A/B 板对接 → 1G；C 管 → 5G；Ct 换热管-管板 → 5FG；D 管板/接管角接 → 5FG；E 附件角焊 → 2F。
        /// </summary>
        public static string GetRequiredPosition(WeldDataModel weld)
        {
            string specimen = weld.GetSpecimenType();
            string cat = weld.GetWeldCategory().ToUpper();

            if (specimen == "换热管-管板") return "5FG";   // Ct：管板角接
            if (cat == "D") return "5FG";                 // D：管板/接管角接
            if (cat == "E") return "2F";                  // E：附件角焊
            if (cat == "C") return "5G";                  // C：管对接
            return "1G";                                  // A/B：板对接
        }

        // ==================== 材料类别 ====================

    }
}
