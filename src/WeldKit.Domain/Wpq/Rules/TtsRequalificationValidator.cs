using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using WeldKit.Domain.Wpq.Models;

namespace WeldKit.Domain.Wpq.Rules
{
    /// <summary>E.5.1.1 单条因素的判定结论。</summary>
    public enum TtsRequalVerdict
    {
        /// <summary>符合：该因素没有朝着"需重评"的方向变。</summary>
        Ok,
        /// <summary>需重新评定：命中 E.5.1.1 的任一条。</summary>
        Requal,
        /// <summary>待确认：任一侧没记录该因素，不能替用户假定"没变"。</summary>
        Pending,
        /// <summary>
        /// 本厂不涉及：该因素对应的工艺本厂根本不用（如预置填充金属、根部自熔焊、焊前胀接），
        /// 既不"符合"也不"待确认" —— 显示成"不涉及"，避免用户以为漏填了。
        /// </summary>
        NotApplicable
    }

    /// <summary>E.5.1.1 的一条因素及结论。</summary>
    public sealed class TtsRequalItem
    {
        /// <summary>标准条款号 a) ~ p)。</summary>
        public string Code { get; set; }
        /// <summary>因素名称（标准原文的简写）。</summary>
        public string Factor { get; set; }
        public TtsRequalVerdict Verdict { get; set; }
        /// <summary>依据说明：左右两侧的实际值。</summary>
        public string Detail { get; set; }
    }

    /// <summary>E.5.1.1 的整份比对结果。</summary>
    public sealed class TtsRequalResult
    {
        public TtsRequalResult() { Items = new List<TtsRequalItem>(); }

        public List<TtsRequalItem> Items { get; private set; }

        public bool RequiresRequalification
        {
            get { return Items.Any(i => i.Verdict == TtsRequalVerdict.Requal); }
        }

        public bool HasPending
        {
            get { return Items.Any(i => i.Verdict == TtsRequalVerdict.Pending); }
        }

        /// <summary>一句话结论，直接进结果表的「工艺因素符合性」列。</summary>
        public string Summary
        {
            get
            {
                var requal = Items.Where(i => i.Verdict == TtsRequalVerdict.Requal).ToList();
                var pending = Items.Where(i => i.Verdict == TtsRequalVerdict.Pending).ToList();
                int na = Items.Count(i => i.Verdict == TtsRequalVerdict.NotApplicable);
                string naTail = na > 0 ? string.Format("（另有 {0} 项本厂不涉及）", na) : "";
                if (requal.Count == 0 && pending.Count == 0)
                    return "E.5.1.1 全部符合" + naTail;

                var sb = new StringBuilder();
                if (requal.Count > 0)
                {
                    sb.Append("E.5.1.1 需重新评定：");
                    sb.Append(string.Join("；", requal.Select(i => i.Code + ") " + i.Factor)));
                }
                else
                {
                    sb.Append("E.5.1.1 待确认：");
                    sb.Append(string.Join("；", pending.Select(i => i.Code + ") " + i.Factor)));
                    sb.Append(naTail);
                }
                return sb.ToString();
            }
        }

        /// <summary>逐条明细（界面"查看"或报告用：条款 + 因素 + 结论 + 依据）。</summary>
        public string DetailText
        {
            get
            {
                var sb = new StringBuilder();
                foreach (var i in Items)
                {
                    string v = i.Verdict == TtsRequalVerdict.Requal ? "需重评"
                             : i.Verdict == TtsRequalVerdict.Pending ? "待确认"
                             : i.Verdict == TtsRequalVerdict.NotApplicable ? "本厂不涉及" : "符合";
                    sb.AppendLine(string.Format("{0}) {1} —— {2}{3}", i.Code, i.Factor, v,
                        string.IsNullOrWhiteSpace(i.Detail) ? "" : "（" + i.Detail + "）"));
                }
                return sb.ToString();
            }
        }
    }

    /// <summary>
    /// 附录E E.5.1.1 —— 换热管与管板焊接工艺评定**重新评定**因素（a~p，共 16 条）。
    ///
    /// 与第6章表5 的区别：表5 是"重要/补加/次要"分级、按因素分派判定；
    /// E.5.1.1 是**平铺的变更清单**——任一条命中就要重评，没有"次要因素"可放宽，
    /// 所以这里不套规则表，直接逐条比对（改动方向也是条款规定的，如"预热降低 55℃ 以上"、
    /// "坡口深度增加超 10%"、"电流改变超 10%"，单侧变化的不能判重评）。
    ///
    /// 缺值一律 <see cref="TtsRequalVerdict.Pending"/>：没记录不等于没变，不能替用户放行。
    /// </summary>
    public sealed class TtsRequalificationValidator
    {
        /// <summary>预热允许降低的幅度（℃），超过即重评（E.5.1.1 h)）。</summary>
        public const double PreheatDropTolerance = 55d;

        /// <summary>道间温度允许升高的幅度（℃），超过即重评（E.5.1.1 h)）。</summary>
        public const double InterpassRiseTolerance = 55d;

        /// <summary>坡口深度允许增加的百分比（E.5.1.1 d)）。</summary>
        public const double GrooveDepthRisePercent = 10d;

        /// <summary>坡口角度允许改变的绝对值（°）（E.5.1.1 d)）。</summary>
        public const double GrooveAngleTolerance = 5d;

        /// <summary>焊接电流允许改变的百分比（E.5.1.1 l)）。</summary>
        public const double CurrentChangePercent = 10d;

        /// <summary>
        /// 逐条比对：<paramref name="pqr"/> 为已评定合格的换热管-管板评定，
        /// <paramref name="target"/> 为拟采用的 pWPS（主表），<paramref name="targetTs"/> 为其附录E 专属参数。
        /// 目标为 null 时返回空结果（调用方应先判断"有没有目标工艺"）。
        /// </summary>
        public TtsRequalResult Evaluate(TubeToTubeSheetPqr pqr, Pwps target, PwpsTubeSheet targetTs)
        {
            var result = new TtsRequalResult();
            if (pqr == null || target == null) return result;

            var ts = targetTs ?? new PwpsTubeSheet();

            // 目标值从哪儿取：附录E 专属栏（管孔/孔桥/坡口深度/焊脚高度 l/三个三态标记）走子表；
            // 表G.1 的通用栏走 pwps 主表；电流种类与电流值走 pwps_process 第一行
            //（附录E 是单道焊，工艺参数只有一行）。子表里**不再重复存这些通用栏**（2026-11-03 修正）。
            var proc = target.Processes != null && target.Processes.Count > 0 ? target.Processes[0] : null;
            string tGrooveType = target.GrooveType;
            double? tGrooveAngle = target.GrooveAngle;
            string tCleaning = target.CleaningMethod;
            string tCurrentType = proc != null ? proc.CurrentType : null;
            double? tPreheat = target.MinPreheatTemp;
            double? tInterpass = target.MaxInterpassTemp;
            bool? tSinglePass = target.IsSinglePassPerSide;
            double? tCurrent = proc != null ? proc.WeldingCurrentMin : null;
            string tDirection = target.WeldingDirection;
            string tPosition = target.FilletWeldPosition;

            // a) 改变焊接方法及机动化程度
            string pMethod = pqr.WeldingMethodName;
            string tMethod = FirstNonEmpty(target.WeldingMethodName,
                target.Processes != null && target.Processes.Count > 0 ? target.Processes[0].WeldingMethodName : null);
            if (Blank(pMethod) || Blank(tMethod))
                Add(result, "a", "改变焊接方法及机动化程度", TtsRequalVerdict.Pending, "焊接方法未记录");
            else if (!SameAggregatedText(pMethod, tMethod))
                Add(result, "a", "改变焊接方法及机动化程度", TtsRequalVerdict.Requal, pMethod + " → " + tMethod);
            else if (Blank(pqr.MechanizationLevel) || Blank(target.MechanizationLevel))
                Add(result, "a", "改变焊接方法及机动化程度", TtsRequalVerdict.Pending, "机动化程度未记录");
            else if (!SameAggregatedText(pqr.MechanizationLevel, target.MechanizationLevel))
                Add(result, "a", "改变焊接方法及机动化程度", TtsRequalVerdict.Requal,
                    "机动化 " + pqr.MechanizationLevel + " → " + target.MechanizationLevel);
            else
                Add(result, "a", "改变焊接方法及机动化程度", TtsRequalVerdict.Ok, pMethod + " / " + pqr.MechanizationLevel);

            // b) 改变母材类别号及填充金属类别号
            EvaluateMaterial(result, "b", "改变母材类别号",
                pqr.TubeSheetBaseMetalCategory, target.BaseMetal1Category, "管板");
            EvaluateMaterial(result, "b", "改变母材类别号",
                pqr.TubeBaseMetalCategory, target.BaseMetal2Category, "换热管");
            EvaluateMaterial(result, "b", "改变填充金属类别号",
                pqr.FillerMetalClassification, target.FillerMetalClassification, "填充金属");

            // c) 小于设计要求的 l 值
            if (!pqr.MinFilletLegSizeRequired.HasValue || !ts.WeldHeightL.HasValue)
                Add(result, "c", "小于设计要求的焊脚高度 l", TtsRequalVerdict.Pending, "l 值未记录");
            else if (ts.WeldHeightL.Value < pqr.MinFilletLegSizeRequired.Value)
                Add(result, "c", "小于设计要求的焊脚高度 l", TtsRequalVerdict.Requal,
                    string.Format("l {0:F1} → {1:F1} mm", pqr.MinFilletLegSizeRequired.Value, ts.WeldHeightL.Value));
            else
                Add(result, "c", "小于设计要求的焊脚高度 l", TtsRequalVerdict.Ok,
                    string.Format("l {0:F1} mm", ts.WeldHeightL.Value));

            // d) 接头结构改变：坡口类型 / 深度增加>10% / 角度改变>5°
            EvaluateGroove(result, pqr, ts, tGrooveType, tGrooveAngle);

            // e) 增加或取消焊后热处理
            bool pPwht = pqr.PwhtCategory != PwhtCategory.None;
            bool tPwht = target.PwhtCategory != PwhtCategory.None;
            if (pPwht != tPwht)
                Add(result, "e", "增加或取消焊后热处理", TtsRequalVerdict.Requal,
                    (pPwht ? "已评定有PWHT" : "已评定无PWHT") + " → " + (tPwht ? "有PWHT" : "无PWHT"));
            else
                Add(result, "e", "增加或取消焊后热处理", TtsRequalVerdict.Ok, pPwht ? "均有PWHT" : "均无PWHT");

            // f) 改变焊前清理或层间清理方法
            if (Blank(pqr.CleaningMethod) || Blank(tCleaning))
                Add(result, "f", "改变清理方法", TtsRequalVerdict.Pending, "清理方法未记录");
            else if (!SameText(pqr.CleaningMethod, tCleaning))
                Add(result, "f", "改变清理方法", TtsRequalVerdict.Requal, pqr.CleaningMethod + " → " + tCleaning);
            else
                Add(result, "f", "改变清理方法", TtsRequalVerdict.Ok, pqr.CleaningMethod);

            // g) 改变电流种类或极性
            if (Blank(pqr.CurrentType) || Blank(tCurrentType))
                Add(result, "g", "改变电流种类或极性", TtsRequalVerdict.Pending, "电流种类未记录");
            else if (!SameText(pqr.CurrentType, tCurrentType))
                Add(result, "g", "改变电流种类或极性", TtsRequalVerdict.Requal, pqr.CurrentType + " → " + tCurrentType);
            else
                Add(result, "g", "改变电流种类或极性", TtsRequalVerdict.Ok, pqr.CurrentType);

            // h) 预热比已评定值低 55℃ 以上 / 道间温度比记录值高 55℃ 以上
            EvaluatePreheat(result, pqr, tPreheat, tInterpass);

            // i) 增加填充金属公称直径（变小不算）
            // 2026-11-12：焊材规格改文本（φ4.0 / 50×0.4），比较前先取出公称直径；
            // 取不到（空、焊带这类非圆形焊材）就不判 —— 不能拿"解析失败"当"没变"。
            double? pqrFillerDiameter = FillerSpecMm(pqr.FillerMetalSpec);
            double? tgtFillerDiameter = FillerSpecMm(target.FillerMetalSpec);
            if (!pqrFillerDiameter.HasValue || !tgtFillerDiameter.HasValue)
                Add(result, "i", "增加填充金属公称直径", TtsRequalVerdict.Pending,
                    "填充金属公称直径未记录或不是单一直径（如焊带 50×0.4）");
            else if (tgtFillerDiameter.Value > pqrFillerDiameter.Value + 0.001)
                Add(result, "i", "增加填充金属公称直径", TtsRequalVerdict.Requal,
                    string.Format("Ø{0:F1} → Ø{1:F1}", pqrFillerDiameter.Value, tgtFillerDiameter.Value));
            else
                Add(result, "i", "增加填充金属公称直径", TtsRequalVerdict.Ok,
                    string.Format("Ø{0:F1}", tgtFillerDiameter.Value));

            // j) 焊前增加管子胀接
            // 2026-11-04 起本厂工艺不涉及（pWPS 不再记录"焊前胀接"），标 NotApplicable：
            // 既不装成"已核对且未变更"（那是替用户下结论），也不常挂"待确认"（那是假装漏填）。
            Add(result, "j", "焊前增加管子胀接", TtsRequalVerdict.NotApplicable,
                "本厂不涉及：工艺不含焊前胀接，该因素不参与判定");

            // k) 单道焊改多道焊或反之
            if (!tSinglePass.HasValue)
                Add(result, "k", "单道焊改多道焊或反之", TtsRequalVerdict.Pending, "目标道数未记录");
            else if (pqr.IsSinglePass != tSinglePass.Value)
                Add(result, "k", "单道焊改多道焊或反之", TtsRequalVerdict.Requal,
                    (pqr.IsSinglePass ? "单道" : "多道") + " → " + (tSinglePass.Value ? "单道" : "多道"));
            else
                Add(result, "k", "单道焊改多道焊或反之", TtsRequalVerdict.Ok, pqr.IsSinglePass ? "单道" : "多道");

            // l) 焊接电流改变超过 10%
            if (pqr.WeldingCurrent.GetValueOrDefault() <= 0 || !tCurrent.HasValue || tCurrent.Value <= 0)
                Add(result, "l", "电流值改变超过10%", TtsRequalVerdict.Pending, "焊接电流未记录");
            else
            {
                double pCur = pqr.WeldingCurrent.Value, tCur = tCurrent.Value;
                double delta = Math.Abs(tCur - pCur) / pCur * 100d;
                Add(result, "l", "电流值改变超过10%",
                    delta > CurrentChangePercent ? TtsRequalVerdict.Requal : TtsRequalVerdict.Ok,
                    string.Format("{0:F0} → {1:F0} A（{2:F1}%）", pCur, tCur, delta));
            }

            // m) 手工焊时由向上立焊改向下立焊或反之（盖面焊道除外）
            bool manual = IsManual(target.MechanizationLevel, tMethod);
            if (!manual)
                Add(result, "m", "手工焊改变立焊方向", TtsRequalVerdict.Ok, "非手工焊，本条不适用");
            else if (Blank(pqr.WeldingDirection) || Blank(tDirection))
                Add(result, "m", "手工焊改变立焊方向", TtsRequalVerdict.Pending, "焊接方向未记录");
            else if (!SameText(pqr.WeldingDirection, tDirection))
                Add(result, "m", "手工焊改变立焊方向", TtsRequalVerdict.Requal,
                    pqr.WeldingDirection + " → " + tDirection);
            else
                Add(result, "m", "手工焊改变立焊方向", TtsRequalVerdict.Ok, pqr.WeldingDirection);

            // n) 变更管子与管板接头焊接位置
            if (Blank(pqr.WeldPosition) || Blank(tPosition))
                Add(result, "n", "变更焊接位置", TtsRequalVerdict.Pending, "焊接位置未记录");
            else if (!SameText(pqr.WeldPosition, tPosition))
                Add(result, "n", "变更焊接位置", TtsRequalVerdict.Requal, pqr.WeldPosition + " → " + tPosition);
            else
                Add(result, "n", "变更焊接位置", TtsRequalVerdict.Ok, pqr.WeldPosition);

            // o) 增加或取消预置填充金属
            Add(result, "o", "增加或取消预置填充金属", TtsRequalVerdict.NotApplicable,
                "本厂不涉及：工艺不预置填充金属，该因素不参与判定");

            // p) 增加或取消根部自熔焊
            Add(result, "p", "增加或取消根部自熔焊", TtsRequalVerdict.NotApplicable,
                "本厂不涉及：工艺无根部自熔焊，该因素不参与判定");

            return result;
        }

        // ==================== 分条实现 ====================

        /// <summary>d) 接头结构：坡口类型、深度增加>10%、角度改变>5°。</summary>
        private static void EvaluateGroove(TtsRequalResult result, TubeToTubeSheetPqr pqr, PwpsTubeSheet ts,
            string tGrooveType, double? tGrooveAngle)
        {
            bool hasPGroove = !Blank(pqr.GrooveType);
            bool hasTGroove = !Blank(tGrooveType);

            if (!hasPGroove || !hasTGroove)
            {
                Add(result, "d", "接头结构改变（坡口）", TtsRequalVerdict.Pending, "坡口形式未记录");
                return;
            }
            if (!WpqTextNormalizer.SameGroove(pqr.GrooveType, tGrooveType))
            {
                Add(result, "d", "接头结构改变（坡口类型）", TtsRequalVerdict.Requal,
                    pqr.GrooveType + " → " + tGrooveType);
                return;
            }

            // 坡口深度：只判"增加"，增加超过 10% 才重评
            if (!pqr.TubeHoleGrooveDepth.HasValue || !ts.GrooveDepth.HasValue)
            {
                Add(result, "d", "接头结构改变（坡口尺寸）", TtsRequalVerdict.Pending, "坡口深度/角度未记录");
                return;
            }

            double pDepth = pqr.TubeHoleGrooveDepth.Value, tDepth = ts.GrooveDepth.Value;
            double pAngle = pqr.TubeHoleGrooveAngle.GetValueOrDefault();
            double tAngle = tGrooveAngle.GetValueOrDefault();

            if (pDepth > 0 && tDepth > pDepth * (1d + GrooveDepthRisePercent / 100d))
            {
                Add(result, "d", "坡口深度增加超过10%", TtsRequalVerdict.Requal,
                    string.Format("{0:F1} → {1:F1} mm", pDepth, tDepth));
                return;
            }
            if (pAngle > 0 && tAngle > 0 && Math.Abs(tAngle - pAngle) > GrooveAngleTolerance)
            {
                Add(result, "d", "坡口角度改变超过5°", TtsRequalVerdict.Requal,
                    string.Format("{0:F0}° → {1:F0}°", pAngle, tAngle));
                return;
            }
            if (pAngle <= 0 || tAngle <= 0)
            {
                Add(result, "d", "接头结构改变（坡口角度）", TtsRequalVerdict.Pending, "坡口角度未记录");
                return;
            }

            Add(result, "d", "接头结构改变（坡口）", TtsRequalVerdict.Ok,
                string.Format("{0} / 深{1:F1}mm / {2:F0}°", tGrooveType, tDepth, tAngle));
        }

        /// <summary>h) 预热降低 55℃ 以上，或道间温度升高 55℃ 以上。</summary>
        private static void EvaluatePreheat(TtsRequalResult result, TubeToTubeSheetPqr pqr,
            double? tPreheat, double? tInterpass)
        {
            var parts = new List<string>();

            if (pqr.PreheatTemp.HasValue && tPreheat.HasValue)
            {
                if (tPreheat.Value < pqr.PreheatTemp.Value - PreheatDropTolerance)
                {
                    Add(result, "h", "预热温度降低55℃以上", TtsRequalVerdict.Requal,
                        string.Format("{0:F0} → {1:F0} ℃", pqr.PreheatTemp.Value, tPreheat.Value));
                    return;
                }
                parts.Add(string.Format("预热 {0:F0}→{1:F0}℃", pqr.PreheatTemp.Value, tPreheat.Value));
            }
            else
            {
                Add(result, "h", "预热/道间温度", TtsRequalVerdict.Pending, "预热温度未记录");
                return;
            }

            if (pqr.InterpassTemp.HasValue && tInterpass.HasValue)
            {
                if (tInterpass.Value > pqr.InterpassTemp.Value + InterpassRiseTolerance)
                {
                    Add(result, "h", "道间温度高于记录值55℃以上", TtsRequalVerdict.Requal,
                        string.Format("{0:F0} → {1:F0} ℃", pqr.InterpassTemp.Value, tInterpass.Value));
                    return;
                }
                parts.Add(string.Format("道间 {0:F0}→{1:F0}℃", pqr.InterpassTemp.Value, tInterpass.Value));
            }
            else
            {
                Add(result, "h", "道间温度", TtsRequalVerdict.Pending, "道间温度未记录");
                return;
            }

            Add(result, "h", "预热/道间温度", TtsRequalVerdict.Ok, string.Join("，", parts));
        }

        /// <summary>b) 类别号比对（任一侧缺值 → 待确认）。</summary>
        private static void EvaluateMaterial(TtsRequalResult result, string code, string factor,
            string pCat, string tCat, string subject)
        {
            if (Blank(pCat) || Blank(tCat))
            {
                Add(result, code, factor, TtsRequalVerdict.Pending, subject + "类别号未记录");
                return;
            }
            if (!SameText(pCat, tCat))
            {
                Add(result, code, factor, TtsRequalVerdict.Requal, subject + " " + pCat + " → " + tCat);
                return;
            }
            Add(result, code, factor, TtsRequalVerdict.Ok, subject + " " + tCat);
        }

        // ==================== 工具 ====================

        private static void Add(TtsRequalResult r, string code, string factor, TtsRequalVerdict v, string detail)
            => r.Items.Add(new TtsRequalItem { Code = code, Factor = factor, Verdict = v, Detail = detail });

        private static bool Blank(string s) => string.IsNullOrWhiteSpace(s);

        /// <summary>
        /// 从焊材规格文本里取公称直径（mm）。支持「φ4.0」「Φ4.0」「Ø4」「4.0」「4.0mm」。
        /// <para>
        /// 焊带/板（50×0.4）没有单一的"公称直径"，返回 null —— E.5.1.1 i) 是"增加填充金属**公称直径**"，
        /// 焊带不适用，硬拿 50 或 0.4 去比会把一条正确工艺判成需重评。
        /// </para>
        /// </summary>
        private static double? FillerSpecMm(string spec)
        {
            if (Blank(spec)) return null;
            string t = spec.Trim();
            if (t.IndexOf('×') >= 0 || t.IndexOf('x') >= 0 || t.IndexOf('X') >= 0) return null;
            t = t.TrimStart('φ', 'Φ', 'Ø', 'ø', 'D', 'd').Trim();
            if (t.EndsWith("mm", StringComparison.OrdinalIgnoreCase)) t = t.Substring(0, t.Length - 2).Trim();
            double v;
            return double.TryParse(t, System.Globalization.NumberStyles.Float,
                System.Globalization.CultureInfo.InvariantCulture, out v) ? (double?)v : null;
        }

        /// <summary>文本比较：忽略空白/全角差异与大小写（写法差异不该判成"改变了工艺"）。</summary>
        private static bool SameText(string a, string b)
            => string.Equals((a ?? "").Replace(" ", "").Replace("　", "").Trim(),
                             (b ?? "").Replace(" ", "").Replace("　", "").Trim(),
                             StringComparison.OrdinalIgnoreCase);

        /// <summary>表头汇总值可能是「GTAW+SMAW」/「手工+机动」：逐段比对，任一段相同即视为同一项。</summary>
        private static bool SameAggregatedText(string a, string b)
        {
            if (SameText(a, b)) return true;
            foreach (var seg in (a ?? "").Split('+'))
                if (SameText(seg, b)) return true;
            foreach (var seg in (b ?? "").Split('+'))
                if (SameText(seg, a)) return true;
            return false;
        }

        private static string FirstNonEmpty(params string[] values)
        {
            foreach (var v in values) if (!Blank(v)) return v;
            return null;
        }

        /// <summary>是否手工焊（机动化程度写"手工"，或方法属焊条/钨极氩弧等手工方法）。</summary>
        private static bool IsManual(string mechanizationLevel, string methodName)
        {
            if (!Blank(mechanizationLevel))
                return SameText(mechanizationLevel, "手工") || SameText(mechanizationLevel, "半机动");
            if (Blank(methodName)) return false;
            string m = methodName.ToUpperInvariant();
            return m.Contains("SMAW") || m.Contains("GTAW") || m.Contains("焊条") || m.Contains("钨极");
        }
    }
}
