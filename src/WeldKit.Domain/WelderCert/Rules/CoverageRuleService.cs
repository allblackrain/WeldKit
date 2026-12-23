using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using WeldKit.Domain.WelderCert.Models;

namespace WeldKit.Domain.WelderCert.Rules
{
    /// <summary>
    /// 覆盖规则判定（TSG Z6002-2026）。
    /// 用法：用一条已有资格（qual）去覆盖一项工作需求（req），全部维度满足才返回 true。
    /// 某维度“需求为空”表示该维度未限定，直接通过；而“资格为空但需求非空”则无法覆盖。
    /// </summary>
    public class CoverageRequirement
    {
        public string Method;     // 需要的焊接方法（可空）
        public string Material;   // 需要的材料类别代号（如 FeⅡ）
        public string Position;   // 需要的位置代号（短码，如 2G / 5G / 2FG）
        public string Thickness;  // 需要的焊缝金属厚度（文本，如 "10"）
        public string Diameter;   // 需要的外径（文本，如 "60"）
        public string Filler;     // 需要的填充金属类别（可空）
        public string StackType;  // 需要的堆焊类型（NS 耐蚀 / NM 耐磨，可空）
        public string Factors;    // 实际施焊的工艺因素代号串（如 "01/06"，多个用 "/" 连接，可空）
    }

    public static class CoverageRuleService
    {
        #region 位置覆盖表（TSG Z6002-2026 表 A-6）
        // 行 = 试件（板/管 + 位置）；列 = 焊件适用范围：
        //   对接>600 ：板材对接、外径 >600mm 的管材对接
        //   对接≤600 ：外径 ≤600mm 的管材对接
        //   角焊缝、管板角接头
        // 单元格 = 允许施焊的焊接位置（已由“平/横/立/仰”换算为位置代号：平=1G、横=2G、立=3G、仰=4G；角焊缝对应 1F/2F/3F/4F）
        private const string GrpButtLarge = "对接>600";
        private const string GrpButtSmall = "对接≤600";
        private const string GrpFillet = "角焊缝";
        private const string GrpTubeSheet = "管板角接头";

        // 接头形式（由试件/焊件位置代号推断）
        private const string JointButt = "对接焊缝";
        private const string JointFillet = "角焊缝";
        private const string JointTubeSheet = "管板角接头";
        private const string JointStack = "堆焊";

        private class PcCell
        {
            public string[] Codes = Empty;
            public double MinOd;   // 管外径下限（0 = 无限制），对应表中“管外径≥76mm”注记
        }

        private static PcCell C(string[] codes, double minOd = 0) => new PcCell { Codes = codes, MinOd = minOd };

        private static readonly string[] Empty = new string[0];
        private static readonly string[] G1 = { "1G" };
        private static readonly string[] G12 = { "1G", "2G" };
        private static readonly string[] G13 = { "1G", "3G" };
        private static readonly string[] G14 = { "1G", "4G" };
        private static readonly string[] G134 = { "1G", "3G", "4G" };
        private static readonly string[] GAll = { "1G", "2G", "3G", "4G" };
        private static readonly string[] F1 = { "1F" };
        private static readonly string[] F12 = { "1F", "2F" };
        private static readonly string[] F123 = { "1F", "2F", "3F" };
        private static readonly string[] F124 = { "1F", "2F", "4F" };
        private static readonly string[] F134 = { "1F", "3F", "4F" };
        private static readonly string[] FAll = { "1F", "2F", "3F", "4F" };
        private static readonly string[] TsAll = { "2FG", "2FRG", "4FG", "5FG", "6FG" };

        private static readonly Dictionary<string, Dictionary<string, PcCell>> A6Table = new Dictionary<string, Dictionary<string, PcCell>>
        {
            {"1G-板对接", new Dictionary<string, PcCell>{
                {GrpButtLarge, C(G1)}, {GrpButtSmall, C(G1, 76)}, {GrpFillet, C(F1)}, {GrpTubeSheet, C(Empty)}}},
            {"2G-板对接", new Dictionary<string, PcCell>{
                {GrpButtLarge, C(G12)}, {GrpButtSmall, C(G12, 76)}, {GrpFillet, C(F12)}, {GrpTubeSheet, C(Empty)}}},
            {"3G-板对接", new Dictionary<string, PcCell>{
                {GrpButtLarge, C(G13)}, {GrpButtSmall, C(G1, 76)}, {GrpFillet, C(F123)}, {GrpTubeSheet, C(Empty)}}},
            {"4G-板对接", new Dictionary<string, PcCell>{
                {GrpButtLarge, C(G14)}, {GrpButtSmall, C(G1, 76)}, {GrpFillet, C(F124)}, {GrpTubeSheet, C(Empty)}}},

            {"1G-管对接", new Dictionary<string, PcCell>{
                {GrpButtLarge, C(G1)}, {GrpButtSmall, C(G1)}, {GrpFillet, C(F1)}, {GrpTubeSheet, C(Empty)}}},
            {"2G-管对接", new Dictionary<string, PcCell>{
                {GrpButtLarge, C(G12)}, {GrpButtSmall, C(G12)}, {GrpFillet, C(F12)}, {GrpTubeSheet, C(new[]{"2FRG","2FG"})}}},
            {"5G-管对接", new Dictionary<string, PcCell>{
                {GrpButtLarge, C(G134)}, {GrpButtSmall, C(G134)}, {GrpFillet, C(F134)}, {GrpTubeSheet, C(new[]{"5FG","2FRG","2FG"})}}},
            {"5GX-管对接", new Dictionary<string, PcCell>{
                {GrpButtLarge, C(G134)}, {GrpButtSmall, C(G134)}, {GrpFillet, C(F134)}, {GrpTubeSheet, C(Empty)}}},
            {"6G-管对接", new Dictionary<string, PcCell>{
                {GrpButtLarge, C(GAll)}, {GrpButtSmall, C(GAll)}, {GrpFillet, C(FAll)}, {GrpTubeSheet, C(TsAll)}}},
            {"6GX-管对接", new Dictionary<string, PcCell>{
                {GrpButtLarge, C(GAll)}, {GrpButtSmall, C(GAll)}, {GrpFillet, C(FAll)}, {GrpTubeSheet, C(Empty)}}},

            {"2FG-管板", new Dictionary<string, PcCell>{
                {GrpButtLarge, C(Empty)}, {GrpButtSmall, C(Empty)}, {GrpFillet, C(F12)}, {GrpTubeSheet, C(new[]{"2FG"})}}},
            {"2FRG-管板", new Dictionary<string, PcCell>{
                {GrpButtLarge, C(Empty)}, {GrpButtSmall, C(Empty)}, {GrpFillet, C(F12)}, {GrpTubeSheet, C(new[]{"2FRG","2FG"})}}},
            {"4FG-管板", new Dictionary<string, PcCell>{
                {GrpButtLarge, C(Empty)}, {GrpButtSmall, C(Empty)}, {GrpFillet, C(F124)}, {GrpTubeSheet, C(new[]{"4FG","2FG"})}}},
            {"5FG-管板", new Dictionary<string, PcCell>{
                {GrpButtLarge, C(Empty)}, {GrpButtSmall, C(Empty)}, {GrpFillet, C(FAll)}, {GrpTubeSheet, C(new[]{"5FG","2FRG","2FG"})}}},
            {"6FG-管板", new Dictionary<string, PcCell>{
                {GrpButtLarge, C(Empty)}, {GrpButtSmall, C(Empty)}, {GrpFillet, C(FAll)}, {GrpTubeSheet, C(TsAll)}}},

            {"1F-板角焊", new Dictionary<string, PcCell>{
                {GrpButtLarge, C(Empty)}, {GrpButtSmall, C(Empty)}, {GrpFillet, C(F1, 76)}, {GrpTubeSheet, C(Empty)}}},
            {"2F-板角焊", new Dictionary<string, PcCell>{
                {GrpButtLarge, C(Empty)}, {GrpButtSmall, C(Empty)}, {GrpFillet, C(F12, 76)}, {GrpTubeSheet, C(Empty)}}},
            {"3F-板角焊", new Dictionary<string, PcCell>{
                {GrpButtLarge, C(Empty)}, {GrpButtSmall, C(Empty)}, {GrpFillet, C(F123, 76)}, {GrpTubeSheet, C(Empty)}}},
            {"4F-板角焊", new Dictionary<string, PcCell>{
                {GrpButtLarge, C(Empty)}, {GrpButtSmall, C(Empty)}, {GrpFillet, C(F124, 76)}, {GrpTubeSheet, C(Empty)}}},

            {"1F-管角焊", new Dictionary<string, PcCell>{
                {GrpButtLarge, C(Empty)}, {GrpButtSmall, C(Empty)}, {GrpFillet, C(F1)}, {GrpTubeSheet, C(Empty)}}},
            {"2F-管角焊", new Dictionary<string, PcCell>{
                {GrpButtLarge, C(Empty)}, {GrpButtSmall, C(Empty)}, {GrpFillet, C(F12)}, {GrpTubeSheet, C(Empty)}}},
            {"2FR-管角焊", new Dictionary<string, PcCell>{
                {GrpButtLarge, C(Empty)}, {GrpButtSmall, C(Empty)}, {GrpFillet, C(F12)}, {GrpTubeSheet, C(Empty)}}},
            {"4F-管角焊", new Dictionary<string, PcCell>{
                {GrpButtLarge, C(Empty)}, {GrpButtSmall, C(Empty)}, {GrpFillet, C(F124)}, {GrpTubeSheet, C(Empty)}}},
            {"5F-管角焊", new Dictionary<string, PcCell>{
                {GrpButtLarge, C(Empty)}, {GrpButtSmall, C(Empty)}, {GrpFillet, C(FAll)}, {GrpTubeSheet, C(Empty)}}},
        };
        #endregion

        #region 主入口
        /// <summary>判断资格 qual 是否覆盖需求 req（operatorType：手工焊 / 机动焊 / 自动焊）</summary>
        public static bool CheckCoverage(WeldingQualification qual, CoverageRequirement req, string operatorType)
        {
            if (qual == null || req == null) return false;

            // 焊接方法须一致
            if (!string.IsNullOrWhiteSpace(req.Method) &&
                !string.Equals(qual.WeldMethod, req.Method, StringComparison.OrdinalIgnoreCase)) return false;

            if (!CheckPositionCoverage(qual.TestPiecePosition, req.Position, req.Diameter)) return false;
            if (!CheckMaterialCoverage(qual.MaterialCategory, req.Material, operatorType)) return false;
            if (!CheckThicknessCoverage(qual.TestPiecePosition, qual.WeldMetalThickness, req.Position, req.Thickness, operatorType)) return false;
            if (!CheckDiameterCoverage(qual.TestPiecePosition, qual.WeldMetalThickness, qual.OuterDiameter, req.Position, req.Diameter, operatorType)) return false;
            if (!CheckFillerCoverage(qual.FillerMetalCategory, req.Filler)) return false;
            if (!CheckStackCoverage(qual, req.StackType, req.Filler, req.Method)) return false;

            // 工艺因素变更需重新考试 → 视为不覆盖
            if (NeedsReexamForFactorChange(qual.WeldingProcessFactor, req.Factors, qual.MaterialCategory)) return false;

            return true;
        }
        #endregion

        #region 位置覆盖（表 A-6）
        /// <summary>
        /// 资格试件位置是否覆盖需求焊接位置。
        /// qualPos 为试件代号（可为短码如 "1G"，或复合码如 "1G-板对接"）；
        /// reqPos 为需求位置代号；reqDiameter 为需求管材外径（用于选 对接>600 / 对接≤600 列）。
        /// 需求为空直接通过。
        /// </summary>
        public static bool CheckPositionCoverage(string qualPos, string reqPos, string reqDiameter = null)
        {
            // 需求为空直接通过
            if (string.IsNullOrWhiteSpace(reqPos)) return true;
            // 资格为空不通过
            if (string.IsNullOrWhiteSpace(qualPos)) return false;

            // 定位表 A-6 的行
            string rowKey = FindTestPieceRow(qualPos);
            if (rowKey == null) return false;
            // 定位表 A-6 的列
            string group = GetApplicationGroup(reqPos, reqDiameter);
            if (group == null) return false;

            var cell = A6Table[rowKey][group];
            if (cell == null || cell.Codes.Length == 0) return false;

            var needed = ExpandRequiredPositions(reqPos);
            if (needed.Length == 0) return false;

            // 表中“管外径≥76mm”注记
            if (cell.MinOd > 0 && TryParseFirstNumber(reqDiameter, out double od) && od > 0 && od < cell.MinOd)
                return false;

            foreach (var code in needed)
            {
                bool ok = false;
                foreach (var c in cell.Codes)
                {
                    if (string.Equals(c, code, StringComparison.OrdinalIgnoreCase)) { ok = true; break; }
                }
                if (!ok) return false;
            }
            return true;
        }

        /// <summary>
        /// 由试件代号定位表 A-6 的行。短码（如 "1G"）同时存在板/管两种试件时，
        /// 按约定取管材（管材覆盖范围更大）。
        /// </summary>
        public static string FindTestPieceRow(string qualPos)
        {
            if (string.IsNullOrWhiteSpace(qualPos)) return null;
            string raw = qualPos.Trim();
            if (A6Table.ContainsKey(raw)) return raw;

            // 归一化后匹配（剥离 "(转动)"/"(向下焊)" 及 "-板对接" 等类别后缀）
            string base_ = NormalizePositionCode(qualPos);
            if (string.IsNullOrEmpty(base_)) return null;

            var cands = new List<string>();
            foreach (var key in A6Table.Keys)
            {
                if (NormalizePositionCode(key).Equals(base_, StringComparison.OrdinalIgnoreCase))
                    cands.Add(key);
            }
            if (cands.Count == 0) return null;

            // 同时存在板/管时优先取管材
            foreach (var c in cands) if (c.Contains("管")) return c;
            return cands[0];
        }

        /// <summary>确定需求属于表 A-6 的哪一列（适用范围）</summary>
        /// <param name="reqPos">需求位置代号</param>
        /// <param name="reqDiameter">管材外径</param>
        /// <returns>列名</returns>
        public static string GetApplicationGroup(string reqPos, string reqDiameter)
        {
            if (string.IsNullOrWhiteSpace(reqPos)) return null;
            string p = NormalizePositionCode(reqPos);

            if (Regex.IsMatch(p, @"^\d+F(R)?G")) return GrpTubeSheet;   // 2FG / 2FRG / 4FG / 5FG / 6FG
            if (Regex.IsMatch(p, @"^\d+F(R)?$")) return GrpFillet;      // 1F / 2F / 2FR / 3F / 4F / 5F

            if (Regex.IsMatch(p, @"^\d+G(X)?$"))                        // 对接
            {
                // 板材对接、外径 >600mm 管材对接 归为“对接>600”；外径 ≤600mm 管材对接 归为“对接≤600”
                if (TryParseFirstNumber(reqDiameter, out double od) && od > 0 && od <= 600)
                    return GrpButtSmall;
                return GrpButtLarge;
            }
            return null;
        }

        /// <summary>
        /// 需求位置代号 → 其实际需要的焊接位置代号集合。
        /// 固定/全位置代号需拆成多个基本位置（如 5G=平+立+仰 → 1G/3G/4G），须全部被覆盖。
        /// </summary>
        public static string[] ExpandRequiredPositions(string reqPos)
        {
            if (string.IsNullOrWhiteSpace(reqPos)) return Empty;
            string p = NormalizePositionCode(reqPos);
            switch (p)
            {
                case "1G": return G1;
                case "2G": return new[] { "2G" };
                case "3G": return new[] { "3G" };
                case "4G": return new[] { "4G" };
                case "5G": case "5GX": return G134;   // 平、立(向下)、仰
                case "6G": case "6GX": return GAll;   // 平、横、立(向下)、仰

                case "1F": return F1;
                case "2F": case "2FR": return F12;
                case "3F": return new[] { "3F" };
                case "4F": return new[] { "4F" };
                case "5F": return FAll;

                case "2FG": return new[] { "2FG" };
                case "2FRG": return new[] { "2FRG" };
                case "4FG": return new[] { "4FG" };
                case "5FG": return new[] { "5FG" };
                case "6FG": return new[] { "6FG" };
            }
            return Empty;
        }
        #endregion

        #region 材料覆盖
        private static readonly HashSet<string> Fe123 = new HashSet<string> { "FeⅠ", "FeⅡ", "FeⅢ" };

        public static bool CheckMaterialCoverage(string qualMat, string reqMat, string operatorType)
        {
            if (string.IsNullOrWhiteSpace(reqMat)) return true;
            if (string.IsNullOrWhiteSpace(qualMat)) return false;

            // 异类别试件（X/X）：任一侧类别覆盖需求即视为覆盖
            if (qualMat.Contains("/"))
            {
                foreach (var part in qualMat.Split('/'))
                    if (CheckMaterialCoverage(part.Trim(), reqMat, operatorType)) return true;
                return false;
            }

            // 焊机操作工（机动焊 / 自动焊）：考某种类中某类别 → 覆盖任一种类中各类别
            if (IsMachineOperator(operatorType))
                return true;

            string qs = GetSpecies(qualMat);
            string rs = GetSpecies(reqMat);

            // 异种钢（需求为 "X/Y" 形式，界面以 "/" 连接两类别）：判断是否涉及 FeⅣ 或 Ni
            bool reqIsDissimilar = reqMat.Contains("/");
            bool reqInvolvesFe4 = reqIsDissimilar && reqMat.Contains("FeⅣ");
            bool reqInvolvesNi = reqIsDissimilar && reqMat.Contains("Ni");

            // 钢：FeⅠ/FeⅡ/FeⅢ 互相覆盖
            if (Fe123.Contains(qualMat) && Fe123.Contains(reqMat))
                return true;

            // FeⅣ 覆盖 FeⅣ，以及 FeⅣ 与 FeⅠ/FeⅡ/FeⅢ 的异种钢
            if (qualMat == "FeⅣ" && (reqMat == "FeⅣ" || reqInvolvesFe4))
                return true;

            // 镍及镍合金：覆盖镍及镍合金各类别；
            // 且合格后可用于 镍及镍合金 与 FeⅠ/FeⅡ/FeⅢ/FeⅣ 的异种钢焊接
            if (qs == "Ni")
            {
                if (rs == "Ni") return true;
                if (reqInvolvesNi) return true;   // Ni 与 FeⅠ~FeⅣ 异种钢
            }

            // 铝及铝合金、钛及钛合金：考某种类中某类别 → 覆盖该种类各类别其他牌号
            if ((qs == "Al" || qs == "Ti") && qs == rs)
                return true;

            // 铜及铜合金：考某类别 → 覆盖该类别其他牌号（须同类别代号）
            if (qs == "Cu" && rs == "Cu")
                return qualMat == reqMat;

            // 锆及锆合金：ZrⅠ 仅覆盖 ZrⅠ；ZrⅡ 覆盖 ZrⅠ、ZrⅡ 任一类
            if (qs == "Zr" && rs == "Zr")
            {
                if (qualMat == "ZrⅠ") return reqMat == "ZrⅠ";
                if (qualMat == "ZrⅡ") return reqMat == "ZrⅠ" || reqMat == "ZrⅡ";
            }

            // 兜底：同类别代号完全相等
            return qualMat == reqMat;
        }
        #endregion

        #region 厚度覆盖（表 A-7 / A-9 / A-10 / A-11）
        /// <summary>资格是否覆盖需求厚度；需求为空直接通过。按接头形式与操作类型分情况处理。</summary>
        public static bool CheckThicknessCoverage(string qualPos, string qualThk, string reqPos, string reqThk, string operatorType)
        {
            if (string.IsNullOrWhiteSpace(reqThk)) return true;
            if (!TryParseFirstNumber(reqThk, out double r)) return true;

            string reqJoint = ClassifyJointType(reqPos);
            string qualJoint = ClassifyJointType(qualPos);

            // 角焊缝 / 管板角接头焊件
            if (reqJoint == JointFillet || reqJoint == JointTubeSheet)
            {
                // 对接或管板试件 → 母材厚度不限
                if (qualJoint == JointButt || qualJoint == JointTubeSheet) return true;
                // 焊机操作工 → 厚度不限
                if (IsMachineOperator(operatorType)) return true;

                // 手工焊：按表 A-9 / A-10 / A-11 处理
                if (reqJoint == JointTubeSheet) return CheckA9Thickness(qualThk, reqThk);
                if (IsPipeFilletTestPiece(qualPos)) return true;            // 表 A-10：管壁厚度不限
                return CheckA11Thickness(qualThk, reqThk);                 // 表 A-11
            }

            // 对接焊缝焊件：表 A-7
            if (!TryParseFirstNumber(qualThk, out double t)) return false;
            if (t >= 12) return true;                 // T≥12mm：厚度不限
            return r > 0 && r <= 2 * t;               // T<12mm：最大值=2t，最小值=不限
        }

        /// <summary>
        /// 表 A-9 焊缝金属厚度列：最小=不限；最大按注 A-7 —— t≥12 不限，t&lt;12 上限 2t。
        /// 其中 t 为**焊缝金属厚度**（与 A-11 的 T 同义，均取 WeldMetalThickness）。
        /// 注：A-9 覆盖范围主要指**管外径**（见 CheckA9Diameter）与**管壁厚**，而**管壁厚不限**，故此处只校核焊缝金属厚度上限。
        /// </summary>
        private static bool CheckA9Thickness(string qualThk, string reqThk)
        {
            if (!TryParseFirstNumber(qualThk, out double t) || t <= 0) return true;
            if (TryParseFirstNumber(reqThk, out double r) && r > 0)
            {
                if (t < 12 && r > 2 * t) return false;
            }
            return true;
        }

        /// <summary>
        /// 表 A-11：试件 T = t = **焊缝金属厚度**（取 WeldMetalThickness）。
        /// 5≤T≤10 → 不限；T&lt;5 → 适用厚度 T~2T；T&gt;10 标准未列，按不限。
        /// </summary>
        private static bool CheckA11Thickness(string qualThk, string reqThk)
        {
            if (!TryParseFirstNumber(qualThk, out double t) || t <= 0) return true;
            if (t >= 5 && t <= 10) return true;
            if (t < 5)
            {
                if (!TryParseFirstNumber(reqThk, out double r) || r <= 0) return true;
                return r >= t && r <= 2 * t;
            }
            return true; // T>10 未明确，按不限
        }
        #endregion

        #region 外径覆盖（表 A-8 / A-9 / A-10 / A-11）
        /// <summary>资格是否覆盖需求外径；需求为空直接通过。按接头形式与操作类型分情况处理。</summary>
        public static bool CheckDiameterCoverage(string qualPos, string qualThk, string qualDia, string reqPos, string reqDia, string operatorType)
        {
            if (string.IsNullOrWhiteSpace(reqDia)) return true;
            if (!TryParseFirstNumber(reqDia, out double r)) return true;

            string reqJoint = ClassifyJointType(reqPos);
            string qualJoint = ClassifyJointType(qualPos);

            // 对接焊缝焊件：表 A-8
            if (reqJoint == JointButt) return CheckA8Diameter(qualDia, r);

            // 管板角接头焊件：表 A-9（仅对接/管板试件适用）
            if (reqJoint == JointTubeSheet)
            {
                if (qualJoint != JointButt && qualJoint != JointTubeSheet) return false;
                return CheckA9Diameter(qualDia, r);
            }

            // 角焊缝焊件
            if (qualJoint == JointButt || qualJoint == JointTubeSheet) return true;   // 对接/管板试件 → 管径不限
            if (IsMachineOperator(operatorType)) return true;                            // 焊机操作工 → 管径不限

            // 手工焊 + 角焊缝试件
            if (IsPipeFilletTestPiece(qualPos)) return CheckA10Diameter(qualDia, r);    // 表 A-10
            return CheckA11Diameter(qualThk, r);                                          // 表 A-11
        }

        private static bool CheckA8Diameter(string qualDia, double r)
        {
            if (!TryParseFirstNumber(qualDia, out double d) || d <= 0) return false;
            if (d >= 76) return true;
            if (d >= 25) return r >= 25;
            return r >= d;
        }

        /// <summary>表 A-9：外径 最小 = D(&lt;25) / 25(25≤D&lt;76) / 76(≥76)；最大=不限</summary>
        private static bool CheckA9Diameter(string qualDia, double r)
        {
            if (!TryParseFirstNumber(qualDia, out double d) || d <= 0) return true;
            double minD = d < 25 ? d : (d < 76 ? 25 : 76);
            return r >= minD;
        }

        /// <summary>表 A-10：与 A-9 外径规则相同（最小 D/25/76，最大不限）</summary>
        private static bool CheckA10Diameter(string qualDia, double r) => CheckA9Diameter(qualDia, r);

        /// <summary>表 A-11：5≤T≤10 不限；T&lt;5 时适用外径 D≥76 的管材角焊缝；T&gt;10 不限</summary>
        private static bool CheckA11Diameter(string qualThk, double r)
        {
            if (!TryParseFirstNumber(qualThk, out double t) || t <= 0) return true;
            if (t < 5) return r >= 76;  // T<5 → 仅覆盖外径 D≥76 管材角焊缝
            return true;                // T≥5 → 不限
        }

        // A-11 在直径判定时也需要试件 T，由调用方通过 qualThk 传入
        #endregion

        #region 堆焊覆盖
        /// <summary>
        /// 堆焊覆盖：同种焊接方法，采用 镍及镍合金 / 不锈钢 / 含不锈钢的异种钢 对接试件，
        /// 且试件母材厚度 12≤T≤25，考试合格后适用于**同类别焊接填充金属**的耐蚀堆焊(NS)，
        /// 适用堆焊焊件母材厚度范围**不限**。
        /// 注：WeldingQualification 目前没有独立的“母材厚度”字段，暂以 WeldMetalThickness 代替。
        /// </summary>
        public static bool CheckStackCoverage(WeldingQualification qual, string reqStackType, string reqFiller, string reqMethod)
        {
            if (string.IsNullOrWhiteSpace(reqStackType)) return true;
            if (qual == null) return false;

            // 该规则仅针对耐蚀堆焊(NS)
            if (!reqStackType.Equals("NS", StringComparison.OrdinalIgnoreCase)) return false;

            // 同种焊接方法
            if (!string.IsNullOrWhiteSpace(reqMethod) &&
                !string.Equals(qual.WeldMethod, reqMethod, StringComparison.OrdinalIgnoreCase)) return false;

            // 须为对接试件
            if (ClassifyJointType(qual.TestPiecePosition) != JointButt) return false;

            // 试件材料：镍及镍合金 / 不锈钢(FeⅣ) / 含不锈钢或镍的异种钢接头
            string sp = GetSpecies(qual.MaterialCategory);
            string mat = qual.MaterialCategory ?? "";
            bool okMaterial = sp == "Ni"
                              || string.Equals(mat, "FeⅣ", StringComparison.OrdinalIgnoreCase)
                              || (mat.Contains("/") && (mat.Contains("FeⅣ") || mat.Contains("Ni")));
            if (!okMaterial) return false;

            // 试件母材厚度 12 ≤ T ≤ 25
            if (!TryParseFirstNumber(qual.WeldMetalThickness, out double t)) return false;
            if (t < 12 || t > 25) return false;

            // 适用于同类别的焊接填充金属
            if (!string.IsNullOrWhiteSpace(reqFiller) &&
                !string.Equals(qual.FillerMetalCategory, reqFiller, StringComparison.OrdinalIgnoreCase)) return false;

            // 适用堆焊焊件母材厚度范围不限
            return true;
        }
        #endregion

        #region 焊接工艺因素（表 A-5）
        // 下列代号因素变更时，需重新进行实际操作技能考试（FeⅠ类材料代号 10 变更除外）
        private static readonly HashSet<string> FactorReexamSet1 = new HashSet<string>
        { "01", "02", "03", "10", "12", "13", "14", "23", "24" };

        // 下列代号因素变更时，需重新进行实际操作技能考试
        private static readonly HashSet<string> FactorReexamSet2 = new HashSet<string>
        { "04", "06", "08", "21", "22", "25" };

        /// <summary>
        /// 判断资格与实际施焊之间的工艺因素差异是否需要重新考试。
        /// qualFactors / reqFactors 为以 '/' 分隔的工艺因素代号串（如 "01/06"，兼容旧 "-" 格式）。
        /// </summary>
        public static bool NeedsReexamForFactorChange(string qualFactors, string reqFactors, string material)
        {
            var qual = SplitFactors(qualFactors);
            var req = SplitFactors(reqFactors);

            var changed = new HashSet<string>(qual);
            changed.SymmetricExceptWith(req);

            foreach (var code in changed)
            {
                if (FactorReexamSet2.Contains(code)) return true;

                if (FactorReexamSet1.Contains(code))
                {
                    // FeⅠ类材料、代号 10 发生变更时除外
                    if (code == "10" && string.Equals(material, "FeⅠ", StringComparison.OrdinalIgnoreCase))
                        continue;
                    return true;
                }
            }
            return false;
        }

        /// <summary>把 "01/06"（或旧格式 "01-06"）形式的因素串拆成代号集合</summary>
        public static HashSet<string> SplitFactors(string factors)
        {
            var set = new HashSet<string>();
            if (string.IsNullOrWhiteSpace(factors)) return set;
            foreach (var part in factors.Split(new[] { '/', '-' }, StringSplitOptions.RemoveEmptyEntries))
            {
                var s = part.Trim();
                if (s.Length > 0) set.Add(s);
            }
            return set;
        }
        #endregion

        #region 填充金属覆盖
        public static bool CheckFillerCoverage(string qualFiller, string reqFiller)
        {
            if (string.IsNullOrWhiteSpace(reqFiller)) return true;
            if (string.IsNullOrWhiteSpace(qualFiller)) return false;
            return qualFiller == reqFiller;
        }
        #endregion

        #region 工具方法
        /// <summary>角焊缝试件是否属于管材（按位置代号推断：5F / 2FR 为管材角焊缝，其余按板材角焊缝处理）</summary>
        public static bool IsPipeFilletTestPiece(string pos)
        {
            if (string.IsNullOrWhiteSpace(pos)) return false;
            string p = NormalizePositionCode(pos);
            return p == "5F" || p == "2FR";
        }

        /// <summary>把位置代号归一化为标准短码：
        /// 去掉类别后缀（"-板对接" 等）、括号说明（"(转动)"/"(向下焊)" 等），并转大写。
        /// 例："1G(转动)"→"1G"、"2FRG(转动)"→"2FRG"、"1G-板对接"→"1G"、"6GX"→"6GX"。
        /// 用于让 TestPiecePositions（含 (转动)）与 A-6 表键（含 -板对接）对齐。</summary>
        public static string NormalizePositionCode(string pos)
        {
            if (string.IsNullOrWhiteSpace(pos)) return "";
            string p = pos.Trim().ToUpperInvariant();
            int paren = p.IndexOf('(');
            if (paren >= 0) p = p.Substring(0, paren);
            int dash = p.IndexOf('-');
            if (dash >= 0) p = p.Substring(0, dash);
            return p;
        }

        /// <summary>把位置代号归一化为短码（兼容旧调用，等价于 NormalizePositionCode）</summary>
        public static string NormalizePosition(string pos) => NormalizePositionCode(pos);

        /// <summary>焊缝类型分类，供“精确查询”按焊缝类型过滤</summary>
        public static string ClassifyJointType(string pos)
        {
            if (string.IsNullOrWhiteSpace(pos)) return "未知";
            string p = NormalizePositionCode(pos);
            if (p.Contains("NS") || p.Contains("NM") || p.Contains("堆焊")) return JointStack;
            if (Regex.IsMatch(p, @"^\d+F(R)?G$")) return JointTubeSheet;   // 2FG / 2FRG / 4FG / 5FG / 6FG
            if (Regex.IsMatch(p, @"^\d+F(R)?$")) return JointFillet;      // 1F / 2F / 2FR / 3F / 4F / 5F
            if (Regex.IsMatch(p, @"^\d+G(X)?$")) return JointButt;        // 1G / 2G / 3G / 4G / 5G / 5GX / 6G / 6GX
            return "未知";
        }

        /// <summary>材料类别代号 → 种类（Fe/Cu/Ni/Al/Ti/Zr）</summary>
        public static string GetSpecies(string code)
        {
            if (string.IsNullOrEmpty(code)) return "";
            if (code.StartsWith("Fe")) return "Fe";
            if (code.StartsWith("Cu")) return "Cu";
            if (code.StartsWith("Ni")) return "Ni";
            if (code.StartsWith("Al")) return "Al";
            if (code.StartsWith("Ti")) return "Ti";
            if (code.StartsWith("Zr")) return "Zr";
            return "";
        }

        /// <summary>是否机械操作（机动焊 / 自动焊）；手工焊为 false</summary>
        public static bool IsMachineOperator(string operatorType)
        {
            if (string.IsNullOrEmpty(operatorType)) return false;
            return operatorType.Contains("机动焊") || operatorType.Contains("自动焊");
        }

        private static bool TryParseFirstNumber(string text, out double value)
        {
            value = 0;
            if (string.IsNullOrEmpty(text)) return false;
            var m = Regex.Match(text, @"\d+(\.\d+)?");
            return m.Success && double.TryParse(m.Value, out value);
        }
        #endregion
    }
}
