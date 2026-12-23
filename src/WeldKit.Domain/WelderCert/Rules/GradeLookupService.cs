using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using WeldKit.Domain.WelderCert.Models;


namespace WeldKit.Domain.WelderCert.Rules
{
    /// <summary>
    /// 牌号反查：根据输入的金属材料/填充金属牌号（或统一数字代号/型号），确定其类别。
    /// 数据来自结构化表 MaterialGrades / FillerMetalGrades（每行一个牌号），每次调用实时查库，
    /// 避免静态缓存因初始化时机导致为空的问题。
    /// - 母材：兼顾 牌号 与 统一数字代号 两种写法（精确匹配，长度≥3 时附加前缀/包含兜底）。
    /// - 焊材：兼顾 型号 与 牌号 两列，沿用前缀/包含模糊匹配（兼容 EXX03 等型号模式）。
    /// </summary>
    public static class GradeLookupService
    {
        private static string Normalize(string s) => (s ?? "").Replace(" ", "").ToUpperInvariant();

        private static bool NormEq(string a, string g) =>
            !string.IsNullOrEmpty(a) && Normalize(a) == g;

        /// <summary>
        /// 根据材料牌号（或统一数字代号）反查类别；找不到返回 null。
        /// 与原版差异（架构适配）：原版在方法内直连 DatabaseService 查库，
        /// 现由调用方传入牌号表（数据访问属基础设施层职责）。
        /// </summary>
        public static CategoryRow FindMaterial(string grade, List<MaterialGradeRow> rows)
        {
            if (string.IsNullOrWhiteSpace(grade)) return null;
            string g = Normalize(grade);
            if (rows == null) rows = new List<MaterialGradeRow>();

            // 1) 精确匹配：牌号 或 统一数字代号
            foreach (var r in rows)
            {
                if (NormEq(r.Grade, g) || NormEq(r.UnifiedNumber, g))
                    return ToRow(r);
            }

            // 2) 兜底：输入是某牌号前缀，或某牌号是输入前缀（避免少打/多打字符漏判）
            foreach (var r in rows)
            {
                string gn = Normalize(r.Grade);
                if (gn.Length >= 3 && (g.StartsWith(gn) || gn.StartsWith(g)))
                    return ToRow(r);
            }

            return null;
        }

        /// <summary>
        /// 根据填充金属牌号（或型号）反查类别；找不到返回 null。
        /// 与原版差异（架构适配）：牌号表由调用方传入。
        /// </summary>
        public static CategoryRow FindFiller(string grade, List<FillerGradeRow> rows)
        {
            if (string.IsNullOrWhiteSpace(grade)) return null;
            string g = Normalize(grade);
            if (rows == null) rows = new List<FillerGradeRow>();

            // 1) 精确匹配牌号
            foreach (var r in rows)
            {
                if (NormEq(r.Grade, g))
                    return ToRow(r);
            }

            // 2) 型号匹配：型号中的 X 视为任意一位数字的通配符
            //    （如 EXX03 可匹配 E0003、E4313、E4303 等），字面型号仍按原规则兜底。
            foreach (var r in rows)
            {
                string mn = Normalize(r.Model);
                if (string.IsNullOrEmpty(mn)) continue;

                if (ModelMatches(mn, g))
                    return ToRow(r);
            }

            return null;
        }

        /// <summary>型号匹配：含 X 时按“X=任意一位数字”的通配规则；否则按字面精确/前缀/包含匹配。</summary>
        private static bool ModelMatches(string model, string input)
        {
            if (model.IndexOf('X') >= 0)
            {
                string pattern = "^" + Regex.Escape(model).Replace("X", "[0-9]") + "$";
                if (Regex.IsMatch(input, pattern, RegexOptions.IgnoreCase))
                    return true;
            }

            return NormEq(model, input)
                || input.StartsWith(model)
                || model.StartsWith(input)
                || (model.Length >= 3 && input.Contains(model));
        }

        private static CategoryRow ToRow(MaterialGradeRow r) =>
            new CategoryRow { Code = r.CategoryCode, Name = r.CategoryName };

        private static CategoryRow ToRow(FillerGradeRow r) =>
            new CategoryRow { Code = r.CategoryCode, Name = r.CategoryName };
    }
}
