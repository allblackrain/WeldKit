using System;
using System.Collections.Generic;
using System.Linq;
using WeldKit.Domain.Wpq.Models;

namespace WeldKit.Domain.Wpq.Rules
{
    /// <summary>
    /// 表15 各种焊接方法的堆焊工艺评定因素（NB/T 47014-2023 第7章 7.1.2）。
    ///
    /// 与第6章表5 的差别（重要）：
    /// · 表15 只有「重新评定的工艺因素（○）」与「非重新评定的工艺因素（—）」两类，
    ///   <b>没有「补加因素」概念</b> —— 因为第7章耐蚀堆焊的检验项目为渗透检测、弯曲试验、
    ///   化学成分分析与耐蚀性能（7.3.1），不做冲击试验，故不存在“补加因素→增补冲击韧性试验”。
    /// · 命中任一 ○ 因素 → 需重新评定堆焊工艺；未命中 → 适用。
    /// · 气焊(OFW)在表15 中几乎全为「—」，即不列入需重新评定的堆焊工艺因素（7.1.2 表15）。
    /// · 表15 注2：药芯焊丝电弧焊(FCAW)的堆焊工艺评定因素与熔化极气体保护焊(GMAW)相同。
    /// </summary>
    public class Table15SpecialFactorValidator
    {
        /// <summary>单个因素的比对结果</summary>
        public class SurfacingFactorEvaluation
        {
            /// <summary>因素所属类别（堆焊层厚度/母材/堆焊用填充金属/焊接位置/预热/焊后热处理/气体/电特性/技术措施）</summary>
            public string Category { get; set; }
            /// <summary>因素名称（与表15 措辞一致）</summary>
            public string FactorName { get; set; }
            public string PqrValue { get; set; }
            public string TargetValue { get; set; }
            /// <summary>是否构成“需重新评定”</summary>
            public bool Changed { get; set; }
            /// <summary>数据缺失/系统未记录该因素 → 待人工确认（不得当作“未变更”）</summary>
            public bool Undetermined { get; set; }
            public string Note { get; set; }
            /// <summary>该因素由哪些焊接方法引入（多方法汇总时用于追溯）</summary>
            public List<string> SourceMethods { get; set; } = new List<string>();
        }

        /// <summary>一次完整比对的结论</summary>
        public class SurfacingFactorResult
        {
            public List<SurfacingFactorEvaluation> Factors { get; set; } = new List<SurfacingFactorEvaluation>();

            /// <summary>是否存在需重新评定的因素</summary>
            public bool HasChange => Factors.Exists(f => f.Changed);

            /// <summary>是否存在“待人工确认”的因素</summary>
            public bool HasUndetermined => Factors.Exists(f => f.Undetermined);
            public int UndeterminedCount => Factors.Count(f => f.Undetermined);

            public string Verdict
            {
                get
                {
                    if (HasChange)
                        return UndeterminedCount > 0
                            ? $"需重新评定；另有{UndeterminedCount}项待人工确认"
                            : "需重新评定";

                    return UndeterminedCount > 0
                        ? $"已比对因素无变更（{UndeterminedCount}项待人工确认）"
                        : "完全适用";
                }
            }
        }

        // ==================== 因素编号（与 rule_factor.factor_code 一致）====================
        // 表15 共 28 项。哪些因素存在、对哪些方法适用、标准原文与类别，
        // 全部来自 rule_* 四张表（WpqRuleSet）；本类只按编号分派判定动作。

        private const string F_S01 = "S-01";   // 堆焊层厚度
        private const string F_S02 = "S-02";   // 母材
        private const string F_S03 = "S-03";   // 增加或取消堆焊用附加填充金属
        private const string F_S04 = "S-04";   // 附加填充金属体积改变超过10%
        private const string F_S05 = "S-05";   // 增加或取消堆焊用填充金属
        private const string F_S06 = "S-06";   // 实芯/药芯/金属粉之间变更
        private const string F_S07 = "S-07";   // 送粉速率改变超过10%
        private const string F_S08 = "S-08";   // 金属粉粒度范围改变超过5%
        private const string F_S09 = "S-09";   // 均质粉 ↔ 机械混合粉
        private const string F_S10 = "S-10";   // 变更焊材标准型号
        private const string F_S11 = "S-11";   // 改变焊接位置
        private const string F_S12 = "S-12";   // 预热温度/层间温度
        private const string F_S13 = "S-13";   // 焊后热处理
        private const string F_S14 = "S-14";   // 保护气体（一般）
        private const string F_S15 = "S-15";   // 等离子弧气体/送粉气体
        private const string F_S16 = "S-16";   // 变更电流种类或极性
        private const string F_S17 = "S-17";   // 首层热输入/熔敷金属体积
        private const string F_S18 = "S-18";   // 作用于填充丝的功率
        private const string F_S19 = "S-19";   // 等离子弧电流/电压变化超过10%
        private const string F_S20 = "S-20";   // 首层堆焊电流超过10%
        private const string F_S21 = "S-21";   // 多层 ↔ 单层
        private const string F_S22 = "S-22";   // 取消焊接熔池磁场控制
        private const string F_S23 = "S-23";   // 变更同一熔池的电极（焊丝）数量
        private const string F_S24 = "S-24";   // 焊接速度范围变化超过15%
        private const string F_S25 = "S-25";   // 等离子弧摆动
        private const string F_S26 = "S-26";   // 压缩电弧转移型/非转移型
        private const string F_S27 = "S-27";   // 等离子枪嘴孔直径
        private const string F_S28 = "S-28";   // 填充丝送入熔池部位

        /// <summary>表15 涉及的全部焊接方法缩写（含气焊，用于校验规则数据）</summary>
        public static IReadOnlyList<string> SurfacingMethods =>
            new[] { "OFW", "SMAW", "SAW", "GMAW", "GTAW", "ESW", "PAW" };

        /// <summary>方法名 → 表15 用的缩写（FCAW 按表15 注2 归入 GMAW；气焊 OFW 表15 中不列入）</summary>
        public static string GetAbbreviation(string methodName)
        {
            if (string.IsNullOrWhiteSpace(methodName)) return "";
            string abbr = Table5SpecialFactorValidator.GetAbbreviation(methodName);
            // 表15 注2：药芯焊丝电弧焊的堆焊工艺评定因素与熔化极气体保护焊相同
            if (abbr.Equals("FCAW", StringComparison.OrdinalIgnoreCase)
                || methodName.Contains("药芯"))
                return "GMAW";
            return abbr;
        }

        /// <summary>
        /// 比对一条已评定 PQR 与目标 pWPS 的表15 堆焊工艺评定因素。
        /// 因素清单、适用方法、标准原文、类别全部来自 <paramref name="rules"/>（TB15），
        /// 判定动作按因素编号分派。
        /// </summary>
        public SurfacingFactorResult Evaluate(Pqr pqr, Pwps target, WpqRuleSet rules)
        {
            if (rules == null) throw new ArgumentNullException("rules");
            var result = new SurfacingFactorResult();

            var ordered = new List<string>();
            var names = new Dictionary<string, string>();
            var categories = new Dictionary<string, string>();
            var srcDict = new Dictionary<string, List<string>>();

            foreach (var abbr in TargetMethodAbbrs(target))
            {
                // 气焊在表15 中全列为“—”，本就不列入需重新评定的因素，不算缺数据
                if (!rules.Covers(abbr))
                {
                    if (IsTable15Method(abbr)) continue;

                    // 表15 未列出的方法：显式提示人工确认，绝不当作“无变更”
                    result.Factors.Add(new SurfacingFactorEvaluation
                    {
                        Category = "焊接方法",
                        FactorName = $"焊接方法「{abbr}」在表15 中未列出堆焊工艺评定因素",
                        PqrValue = "",
                        TargetValue = abbr,
                        Changed = false,
                        Undetermined = true,
                        Note = "表15 仅列气焊、焊条电弧焊、埋弧焊、熔化极气体保护焊、钨极气体保护焊、电渣焊、等离子弧焊；该方法请按标准相应章节人工确认",
                        SourceMethods = new List<string> { abbr }
                    });
                    continue;
                }

                foreach (var e in rules.Entries)
                {
                    if (e.ProcessAbbr != abbr) continue;
                    if (e.Level != "review") continue;   // 表15 只有一个级别：需重新评定

                    if (!names.ContainsKey(e.FactorCode)) names[e.FactorCode] = e.NameText;
                    if (!categories.ContainsKey(e.FactorCode)) categories[e.FactorCode] = e.Category;
                    if (!ordered.Contains(e.FactorCode)) ordered.Add(e.FactorCode);
                    if (!srcDict.ContainsKey(e.FactorCode)) srcDict[e.FactorCode] = new List<string>();
                    if (!srcDict[e.FactorCode].Contains(abbr)) srcDict[e.FactorCode].Add(abbr);
                }
            }

            foreach (var code in ordered)
            {
                var fe = EvalFactor(code, pqr, target);
                string name, cat;
                if (names.TryGetValue(code, out name) && !string.IsNullOrEmpty(name)) fe.FactorName = name;
                if (categories.TryGetValue(code, out cat)) fe.Category = cat;
                fe.SourceMethods = srcDict.ContainsKey(code) ? srcDict[code] : new List<string>();
                result.Factors.Add(fe);
            }

            return result;
        }

        /// <summary>是否为本标准表15 列出的焊接方法（用于区分「表15 不适用」与「方法未知」）。</summary>
        private static bool IsTable15Method(string abbr)
        {
            foreach (var m in SurfacingMethods)
                if (string.Equals(m, abbr, StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

        /// <summary>
        /// 【自检】用规则集校验：数据里出现的每个因素是否都有判定实现（EvalFactor 能识别）、
        /// 方法缩写是否合法、气焊是否被误标。返回问题列表（空=通过）。
        /// </summary>
        public static List<string> SelfCheck(WpqRuleSet rules)
        {
            var problems = new List<string>();
            if (rules == null || rules.Entries == null || rules.Entries.Count == 0)
            {
                problems.Add("表15 规则集为空（rule_* 数据未加载）");
                return problems;
            }

            var known = new HashSet<string>(SurfacingMethods, StringComparer.OrdinalIgnoreCase);
            var checkedFactors = new HashSet<string>();

            foreach (var e in rules.Entries)
            {
                if (string.IsNullOrWhiteSpace(e.Category))
                    problems.Add($"因素「{e.FactorCode}」缺少类别");
                if (string.IsNullOrWhiteSpace(e.NameText))
                    problems.Add($"因素「{e.FactorCode}」缺少标准原文");
                if (!known.Contains(e.ProcessAbbr))
                    problems.Add($"因素「{e.FactorCode}」标注了未知方法「{e.ProcessAbbr}」");
                if (string.Equals(e.ProcessAbbr, "OFW", StringComparison.OrdinalIgnoreCase))
                    problems.Add($"因素「{e.FactorCode}」被标注适用于气焊，与表15 不符（气焊列全为“—”）");

                if (!checkedFactors.Add(e.FactorCode)) continue;
                var fe = EvalFactor(e.FactorCode, new Pqr { Processes = new List<PqrProcess>() },
                                                     new Pwps { Processes = new List<PwpsProcess>() });
                if (fe.Note != null && fe.Note.Contains("未实现的表15因素"))
                    problems.Add($"因素「{e.FactorCode}」缺少判定实现（EvalFactor 中无对应分支）");
            }

            return problems;
        }

        /// <summary>
        /// 【内置用例】对若干因素构造“明确变更 / 明确一致 / 数据缺失”的最小场景并断言判定方向。
        /// </summary>
        public static List<string> RunBuiltInCases()
        {
            var fails = new List<string>();
            Pqr P() => new Pqr { Processes = new List<PqrProcess>() };
            Pwps T() => new Pwps { Processes = new List<PwpsProcess>() };
            // 1) 基层类别号 Fe-1 → Fe-8：应判变更
            var e1 = EvalFactor(F_S02, PqrSet(P(), p => p.BaseMetal1Category = "Fe-1"),
                                                PwpsSet(T(), t => t.BaseMetal1Category = "Fe-8"));
            if (!e1.Changed) fails.Add("用例1 基层类别号变更：应判为需重评，实际未判");

            // 2) 基层类别号相同：应判未变更
            var e2 = EvalFactor(F_S02, PqrSet(P(), p => p.BaseMetal1Category = "Fe-1"),
                                                PwpsSet(T(), t => t.BaseMetal1Category = "Fe-1"));
            if (e2.Changed) fails.Add("用例2 基层类别号相同：应判为未变更，实际判为变更");

            // 3) 多层 → 单层：应判变更
            // 4) 附加填充金属：取消（有→无）：应判变更
            // 5) 堆焊层规定厚度低于已评定最小厚度：应判变更
            // 6) 堆焊层厚度不低于：应判未变更
            // 7) 预热降低 60℃(≥55)：应判变更
            var e7 = EvalFactor(F_S12, PqrSet(P(), p => p.ActualPreheatTemp = 150),
                                              PwpsSet(T(), t => t.MinPreheatTemp = 90));
            if (!e7.Changed) fails.Add("用例7 预热降低60℃：应判为需重评，实际未判");

            // 8) 预热降低 50℃(<55)：应判未变更
            var e8 = EvalFactor(F_S12, PqrSet(P(), p => p.ActualPreheatTemp = 150),
                                              PwpsSet(T(), t => t.MinPreheatTemp = 100));
            if (e8.Changed) fails.Add("用例8 预热降低50℃：应判为未变更，实际判为变更");

            // 9) 电流种类变更：应判变更
            var e9 = EvalFactor(F_S16,
                PqrSet(P(), p => p.Processes = new List<PqrProcess> { new PqrProcess { CurrentType = "直流反接DCEP" } }),
                PwpsSet(T(), t => t.Processes = new List<PwpsProcess> { new PwpsProcess { CurrentType = "交流电源AC" } }));
            if (!e9.Changed) fails.Add("用例9 电流种类变更：应判为需重评，实际未判");

            // 10) 预热温度双方缺失：应标记待人工确认
            var e10 = EvalFactor(F_S12, P(), T());
            if (!e10.Undetermined) fails.Add("用例10 预热温度缺失：应标记为待人工确认，实际未标记");

            // 11) 系统未记录的因素（送粉速率）：应标记待人工确认
            var e11 = EvalFactor(F_S07, P(), T());
            if (!e11.Undetermined) fails.Add("用例11 送粉速率（系统未记录）：应标记为待人工确认，实际未标记");

            // 12) 平焊位置：评定为立焊、目标为平焊 → 表15 允许，不应判变更
            var e12 = EvalFactor(F_S11, PqrSet(P(), p => p.ButtWeldPosition = "立焊"),
                                                PwpsSet(T(), t => t.ButtWeldPosition = "平焊"));
            if (e12.Changed) fails.Add("用例12 立焊评定用于平焊：表15 允许，不应判为变更");

            // 13) 平焊评定用于立焊 → 应判变更
            var e13 = EvalFactor(F_S11, PqrSet(P(), p => p.ButtWeldPosition = "平焊"),
                                                PwpsSet(T(), t => t.ButtWeldPosition = "立焊"));
            if (!e13.Changed) fails.Add("用例13 平焊评定用于立焊：应判为需重评，实际未判");

            // 14) 送粉速率增加 20%（>10%）：应判变更（2026-11-02 补字段后改为自动判定）
            // 15) 送粉速率增加 8%（<10%）：应判未变更
            // 16) 取消熔池磁场控制：应判变更
            // 17) 压缩电弧类型改变：应判变更
            // 18) 嘴孔直径改变（无百分比阈值）：应判变更
            return fails;
        }

        private static Pqr PqrSet(Pqr p, Action<Pqr> set) { set(p); return p; }
        private static Pwps PwpsSet(Pwps p, Action<Pwps> set) { set(p); return p; }

        /// <summary>目标的所有焊接方法缩写（表头 + 子表，去重；FCAW 归入 GMAW）</summary>
        /// <summary>表头焊接方法可能是「GTAW+SMAW+SAW」汇总值，逐段拆开判定。</summary>
        private static IEnumerable<string> SplitAggregated(string value)
        {
            if (string.IsNullOrWhiteSpace(value)) yield break;
            foreach (var seg in value.Split('+'))
                if (!string.IsNullOrWhiteSpace(seg)) yield return seg.Trim();
        }

        private static IEnumerable<string> TargetMethodAbbrs(Pwps target)
        {
            var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            // 表头写入的是子表去重汇总（GTAW+SMAW+SAW），逐段转换，不能整串当成一个方法
            foreach (var seg in SplitAggregated(target.WeldingMethodName))
                set.Add(GetAbbreviation(seg));
            if (target.Processes != null)
                foreach (var p in target.Processes)
                    if (!string.IsNullOrWhiteSpace(p.WeldingMethodName))
                        set.Add(GetAbbreviation(p.WeldingMethodName));
            return set;
        }

        // ==================== 逐因素判定 ====================

        private static SurfacingFactorEvaluation EvalFactor(string code, Pqr pqr, Pwps target)
        {
            // 类别与标准原文由调用方用规则数据回填；这里只按编号做判定
            var fe = new SurfacingFactorEvaluation
            {
                Category = "",
                FactorName = code
            };

            bool changed = false;
            bool undetermined = false;
            string note = "";
            string pqrVal = "", tgtVal = "";

            switch (code)
            {
                // ---------- 堆焊层厚度 ----------
                case F_S01:
                {
                    // 7.3.2：评定侧的适用范围就是「堆焊层评定最小厚度」（2026-11-13 起
                    // 「试件堆焊层厚度」列已删，堆焊层厚度改在逐方法范围里按方法填）。
                    double? qMin = pqr.QualifiedSurfacingThicknessMin ?? pqr.SurfacingMinThickness;
                    double? tgtT = target.SurfacingMinThickness;
                    if (qMin.HasValue && tgtT.HasValue)
                    {
                        pqrVal = qMin.Value.ToString("F1");
                        tgtVal = tgtT.Value.ToString("F1");
                        changed = tgtT.Value < qMin.Value;
                    }
                    else { note = "PQR 或目标 pWPS 未记录堆焊层评定最小厚度，无法自动判定，请人工确认"; undetermined = true; }
                    break;
                }

                // ---------- 母材 ----------
                case F_S02:
                {
                    pqrVal = pqr.BaseMetal1Category ?? "";
                    tgtVal = target.BaseMetal1Category ?? "";
                    if (string.IsNullOrWhiteSpace(pqrVal) || string.IsNullOrWhiteSpace(tgtVal))
                    { note = "基层材料类别号缺失，无法自动判定，请人工确认"; undetermined = true; }
                    else changed = !SafeEq(pqrVal, tgtVal);
                    break;
                }

                // ---------- 堆焊用填充金属 ----------
                case F_S03:
                    // 2026-11-13 用户要求删除对应录入项，数据源不存在 → 一律转人工确认
                    note = "「有堆焊用附加填充金属」录入项已于 2026-11-13 删除，无法自动判定，请人工确认";
                    undetermined = true;
                    break;

                case F_S04:
                    // 2026-11-13 用户要求删除对应录入项，数据源不存在 → 一律转人工确认
                    note = "「附加填充金属体积」录入项已于 2026-11-13 删除，无法自动判定，请人工确认";
                    undetermined = true;
                    break;

                case F_S05:
                    // 不能只看 FillerMetalId：填充金属主表 grade 为空串、牌号维护在别名表，
                    // 而别名表没有指向 filler_metal_categories 的列 —— 手填牌号时 id 恒为 0。
                    // 只看 id 会把"用了 J507"读成"不使用填充金属"，F-03/S-05 直接漏判。
                    pqrVal = pqr.UsesFillerMetal ? "使用填充金属" : "不使用填充金属";
                    tgtVal = target.UsesFillerMetal ? "使用填充金属" : "不使用填充金属";
                    changed = pqr.UsesFillerMetal != target.UsesFillerMetal;
                    break;

                case F_S06:
                {
                    // 实芯焊丝 / 药芯焊丝 / 金属粉 之间变更
                    pqrVal = pqr.FillerMetalType ?? "";
                    tgtVal = target.FillerMetalType ?? "";
                    if (string.IsNullOrWhiteSpace(pqrVal) || string.IsNullOrWhiteSpace(tgtVal))
                    { note = "填充金属形态（实芯焊丝/药芯焊丝/金属粉）未记录，请人工确认"; undetermined = true; }
                    else changed = !SafeEq(pqrVal, tgtVal);
                    break;
                }

                case F_S07:
                    // 2026-11-13 用户要求删除对应录入项，数据源不存在 → 一律转人工确认
                    note = "「送粉速率」录入项已于 2026-11-13 删除，无法自动判定，请人工确认";
                    undetermined = true;
                    break;

                case F_S08:
                    // 2026-11-13 用户要求删除对应录入项，数据源不存在 → 一律转人工确认
                    note = "「金属粉粒度」录入项已于 2026-11-13 删除，无法自动判定，请人工确认";
                    undetermined = true;
                    break;

                case F_S09:
                    // 2026-11-13 用户要求删除对应录入项，数据源不存在 → 一律转人工确认
                    note = "「金属粉类型」录入项已于 2026-11-13 删除，无法自动判定，请人工确认";
                    undetermined = true;
                    break;

                case F_S10:
                {
                    string pStd = pqr.FillerMetalStandard ?? pqr.FillerMetalGrade ?? "";
                    string tStd = target.FillerMetalStandard ?? target.FillerMetalGrade ?? "";
                    pqrVal = pStd; tgtVal = tStd;
                    if (string.IsNullOrWhiteSpace(pStd) || string.IsNullOrWhiteSpace(tStd))
                    { note = "焊材标准型号/牌号缺失，无法自动判定，请人工确认"; undetermined = true; }
                    else if (!SafeEq(pStd, tStd))
                    {
                        changed = true;
                        note = "焊材标准型号不同；若变更为“同一化学成分分类中含碳量较低”的型号，则属表15 豁免情形，请人工确认";
                    }
                    break;
                }

                // ---------- 焊接位置 ----------
                case F_S11:
                    pqrVal = pqr.ButtWeldPosition ?? "";
                    tgtVal = target.ButtWeldPosition ?? "";
                    if (string.IsNullOrWhiteSpace(pqrVal) || string.IsNullOrWhiteSpace(tgtVal))
                    { note = "焊接位置缺失，无法自动判定，请人工确认"; undetermined = true; }
                    else changed = PositionChanged(pqrVal, tgtVal);
                    break;

                // ---------- 预热 ----------
                case F_S12:
                {
                    bool a = pqr.ActualPreheatTemp.HasValue && target.MinPreheatTemp.HasValue;
                    bool b = pqr.ActualMaxInterpassTemp.HasValue && target.MaxInterpassTemp.HasValue;
                    if (a)
                    {
                        pqrVal = pqr.ActualPreheatTemp.Value.ToString("F0");
                        tgtVal = target.MinPreheatTemp.Value.ToString("F0");
                        if (target.MinPreheatTemp.Value < pqr.ActualPreheatTemp.Value - 55) changed = true;
                    }
                    if (b && target.MaxInterpassTemp.Value > pqr.ActualMaxInterpassTemp.Value)
                    {
                        changed = true;
                        note = "目标最高层间温度超过评定记录的最高层间温度";
                    }
                    if (!a && !b) { note = "PQR 或目标缺预热/道间温度，无法自动判定，请人工确认"; undetermined = true; }
                    break;
                }

                // ---------- 焊后热处理 ----------
                case F_S13:
                {
                    pqrVal = pqr.PwhtCategory.ToString();
                    tgtVal = target.PwhtCategory.ToString();
                    if (pqr.PwhtCategory != target.PwhtCategory)
                    {
                        // 表15 豁免：耐蚀面层由“焊后热处理态”改变为“焊态”
                        if (pqr.PwhtCategory != PwhtCategory.None && target.PwhtCategory == PwhtCategory.None)
                            note = "PQR 为焊后热处理态、目标为焊态：表15 规定“耐蚀面层焊后热处理态改变为焊态”不属重评因素，请人工确认";
                        else
                            changed = true;
                    }
                    // 保温温度下的总时间增加超过评定值的25%
                    if (pqr.ActualPwhtHoldTime.HasValue && target.PwhtHoldTime.HasValue
                        && target.PwhtHoldTime.Value > pqr.ActualPwhtHoldTime.Value * 1.25)
                    {
                        changed = true;
                        note += (note.Length > 0 ? "；" : "") +
                                $"焊后热处理保温总时间增加超过评定值的25%（评定 {pqr.ActualPwhtHoldTime.Value:F2}h → 目标 {target.PwhtHoldTime.Value:F2}h）";
                    }
                    break;
                }

                // ---------- 气体 ----------
                case F_S14:
                    if (string.IsNullOrWhiteSpace(pqr.ShieldingGasType) || string.IsNullOrWhiteSpace(target.ShieldingGasType))
                    { note = "保护气体种类缺失，无法自动判定，请人工确认"; undetermined = true; break; }
                    // 归一后比较：氩气/Ar、80%Ar+20%CO2 与 80/20 属同一工艺，不算变更
                    pqrVal = WpqTextNormalizer.Gas(pqr.ShieldingGasType, pqr.ShieldingGasMixRatio);
                    tgtVal = WpqTextNormalizer.Gas(target.ShieldingGasType, target.ShieldingGasMixRatio);
                    changed = !SafeEq(pqrVal, tgtVal);
                    if (changed) note = "保护气体种类或配比不同（表15：超出 GB/T 39255 公称值的制备公差范围需重评，请核对配比）";
                    break;

                case F_S15:
                    // 2026-11-13 用户要求删除对应录入项，数据源不存在 → 一律转人工确认
                    note = "「等离子弧气体流量 / 送粉气体流量」录入项已于 2026-11-13 删除，无法自动判定，请人工确认";
                    undetermined = true;
                    break;

                case F_S16:
                    CompareProcessField(pqr.Processes?.Select(p => p.CurrentType),
                                        target.Processes?.Select(p => p.CurrentType),
                                        out pqrVal, out tgtVal, out changed);
                    if (string.IsNullOrWhiteSpace(pqrVal) || string.IsNullOrWhiteSpace(tgtVal))
                    { note = "电流种类/极性未记录，无法自动判定，请人工确认"; undetermined = true; }
                    break;

                case F_S17:
                {
                    double? pHi = FirstLayerHeatInput(pqr), tHi = FirstLayerHeatInput(target);
                    if (pHi.HasValue && tHi.HasValue)
                    {
                        pqrVal = pHi.Value.ToString("F2");
                        tgtVal = tHi.Value.ToString("F2");
                        changed = tHi.Value > pHi.Value * 1.10;
                    }
                    else { note = "首层热输入缺失，无法自动判定，请人工确认"; undetermined = true; }
                    break;
                }

                case F_S18:
                    // 2026-11-13 用户要求删除对应录入项，数据源不存在 → 一律转人工确认
                    note = "「填充丝功率」录入项已于 2026-11-13 删除，无法自动判定，请人工确认";
                    undetermined = true;
                    break;

                case F_S19:
                {
                    double? pI = MaxDouble(pqr.Processes?.Select(p => p.RepresentativeCurrent));
                    double? tI = MaxDouble(target.Processes?.Select(p => p.WeldingCurrentMax));
                    double? pU = MaxDouble(pqr.Processes?.Select(p => p.RepresentativeVoltage));
                    double? tU = MaxDouble(target.Processes?.Select(p => p.ArcVoltageMax));
                    pqrVal = FmtPair(pI, pU); tgtVal = FmtPair(tI, tU);
                    if (pI.HasValue && tI.HasValue && pI.Value > 0 && Math.Abs(tI.Value - pI.Value) / pI.Value > 0.10)
                    {
                        changed = true; note = "等离子弧电流值变化超过10%";
                    }
                    if (pU.HasValue && tU.HasValue && pU.Value > 0 && Math.Abs(tU.Value - pU.Value) / pU.Value > 0.10)
                    {
                        changed = true;
                        note += (note.Length > 0 ? "；" : "") + "等离子弧电压值变化超过10%";
                    }
                    if (!pI.HasValue || !tI.HasValue)
                    { note += (note.Length > 0 ? "；" : "") + "电流值缺失，请人工确认"; undetermined = true; }
                    break;
                }

                case F_S20:
                {
                    double? pI = FirstLayerCurrent(pqr), tI = FirstLayerCurrent(target);
                    if (pI.HasValue && tI.HasValue)
                    {
                        pqrVal = pI.Value.ToString("F0");
                        tgtVal = tI.Value.ToString("F0");
                        changed = tI.Value > pI.Value * 1.10;
                    }
                    else { note = "首层堆焊电流缺失，无法自动判定，请人工确认"; undetermined = true; }
                    break;
                }

                // ---------- 技术措施 ----------
                case F_S21:
                    // 2026-11-13 用户要求删除对应录入项，数据源不存在 → 一律转人工确认
                    note = "「堆焊层数」录入项已于 2026-11-13 删除，无法自动判定，请人工确认";
                    undetermined = true;
                    break;

                case F_S22:
                    // 2026-11-13 用户要求删除对应录入项，数据源不存在 → 一律转人工确认
                    note = "「熔池磁场控制」录入项已于 2026-11-13 删除，无法自动判定，请人工确认";
                    undetermined = true;
                    break;

                case F_S23:
                    // 与表5 T-09 同一条口径：留空（焊条焊等不涉及）→ 不判，转待确认
                    if (string.IsNullOrWhiteSpace(pqr.SingleWireMode) || string.IsNullOrWhiteSpace(target.SingleWireMode))
                    {
                        note = "PQR 或目标未记录「单丝焊/多丝焊」，无法自动判定，请人工确认";
                        undetermined = true;
                        break;
                    }
                    pqrVal = pqr.SingleWireMode.Trim();
                    tgtVal = target.SingleWireMode.Trim();
                    changed = !SafeEq(pqrVal, tgtVal);
                    break;

                case F_S24:
                {
                    double? pV = MaxDouble(pqr.Processes?.Select(p => p.RepresentativeSpeed));
                    double? tV = MaxDouble(target.Processes?.Select(p => p.WeldingSpeedMax));
                    if (pV.HasValue && tV.HasValue && pV.Value > 0)
                    {
                        pqrVal = pV.Value.ToString("F0");
                        tgtVal = tV.Value.ToString("F0");
                        changed = Math.Abs(tV.Value - pV.Value) / pV.Value > 0.15;
                    }
                    else { note = "焊接速度缺失，无法自动判定，请人工确认"; undetermined = true; }
                    break;
                }

                case F_S25:
                    pqrVal = pqr.IsWeaving ? "有摆动" : "无摆动";
                    tgtVal = target.IsWeaving ? "有摆动" : "无摆动";
                    changed = pqr.IsWeaving != target.IsWeaving;
                    if (!changed && pqr.IsWeaving && target.IsWeaving
                        && !SafeEq(pqr.WeavingParams ?? "", target.WeavingParams ?? ""))
                    {
                        changed = true;
                        note = "摆动参数不同（表15：简谐↔等速、摆幅变化超过10% 需重评）";
                    }
                    break;

                case F_S26:
                    // 2026-11-13 用户要求删除对应录入项，数据源不存在 → 一律转人工确认
                    note = "「压缩电弧类型」录入项已于 2026-11-13 删除，无法自动判定，请人工确认";
                    undetermined = true;
                    break;

                case F_S27:
                    // 2026-11-13 用户要求删除对应录入项，数据源不存在 → 一律转人工确认
                    note = "「喷嘴直径」录入项已于 2026-11-13 删除，无法自动判定，请人工确认";
                    undetermined = true;
                    break;

                case F_S28:
                    // 2026-11-13 用户要求删除对应录入项，数据源不存在 → 一律转人工确认
                    note = "「填充丝送入部位」录入项已于 2026-11-13 删除，无法自动判定，请人工确认";
                    undetermined = true;
                    break;

                default:
                    // 因素表与判定代码不同步时必须显式暴露，绝不能静默按“未变更”处理
                    note = $"⚠ 未实现的表15因素「{code}」：规则数据与判定代码不同步，请核对";
                    undetermined = true;
                    break;
            }

            fe.PqrValue = pqrVal ?? "";
            fe.TargetValue = tgtVal ?? "";
            fe.Changed = changed;
            fe.Undetermined = undetermined;
            fe.Note = note;
            return fe;
        }

        // ==================== 辅助 ====================

        /// <summary>目标值相对评定值的变化是否超过给定比例（评定值为 0 时不判变化）。</summary>
        private static bool Exceeds(double pqrValue, double targetValue, double ratio)
        {
            if (pqrValue <= 0) return false;
            return Math.Abs(targetValue - pqrValue) / pqrValue > ratio;
        }

        private static string FmtNum(double? v) => v.HasValue ? v.Value.ToString("0.###") : "-";

        private static string RangeFmt(double? min, double? max)
            => (min.HasValue || max.HasValue) ? FmtNum(min) + "~" + FmtNum(max) : "-";

        private static bool SafeEq(string a, string b)
            => string.Equals((a ?? "").Trim(), (b ?? "").Trim(), StringComparison.OrdinalIgnoreCase);

        /// <summary>
        /// 表15「焊接位置」：平焊位置可由横焊、立焊、仰焊的评定覆盖，其余改变均需重评。
        /// </summary>
        private static bool PositionChanged(string pqrPos, string tgtPos)
        {
            if (SafeEq(pqrPos, tgtPos)) return false;
            bool tgtFlat = HasAny(tgtPos, "平焊", "1G", "1F", "PA");
            bool pqrOblique = HasAny(pqrPos, "横焊", "立焊", "仰焊", "2G", "2F", "3G", "3F", "4G", "4F",
                                              "PC", "PF", "PE");
            if (tgtFlat && pqrOblique) return false;
            return true;
        }

        private static bool HasAny(string s, params string[] keys)
        {
            if (string.IsNullOrEmpty(s)) return false;
            foreach (var k in keys)
                if (s.IndexOf(k, StringComparison.OrdinalIgnoreCase) >= 0) return true;
            return false;
        }

        /// <summary>堆焊首层（焊层=1，缺失时取序号最小的一行）的工艺参数</summary>
        private static PqrProcess FirstLayerProcess(Pqr pqr)
        {
            var rows = pqr?.Processes;
            if (rows == null || rows.Count == 0) return null;
            return rows.FirstOrDefault(p => (p.WeldLayer ?? "").Trim() == "1")
                   ?? rows.OrderBy(p => p.Seq).First();
        }

        private static PwpsProcess FirstLayerProcess(Pwps pwps)
        {
            var rows = pwps?.Processes;
            if (rows == null || rows.Count == 0) return null;
            return rows.FirstOrDefault(p => (p.WeldLayer ?? "").Trim() == "1")
                   ?? rows.OrderBy(p => p.Seq).First();
        }

        private static double? FirstLayerHeatInput(Pqr pqr)
            => FirstLayerProcess(pqr)?.HeatInput;

        private static double? FirstLayerHeatInput(Pwps pwps)
            => FirstLayerProcess(pwps)?.HeatInput;

        private static double? FirstLayerCurrent(Pqr pqr)
            => FirstLayerProcess(pqr)?.RepresentativeCurrent;

        private static double? FirstLayerCurrent(Pwps pwps)
            => FirstLayerProcess(pwps)?.WeldingCurrentMax;

        private static double? MaxDouble(IEnumerable<double?> vals)
        {
            double? m = null;
            if (vals == null) return null;
            foreach (var v in vals) if (v.HasValue) m = m.HasValue ? Math.Max(m.Value, v.Value) : v.Value;
            return m;
        }

        private static string FmtPair(double? a, double? b)
            => (a.HasValue ? a.Value.ToString("F0") : "-") + "/" + (b.HasValue ? b.Value.ToString("F0") : "-");

        /// <summary>多方法/多焊道字段的集合比较：目标存在而评定没有 → 变更</summary>
        private static void CompareProcessField(IEnumerable<string> pqrVals, IEnumerable<string> tgtVals,
            out string pqrVal, out string tgtVal, out bool changed)
        {
            var pqrSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var tgtSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (pqrVals != null) foreach (var v in pqrVals) if (!string.IsNullOrWhiteSpace(v)) pqrSet.Add(v.Trim());
            if (tgtVals != null) foreach (var v in tgtVals) if (!string.IsNullOrWhiteSpace(v)) tgtSet.Add(v.Trim());
            pqrVal = string.Join("/", pqrSet);
            tgtVal = string.Join("/", tgtSet);
            changed = tgtSet.Any(c => !pqrSet.Contains(c));
        }
    }
}
