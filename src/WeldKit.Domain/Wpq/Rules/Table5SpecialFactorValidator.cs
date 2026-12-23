using System;
using System.Collections.Generic;
using System.Linq;
using WeldKit.Domain.Wpq.Models;

namespace WeldKit.Domain.Wpq.Rules
{
    /// <summary>
    /// 表5 各种焊接方法的专用焊接工艺评定因素（NB/T 47014-2023 第6章 6.2）。
    ///
    /// 标准表5 共 67 项因素，分 7 类（接头、填充金属、焊接位置、预热后热、气体、电特性、技术措施），
    /// 每一因素对 10 种焊接方法分别标注「重要因素 / 补加因素 / 次要因素」。
    /// 本类只纳入<b>重要因素与补加因素</b>（共 46 项）：
    /// · 重要因素变更 → 需重新进行焊接工艺评定；
    /// · 补加因素变更 → 不必重评，但需增补冲击韧性试验（仅当原评定未做冲击时）；
    /// · <b>次要因素变更不需要任何行动，故完全不纳入</b>（既不显示也不判定）。
    ///
    /// 同一因素对同一方法同时出现在两层时（如「改变电流种类或极性」对 SMAW 既是重要因素又是补加因素），
    /// 按<b>重要因素</b>处理（取严）。
    /// </summary>
    public class Table5SpecialFactorValidator
    {
        public enum FactorLevel { Important, Supplementary }

        /// <summary>单个因素的比对结果</summary>
        public class FactorEvaluation
        {
            public string FactorName { get; set; }
            public FactorLevel Level { get; set; }
            public string PqrValue { get; set; }
            public string TargetValue { get; set; }
            public bool Changed { get; set; }
            public string Note { get; set; }

            /// <summary>
            /// 是否“待人工确认”：数据缺失、系统未记录、或该因素尚无判定实现。
            /// 注意：这类因素 **不能** 被当成“未变更”，否则会把“需重新评定”误判为“完全适用”。
            /// </summary>
            public bool Undetermined { get; set; }

            /// <summary>该因素由哪些焊接方法引入（多方法汇总时用于追溯）</summary>
            public List<string> SourceMethods { get; set; } = new List<string>();
        }

        /// <summary>一次完整比对的结论</summary>
        public class SpecialFactorResult
        {
            public List<FactorEvaluation> Factors { get; set; } = new List<FactorEvaluation>();
            public bool HasImportantChange => Factors.Exists(f => f.Level == FactorLevel.Important && f.Changed);
            public bool HasSupplementaryChange => Factors.Exists(f => f.Level == FactorLevel.Supplementary && f.Changed);

            /// <summary>是否存在“待人工确认”的因素</summary>
            public bool HasUndetermined => Factors.Exists(f => f.Undetermined);
            /// <summary>“待人工确认”因素数量</summary>
            public int UndeterminedCount => Factors.Count(f => f.Undetermined);

            public string Verdict
            {
                get
                {
                    string baseText;
                    if (HasImportantChange) baseText = "需重新评定";
                    else if (HasSupplementaryChange) baseText = "适用(需增补冲击韧性试验)";
                    else if (UndeterminedCount > 0) baseText = "已比对因素无变更";
                    else baseText = "完全适用";

                    if (UndeterminedCount <= 0) return baseText;
                    return (HasImportantChange || HasSupplementaryChange)
                        ? baseText + $"；另有{UndeterminedCount}项待人工确认"
                        : baseText + $"（{UndeterminedCount}项待人工确认）";
                }
            }
        }

        // ==================== 因素常量（名称与标准表5 原文一致）====================
        // 命名后缀：类别前缀 + 表5 中该类别的序号
        //   J=接头  F=填充金属  P=焊接位置  H=预热、后热  G=气体  E=电特性  T=技术措施

        // —— 接头 ——
        private const string F_J01 = "J-01";
        private const string F_J02 = "J-02";
        private const string F_J04 = "J-04";
        private const string F_J07 = "J-07";
        private const string F_J08 = "J-08";
        private const string F_J09 = "J-09";
        private const string F_J10 = "J-10";
        private const string F_J11 = "J-11";
        private const string F_J12 = "J-12";
        private const string F_J13 = "J-13";
        private const string F_J14 = "J-14";

        // —— 填充金属 ——
        private const string F_F01 = "F-01";
        private const string F_F02 = "F-02";
        private const string F_F03 = "F-03";
        private const string F_F04 = "F-04";
        private const string F_F05 = "F-05";

        // —— 焊接位置 ——
        private const string F_P01 = "P-01";
        private const string F_P03 = "P-03";

        // —— 预热、后热 ——
        private const string F_H01 = "H-01";
        private const string F_H02 = "H-02";

        // —— 气体 ——
        private const string F_G01 = "G-01";
        private const string F_G02 = "G-02";
        private const string F_G03 = "G-03";
        private const string F_G04 = "G-04";
        private const string F_G05 = "G-05";
        private const string F_G06 = "G-06";

        // —— 电特性 ——
        private const string F_E01 = "E-01";
        private const string F_E02 = "E-02";
        private const string F_E06 = "E-06";
        private const string F_E07 = "E-07";
        private const string F_E08 = "E-08";
        private const string F_E09 = "E-09";
        private const string F_E10 = "E-10";
        private const string F_E11 = "E-11";

        // —— 技术措施 ——
        private const string F_T06 = "T-06";
        private const string F_T08 = "T-08";
        private const string F_T09 = "T-09";
        private const string F_T14 = "T-14";
        private const string F_T15 = "T-15";
        private const string F_T16 = "T-16";
        private const string F_T17 = "T-17";
        private const string F_T18 = "T-18";
        private const string F_T19 = "T-19";
        private const string F_T20 = "T-20";
        private const string F_T21 = "T-21";
        private const string F_T22 = "T-22";

        /// <summary>焊接方法中文名 → 缩写</summary>
        private static readonly Dictionary<string, string> NameToAbbr = new Dictionary<string, string>
        {
            { "焊条电弧焊", "SMAW" },
            { "埋弧焊", "SAW" },
            { "钨极气体保护焊", "GTAW" },
            { "熔化极气体保护焊(含药芯焊丝电弧焊FCAW)", "GMAW" },
            { "熔化极气体保护焊", "GMAW" },
            { "药芯焊丝电弧焊", "GMAW" },
            { "气焊", "OFW" },
            { "电渣焊", "ESW" },
            { "等离子弧焊", "PAW" },
            { "摩擦焊", "FRW" },
            { "气电立焊", "EGW" },
            { "螺柱电弧焊", "SW" },
            { "电子束焊", "EBW" },
        };

        /// <summary>表5 中列有专用因素的方法（用于识别“表5 未涵盖的方法”）</summary>
        public static IReadOnlyList<string> CoveredMethods =>
            new[] { "OFW", "SMAW", "SAW", "GMAW", "GTAW", "PAW", "EGW", "SW", "FRW", "EBW" };

        /// <summary>方法名 → 缩写（按名称长度降序匹配，避免“熔化极气体保护焊”抢先于其带 FCAW 的全称）</summary>
        public static string GetAbbreviation(string methodName)
        {
            if (string.IsNullOrEmpty(methodName)) return "";
            // 表5 中“药芯焊丝电弧焊”与熔化极气体保护焊同属 GMAW
            if (methodName.Contains("药芯")) return "GMAW";
            foreach (var kv in NameToAbbr.OrderByDescending(x => x.Key.Length))
                if (methodName.Contains(kv.Key)) return kv.Value;
            return methodName;
        }

        /// <summary>
        /// 比对一条已评定 PQR 与目标 pWPS 的表5专用因素。
        /// </summary>
        /// <param name="rules">
        /// 表5 规则集（来自 rule_* 表）：因素清单、适用方法、级别全部由数据决定；
        /// 判定动作按因素编号分派（EvalFactor），复杂因素仍保留策略代码。
        /// </param>
        public SpecialFactorResult Evaluate(Pqr pqr, Pwps target, WpqRuleSet rules)
        {
            if (rules == null) throw new ArgumentNullException("rules");
            var result = new SpecialFactorResult();

            var imp = new List<string>();
            var sup = new List<string>();
            var impSrc = new Dictionary<string, List<string>>();
            var supSrc = new Dictionary<string, List<string>>();
            var names = new Dictionary<string, string>();
            var methods = new List<string>();

            // 第一遍：重要因素（跨方法去重，记录引入该因素的方法）
            foreach (var abbr in TargetMethodAbbrs(target))
            {
                methods.Add(abbr);

                // 规则集中未列出的方法（如电渣焊对表5）：显式提示人工确认，绝不当作"无变更"
                if (!rules.Covers(abbr))
                {
                    result.Factors.Add(new FactorEvaluation
                    {
                        FactorName = $"焊接方法「{abbr}」在表5 中未列出专用工艺评定因素",
                        Level = FactorLevel.Important,
                        PqrValue = "",
                        TargetValue = abbr,
                        Changed = false,
                        Undetermined = true,
                        Note = "表5 仅列气焊、焊条电弧焊、埋弧焊、熔化极气体保护焊、钨极气体保护焊、等离子弧焊、电气立焊、螺柱电弧焊、摩擦焊、电子束焊；该方法请按标准相应章节人工确认",
                        SourceMethods = new List<string> { abbr }
                    });
                    continue;
                }

                foreach (var e in rules.Entries)
                {
                    if (e.ProcessAbbr != abbr || e.Level != "important") continue;
                    if (!names.ContainsKey(e.FactorCode)) names[e.FactorCode] = e.NameText;
                    if (!imp.Contains(e.FactorCode)) imp.Add(e.FactorCode);
                    if (!impSrc.ContainsKey(e.FactorCode)) impSrc[e.FactorCode] = new List<string>();
                    if (!impSrc[e.FactorCode].Contains(abbr)) impSrc[e.FactorCode].Add(abbr);
                }
            }

            // 第二遍：补加因素 —— 同一因素已作为重要因素时不再重复列入（取严：重要优先）
            foreach (var abbr in methods)
            {
                if (!rules.Covers(abbr)) continue;
                foreach (var e in rules.Entries)
                {
                    if (e.ProcessAbbr != abbr || e.Level != "supplementary") continue;
                    if (imp.Contains(e.FactorCode)) continue;
                    if (!names.ContainsKey(e.FactorCode)) names[e.FactorCode] = e.NameText;
                    if (!sup.Contains(e.FactorCode)) sup.Add(e.FactorCode);
                    if (!supSrc.ContainsKey(e.FactorCode)) supSrc[e.FactorCode] = new List<string>();
                    if (!supSrc[e.FactorCode].Contains(abbr)) supSrc[e.FactorCode].Add(abbr);
                }
            }

            foreach (var f in imp)
            {
                var fe = EvalFactor(f, FactorLevel.Important, pqr, target);
                ApplyName(fe, names, f);
                fe.SourceMethods = impSrc.ContainsKey(f) ? impSrc[f] : new List<string>();
                result.Factors.Add(fe);
            }
            foreach (var f in sup)
            {
                var fe = EvalFactor(f, FactorLevel.Supplementary, pqr, target);
                ApplyName(fe, names, f);
                fe.SourceMethods = supSrc.ContainsKey(f) ? supSrc[f] : new List<string>();
                result.Factors.Add(fe);
            }

            return result;
        }

        /// <summary>用规则集里的标准原文替换因素的显示名（EvalFactor 只认编号）。</summary>
        private static void ApplyName(FactorEvaluation fe, Dictionary<string, string> names, string code)
        {
            string name;
            if (names.TryGetValue(code, out name) && !string.IsNullOrEmpty(name))
                fe.FactorName = name;
        }

        /// <summary>
        /// 【自检】用规则集校验：数据里出现的「重要/补加」因素是否都有判定实现（EvalFactor 能识别），
        /// 把"规则数据与判定代码不同步"变成显式报错。返回问题列表（空=通过）。
        /// </summary>
        public static List<string> SelfCheck(WpqRuleSet rules)
        {
            var problems = new List<string>();
            if (rules == null)
            {
                problems.Add("规则集为空（未加载 rule_* 数据）");
                return problems;
            }

            var all = new List<string>();
            foreach (var e in rules.Entries)
            {
                if (e.Level != "important" && e.Level != "supplementary") continue;
                if (!all.Contains(e.FactorCode)) all.Add(e.FactorCode);
            }

            foreach (var f in all)
            {
                var fe = EvalFactor(f, FactorLevel.Important,
                    new Pqr { Processes = new List<PqrProcess>() },
                    new Pwps { Processes = new List<PwpsProcess>() });
                if (fe.Note != null && fe.Note.Contains("未实现的表5因素"))
                    problems.Add($"因素「{f}」缺少判定实现（EvalFactor 中无对应 case）");
            }

            foreach (var e in rules.Entries)
            {
                if (!CoveredMethods.Contains(e.ProcessAbbr))
                    problems.Add($"规则数据含未知方法「{e.ProcessAbbr}」（因素 {e.FactorCode}）");
            }

            return problems;
        }

        /// <summary>
        /// 【内置用例】对若干因素构造“明确变更 / 明确一致 / 数据缺失”的最小场景并断言判定方向，
        /// 用于回归，防止判定逻辑被改错。返回失败列表（空=全部通过）。
        /// </summary>
        public static List<string> RunBuiltInCases()
        {
            var fails = new List<string>();
            Pqr P() => new Pqr { Processes = new List<PqrProcess>() };
            Pwps T() => new Pwps { Processes = new List<PwpsProcess>() };

            // 1) 坡口形式 V形 → U形：应判为变更（EBW 重要因素）
            var e1 = EvalFactor(F_J01, FactorLevel.Important, PqrSet(P(), p => p.GrooveType = "V形"), PwpsSet(T(), t => t.GrooveType = "U形"));
            if (!e1.Changed) fails.Add("用例1 坡口形式 V形→U形：应判定为变更，实际未变更");

            // 2) 坡口形式同值：应判为未变更
            var e2 = EvalFactor(F_J01, FactorLevel.Important, PqrSet(P(), p => p.GrooveType = "V形"), PwpsSet(T(), t => t.GrooveType = "V形"));
            if (e2.Changed) fails.Add("用例2 坡口形式 同值：应判定为未变更，实际判为变更");

            // 3) 增加或取消衬垫（有→无）：应判为变更
            var e3 = EvalFactor(F_J02, FactorLevel.Important, PqrSet(P(), p => p.HasBacking = true), PwpsSet(T(), t => t.HasBacking = false));
            if (!e3.Changed) fails.Add("用例3 取消衬垫：应判定为变更，实际未变更");

            // 4) 衬垫或锁底焊缝：评定无锁底、目标有锁底 → 应判为变更
            var e4 = EvalFactor(F_J08, FactorLevel.Important, PqrSet(P(), p => p.GrooveType = "V形"), PwpsSet(T(), t => t.GrooveType = "V形带锁底"));
            if (!e4.Changed) fails.Add("用例4 增加锁底焊缝：应判定为变更，实际未变更");

            // 5) 增大坡口根部间隙：应判为变更
            var e5 = EvalFactor(F_J04, FactorLevel.Important, PqrSet(P(), p => p.RootGap = 2.0), PwpsSet(T(), t => t.RootGap = 4.0));
            if (!e5.Changed) fails.Add("用例5 增大根部间隙：应判定为变更，实际未变更");

            // 6) 减小坡口根部间隙：不属“增大”，应判为未变更
            var e6 = EvalFactor(F_J04, FactorLevel.Important, PqrSet(P(), p => p.RootGap = 4.0), PwpsSet(T(), t => t.RootGap = 2.0));
            if (e6.Changed) fails.Add("用例6 减小根部间隙：应判定为未变更，实际判为变更");

            // 7) 预热温度降低 60℃(≥55)：应判为变更
            var e7 = EvalFactor(F_H01, FactorLevel.Important, PqrSet(P(), p => p.ActualPreheatTemp = 150), PwpsSet(T(), t => t.MinPreheatTemp = 90));
            if (!e7.Changed) fails.Add("用例7 预热降低60℃：应判定为变更，实际未变更");

            // 8) 预热温度降低 50℃(<55)：应判为未变更
            var e8 = EvalFactor(F_H01, FactorLevel.Important, PqrSet(P(), p => p.ActualPreheatTemp = 150), PwpsSet(T(), t => t.MinPreheatTemp = 100));
            if (e8.Changed) fails.Add("用例8 预热降低50℃：应判定为未变更，实际判为变更");

            // 9) 道间温度升高 60℃(≥55)：应判为变更
            var e9 = EvalFactor(F_H02, FactorLevel.Supplementary, PqrSet(P(), p => p.ActualMaxInterpassTemp = 150), PwpsSet(T(), t => t.MaxInterpassTemp = 210));
            if (!e9.Changed) fails.Add("用例9 道间升高60℃：应判定为变更，实际未变更");

            // 10) 道间温度升高 50℃(<55)：应判为未变更
            var e10 = EvalFactor(F_H02, FactorLevel.Supplementary, PqrSet(P(), p => p.ActualMaxInterpassTemp = 150), PwpsSet(T(), t => t.MaxInterpassTemp = 200));
            if (e10.Changed) fails.Add("用例10 道间升高50℃：应判定为未变更，实际判为变更");

            // 11) 电流种类或极性变更：应判为变更
            var e11 = EvalFactor(F_E01, FactorLevel.Important,
                PqrSet(P(), p => p.Processes = new List<PqrProcess> { new PqrProcess { CurrentType = "直流反接DCEP" } }),
                PwpsSet(T(), t => t.Processes = new List<PwpsProcess> { new PwpsProcess { CurrentType = "交流电源AC" } }));
            if (!e11.Changed) fails.Add("用例11 电流种类变更：应判定为变更，实际未变更");

            // 12) 热输入增加：应判为变更
            var e12 = EvalFactor(F_E02, FactorLevel.Supplementary,
                PqrSet(P(), p => p.Processes = new List<PqrProcess> { new PqrProcess { HeatInput = 1.5 } }),
                PwpsSet(T(), t => t.Processes = new List<PwpsProcess> { new PwpsProcess { HeatInput = 2.0 } }));
            if (!e12.Changed) fails.Add("用例12 热输入增加：应判定为变更，实际未变更");

            // 13) 热输入未增加：应判为未变更
            var e13 = EvalFactor(F_E02, FactorLevel.Supplementary,
                PqrSet(P(), p => p.Processes = new List<PqrProcess> { new PqrProcess { HeatInput = 2.0 } }),
                PwpsSet(T(), t => t.Processes = new List<PwpsProcess> { new PwpsProcess { HeatInput = 1.5 } }));
            if (e13.Changed) fails.Add("用例13 热输入未增加：应判定为未变更，实际判为变更");

            // 14) 每面多道 → 单道：应判为变更
            var e14 = EvalFactor(F_T08, FactorLevel.Supplementary, PqrSet(P(), p => p.IsSinglePassPerSide = false), PwpsSet(T(), t => t.IsSinglePassPerSide = true));
            if (!e14.Changed) fails.Add("用例14 多道→单道：应判定为变更，实际未变更");

            // 15) 单丝 → 多丝：应判为变更
            var e15 = EvalFactor(F_T09, FactorLevel.Supplementary, PqrSet(P(), p => p.SingleWireMode = "单丝焊"), PwpsSet(T(), t => t.SingleWireMode = "多丝焊"));
            if (!e15.Changed) fails.Add("用例15 单丝→多丝：应判定为变更，实际未变更");

            // 15b) 双方都留空（焊条电弧焊）：应标「待确认」，不得判成有变更
            var e15b = EvalFactor(F_T09, FactorLevel.Supplementary, PqrSet(P(), p => p.SingleWireMode = null), PwpsSet(T(), t => t.SingleWireMode = "  "));
            if (e15b.Changed || !e15b.Undetermined) fails.Add("用例15b 单丝/多丝双方留空：应判定为待确认，实际给出了明确结论");

            // 16) 过渡方式改变：应判为变更
            var e16 = EvalFactor(F_E06, FactorLevel.Important,
                PqrSet(P(), p => p.Processes = new List<PqrProcess> { new PqrProcess { MetalTransferMode = "喷射过渡" } }),
                PwpsSet(T(), t => t.Processes = new List<PwpsProcess> { new PwpsProcess { MetalTransferMode = "短路过渡" } }));
            if (!e16.Changed) fails.Add("用例16 喷射→短路过渡：应判定为变更，实际未变更");

            // 17) 焊材形态改变（实芯→药芯）：应判为变更
            var e17 = EvalFactor(F_F05, FactorLevel.Important, PqrSet(P(), p => p.FillerMetalType = "实芯焊丝"), PwpsSet(T(), t => t.FillerMetalType = "药芯焊丝"));
            if (!e17.Changed) fails.Add("用例17 实芯→药芯焊丝：应判定为变更，实际未变更");

            // 18) 增加或取消填充金属（无→有）：应判为变更
            var e18 = EvalFactor(F_F03, FactorLevel.Important, PqrSet(P(), p => p.FillerMetalId = 0), PwpsSet(T(), t => t.FillerMetalId = 5));
            if (!e18.Changed) fails.Add("用例18 增加填充金属：应判定为变更，实际未变更");

            // 18b) 手填牌号（别名解析只能给 id=0）vs 不填填充金属：应判为变更。
            //      只看 FillerMetalId 的旧实现两边都是 0 → 判"未变更"，F-03 直接漏报。
            var e18b = EvalFactor(F_F03, FactorLevel.Important,
                PqrSet(P(), p => { p.FillerMetalId = 0; p.FillerMetalGrade = "J507"; }),
                PwpsSet(T(), t => { t.FillerMetalId = 0; t.FillerMetalGrade = null; }));
            if (!e18b.Changed) fails.Add("用例18b 手填牌号(id=0) vs 无填充金属：应判定为变更，实际未变更");

            // 19) 预热温度双方缺失：应标记“待人工确认”，不得判为未变更
            var e19 = EvalFactor(F_H01, FactorLevel.Important, P(), T());
            if (!e19.Undetermined) fails.Add("用例19 预热温度缺失：应标记为待人工确认，实际未标记");

            // 20) 系统未记录的因素（螺柱焊端部形状）：应标记“待人工确认”
            var e20 = EvalFactor(F_J10, FactorLevel.Important, P(), T());
            if (!e20.Undetermined) fails.Add("用例20 螺柱焊端部形状（系统未记录）：应标记为待人工确认，实际未标记");

            // 21) 可燃气体种类：数据缺失应标记“待人工确认”
            var e21 = EvalFactor(F_G01, FactorLevel.Important, P(), T());
            if (!e21.Undetermined) fails.Add("用例21 可燃气体种类（系统未记录）：应标记为待人工确认，实际未标记");

            // 22) 坡口形式：评定侧未记录、目标侧为 V形 → 不得判变更（缺失是不知道，不是变了）
            var e22 = EvalFactor(F_J01, FactorLevel.Important, P(), PwpsSet(T(), t => t.GrooveType = "V形"));
            if (e22.Changed) fails.Add("用例22 坡口形式仅单侧记录：不应判为变更，实际判为变更");
            if (!e22.Undetermined) fails.Add("用例22 坡口形式仅单侧记录：应标记为待人工确认，实际未标记");

            // 23) 坡口形式同义写法：双V形 = X形 → 不应判变更
            var e23 = EvalFactor(F_J01, FactorLevel.Important,
                PqrSet(P(), p => p.GrooveType = "双V形"), PwpsSet(T(), t => t.GrooveType = "X形"));
            if (e23.Changed) fails.Add("用例23 双V形 vs X形（同义写法）：不应判为变更，实际判为变更");

            // 24) 气体写法差异：氩气 vs Ar → 不应判变更
            var e24 = EvalFactor(F_G03, FactorLevel.Important,
                PqrSet(P(), p => p.ShieldingGasType = "氩气"), PwpsSet(T(), t => t.ShieldingGasType = "Ar"));
            if (e24.Changed) fails.Add("用例24 氩气 vs Ar（写法差异）：不应判为变更，实际判为变更");

            // 25) 气体配比写法差异：80/20 vs 80%Ar+20%CO2 → 不应判变更
            var e25 = EvalFactor(F_G03, FactorLevel.Important,
                PqrSet(P(), p => { p.ShieldingGasType = "Ar+CO2"; p.ShieldingGasMixRatio = "80/20"; }),
                PwpsSet(T(), t => { t.ShieldingGasType = "Ar+CO2"; t.ShieldingGasMixRatio = "80%Ar+20%CO2"; }));
            if (e25.Changed) fails.Add("用例25 配比写法差异（80/20 vs 80%Ar+20%CO2）：不应判为变更，实际判为变更");

            // 26) 气体真的换了：Ar → He → 必须判变更
            var e26 = EvalFactor(F_G03, FactorLevel.Important,
                PqrSet(P(), p => p.ShieldingGasType = "Ar"), PwpsSet(T(), t => t.ShieldingGasType = "He"));
            if (!e26.Changed) fails.Add("用例26 Ar→He：应判定为变更，实际未变更");

            return fails;
        }

        private static Pqr PqrSet(Pqr p, Action<Pqr> set) { set(p); return p; }
        private static Pwps PwpsSet(Pwps p, Action<Pwps> set) { set(p); return p; }

        /// <summary>目标的所有焊接方法缩写（表头 + 子表，去重）</summary>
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
                    if (!string.IsNullOrWhiteSpace(p.WeldingMethodName)) set.Add(GetAbbreviation(p.WeldingMethodName));
            return set;
        }

        /// <summary>把表头方法名与子表方法名合成集合（去空白、忽略大小写）</summary>
        public static HashSet<string> BuildMethodSet(string header, IEnumerable<string> processNames)
        {
            var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var seg in SplitAggregated(header)) set.Add(seg);
            if (processNames != null)
                foreach (var n in processNames)
                    if (!string.IsNullOrWhiteSpace(n)) set.Add(n.Trim());
            return set;
        }

        /// <summary>目标方法集合是否为 PQR 方法集合的子集（目标 ⊆ PQR 视为未变更）</summary>
        public static bool IsSubset(HashSet<string> sub, HashSet<string> super)
        {
            foreach (var x in sub) if (!super.Contains(x)) return false;
            return true;
        }

        // ==================== 逐因素判定 ====================

        private static FactorEvaluation EvalFactor(string factor, FactorLevel level, Pqr pqr, Pwps target)
        {
            var fe = new FactorEvaluation { FactorName = factor, Level = level };
            bool changed = false;
            bool undetermined = false;   // 数据缺失/系统未记录/判定未实现 → 待人工确认（不得当作“未变更”）
            string note = "";
            string pqrVal = "", tgtVal = "";

            switch (factor)
            {
                // ========== 接头 ==========
                case F_J01:   // 改变坡口形式
                    pqrVal = pqr.GrooveType; tgtVal = target.GrooveType;
                    // 任一侧缺失都不能判“变更”：缺失是不知道，不是变了（旧实现会把缺失侧当成变更）
                    if (IsBlank(pqrVal) || IsBlank(tgtVal))
                    { note = "坡口形式未记录（评定侧或目标侧缺失），无法自动判定，请人工确认"; undetermined = true; }
                    else changed = !WpqTextNormalizer.SameGroove(pqrVal, tgtVal);
                    break;

                case F_J02:   // 增加或取消衬垫
                    pqrVal = pqr.HasBacking ? "有衬垫" : "无衬垫";
                    tgtVal = target.HasBacking ? "有衬垫" : "无衬垫";
                    changed = pqr.HasBacking != target.HasBacking;
                    break;

                case F_J04:   // 增大坡口根部间隙
                    if (pqr.RootGap.HasValue && target.RootGap.HasValue)
                    {
                        pqrVal = pqr.RootGap.Value.ToString("F1");
                        tgtVal = target.RootGap.Value.ToString("F1");
                        changed = target.RootGap.Value > pqr.RootGap.Value;   // 仅“增大”需重评
                    }
                    else { note = "PQR 或目标未记录根部间隙，无法自动判定，请人工确认"; undetermined = true; }
                    break;

                case F_J07:   // 增加或取消非金属/非熔化成形块
                    note = "系统未记录“焊接熔池金属成形块/背面成形块”，请按技术文件人工确认";
                    undetermined = true;
                    break;

                case F_J08:   // 增加或取消衬垫或锁底焊缝
                {
                    bool pLock = HasLockBottom(pqr.GrooveType);
                    bool tLock = HasLockBottom(target.GrooveType);
                    pqrVal = pqr.HasBacking ? (pLock ? "有衬垫+锁底" : "有衬垫") : (pLock ? "有锁底" : "无衬垫无锁底");
                    tgtVal = target.HasBacking ? (tLock ? "有衬垫+锁底" : "有衬垫") : (tLock ? "有锁底" : "无衬垫无锁底");
                    changed = pqr.HasBacking != target.HasBacking || pLock != tLock;
                    break;
                }

                case F_J09:   // 增加衬垫，或改变衬垫的公称成分
                    pqrVal = pqr.HasBacking ? ("有衬垫 " + (pqr.BaseMetal1Standard ?? "")).Trim() : "无衬垫";
                    tgtVal = target.HasBacking ? ("有衬垫 " + (target.BackingMaterial ?? "")).Trim() : "无衬垫";
                    changed = pqr.HasBacking != target.HasBacking;
                    if (!changed && pqr.HasBacking && !SafeEq(target.BackingMaterial, pqr.BaseMetal1Standard))
                    {
                        note = "衬垫公称成分未记录，请人工确认是否改变（系统未单独记录 PQR 侧衬垫材质）";
                        undetermined = true;
                    }
                    break;

                case F_J10:   // 改变螺柱焊端部的尺寸和形状
                    note = "系统未记录“螺柱焊端部尺寸/形状”，请按附录F 人工确认";
                    undetermined = true;
                    break;

                case F_J11:   // 改变电弧保护套圈型号或焊剂型号
                    pqrVal = pqr.FluxGrade; tgtVal = target.FluxGrade;
                    if (IsBlank(pqrVal) && IsBlank(tgtVal)) { note = "双方均未记录焊剂型号/保护套圈型号，请人工确认"; undetermined = true; }
                    else changed = !SafeEq(pqrVal, tgtVal);
                    break;

                case F_J12:   // 摩擦焊：两工件端部焊接平面与旋转轴线夹角变化
                    note = "系统未记录“摩擦焊工件端面与旋转轴线夹角”，请按技术文件人工确认";
                    undetermined = true;
                    break;

                case F_J13:   // 摩擦焊：接头横截面积变化
                    note = "系统未记录“摩擦焊接头横截面积”，请按技术文件人工确认";
                    undetermined = true;
                    break;

                case F_J14:   // 摩擦焊：管-管相焊处的外径变化
                    {
                        // 目标侧是 pWPS：管外径现在挂在母材1/母材2 上（两块都可能是管），
                        // 取母材2 外径、没有再退到母材1；两边都没填就转人工确认。
                        double? tgtOd = target.BaseMetal2OuterDiameter ?? target.BaseMetal1OuterDiameter;
                        double? pqrOd = pqr.BaseMetal2OuterDiameter ?? pqr.BaseMetal1OuterDiameter;
                        if (pqrOd.HasValue && tgtOd.HasValue && pqrOd.Value > 0)
                        {
                            pqrVal = pqrOd.Value.ToString("F1");
                            tgtVal = tgtOd.Value.ToString("F1");
                            changed = Math.Abs(tgtOd.Value - pqrOd.Value) / pqrOd.Value > 0.10;
                        }
                        else { note = "PQR 或目标未记录管外径，无法自动判定，请人工确认"; undetermined = true; }
                    }
                    break;

                // ========== 填充金属 ==========
                case F_F01:   // 焊丝或填充丝
                    CompareProcessField(
                        FillerKeys(pqr.FillerMetalClassification, pqr.FillerMetalGrade,
                                   pqr.Processes?.Select(p => p.FillerMetalClassification), pqr.Processes?.Select(p => p.FillerMetalGrade)),
                        FillerKeys(target.FillerMetalClassification, target.FillerMetalGrade,
                                   target.Processes?.Select(p => p.FillerMetalClassification), target.Processes?.Select(p => p.FillerMetalGrade)),
                        out pqrVal, out tgtVal, out changed);
                    if (IsBlank(pqrVal) || IsBlank(tgtVal)) { note = "焊丝/填充丝标识缺失，无法自动判定，请人工确认"; undetermined = true; }
                    break;

                case F_F02:   // 改变混合焊剂的混合比例
                    pqrVal = pqr.FluxGrade; tgtVal = target.FluxGrade;
                    if (IsBlank(pqrVal) || IsBlank(tgtVal)) { note = "PQR 或目标未记录焊剂型号/配比，无法自动判定，请人工确认"; undetermined = true; }
                    else
                    {
                        changed = !SafeEq(pqrVal, tgtVal);
                        if (changed) note = "焊剂型号不同；若混合比例本身改变请人工确认（系统按焊剂型号整体比对）";
                    }
                    break;

                case F_F03:   // 增加或取消填充金属
                    // 不能只看 FillerMetalId：填充金属主表 grade 为空串、牌号维护在别名表，
                    // 而别名表没有指向 filler_metal_categories 的列 —— 手填牌号时 id 恒为 0。
                    // 只看 id 会把"用了 J507"读成"不使用填充金属"，F-03/S-05 直接漏判。
                    pqrVal = pqr.UsesFillerMetal ? "使用填充金属" : "不使用填充金属";
                    tgtVal = target.UsesFillerMetal ? "使用填充金属" : "不使用填充金属";
                    changed = pqr.UsesFillerMetal != target.UsesFillerMetal;
                    break;

                case F_F04:   // 添加或取消附加的填充丝，填充金属体积改变超过10%
                    note = "系统未记录“附加填充丝的体积”，请按技术文件人工确认（体积改变超过10% 需重评）";
                    undetermined = true;
                    break;

                case F_F05:   // 实心焊丝、药芯焊丝、金属粉之间变更
                    pqrVal = pqr.FillerMetalType; tgtVal = target.FillerMetalType;
                    if (IsBlank(pqrVal) || IsBlank(tgtVal)) { note = "填充金属形态（实芯/药芯/金属粉）未记录，请人工确认"; undetermined = true; }
                    else changed = !SafeEq(pqrVal, tgtVal);
                    break;

                // ========== 焊接位置 ==========
                case F_P01:   // 与评定试件相比，改变焊接位置
                    pqrVal = PickPosition(pqr, target.JointType);
                    tgtVal = PickPosition(target, target.JointType);
                    if (IsBlank(pqrVal) || IsBlank(tgtVal)) { note = "焊接位置缺失，无法自动判定，请人工确认"; undetermined = true; }
                    else changed = !SafeEq(pqrVal, tgtVal);
                    break;

                case F_P03:   // 从评定合格的焊接位置改变为向上立焊
                    pqrVal = pqr.WeldingDirection ?? "";
                    tgtVal = target.WeldingDirection ?? "";
                    if (IsBlank(pqrVal) || IsBlank(tgtVal))
                    { note = "焊接方向（向上/向下立焊）未记录，无法自动判定，请人工确认"; undetermined = true; }
                    else changed = !IsUpward(pqrVal) && IsUpward(tgtVal);   // 仅“改变为向上立焊”需补冲击
                    break;

                // ========== 预热、后热 ==========
                case F_H01:   // 预热温度比已评定合格值降低55℃以上
                    if (pqr.ActualPreheatTemp.HasValue && target.MinPreheatTemp.HasValue)
                    {
                        pqrVal = pqr.ActualPreheatTemp.Value.ToString("F0");
                        tgtVal = target.MinPreheatTemp.Value.ToString("F0");
                        changed = target.MinPreheatTemp.Value < pqr.ActualPreheatTemp.Value - 55;
                    }
                    else { note = "PQR 或目标缺预热温度，无法自动判定，请人工确认"; undetermined = true; }
                    break;

                case F_H02:   // 道间最高温度比经评定记录值高55℃以上
                    if (pqr.ActualMaxInterpassTemp.HasValue && target.MaxInterpassTemp.HasValue)
                    {
                        pqrVal = pqr.ActualMaxInterpassTemp.Value.ToString("F0");
                        tgtVal = target.MaxInterpassTemp.Value.ToString("F0");
                        changed = target.MaxInterpassTemp.Value > pqr.ActualMaxInterpassTemp.Value + 55;
                    }
                    else { note = "PQR 或目标缺道间温度，无法自动判定，请人工确认"; undetermined = true; }
                    break;

                // ========== 气体 ==========
                case F_G01:   // 改变可燃气体种类
                    note = "系统未记录可燃气体（气焊/气电立焊）种类，请人工确认";
                    undetermined = true;
                    break;

                case F_G02:   // 改变气体保护方式（如真空、惰性气体等）
                    if (IsBlank(pqr.ShieldingGasType) || IsBlank(target.ShieldingGasType))
                    { note = "气体保护方式未记录（评定侧或目标侧缺失），请人工确认（真空/惰性气体等）"; undetermined = true; }
                    else
                    {
                        pqrVal = WpqTextNormalizer.GasType(pqr.ShieldingGasType);
                        tgtVal = WpqTextNormalizer.GasType(target.ShieldingGasType);
                        changed = !SafeEq(pqrVal, tgtVal);
                        note = "系统按保护气体种类近似比对“气体保护方式”，请人工确认（真空焊接等特殊方式未单独记录）";
                    }
                    break;

                case F_G03:   // 改变单一保护气体种类等
                    if (IsBlank(pqr.ShieldingGasType) || IsBlank(target.ShieldingGasType))
                    { note = "保护气体种类缺失，无法自动判定，请人工确认"; undetermined = true; }
                    else
                    {
                        // 归一后比较：氩气/Ar、80%Ar+20%CO2 与 80/20 属同一工艺，不算变更
                        pqrVal = WpqTextNormalizer.Gas(pqr.ShieldingGasType, pqr.ShieldingGasMixRatio);
                        tgtVal = WpqTextNormalizer.Gas(target.ShieldingGasType, target.ShieldingGasMixRatio);
                        changed = !SafeEq(pqrVal, tgtVal);
                    }
                    break;

                case F_G04:   // 背面保护气体（特定材料类别）
                {
                    pqrVal = WpqTextNormalizer.Gas(pqr.BackingGasType, pqr.BackingGasMixRatio);
                    tgtVal = WpqTextNormalizer.Gas(target.BackingGasType, target.BackingGasMixRatio);
                    if (IsBlank(pqrVal) || IsBlank(tgtVal))
                    { note = "背面保护气体未记录（评定侧或目标侧缺失），请人工确认（本因素仅当母材为 Fe-10I/Ti/Zr/Ni 类时适用）"; undetermined = true; }
                    else
                    {
                        changed = !SafeEq(pqrVal, tgtVal);
                        if (changed) note = "背面保护气体种类不同；流量减少10%以上亦为变更，请人工确认";
                        else if (IsTargetCategory(pqr, target))
                            note = "背面保护气体相同，但流量是否较评定值减少10%以上请人工确认";
                    }
                    break;
                }

                case F_G05:   // 尾部保护气体（特定材料类别）
                {
                    pqrVal = WpqTextNormalizer.Gas(pqr.TailingGasType, pqr.TailingGasMixRatio);
                    tgtVal = WpqTextNormalizer.Gas(target.TailingGasType, target.TailingGasMixRatio);
                    if (IsBlank(pqrVal) || IsBlank(tgtVal))
                    { note = "尾部保护气体未记录（评定侧或目标侧缺失），请人工确认（本因素仅当母材为 Fe-10I/Ti/Zr 类时适用）"; undetermined = true; }
                    else
                    {
                        changed = !SafeEq(pqrVal, tgtVal);
                        if (changed) note = "尾部保护气体种类不同；流量减少10%以上亦为变更，请人工确认";
                    }
                    break;
                }

                case F_G06:   // 改变离子气和保护气体的组成
                    pqrVal = WpqTextNormalizer.Gas(pqr.ShieldingGasType, pqr.ShieldingGasMixRatio);
                    tgtVal = WpqTextNormalizer.Gas(target.ShieldingGasType, target.ShieldingGasMixRatio);
                    if (IsBlank(pqrVal) || IsBlank(tgtVal)) { note = "离子气/保护气体组成未记录（评定侧或目标侧缺失），请人工确认"; undetermined = true; }
                    else
                    {
                        changed = !SafeEq(pqrVal, tgtVal);
                        note = "系统未单独记录“离子气”组成，按保护气体近似比对，请人工确认";
                    }
                    break;

                // ========== 电特性 ==========
                case F_E01:   // 改变电流种类或极性
                    CompareProcessField(pqr.Processes?.Select(p => p.CurrentType),
                                        target.Processes?.Select(p => p.CurrentType),
                                        out pqrVal, out tgtVal, out changed);
                    if (IsBlank(pqrVal) || IsBlank(tgtVal)) { note = "电流种类/极性未记录，无法自动判定，请人工确认"; undetermined = true; }
                    break;

                case F_E02:   // 增加热输入或单位长度焊道的熔敷金属体积超过评定合格值
                {
                    double? pHi = MaxDouble(pqr.Processes?.Select(p => p.HeatInput));
                    double? tHi = MaxDouble(target.Processes?.Select(p => p.HeatInput));
                    if (pHi.HasValue && tHi.HasValue)
                    {
                        pqrVal = pHi.Value.ToString("F2");
                        tgtVal = tHi.Value.ToString("F2");
                        changed = tHi.Value > pHi.Value;
                    }
                    else { note = "PQR 或目标缺热输入，无法自动判定，请人工确认"; undetermined = true; }
                    break;
                }

                case F_E06:   // 粗滴/喷射/脉冲过渡 → 短路过渡，或反之
                    CompareProcessField(pqr.Processes?.Select(p => p.MetalTransferMode),
                                        target.Processes?.Select(p => p.MetalTransferMode),
                                        out pqrVal, out tgtVal, out changed);
                    if (IsBlank(pqrVal) || IsBlank(tgtVal)) { note = "熔滴过渡方式未记录，无法自动判定，请人工确认"; undetermined = true; }
                    break;

                case F_E07:   // 螺柱焊：改变电弧时间超过±0.1s
                    note = "系统未记录“螺柱焊电弧时间”，请按附录F 人工确认";
                    undetermined = true;
                    break;

                case F_E08:   // 螺柱焊：改变电流超过±10%
                {
                    double? pI = MaxDouble(pqr.Processes?.Select(p => p.RepresentativeCurrent));
                    double? tI = MaxDouble(target.Processes?.Select(p => p.WeldingCurrentMax));
                    if (pI.HasValue && tI.HasValue && pI.Value > 0)
                    {
                        pqrVal = pI.Value.ToString("F0");
                        tgtVal = tI.Value.ToString("F0");
                        changed = Math.Abs(tI.Value - pI.Value) / pI.Value > 0.10;
                    }
                    else { note = "螺柱焊电流缺失，无法自动判定，请人工确认"; undetermined = true; }
                    break;
                }

                case F_E09:   // 螺柱焊：改变焊接电源类型
                    CompareProcessField(pqr.Processes?.Select(p => p.CurrentType),
                                        target.Processes?.Select(p => p.CurrentType),
                                        out pqrVal, out tgtVal, out changed);
                    if (IsBlank(pqrVal) || IsBlank(tgtVal)) { note = "焊接电源类型（电流种类）未记录，无法自动判定，请人工确认"; undetermined = true; }
                    else note = "系统按电源种类/极性近似比对“焊接电源类型”，请人工确认";
                    break;

                case F_E10:   // 电子束焊：电流/电压/速度/焦点电流
                    note = "系统未记录电子束焊（束流/聚焦电流/真空度等）专有参数，请按技术文件人工确认";
                    undetermined = true;
                    break;

                case F_E11:   // 电子束焊：电子枪距离/振荡/脉动
                    note = "系统未记录“电子枪至工件距离、振荡幅度/宽度、脉动频率”，请按技术文件人工确认";
                    undetermined = true;
                    break;

                // ========== 技术措施 ==========
                case F_T06:   // 机动焊/自动焊：改变电极摆动幅度、频率和两端停留时间
                    pqrVal = pqr.IsWeaving ? ("有摆动 " + (pqr.WeavingParams ?? "")).Trim() : "无摆动";
                    tgtVal = target.IsWeaving ? ("有摆动 " + (target.WeavingParams ?? "")).Trim() : "无摆动";
                    if (pqr.IsWeaving && target.IsWeaving)
                    {
                        changed = !SafeEq(pqr.WeavingParams, target.WeavingParams);
                        if (changed) note = "摆动参数（幅度/频率/停留时间）不同，请人工确认";
                    }
                    else changed = pqr.IsWeaving != target.IsWeaving;
                    break;

                case F_T08:   // 由每面多道焊改为每面单道焊
                    // 三态：任一未记录就不判（不能把 NULL 当成"多道"，否则会漏报"多道改单道"）
                    if (!pqr.IsSinglePassPerSide.HasValue || !target.IsSinglePassPerSide.HasValue)
                    {
                        note = "PQR 或目标未记录「每面单道焊/多道焊」，无法自动判定，请人工确认";
                        undetermined = true;
                        break;
                    }
                    pqrVal = pqr.IsSinglePassPerSide.Value ? "单道" : "多道";
                    tgtVal = target.IsSinglePassPerSide.Value ? "单道" : "多道";
                    changed = !pqr.IsSinglePassPerSide.Value && target.IsSinglePassPerSide.Value;
                    break;

                case F_T09:   // 机动焊/自动焊：单丝焊改多丝焊，或反之
                    // 三态：任一侧未记录就不判 —— 焊条电弧焊既非单丝也非多丝，
                    // 把留空当成"多丝"会凭空报出"单丝改多丝"。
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

                case F_T14:   // 螺柱焊：改变焊枪型号；提升高度变化超过0.8mm
                    note = "系统未记录“螺柱焊枪型号、提升高度”，请按附录F 人工确认";
                    undetermined = true;
                    break;

                case F_T15:   // 摩擦焊：工件外表面线速度变化
                    note = "系统未记录“摩擦焊工件外表面线速度”，请按技术文件人工确认";
                    undetermined = true;
                    break;

                case F_T16:   // 摩擦焊：顶锻压力变化
                    note = "系统未记录“摩擦焊顶锻压力”，请按技术文件人工确认";
                    undetermined = true;
                    break;

                case F_T17:   // 摩擦焊：转动能量变化
                    note = "系统未记录“摩擦焊转动能量”，请按技术文件人工确认";
                    undetermined = true;
                    break;

                case F_T18:   // 摩擦焊：顶锻变形量变化
                    note = "系统未记录“摩擦焊顶锻变形量”，请按技术文件人工确认";
                    undetermined = true;
                    break;

                case F_T19:   // 等离子弧焊：填丝焊改小孔焊，或反之
                    note = "系统未记录“填丝焊/小孔焊”方式，请按技术文件人工确认";
                    undetermined = true;
                    break;

                case F_T20:   // 钛/锆：密封室内焊接改为密封室外
                    note = "系统未记录“密封室内/外焊接”，请按技术文件人工确认";
                    undetermined = true;
                    break;

                case F_T21:   // 电子束焊：射束角度/设备类型/真空压力/灯丝
                    note = "系统未记录电子束焊设备与射束参数，请按技术文件人工确认";
                    undetermined = true;
                    break;

                case F_T22:   // 电子束焊：增加饰面焊道/设备类型/单面改双面
                    note = "系统未记录“饰面焊道、单面/双面焊”，请按技术文件人工确认";
                    undetermined = true;
                    break;

                default:
                    // 因素字典与判定代码不同步时必须显式暴露，绝不能静默按“未变更”处理
                    note = $"⚠ 未实现的表5因素「{factor}」：因素定义与判定代码不同步，请核对";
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

        private static bool SafeEq(string a, string b)
            => string.Equals((a ?? "").Trim(), (b ?? "").Trim(), StringComparison.OrdinalIgnoreCase);

        private static bool IsBlank(string s) => string.IsNullOrWhiteSpace(s);

        private static bool HasLockBottom(string grooveType)
            => !IsBlank(grooveType) && grooveType.Contains("锁底");

        /// <summary>按接头类型取焊接位置（对接取 ButtWeldPosition，角接取 FilletWeldPosition，堆焊取 ButtWeldPosition）</summary>
        private static string PickPosition(Pqr p, string jointType)
            => jointType == "角接" ? (p.FilletWeldPosition ?? p.ButtWeldPosition) : p.ButtWeldPosition;

        private static string PickPosition(Pwps p, string jointType)
            => jointType == "角接" ? (p.FilletWeldPosition ?? p.ButtWeldPosition) : p.ButtWeldPosition;

        private static bool IsUpward(string dir)
            => !IsBlank(dir) && (dir.Contains("向上") || dir.Contains("UP") || dir.Contains("上立"));

        /// <summary>气体组成拼装（种类 + 配比）</summary>
        /// <summary>目标母材是否属于表5 气体 4)/5) 规定的材料类别</summary>
        private static bool IsTargetCategory(Pqr pqr, Pwps target)
        {
            var cat = !IsBlank(target.BaseMetal1Category) ? target.BaseMetal1Category : pqr.BaseMetal1Category;
            if (IsBlank(cat)) return false;
            foreach (var k in new[] { "Fe-10I", "Ti-1", "Ti-2", "Zr-3", "Zr-5", "Ni-1", "Ni-2", "Ni-3", "Ni-4", "Ni-5" })
                if (cat.IndexOf(k, StringComparison.OrdinalIgnoreCase) >= 0) return true;
            return false;
        }

        private static void CompareProcessField(IEnumerable<string> pqrVals, IEnumerable<string> tgtVals, out string pqrVal, out string tgtVal, out bool changed)
        {
            var pqrSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var tgtSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (pqrVals != null) foreach (var v in pqrVals) if (!string.IsNullOrWhiteSpace(v)) pqrSet.Add(v.Trim());
            if (tgtVals != null) foreach (var v in tgtVals) if (!string.IsNullOrWhiteSpace(v)) tgtSet.Add(v.Trim());
            pqrVal = string.Join("/", pqrSet);
            tgtVal = string.Join("/", tgtSet);
            changed = tgtSet.Any(c => !pqrSet.Contains(c));
        }

        /// <summary>填充金属标识集合：优先用分类代号，缺失时用牌号（表头 + 子表）</summary>
        private static IEnumerable<string> FillerKeys(string cls, string grade, IEnumerable<string> pCls, IEnumerable<string> pGrades)
        {
            var list = new List<string>();
            void Add(string v) { if (!string.IsNullOrWhiteSpace(v) && !list.Contains(v.Trim())) list.Add(v.Trim()); }
            Add(cls);
            if (pCls != null) foreach (var v in pCls) Add(v);
            if (list.Count == 0)
            {
                Add(grade);
                if (pGrades != null) foreach (var v in pGrades) Add(v);
            }
            return list;
        }

        private static double? MaxDouble(IEnumerable<double?> vals)
        {
            double? m = null;
            if (vals == null) return null;
            foreach (var v in vals) if (v.HasValue) m = m.HasValue ? Math.Max(m.Value, v.Value) : v.Value;
            return m;
        }
    }
}
