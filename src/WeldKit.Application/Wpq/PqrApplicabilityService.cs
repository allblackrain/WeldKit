using System;
using System.Collections.Generic;
using System.Data;
using System.Linq;
using WeldKit.Application.Abstractions.Wpq;
using WeldKit.Domain.Wpq.Models;
using WeldKit.Domain.Wpq.Rules;

namespace WeldKit.Application.Wpq
{
    /// <summary>
    /// 焊接工艺评定适用范围查询服务（NB/T 47014-2023）——**唯一的评定查询判定实现**。
    ///
    /// <para>
    /// 原先这套判定写在「焊接评定管理 → 评定查询」界面的 code-behind 里（约 300 行主循环 +
    /// 20 多个判定辅助方法），只能在那个页面点击按钮时执行一次。焊接数据模块要"用同一个查询
    /// 找可用的评定"，就必须把判定抽到应用层：于是有了这个服务。
    /// </para>
    ///
    /// <para>两个调用方：</para>
    /// <list type="bullet">
    /// <item>「焊接评定管理 → 评定查询」：条件由 7 行输入框提供，结果原样铺成表格（支持下钻）。</item>
    /// <item>「焊接数据 → 推荐焊接评定」：条件由焊缝字段按约定换算（见
    /// <c>WeldingWorkflowService.BuildPqrCriteria</c>），结果里 <c>Source=pqr</c> 的行即候选评定。</item>
    /// </list>
    ///
    /// <para>
    /// 判定口径（逐条对应原版）：母材 6.1.2、填充金属 6.1.3/6.1.3.3/6.1.3.4、接头 6.3.2/6.3.3、
    /// 使用侧冲击放宽 6.1.5.2、耐蚀堆焊 7.3.2/表15、附录 C（堆焊隔离层）、附录 D（不锈钢-钢复合板）、
    /// 附录 E（换热管与管板）、附录 F（螺柱电弧焊），以及第二/第三种焊接方法与焊材的匹配。
    /// </para>
    /// </summary>
    public sealed class PqrApplicabilityService
    {
        private readonly IWpqMaterialRepository _matRepo;
        private readonly IWpqPqrRepository _pqrRepo;
        private readonly IWpqPwpsRepository _pwpsRepo;
        private readonly IWpqWeldingMethodRepository _wmRepo;
        private readonly IWpqRuleRepository _ruleRepo;
        private WpqRuleSet _ruleSet5;
        private WpqRuleSet _ruleSet15;

        /// <summary>表5 规则集（首次使用时从 rule_* 表加载并缓存；库不可达时退回空集，判定降级为待人工确认）。</summary>
        private WpqRuleSet RuleSet5()
        {
            if (_ruleSet5 == null) _ruleSet5 = LoadRuleSet("TB5");
            return _ruleSet5;
        }

        /// <summary>表15 规则集（耐蚀堆焊工艺评定因素，同表5 机制）。</summary>
        private WpqRuleSet RuleSet15()
        {
            if (_ruleSet15 == null) _ruleSet15 = LoadRuleSet("TB15");
            return _ruleSet15;
        }

        /// <summary>加载规则集；库不可达时退回空集（判定降级为待人工确认，绝不当作“无变更”）。</summary>
        private WpqRuleSet LoadRuleSet(string ruleCode)
        {
            try
            {
                return _ruleRepo.GetRuleSet(ruleCode);
            }
            catch
            {
                return new WpqRuleSet { RuleCode = ruleCode };
            }
        }

        /// <summary>
        /// 焊接方法别名表（缩写 ↔ 中文名 → 统一成中文名）。
        /// 库里 `welding_method_name` 存的是中文名（"钨极气体保护焊"），而焊接数据端
        /// `DetermineMethod` 返回缩写（"GTAW"）——没有这张表，推荐永远匹配不上（2026-10-29 实测发现）。
        /// </summary>
        private Dictionary<string, string> _methodAlias;
        private readonly QualificationCalculator _calc = new QualificationCalculator();

        /// <summary>
        /// 热处理状态的显示短名。直接取 Domain 参考目录
        /// （与库里 `pwht_states.short_name` 同一份定义），避免"表里一份、代码里一份"。
        /// </summary>
        private static readonly Dictionary<int, string> PwhtNames = BuildPwhtNames();

        private static Dictionary<int, string> BuildPwhtNames()
        {
            var map = new Dictionary<int, string>();
            foreach (var p in WeldKit.Domain.Wpq.Reference.WpqReferenceData.PwhtStates)
                map[p.Code] = p.ShortName;
            return map;
        }

        public PqrApplicabilityService(IWpqMaterialRepository matRepo,
                                       IWpqPqrRepository pqrRepo,
                                       IWpqPwpsRepository pwpsRepo,
                                       IWpqWeldingMethodRepository wmRepo,
                                       IWpqRuleRepository ruleRepo)
        {
            if (matRepo == null) throw new ArgumentNullException("matRepo");
            if (pqrRepo == null) throw new ArgumentNullException("pqrRepo");
            if (pwpsRepo == null) throw new ArgumentNullException("pwpsRepo");
            if (wmRepo == null) throw new ArgumentNullException("wmRepo");
            if (ruleRepo == null) throw new ArgumentNullException("ruleRepo");
            _matRepo = matRepo;
            _pqrRepo = pqrRepo;
            _pwpsRepo = pwpsRepo;
            _wmRepo = wmRepo;
            _ruleRepo = ruleRepo;
        }

        // ==================== 母材牌号解析（供界面做前置校验 / 本服务内部使用） ====================

        /// <summary>
        /// 按牌号在母材库中查找：优先精确匹配，其次**唯一**的前缀/包含匹配（多条命中视为查不到）。
        /// 与原「评定查询」界面的 FindBaseMetalRow 完全一致——焊接数据端也走这条，避免两处解析口径不同。
        /// </summary>
        public BaseMetal ResolveBaseMetalByGrade(string grade, DataTable baseMetals,
            out bool notFound, out string categoryGroupText)
        {
            notFound = false;
            categoryGroupText = "";
            string g = (grade ?? "").Trim();
            if (g.Length == 0) return null;

            DataTable table = baseMetals ?? _matRepo.GetAllBaseMetals();
            DataRow row = BaseMetalGradeMatcher.Find(table, g);
            if (row == null)
            {
                notFound = true;
                return null;
            }
            categoryGroupText = string.Format("{0}/{1}", row["category_code"], row["group_code"]);
            return _matRepo.GetBaseMetalById(Convert.ToInt32(row["id"]));
        }

        /// <summary>内部简化版：只要"查没查到 + 解析结果"。</summary>
        private BaseMetal ResolveBaseMetalByGrade(string grade, DataTable baseMetals, out bool notFound)
        {
            string ignored;
            return ResolveBaseMetalByGrade(grade, baseMetals, out notFound, out ignored);
        }

        // ==================== 主查询 ====================

        /// <summary>
        /// 按条件查询适用（覆盖）的合格评定记录。
        /// 结果包含 pqr / tts（附录E）/ stud（附录F）三类来源，由 <c>Source</c> 区分。
        /// </summary>
        public PqrApplicabilityResult Query(PqrApplicabilityCriteria criteria)
        {
            if (criteria == null) throw new ArgumentNullException("criteria");
            var result = new PqrApplicabilityResult();
            var baseMetals = _matRepo.GetAllBaseMetals();

            // ---- 条件标准化 ----
            double t = criteria.Thickness > 0 ? criteria.Thickness : 0;
            bool useT = t > 0;
            string wmName = string.IsNullOrWhiteSpace(criteria.WeldingMethod) ? null : criteria.WeldingMethod.Trim();
            FillerMetal fm = criteria.FillerMetal;
            // 焊件填充金属的牌号原文（filler_metal_categories 没有牌号列，只存在于用户输入里）
            // 「-- 不限 --」是界面填充金属下拉的**占位项**，不是真牌号 → 视为没填（否则会被当成
            // "填了个库里没有的牌号" → 结论降级成待人工确认）。
            string prodFillerGrade = (criteria.FillerMetalGrade ?? "").Trim();
            if (IsPlaceholderFillerGrade(prodFillerGrade)) prodFillerGrade = "";
            int? htCat = criteria.HeatTreatmentCategory;
            int evalType = criteria.EvalType;
            double bridge = criteria.BridgeWidth > 0 ? criteria.BridgeWidth : 0;
            double studDia = criteria.StudDiameter > 0 ? criteria.StudDiameter : 0;
            double surfThick = criteria.SurfacingThickness > 0 ? criteria.SurfacingThickness : 0;
            bool targetClad = criteria.IsCladPlate;
            double cladThick = criteria.CladThickness > 0 ? criteria.CladThickness : 0;
            double tubeWall = criteria.TubeWallThickness > 0 ? criteria.TubeWallThickness : 0;
            double tubeDia = criteria.TubeOuterDiameter > 0 ? criteria.TubeOuterDiameter : 0;
            double effTubeWall = tubeWall > 0 ? tubeWall : t;
            bool useTubeWall = effTubeWall > 0;

            // ---- 母材解析（查不到 → 记入 UnresolvedGrades，按"不限"处理）----
            bool nf1 = false, nf2 = false;
            BaseMetal prod1 = ResolveBaseMetalByGrade(criteria.BaseMetal1Grade, baseMetals, out nf1);
            BaseMetal prod2 = ResolveBaseMetalByGrade(criteria.BaseMetal2Grade, baseMetals, out nf2);
            if (nf1) result.UnresolvedGrades.Add((criteria.BaseMetal1Grade ?? "").Trim());
            if (nf2) result.UnresolvedGrades.Add((criteria.BaseMetal2Grade ?? "").Trim());

            BaseMetal cladProd = null;
            bool nfClad = false;
            if (targetClad)
            {
                cladProd = ResolveBaseMetalByGrade(criteria.CladGrade, baseMetals, out nfClad);
                if (nfClad) result.UnresolvedGrades.Add((criteria.CladGrade ?? "").Trim());
            }

            // ---- 判定前提有没有缺口（→ 结论只能是「待人工确认」）----
            // 母材/覆层牌号在母材库查不到、或焊材牌号根本解析不出来时，覆盖判定只能按「不限」放行，
            // 命中不等于「完全适用」——着色用蓝色（PENDING），并在覆盖依据里写明缺哪一项。
            var pendingItems = new List<string>();
            if (nf1) pendingItems.Add("母材1牌号「" + (criteria.BaseMetal1Grade ?? "").Trim() + "」");
            if (nf2) pendingItems.Add("母材2牌号「" + (criteria.BaseMetal2Grade ?? "").Trim() + "」");
            if (nfClad) pendingItems.Add("覆层牌号「" + (criteria.CladGrade ?? "").Trim() + "」");
            bool pendingMetal = pendingItems.Count > 0;
            bool pendingFiller = fm == null && !string.IsNullOrWhiteSpace(prodFillerGrade);
            bool pending = pendingMetal || pendingFiller;
            string pendingNote = "";
            if (pendingMetal)
                pendingNote += "；" + string.Join("、", pendingItems) + "未在母材库建档，母材覆盖按「不限」处理";
            if (pendingFiller)
                pendingNote += string.Format("；焊材牌号「{0}」未建档，填充金属覆盖按「不限」处理", prodFillerGrade);
            bool fe13Product = IsFe13(prod1 == null ? null : prod1.CategoryCode)
                            || IsFe13(prod2 == null ? null : prod2.CategoryCode);

            bool scanPqr = (evalType == 0 || evalType == 1 || evalType == 3 || evalType == 4 || evalType == 7);
            string wantJoint = evalType == 1 ? "对接" : evalType == 3 ? "角接" : evalType == 4 ? "堆焊" : (evalType == 7 ? "对接" : null);
            bool wantButteringOnly = evalType == 7;
            int scanned = 0;

            // ---------- 第6/7章：对接 / 角接 / 耐蚀堆焊（pqr 表，按 joint_type 区分） ----------
            DataTable pqrRows = _pqrRepo.GetQualifiedPqrs();
            foreach (DataRow r in pqrRows.Rows)
            {
                if (!scanPqr) break;

                // 附录E（换热管-管板）不归第6/7章：它虽是表G.2 的一种，但接头形式记的「角接」
                // 只是载体，判定走 E.5.1.1，由下面单独的附录E 分支处理。
                // 不排除会同时出现「第6章 角接」的重复行，还会被当成角接评定去覆盖 C/D/E 焊缝。
                // 2026-11-27 用真实库复现：PQR10-2/19 在第6章与附录E 各出一行，且能匹配角接焊缝。
                if (GetInt(r, "is_tube_sheet") == 1) continue;

                scanned++;

                // 6.1.5.2 的"要求侧"（2026-11-16 补）：焊件**规定进行冲击试验**时，评定本身也必须
                // 规定进行冲击试验 —— 否则这项要求没有任何试验数据支撑，母材/接头/厚度全对上也覆盖不了。
                // 只对**对接**记录生效：6.1.5.2 管的是表6/表7（对接试件）；角接按 6.1.5.5 厚度本就不限、
                // 试件评价项目里没有冲击，堆焊走第7章表15，两者不套本款。
                if (criteria.ImpactRequired == true
                    && GetStr(r, "joint_type") == "对接"
                    && GetInt(r, "has_impact_test") != 1) continue;

                var metals = new[]
                {
                    (cat: GetStr(r, "base_metal1_category"), grp: GetStr(r, "base_metal1_group")),
                    (cat: GetStr(r, "base_metal2_category"), grp: GetStr(r, "base_metal2_group"))
                };
                // 6.1.2.1 b)：跨类别号覆盖要看试件的工艺方法是否在白名单内
                if (!MetalsCovered(prod1, prod2, metals, PickCouponMethod(r), CouponUsesFillerWire(r))) continue;

                // 附录D 不锈钢-钢复合板：
                // · 焊件为复合板 → 只接受"以复合板制备试件"(D.2.1)的评定，覆层的类别号与厚度须分别被覆盖(D.2.2)
                // · 焊件非复合板 → 复合板评定不适用于一般钢制焊件，避免误命中
                bool couponClad = GetInt(r, "is_clad_plate") == 1;
                string cladNote = "";
                if (targetClad)
                {
                    if (!couponClad) continue;
                    if (cladProd != null)
                    {
                        // 2026-11-13：覆层 = 母材2，类别/牌号都读 base_metal2_*
                        string couponCladCat = GetStr(r, "base_metal2_category");
                        if (string.IsNullOrEmpty(couponCladCat)) continue;
                        // 覆层比的是「试件覆层 vs 焊件覆层」同一部位，不涉及 6.1.2.1 b) 的
                        // 「高类别号母材覆盖低类别号母材相焊」场景 → 不传方法（跨类别号不放行），与改动前一致。
                        if (!_calc.IsBaseMetalCovered(couponCladCat, "", cladProd.CategoryCode, cladProd.GroupCode)) continue;
                        cladNote += string.Format("；覆层{0}({1})", cladProd.Grade, cladProd.CategoryCode);
                    }
                    double cMin = GetDbl(r, "qualified_clad_thickness_min");
                    double cMax = GetDbl(r, "qualified_clad_thickness_max");
                    if (cladThick > 0 && !ThickCovered(cladThick, cMin, cMax)) continue;
                    if (cladThick > 0 && cMin > 0)
                        cladNote += cMax > 0
                            ? string.Format("；覆层{0:F1}mm∈{1:F1}~{2:F1}mm(D.2.2)", cladThick, cMin, cMax)
                            : string.Format("；覆层{0:F1}mm≥{1:F1}mm(D.2.2)", cladThick, cMin);

                    // D.2.3 a)：覆层焊缝金属评定最小厚度 b —— 焊件覆层厚度（= 覆层焊缝金属厚度）不得低于该值
                    // 2026-11-17：不再有单独的"覆层焊缝金属厚度"输入，判定统一用覆层厚度 cladThick。
                    double bMin = GetDbl(r, "qualified_surfacing_thickness_min");
                    if (cladThick > 0 && bMin > 0 && cladThick < bMin) continue;
                    if (cladThick > 0 && bMin > 0)
                        cladNote += string.Format("；覆层焊缝金属{0:F1}mm≥b={1:F1}mm(D.2.3)", cladThick, bMin);

                    // 覆层焊缝金属厚度适用范围（表6/表7 由试件覆层厚度 T1 算出）。
                    // 与上面那个 b 不是一回事：b 是 D.2.3 a) 化学成分取样的最小深度，
                    // 这里是「覆层那条焊缝能覆盖多厚的焊缝金属」—— 两者都要满足。
                    double cwMin = GetDbl(r, "qualified_clad_weld_metal_thickness_min");
                    double cwMax = GetDbl(r, "qualified_clad_weld_metal_thickness_max");
                    if (cladThick > 0 && cwMin > 0 && !ThickCovered(cladThick, cwMin, cwMax)) continue;
                    if (cladThick > 0 && cwMin > 0)
                        cladNote += string.Format("；覆层焊缝金属范围{0:F1}mm∈{1}",
                            cladThick, RangeStr(cwMin, cwMax));
                }
                else if (couponClad) continue;

                // 6.1.3 填充金属覆盖：类别/牌号覆盖 + 6.1.3.3 补加因素 + 6.1.3.4 焊剂制造方法变更
                string fillNote;
                var fillCov = EvaluateFillerRecord(fm, fe13Product, r, criteria, out fillNote);
                if (fillCov == FillerCoverage.NotCovered) continue;
                string method = GetStr(r, "welding_method_name");
                if (!MatchMethod(wmName, method, GetStr(r, "process_methods"))) continue;
                if (htCat != null && GetInt(r, "pwht_category") != htCat.Value) continue;
                string pqrJoint = GetStr(r, "joint_type");
                string pqrVariant = GetStr(r, "joint_variant");
                bool isSurfacing = pqrJoint == "堆焊";
                bool isButtering = pqrVariant == "带堆焊隔离层";
                // 仅筛选带堆焊隔离层(对接) 时，跳过普通对接记录
                if (wantButteringOnly && !isButtering) continue;
                // 6.3.2/6.3.3 接头形式覆盖范围
                if (wantJoint != null && !JointCovered(wantJoint, pqrJoint)) continue;
                // 用对接试件（含带堆焊隔离层）覆盖角焊缝时（6.3.2），在覆盖依据中提示
                string jointNote = (wantJoint == "角接" && pqrJoint == "对接") ? "（对接试件按6.3.2覆盖角焊缝）" : "";
                double qMin = GetDbl(r, "qualified_base_metal_thickness_min");
                // 第7章 耐蚀堆焊：基层厚度按表16，仅设下限、无上限
                double qMax = isSurfacing ? 0 : GetDbl(r, "qualified_base_metal_thickness_max");
                // 6.1.5.2 使用侧放宽：用于"不要求冲击试验"的焊件时，下限按表6/表7（不收紧）
                if (useT) qMin = EffectiveQMin(r, qMin, criteria);
                if (useT && !ThickCovered(t, qMin, qMax)) continue;

                // 第7章 7.3.2 / 表15「堆焊层厚度」因素
                double qSurfMin = 0;
                string surfNote = "";
                if (isSurfacing)
                {
                    // 2026-11-13：只认「堆焊层评定最小厚度」结论值。旧的兜底读
                    // pqr.weld_metal_thickness（当时堆焊语义是试件堆焊层厚度），但该列已不再
                    // 随堆焊自动带出（表单返回 0），留着只会拿无关的数当评定最小厚度。
                    qSurfMin = GetDbl(r, "qualified_surfacing_thickness_min");
                    if (surfThick > 0 && qSurfMin > 0
                        && _calc.SurfacingThicknessRequiresRequalification(method, qSurfMin, surfThick)) continue;
                    if (surfThick > 0 && qSurfMin > 0)
                        surfNote = string.Format("；堆焊层{0:F1}mm≥评定最小{1:F1}mm(7.3.2)", surfThick, qSurfMin);
                }

                // 汇总该评定的焊接方法/填充金属集合（工艺参数子表优先，表头兜底）
                var mSet = SplitSet(GetStr(r, "process_methods"));
                if (!string.IsNullOrEmpty(method) && !mSet.Contains(method)) mSet.Insert(0, method);
                var fSet = SplitSet(GetStr(r, "process_filler_grades"));
                if (fSet.Count == 0) fSet.AddRange(SplitSet(GetStr(r, "process_filler_classes")));
                if (fSet.Count == 0)
                {
                    string headFiller = PickFiller(r, "filler_metal_classification", "filler_metal_grade");
                    if (!string.IsNullOrEmpty(headFiller)) fSet.Add(headFiller);
                }

                // 2026-11-09：焊缝金属范围列已删，「其他评定范围」不再拼焊缝范围
                string otherRange = isButtering
                    ? string.Format("隔离层≥{0:F1}", GetDbl(r, "qualified_buttering_thickness_min"))
                    : (isSurfacing && qSurfMin > 0 ? string.Format("堆焊层 ≥{0:F1}（7.3.2，无上限）", qSurfMin) : "");
                // 附录D：在"其他评定范围"列给出覆层厚度适用范围（D.2.2）
                if (couponClad)
                {
                    double ccMin = GetDbl(r, "qualified_clad_thickness_min");
                    double ccMax = GetDbl(r, "qualified_clad_thickness_max");
                    string cladName = GetStr(r, "base_metal2_grade");   // 覆层 = 母材2（2026-11-13）
                    if (ccMin > 0 || ccMax > 0 || !string.IsNullOrEmpty(cladName))
                        otherRange += string.Format("; 覆层{0}{1}", string.IsNullOrEmpty(cladName) ? "" : cladName + " ", RangeStr(ccMin, ccMax));
                }

                // 焊接位置**不作为查询条件**（2026-11-12 定）。
                // 理由：表5 的 P-01「改变焊接位置」对 SMAW/SAW/GMAW/GTAW/PAW 全是**次要因素**，
                // 只有螺柱焊等少数方法才是重要因素，而本厂不做螺柱焊 —— 用位置硬筛只会把
                // 本该可用的评定误排除（记忆里 2026-11-02 的同一个判断）。
                // 位置仍留在 PQR/pWPS 记录里供人工核对。
                string typeLabel = PqrTypeLabel(pqrJoint, pqrVariant) + (couponClad ? "·复合板(D.2)" : "");
                string coverText = CoverText(useT, t, qMin, qMax, isSurfacing ? "基层厚度" : "焊件厚度")
                                   + surfNote + cladNote + jointNote + fillNote + pendingNote;

                result.Rows.Add(new PqrApplicabilityRow
                {
                    TypeLabel = typeLabel,
                    RecordNo = GetStr(r, "pqr_no"),
                    Methods = mSet.Count > 0 ? string.Join("、", mSet) : "—",
                    MethodCount = mSet.Count > 0 ? mSet.Count.ToString() : "—",
                    FillerCount = fSet.Count > 0 ? fSet.Count.ToString() : "—",
                    MetalInfo = MetalInfo(r),
                    Filler = PickFiller(r, "filler_metal_classification", "filler_metal_grade"),
                    PwhtName = PwhtNameOf(r),
                    BaseRange = RangeStr(qMin, qMax),
                    OtherRange = otherRange,
                    CoverText = coverText,
                    Verdict = VerdictKey(fillCov, pending),
                    Source = "pqr",
                    RecordId = GetInt(r, "id"),
                    PwpsNo = GetStr(r, "pwps_no"),
                    BaseMetal1Grade = GetStr(r, "base_metal1_grade"),
                    BaseMetal2Grade = GetStr(r, "base_metal2_grade")
                });
            }

            // ---------- 附录E 换热管与管板 ----------
            // 2026-11-12：原先要选「目标 pWPS」才能做 E.5.1.1 的 16 条因素比对，
            // 但查询入口已改为纯按焊件条件（用户决定），此处不再加载目标工艺、也不再做逐条比对。
            // 附录E 现在只按母材/填充金属/方法/热处理/管壁厚/管径/孔桥这些覆盖条件筛选。

            // 附录E 现在也是 pqr 行（is_tube_sheet=1），直接从同一条记录投影出"管板/换热管"语义，
            // 不再有第二张表、也不再逐条 GetById 二次取数。
            foreach (var cand in _pqrRepo.GetQualifiedTubeSheetPqrs())
            {
                // 附录D：焊件为复合板时只查第6/7章评定（覆层/基层判定），附录E 不适用
                if (targetClad) break;
                if (evalType != 0 && evalType != 5) break;
                scanned++;

                var tts = TubeToTubeSheetPqrProjection.From(cand);
                var metals = new[]
                {
                    (cat: tts.TubeBaseMetalCategory ?? "", grp: ""),
                    (cat: tts.TubeSheetBaseMetalCategory ?? "", grp: "")
                };
                // 附录E 同样按 6.1.2.1 b) 判：跨类别号覆盖要看试件（换热管/管板评定）的工艺方法
                bool ttsUsesFiller = tts.FillerMetalId > 0
                    || !string.IsNullOrWhiteSpace(tts.FillerMetalGrade)
                    || !string.IsNullOrWhiteSpace(tts.FillerMetalClassification);
                if (!MetalsCovered(prod1, prod2, metals, tts.WeldingMethodName, ttsUsesFiller)) continue;
                bool fe13Tts = IsFe13(tts.TubeBaseMetalCategory) || IsFe13(tts.TubeSheetBaseMetalCategory);
                if (!FillerCoveredRecord(fm, prodFillerGrade, fe13Tts, tts)) continue;
                string method = tts.WeldingMethodName;
                if (!MatchMethod(wmName, method)) continue;
                if (htCat != null && (int)tts.PwhtCategory != htCat.Value) continue;

                // 换热管壁厚按 E.5.1.2 覆盖
                double qMin = tts.QualifiedTubeWallThicknessMin ?? 0;
                double qMax = tts.QualifiedTubeWallThicknessMax ?? 0;
                if (useTubeWall && !ThickCovered(effTubeWall, qMin, qMax)) continue;

                // 换热管直径：按试件管外径筛选（0 或记录无值时不限制）
                double couponTubeDia = tts.TubeOuterDiameter;
                if (tubeDia > 0 && couponTubeDia > 0 && Math.Abs(tubeDia - couponTubeDia) > 0.01) continue;

                // 孔桥宽度（E.5.1.3）：2026-11-12 按用户口径改为**上限** —— 适用范围 = 1.1 × 试件孔桥 B，
                // 产品孔桥超过它就不覆盖。旧实现按「Bn ≥ B/1.1 的下限」比较，方向相反，已随列一起撤掉。
                // 仍只在**窄孔桥**时生效：Bn<10，或 Bn≥10 却小于 3b —— 这是条文自己给的适用条件，
                // 宽孔桥（≥10 且 ≥3b）的焊件本就不受此条约束，拿上限去拦会把可用评定误杀。
                // 产品管壁厚未知就按"受限"处理（保守），宁可多拦也不少拦。
                // 注：焊接数据侧没有孔桥栏，PqrCriteria.BridgeWidth 目前恒为 0，这段暂不生效。
                double brMax = tts.QualifiedBridgeWidthMax ?? 0;
                bool bridgeRestricted = bridge > 0
                    && (bridge < 10 || !useTubeWall || bridge < 3 * effTubeWall);
                if (bridgeRestricted && brMax > 0 && bridge > brMax) continue;

                var other = new List<string>();
                if (couponTubeDia > 0) other.Add(string.Format("管Ø{0:F1}", couponTubeDia));
                if (brMax > 0) other.Add(string.Format("孔桥≤{0:F1}", brMax));

                string cover = CoverText(useTubeWall, effTubeWall, qMin, qMax, "换热管壁厚");
                if (tubeDia > 0 && couponTubeDia > 0) cover += string.Format("；试件管外径Ø{0:F1}", couponTubeDia);
                cover += pendingNote;

                result.Rows.Add(new PqrApplicabilityRow
                {
                    TypeLabel = "附录E 换热管与管板",
                    RecordNo = tts.PqrNo,
                    Methods = method,
                    MethodCount = "1",
                    FillerCount = "1",
                    MetalInfo = MetalInfoTts(tts),
                    Filler = PickFiller(tts),
                    PwhtName = PwhtNameOf(tts.PwhtCategory),
                    BaseRange = string.Format("壁厚 {0}", RangeStr(qMin, qMax)),
                    OtherRange = other.Count > 0 ? string.Join(" ", other) : "—",
                    CoverText = cover,
                    Verdict = VerdictKey(FillerCoverage.Covered, pending),
                    Source = "tts",
                    RecordId = cand.Id,
                    // 管板评定也必须带 pWPS 编号，否则界面选中后级联带不出工艺参数（2026-10-29 实测）
                    PwpsNo = tts.PwpsNo,
                    // 母材1 = 换热管、母材2 = 管板（2026-11-05 与表单/报告同口径）
                    BaseMetal1Grade = tts.TubeBaseMetalGrade,
                    BaseMetal2Grade = tts.TubeSheetBaseMetalGrade
                });
            }

            // ---------- 附录F 螺柱电弧焊 ----------
            // 说明：螺柱焊评定一般不含焊接方法与焊材因素，指定这两项条件时跳过该类型
            // 2026-11-27：附录F 已并入 pqr（is_stud_weld=1），数据源换成主表 + pqr_stud_weld。
            // 返回的列名刻意保持原 stud_weld_pqr 的别名，下面这段判定一行未改。
            foreach (DataRow r in _pqrRepo.GetQualifiedStudWeld().Rows)
            {
                // 附录D：焊件为复合板时只查第6/7章评定（覆层/基层判定），附录F 不适用
                if (targetClad) break;
                if (evalType != 0 && evalType != 6) break;
                scanned++;
                if (wmName != null || fm != null) continue;
                var metals = new[]
                {
                    (cat: GetStr(r, "base_plate_metal_category"), grp: GetStr(r, "base_plate_metal_group")),
                    (cat: GetStr(r, "stud_base_metal_category"), grp: "")
                };
                // 螺柱焊不适用 6.1.2.1/6.1.2.2（条文明示「螺柱焊、摩擦焊除外」）→ 不传方法，
                // 6.1.2.1 b) 的跨类别号放宽对它不生效。
                if (!MetalsCovered(prod1, prod2, metals, null, false)) continue;
                if (htCat != null && GetInt(r, "pwht_category") != htCat.Value) continue;
                double couponPlate = GetDbl(r, "base_plate_thickness");
                double couponDia = GetDbl(r, "stud_diameter");
                if (useT && couponPlate > 0 && t > couponPlate) continue;
                if (studDia > 0 && couponDia > 0 && studDia > couponDia) continue;

                result.Rows.Add(new PqrApplicabilityRow
                {
                    TypeLabel = "附录F 螺柱焊",
                    RecordNo = GetStr(r, "pqr_no"),
                    Methods = "—",
                    MethodCount = "—",
                    FillerCount = "—",
                    MetalInfo = MetalInfo(r),
                    Filler = "—",
                    PwhtName = PwhtNameOf(r),
                    BaseRange = couponPlate > 0 ? string.Format("底板厚 {0:F1}", couponPlate) : "—",
                    OtherRange = couponDia > 0 ? string.Format("螺柱Ø{0:F1}", couponDia) : "—",
                    CoverText = "底板类别/组别覆盖；螺柱材料类别覆盖(F.2.2)" + pendingNote,
                    Verdict = VerdictKey(FillerCoverage.Covered, pending),
                    Source = "stud",
                    RecordId = GetInt(r, "id")
                });
            }

            result.ScannedCount = scanned;
            result.ConditionSummary = BuildConditionSummary(criteria, prod1, prod2, cladProd);
            // 「覆盖成立」= 完全适用（OK）或覆盖成立但需补加冲击（IMPACT）；
            // 待人工确认（PENDING）不算 —— 那条结论还得人工看过才能算数。
            result.HasCoveredRow = result.Rows.Any(x => x.Verdict == "OK" || x.Verdict == "IMPACT");
            return result;
        }

        /// <summary>把条件摘要成一行文字（结果说明 / 状态栏用）。</summary>
        private static string BuildConditionSummary(PqrApplicabilityCriteria c, BaseMetal prod1, BaseMetal prod2, BaseMetal cladProd)
        {
            var cond = new List<string>();
            if (c.EvalType != 0) cond.Add(string.Format("评定类型={0}", EvalTypeName(c.EvalType)));
            if (prod1 != null) cond.Add(string.Format("母材1={0}({1}/{2})", prod1.Grade, prod1.CategoryCode, prod1.GroupCode));
            if (prod2 != null) cond.Add(string.Format("母材2={0}({1}/{2})", prod2.Grade, prod2.CategoryCode, prod2.GroupCode));
            if (c.Thickness > 0) cond.Add(string.Format("焊件厚度={0:F1}mm", c.Thickness));
            if (c.SurfacingThickness > 0) cond.Add(string.Format("焊件堆焊层厚度={0:F1}mm", c.SurfacingThickness));
            if (c.IsCladPlate)
                cond.Add("不锈钢-钢复合板(D.2)" +
                         (cladProd != null ? string.Format("：覆层={0}({1})", cladProd.Grade, cladProd.CategoryCode) : "") +
                         (c.CladThickness > 0 ? string.Format(" 覆层厚度={0:F1}mm", c.CladThickness) : ""));
            if (c.TubeWallThickness > 0) cond.Add(string.Format("换热管壁厚={0:F1}mm", c.TubeWallThickness));
            if (c.TubeOuterDiameter > 0) cond.Add(string.Format("换热管直径={0:F1}mm", c.TubeOuterDiameter));
            if (c.BridgeWidth > 0) cond.Add(string.Format("孔桥宽度={0:F1}mm", c.BridgeWidth));
            if (c.StudDiameter > 0) cond.Add(string.Format("螺柱直径={0:F1}mm", c.StudDiameter));
            if (!string.IsNullOrWhiteSpace(c.WeldingMethod)) cond.Add(string.Format("焊接方法={0}", c.WeldingMethod));
            if (c.FillerMetal != null)
                cond.Add(string.Format("焊材={0}", string.IsNullOrWhiteSpace(c.FillerMetalGrade)
                    ? c.FillerMetal.ClassificationCode : c.FillerMetalGrade));
            if (c.HeatTreatmentCategory != null)
                cond.Add(string.Format("热处理={0}", PwhtNames.ContainsKey(c.HeatTreatmentCategory.Value)
                    ? PwhtNames[c.HeatTreatmentCategory.Value] : c.HeatTreatmentCategory.Value.ToString()));
            if (c.ImpactRequired == true) cond.Add("焊件要求进行冲击试验");
            else if (c.ImpactRequired == false) cond.Add("焊件不要求冲击试验（母材厚度下限按表6/表7 放宽）");
            return cond.Count == 0 ? "（未设置筛选条件）" : "条件：" + string.Join("，", cond);
        }

        /// <summary>评定类型名称（0=不限 1=对接 3=角接 4=耐蚀堆焊 5=换热管与管板焊接 6=螺柱电弧焊 7=带堆焊隔离层(对接)）。</summary>
        public static string EvalTypeName(int evalType)
        {
            switch (evalType)
            {
                case 0: return "（不限）";
                case 1: return "对接";
                case 3: return "角接";
                case 4: return "耐蚀堆焊";
                case 5: return "换热管与管板焊接";
                case 6: return "螺柱电弧焊";
                case 7: return "带堆焊隔离层(对接)";
                default: return evalType.ToString();
            }
        }

        #region 覆盖判定（母材/厚度/填充金属/方法/接头）

        /// <summary>
        /// 6.1.5.2 的"使用侧"下限修正：评定本身"规定进行冲击试验"时，库中存的是收紧后的母材厚度下限；
        /// 若目标焊件"不要求冲击试验"，则按表6/表7 重新计算**未收紧**的下限用于覆盖判定。
        /// </summary>
        /// <summary>
        /// 6.1.5.2 末句：有冲击试验的评定用于**无冲击要求**的焊件时，母材厚度下限仍按表6/表7（不收紧）。
        /// 库里存的是收紧后的下限，所以查询时按"无冲击"重算一遍取回宽值。
        ///
        /// <para><b>分工</b>：本条的另外三种豁免（经高于上转变温度的焊后热处理、双相钢、
        /// 奥氏体接头经固溶处理）在<b>计算</b>母材/焊缝金属厚度范围时就已经体现在入库值里，
        /// 查询侧<b>不再重判</b>——这里只补"焊件无冲击要求"这一种。
        /// 反过来"焊件要求冲击、评定没做冲击 → 整条不覆盖"也不在这里判（这里只放不卡），
        /// 由 <see cref="Query"/> 循环开头的早淘汰负责。</para>
        ///
        /// <para>只对**对接**记录生效：6.1.5.2 管的是表6/表7，而角接按 6.1.5.5 恒为不限、
        /// 堆焊走第7章表16 的基层下限。若无条件按表6 重算，角接会被凭空收出 5mm 下限（漏命中），
        /// 堆焊则会把 20mm 的基层下限放宽成 5mm（误命中）。</para>
        ///
        /// <para>手改过的范围（<c>qualified_range_manual=1</c>）一律不动：与"手填优先"同一条约定，
        /// 否则人把下限改宽/清空后，查询时又被重算盖回去，等于白填。</para>
        /// </summary>
        private double EffectiveQMin(DataRow r, double storedQMin, PqrApplicabilityCriteria c)
        {
            if (c.ImpactRequired != false) return storedQMin;             // 未指定/要求冲击 → 保持收紧值
            if (GetInt(r, "has_impact_test") != 1) return storedQMin;     // 评定本身不含冲击
            if (GetInt(r, "qualified_range_manual") == 1) return storedQMin; // 手填优先，不参与放宽
            if (GetStr(r, "joint_type") != "对接") return storedQMin;     // 角接/堆焊不套表6
            string method = GetStr(r, "welding_method_name");
            if (!QualificationCalculator.IsImpactThicknessTestMethod(method)) return storedQMin; // 该方法不受 6.1.5.2 约束

            // hasImpactTest:false 已把 6.1.5.2 整块跳过，PWHT/双相钢两个豁免参数在此不生效，
            // 故按默认值不传（三种豁免已固化在入库值里，不在查询侧重判）。
            var raw = _calc.CalculateButtWeldThicknessRange(
                GetDbl(r, "base_metal1_thickness"),
                hasImpactTest: false,
                weldMetalThickness: GetDbl(r, "weld_metal_thickness"),
                isVerticalBend: GetStr(r, "bend_test_type") == "纵向弯曲",
                weldingMethodName: method);
            return raw.BaseMetalMin;
        }

        /// <summary>两焊件母材是否均被该评定记录的母材(类别号/组别号)覆盖 (6.1.2 覆盖原则)</summary>
        /// <summary>
        /// 母材覆盖判定（6.1.2）。<paramref name="couponMethod"/> 是**试件的焊接工艺方法**，
        /// 供 6.1.2.1 b) 的方法白名单使用（见 <see cref="PickCouponMethod"/>）；传 null 表示
        /// 「这条评定不适用 6.1.2.1 b) 的跨类别号放宽」（螺柱焊等）。
        /// </summary>
        private bool MetalsCovered(BaseMetal prod1, BaseMetal prod2, (string cat, string grp)[] couponMetals,
            string couponMethod, bool pawWithFillerWire)
        {
            return CoveredByAny(prod1, couponMetals, couponMethod, pawWithFillerWire)
                && CoveredByAny(prod2, couponMetals, couponMethod, pawWithFillerWire);
        }

        private bool CoveredByAny(BaseMetal prod, (string cat, string grp)[] couponMetals,
            string couponMethod, bool pawWithFillerWire)
        {
            if (prod == null) return true;
            foreach (var cm in couponMetals)
            {
                if (string.IsNullOrEmpty(cm.cat)) continue;
                // 6.1.2.1 b) 的方法白名单只看**试件的工艺方法**（2026-11-15 查条文确认，见 docs §5.3）。
                // 此前这里只传 4 个参数，weldingMethod 取默认 null → 白名单判不过 → 跨类别号覆盖一律不生效。
                if (_calc.IsBaseMetalCovered(cm.cat, cm.grp ?? "", prod.CategoryCode, prod.GroupCode,
                        couponMethod, requiresImpactTest: false, pwpsMatchesQualified: false,
                        pawWithFillerWire: pawWithFillerWire)) return true;
            }
            return false;
        }

        /// <summary>
        /// 挑出该评定里**命中 6.1.2.1 b) 白名单**的工艺方法，作为「试件工艺方法」传给母材覆盖判定。
        ///
        /// <para>条文（NB/T 47014-2023 6.1.2.1 b)）：「Fe-1~Fe-5A 某类别号母材相焊，**评定合格的**
        /// 焊条电弧焊、埋弧焊、熔化极气体保护焊、钨极气体保护焊及填丝等离子弧焊焊接工艺，
        /// 适用于该类别号母材与低类别号母材相焊」—— 限定的是**试件那道评定用的方法**，不是焊件的方法。
        /// </para>
        ///
        /// <para>取法：表头方法优先；表头不在白名单时再看子表任一方法（与 <see cref="MatchMethod"/>
        /// 的「表头 OR 子表」口径一致，避免出现"方法匹配了但母材不覆盖"的怪象）。
        /// 都不在白名单时返回表头原值 —— 覆盖判定内部会因不在白名单而不放行跨类别号，语义正确。</para>
        /// </summary>
        private string PickCouponMethod(DataRow r)
        {
            string head = GetStr(r, "welding_method_name");
            if (_calc.IsFe15ACategoryMethod(head)) return head;
            foreach (var m in SplitSet(GetStr(r, "process_methods")))
                if (_calc.IsFe15ACategoryMethod(m)) return m;
            return head;
        }

        /// <summary>
        /// PAW 是否填丝 —— 6.1.2.1 b) 的「填丝等离子弧焊」限定。
        /// 判据沿用 <see cref="WeldKit.Domain.Wpq.Models.Pqr.UsesFillerMetal"/> 的口径：
        /// 牌号或类别号任一有值即算「用了填充金属」。
        /// </summary>
        private static bool CouponUsesFillerWire(DataRow r)
        {
            return !string.IsNullOrWhiteSpace(GetStr(r, "process_filler_grades"))
                || !string.IsNullOrWhiteSpace(GetStr(r, "process_filler_classes"))
                || !string.IsNullOrWhiteSpace(GetStr(r, "filler_metal_grade"))
                || !string.IsNullOrWhiteSpace(GetStr(r, "filler_metal_classification"));
        }

        /// <summary>焊件厚度是否落在评定合格的母材厚度范围内 (下限/上限，0 视为不限定)</summary>
        private static bool ThickCovered(double t, double qMin, double qMax)
        {
            if (qMax > 0 && t > qMax) return false;
            if (qMin > 0 && t < qMin) return false;
            return true;
        }

        private static string CoverText(bool useT, double t, double qMin, double qMax, string thickLabel = "焊件厚度")
        {
            string s = "母材按类别号/组别号覆盖";
            if (useT)
                s += qMax > 0
                    ? string.Format("；{0}{1:F1}mm∈{2:F1}~{3:F1}mm", thickLabel, t, qMin, qMax)
                    : string.Format("；{0}{1:F1}mm≥{2:F1}mm", thickLabel, t, qMin);
            return s;
        }

        private static bool IsFe13(string cat)
        {
            return cat == "Fe-1" || cat == "Fe-3";
        }

        /// <summary>
        /// 界面下拉里的**占位项**（如填充金属的「-- 不限 --」）不是真牌号。
        /// 只认「-- xxx --」这种被两条横线包起来的写法，避免把真实牌号误判成占位符。
        /// </summary>
        private static bool IsPlaceholderFillerGrade(string text)
        {
            if (string.IsNullOrWhiteSpace(text)) return false;
            string t = text.Trim();
            return t.Length > 4 && t.StartsWith("--") && t.EndsWith("--");
        }

        /// <summary>按记录（表头 + 工艺参数子表）构造填充金属候选集并判定覆盖（附录E 用）</summary>
        private bool FillerCoveredRecord(FillerMetal fm, string productGrade, bool fe13BaseMetal, DataRow r)
        {
            var classes = new List<string> { GetStr(r, "filler_metal_classification") };
            classes.AddRange(SplitSet(GetStr(r, "process_filler_classes")));
            var grades = new List<string> { GetStr(r, "filler_metal_grade") };
            grades.AddRange(SplitSet(GetStr(r, "process_filler_grades")));
            return FillerCovered(fm, productGrade, fe13BaseMetal, classes, grades);
        }

        /// <summary>按附录E 投影对象构造填充金属候选集（表头 + 工艺参数子表的多焊材）</summary>
        private bool FillerCoveredRecord(FillerMetal fm, string productGrade, bool fe13BaseMetal, TubeToTubeSheetPqr tts)
        {
            var classes = new List<string> { tts.FillerMetalClassification ?? "" };
            var grades = new List<string> { tts.FillerMetalGrade ?? "" };
            if (tts.PwpsId.HasValue) { /* 附录E 的焊道参数在主表 Processes，已由投影取首行，这里不重复 */ }
            return FillerCovered(fm, productGrade, fe13BaseMetal, classes, grades);
        }

        /// <summary>附录E 的母材信息文案（换热管 + 管板，与第6章 的"母材1 + 母材2"同构）</summary>
        private static string MetalInfoTts(TubeToTubeSheetPqr p)
        {
            return string.Format("换热管:{0}({1}) 管板:{2}({3})",
                p.TubeBaseMetalGrade, p.TubeBaseMetalCategory,
                p.TubeSheetBaseMetalGrade, p.TubeSheetBaseMetalCategory);
        }

        private static string PickFiller(TubeToTubeSheetPqr p)
        {
            return !string.IsNullOrEmpty(p.FillerMetalClassification) ? p.FillerMetalClassification : (p.FillerMetalGrade ?? "");
        }

        private static string PwhtNameOf(PwhtCategory cat)
        {
            int c = (int)cat;
            return PwhtNames.ContainsKey(c) ? PwhtNames[c] : "未知";
        }

        /// <summary>
        /// 填充金属覆盖判定 (6.1.3.1)
        /// 基本规则：任一分类代号或牌号相同即覆盖（支持表头 + 子表的多焊材）；
        /// 例外（焊接 Fe-1/Fe-3 母材）：允许以高强度级别填充金属代替低强度级别。
        /// </summary>
        private bool FillerCovered(FillerMetal fm, string productGrade, bool fe13BaseMetal,
            List<string> classes, List<string> grades)
        {
            if (fm == null) return true;
            foreach (var c in classes) if (!string.IsNullOrEmpty(c) && c == fm.ClassificationCode) return true;
            // 牌号相同也算覆盖：牌号原文只存在于用户输入（criteria.FillerMetalGrade），分类目录里没有
            if (!string.IsNullOrWhiteSpace(productGrade)
                && grades.Exists(g => !string.IsNullOrEmpty(g) && g == productGrade)) return true;
            // 例外：Fe-1/Fe-3 母材，高强代低强（双方强度字段均有效时）
            if (fe13BaseMetal && fm.TensileStrengthMin > 0)
            {
                foreach (var c in classes)
                {
                    if (string.IsNullOrEmpty(c)) continue;
                    double pqrStrength = _matRepo.GetFillerTensileStrengthByClassification(c);
                    if (pqrStrength > 0 && fm.TensileStrengthMin >= pqrStrength) return true;
                }
            }
            return false;
        }

        /// <summary>
        /// 填充金属覆盖四态：
        /// · <see cref="Covered"/> 覆盖成立；
        /// · <see cref="CoveredWithAdditionalImpactTest"/> 覆盖成立但需增补冲击韧性试验（6.1.3.3）；
        /// · <see cref="CoveredButUndetermined"/> 覆盖成立，但判定所需的牌号级属性拿不到 → 结论待人工确认；
        /// · <see cref="NotCovered"/> 不覆盖（不进结果集）。
        /// </summary>
        private enum FillerCoverage { Covered, CoveredWithAdditionalImpactTest, CoveredButUndetermined, NotCovered }

        /// <summary>
        /// 填充金属覆盖判定（6.1.3）：
        /// · 6.1.3.1 类别号/牌号相同即覆盖（焊接 Fe-1/Fe-3 时允许高强代低强）；
        /// · 6.1.3.4 奥氏体不锈钢埋弧焊（分类以 FeT-8/FeS-8 开头且方法为 SAW）改变焊剂制造方法 → 需重新评定；
        /// · 6.1.3.3 规定冲击时，同类别号内低冲击指标替代、碱性药皮→非碱性药皮 → 属补加因素（需增补冲击韧性试验）。
        ///
        /// <para><b>「待人工确认」什么时候出现</b>（2026-11-16）：6.1.3.3 / 6.1.3.4 都要比较**牌号级属性**
        /// （冲击功 / 药皮类型 / 焊剂制造方法），而这些属性只存在于 <c>filler_metal_grades</c>。
        /// 焊件填的是分类代号（如下拉选的 FeMSG-8）时牌号级属性根本取不到 → 判不了「同还是不同」，
        /// 此时既不能判成覆盖（乐观放行），也不能判成不覆盖（误杀），只能交人工确认。</para>
        /// </summary>
        private FillerCoverage EvaluateFillerRecord(FillerMetal target, bool fe13BaseMetal, DataRow r,
            PqrApplicabilityCriteria c, out string note)
        {
            note = "";
            if (target == null) return FillerCoverage.Covered;

            var classes = new List<string> { GetStr(r, "filler_metal_classification") };
            classes.AddRange(SplitSet(GetStr(r, "process_filler_classes")));
            var grades = new List<string> { GetStr(r, "filler_metal_grade") };
            grades.AddRange(SplitSet(GetStr(r, "process_filler_grades")));
            string method = GetStr(r, "welding_method_name");
            var pqrGrade = PickGrade(grades);

            // 6.1.3.4 奥氏体不锈钢埋弧焊：改变焊剂制造方法 → 需重新评定
            if (classes.Exists(x => IsAusteniticStainlessSaw(x, method)))
            {
                string pqrFlux = pqrGrade == null ? null : pqrGrade.FluxMethod;
                if (!string.IsNullOrWhiteSpace(pqrFlux) && !string.IsNullOrWhiteSpace(target.FluxMethod)
                    && pqrFlux.Trim() != target.FluxMethod.Trim())
                    return FillerCoverage.NotCovered;
                // 评定记了焊剂制造方法、焊件侧却取不到 → 判不了是同还是不同，不能当覆盖放行
                if (!string.IsNullOrWhiteSpace(pqrFlux) && string.IsNullOrWhiteSpace(target.FluxMethod))
                {
                    note = "（6.1.3.4 焊剂制造方法：焊件牌号未建档，无法比较焊剂制造方法）";
                    return FillerCoverage.CoveredButUndetermined;
                }
            }

            // 6.1.3.1 基本覆盖
            if (!FillerCovered(target, (c == null ? null : c.FillerMetalGrade), fe13BaseMetal, classes, grades))
                return FillerCoverage.NotCovered;

            // 6.1.3.3 规定冲击时的补加因素（仅同类别号内适用）
            bool impactRequired = c != null && c.ImpactRequired == true;
            if (impactRequired && classes.Exists(x => !string.IsNullOrEmpty(x) && x == target.ClassificationCode))
            {
                var reasons = new List<string>();     // 已确定要补加冲击
                var unknowns = new List<string>();    // 判不了，要人工确认
                // 2026-11-16：一个牌号可以有多条规格（GB/T 5117 E5015 / AWS A5.1 E7015；
                // -20℃/47J、-46℃/27J…），这里取该牌号**全部规格里的最低冲击功**参与比较 ——
                // 拿它能达到的最差指标去比，结论只会偏保守，不会把该补冲击的评定放过去。
                double pqrImpact = pqrGrade == null ? 0 : (pqrGrade.LowestImpactEnergyJ ?? 0);
                if (pqrImpact > 0)
                {
                    if (target.ImpactEnergyJ > 0)
                    {
                        if (target.ImpactEnergyJ < pqrImpact)
                            reasons.Add("冲击功低于评定值（" + pqrImpact.ToString("F0") + "J）");
                    }
                    else unknowns.Add("焊件冲击功");
                }
                string pqrCoating = pqrGrade == null ? null : pqrGrade.CoatingType;
                if (!string.IsNullOrWhiteSpace(pqrCoating))
                {
                    if (!string.IsNullOrWhiteSpace(target.CoatingType))
                    {
                        // 2026-11-16 修：原来写成 `!target.CoatingType.Contains("碱性")`，
                        // 而「非碱性」这个字符串本身就**含**「碱性」两字 → 条件恒为 false，
                        // 「碱性药皮 → 非碱性药皮」这条补加因素从来没触发过（死代码）。
                        // 改用「是不是碱性药皮」的正向判断。
                        if (IsBasicCoating(pqrCoating) && !IsBasicCoating(target.CoatingType))
                            reasons.Add("碱性药皮→非碱性药皮");
                    }
                    else unknowns.Add("焊件药皮类型");
                }
                if (reasons.Count > 0)
                {
                    note = "（6.1.3.3 补加因素：" + string.Join("、", reasons) + "，需增补冲击韧性试验）";
                    return FillerCoverage.CoveredWithAdditionalImpactTest;
                }
                if (unknowns.Count > 0)
                {
                    // 2026-11-16：焊件药皮/冲击功取不到时，原来会把空药皮当成「非碱性」判成 IMPACT，
                    // 那是误判（不知道 ≠ 不是）。改为待人工确认。
                    note = "（6.1.3.3 补加因素：" + string.Join("、", unknowns) + "未建档，无法判定是否需增补冲击韧性试验）";
                    return FillerCoverage.CoveredButUndetermined;
                }
            }

            return FillerCoverage.Covered;
        }

        /// <summary>
        /// 药皮类型是不是**碱性**（6.1.3.3：碱性药皮焊条 → 非碱性药皮焊条属补加因素）。
        ///
        /// <para>不能用 <c>Contains("碱性")</c>：库里的写法是「碱性」「非碱性」，
        /// 而「非碱性」本身就含「碱性」两字 → 判出来全是碱性，这条补加因素就成了死代码。</para>
        /// </summary>
        /// <summary>
        /// 药皮是否属**碱性**（6.1.3.3 补加因素「碱性药皮焊条 → 非碱性药皮焊条」的判据）。
        ///
        /// <para>取值是自由文本（界面是可编辑下拉）：碱性 / 低氢钠型 / 低氢钾型 / 铁粉低氢型 = 碱性；
        /// 钛型 / 钛钙型 / 金红石 / 氧化铁型 / 纤维素型 = 酸性（非碱性）。</para>
        ///
        /// <para>两个坑：①「非碱性」这串字本身含「碱性」，必须**先**排除，否则这条补加因素
        /// 变成永远不触发的死代码（2026-11-16 才发现过一次）；②「低氢钠型」不含「碱性」两字，
        /// 但它就是碱性焊条 —— 只判 <c>Contains("碱性")</c> 会把它当成酸性，这条补加因素照样漏判。
        /// 所以按**正向白名单**判，匹配不到的一律当"非碱性"（与既有口径一致，不引入第三种状态）。</para>
        /// </summary>
        private static bool IsBasicCoating(string coating)
        {
            if (string.IsNullOrWhiteSpace(coating)) return false;
            string t = coating.Trim();
            if (t.Contains("非碱性")) return false;
            if (t.Contains("低氢")) return true;      // 低氢钠型 / 低氢钾型 / 铁粉低氢型
            return t.Contains("碱性");
        }

        /// <summary>
        /// 从记录的多焊材牌号集合中取第一个能查到牌号属性（药皮/焊剂/规格明细）的记录。
        /// 冲击功取该牌号的 <see cref="FillerMetalGrade.LowestImpactEnergyJ"/>（多组温度-冲击功取最低）。
        /// </summary>
        private FillerMetalGrade PickGrade(List<string> grades)
        {
            foreach (var g in grades)
            {
                if (string.IsNullOrWhiteSpace(g)) continue;
                var a = _matRepo.GetFillerMetalGradeByGrade(g);
                if (a != null) return a;
            }
            return null;
        }

        /// <summary>
        /// NB/T 47018.4 奥氏体不锈钢埋弧焊用焊接材料：分类以 FeMSG-8（焊丝-焊剂组合）/ FeT-8 / FeS-8 开头
        /// 且方法为埋弧焊。
        ///
        /// <para><b>为什么必须有 FeMSG-8</b>（2026-11-11 补）：埋弧焊的「焊丝-焊剂组合」在
        /// `filler_metal_categories` 里的分类代号就是 `FeMSG-xx`（NB/T 47018.4，
        /// 见 WpqSchema 播种 `FeMSG-8`「熔敷金属为奥氏体组织的不锈钢埋弧焊焊丝-焊剂组合」）。
        /// 原来只认 FeT-8/FeS-8 —— 那是焊条(47018.2)与焊丝(47018.3)的代号，不以 FeMSG 开头，
        /// 于是"组合的焊剂制造方法变更"这条判定从来没被触发过。</para>
        ///
        /// <para>FeT-8/FeS-8 保留不删：删掉会让原本能触发的场景静默变成"覆盖"（放宽），
        /// 且焊条行的 flux_method 在界面里是"无/不适用"（存空串），走不到比较那一步。</para>
        /// </summary>
        private static bool IsAusteniticStainlessSaw(string classification, string method)
        {
            if (string.IsNullOrEmpty(classification)) return false;
            bool austenitic = classification.StartsWith("FeMSG-8", StringComparison.OrdinalIgnoreCase)
                              || classification.StartsWith("FeT-8", StringComparison.OrdinalIgnoreCase)
                              || classification.StartsWith("FeS-8", StringComparison.OrdinalIgnoreCase);
            bool saw = !string.IsNullOrEmpty(method)
                       && (method.Equals("SAW", StringComparison.OrdinalIgnoreCase) || method.Contains("埋弧焊"));
            return austenitic && saw;
        }

        /// <summary>
        /// 焊接方法匹配：未指定方法=不限；否则命中表头方法或子表方法集合中任一即算匹配。
        /// 比较前先把两边的写法统一（缩写 GTAW ↔ 中文名 钨极气体保护焊），见 <see cref="NormalizeMethod"/>。
        /// </summary>
        private bool MatchMethod(string wmName, string headerMethod, string processMethodsCsv = null)
        {
            if (string.IsNullOrEmpty(wmName)) return true;
            string want = NormalizeMethod(wmName);
            if (string.Equals(NormalizeMethod(headerMethod), want, StringComparison.OrdinalIgnoreCase)) return true;
            foreach (var m in SplitSet(processMethodsCsv))
                if (string.Equals(NormalizeMethod(m), want, StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

        /// <summary>
        /// 把焊接方法写法归一化：先查库里的 name/abbreviation 对照表，查不到再用内置兜底表；
        /// 都查不到就返回原文（退化为精确比较，与改造前行为一致）。
        /// </summary>
        private string NormalizeMethod(string method)
        {
            if (string.IsNullOrWhiteSpace(method)) return "";
            string key = method.Trim();
            EnsureMethodAlias();
            string val;
            return _methodAlias.TryGetValue(key, out val) ? val : key;
        }

        private void EnsureMethodAlias()
        {
            if (_methodAlias != null) return;
            var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

            // 内置兜底：库不可用 / 表为空时也能对上常见写法
            var fallback = new[]
            {
                new[] { "OFW", "气焊" }, new[] { "SMAW", "焊条电弧焊", "手工电弧焊" },
                new[] { "SAW", "埋弧焊" }, new[] { "GTAW", "钨极气体保护焊", "氩弧焊", "TIG" },
                new[] { "GMAW", "熔化极气体保护焊", "MIG", "MAG" }, new[] { "ESW", "电渣焊" },
                new[] { "PAW", "等离子弧焊" }, new[] { "FRW", "摩擦焊" }, new[] { "EGW", "气电立焊" },
                new[] { "SW", "螺柱电弧焊", "螺柱焊" }, new[] { "EBW", "电子束焊" }
            };
            foreach (var row in fallback)
            {
                string canonical = row[1];
                foreach (var alias in row) map[alias] = canonical;
            }

            // 以库里数据为准覆盖（名字可能有厂内叫法）
            try
            {
                DataTable dt = _wmRepo.GetAll();
                if (dt != null)
                {
                    foreach (DataRow r in dt.Rows)
                    {
                        string name = (Convert.ToString(r["name"]) ?? "").Trim();
                        string abbr = (Convert.ToString(r["abbreviation"]) ?? "").Trim();
                        if (name.Length == 0) continue;
                        map[name] = name;
                        if (abbr.Length > 0) map[abbr] = name;
                    }
                }
            }
            catch
            {
                // 库读不到就用内置表，不影响匹配
            }
            _methodAlias = map;
        }

        /// <summary>把 "A,B,C" 形式的聚合串拆成集合（去空白、去重）</summary>
        private static List<string> SplitSet(string csv)
        {
            var list = new List<string>();
            if (string.IsNullOrEmpty(csv)) return list;
            foreach (var s in csv.Split(','))
            {
                var t = s.Trim();
                if (t.Length > 0 && !list.Contains(t)) list.Add(t);
            }
            return list;
        }

        #endregion

        #region 结果格式化与取值辅助

        /// <summary>
        /// 行着色类别（2026-11-16 重做）：由**判定过程**直接产出，不再对覆盖依据文本做关键词嗅探。
        ///
        /// <para><b>为什么重做</b>：原实现靠搜「需重新评定 / 增补冲击 / 完全适用 / 待人工确认」四个关键词
        /// 来定色。而「完全适用 / 需重新评定 / 待人工确认」这三个词只由已下线的表5/表15 因素比对链路产出
        /// （2026-11-12 取消「与目标 pWPS 的逐因素比对」），查询链路永远产不出来 →
        /// 结果只有 IMPACT 一档会着色，其余全落到 NONE（缺陷 ②）。</para>
        ///
        /// <para><b>现在的口径</b>（查询链路 = 纯按焊件条件判覆盖）：
        /// · <b>IMPACT</b>（黄）：覆盖成立，但 6.1.3.3 规定要补加冲击韧性试验 → 有明确动作要做。
        /// · <b>PENDING</b>（蓝）：覆盖结论**待人工确认** —— 判定前提有缺口：母材/覆层牌号未建档
        ///   （母材覆盖只能按「不限」放行）、焊材牌号未建档、或 6.1.3.3/6.1.3.4 需要的牌号级属性
        ///   （冲击功 / 药皮类型 / 焊剂制造方法）取不到而判不了。
        /// · <b>OK</b>（绿）：覆盖成立、前提齐备、无附加要求 → 完全适用。
        /// </para>
        ///
        /// <para><b>优先级</b>：IMPACT 优先于 PENDING —— 「必须补做冲击试验」是已经确定的硬结论，
        /// 不能因为另一个因素待确认就丢掉；PENDING 优先于 OK —— 前提有缺口时「覆盖成立」本身就不可靠，
        /// 不能按绿色「完全适用」显示。</para>
        ///
        /// <para><b>REQUAL（红）当前无产生源</b>：「需重新评定」在覆盖原则下表示该评定**不覆盖**
        /// （如 6.1.3.4 改变焊剂制造方法），这类记录按覆盖原则根本不进结果集。
        /// 键值保留是为了兼容既有 XAML 触发器与历史数据，不代表会着色。</para>
        /// </summary>
        private static string VerdictKey(FillerCoverage fillCov, bool pending)
        {
            if (fillCov == FillerCoverage.CoveredWithAdditionalImpactTest) return "IMPACT";
            if (pending || fillCov == FillerCoverage.CoveredButUndetermined) return "PENDING";
            return "OK";
        }

        private static string PickFiller(DataRow r, string clsCol, string gradeCol)
        {
            string c = GetStr(r, clsCol);
            return c != "" ? c : GetStr(r, gradeCol);
        }

        private static string MetalInfo(DataRow r)
        {
            if (GetStr(r, "base_metal1_grade") != "")
            {
                string s = string.Format("{0}({1}/{2})", GetStr(r, "base_metal1_grade"), GetStr(r, "base_metal1_category"), GetStr(r, "base_metal1_group"));
                string m2 = GetStr(r, "base_metal2_grade");
                if (m2 != "") s += string.Format(" + {0}({1}/{2})", m2, GetStr(r, "base_metal2_category"), GetStr(r, "base_metal2_group"));
                return s;
            }
            if (GetStr(r, "base_plate_metal_grade") != "")
                return string.Format("底板:{0}({1}/{2}) 螺柱:{3}({4})",
                    GetStr(r, "base_plate_metal_grade"), GetStr(r, "base_plate_metal_category"), GetStr(r, "base_plate_metal_group"),
                    GetStr(r, "stud_base_metal_grade"), GetStr(r, "stud_base_metal_category"));
            return string.Format("换热管:{0}({1}) 管板:{2}({3})",
                GetStr(r, "tube_base_metal_grade"), GetStr(r, "tube_base_metal_category"),
                GetStr(r, "tube_sheet_base_metal_grade"), GetStr(r, "tube_sheet_base_metal_category"));
        }

        private static string RangeStr(double min, double max)
        {
            if (max <= 0 || double.IsInfinity(max) || max >= double.MaxValue)
                return min > 0 ? string.Format("≥{0:F1}", min) : "—";
            return string.Format("{0:F1}~{1:F1}", min, max);
        }

        /// <summary>按 joint_type 细分 pqr 表的评定类型标签（第6章 对接/角接、第7章 耐蚀堆焊）</summary>
        private static string PqrTypeLabel(string jointType, string jointVariant)
        {
            if (jointType == "堆焊") return "第7章 耐蚀堆焊";
            if (jointType == "角接") return "第6章 角接";
            if (jointType == "对接")
                return jointVariant == "带堆焊隔离层" ? "第6章 对接（带堆焊隔离层，附录C）" : "第6章 对接";
            return "第6章 对接/角接";
        }

        /// <summary>
        /// 6.3.2/6.3.3 接头形式覆盖范围判定：
        /// 对接试件评定合格的焊接工艺也适用于焊件中的角焊缝；
        /// 角焊缝试件评定合格的焊接工艺适用于所有形式的焊件角焊缝（不覆盖对接）。
        /// </summary>
        private static bool JointCovered(string want, string pqr)
        {
            if (want == "对接") return pqr == "对接";
            if (want == "角接") return pqr == "角接" || pqr == "对接"; // 对接覆盖角接(6.3.2)
            if (want == "堆焊") return pqr == "堆焊";
            return false;
        }

        private static string PwhtNameOf(DataRow r)
        {
            int c = GetInt(r, "pwht_category");
            return PwhtNames.ContainsKey(c) ? PwhtNames[c] : (c == -1 ? "—" : "未知");
        }

        // 下面三个取值辅助与原「评定查询」页逐字一致 —— 特别是 GetInt：
        // 列缺失/DBNull 时返回 **-1**（不是 0）。热处理状态筛选、PwhtName 的"未知"分支都依赖这个 -1，
        // 改成 0 会让"条件=不热处理"误命中 pwht_category 为空的记录（2026-10-29 对拍时发现并改回）。
        private static string GetStr(DataRow r, string col)
        {
            return (r.Table.Columns.Contains(col) && r[col] != DBNull.Value) ? r[col].ToString() : "";
        }

        private static double GetDbl(DataRow r, string col)
        {
            return (r.Table.Columns.Contains(col) && r[col] != DBNull.Value) ? Convert.ToDouble(r[col]) : 0;
        }

        private static int GetInt(DataRow r, string col)
        {
            return (r.Table.Columns.Contains(col) && r[col] != DBNull.Value) ? Convert.ToInt32(r[col]) : -1;
        }

        #endregion
    }
}
