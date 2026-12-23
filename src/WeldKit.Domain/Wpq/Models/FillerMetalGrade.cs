using System;
using System.Collections.Generic;

namespace WeldKit.Domain.Wpq.Models
{
    /// <summary>
    /// 填充金属牌号（商业牌号 → 分类代号 的翻译表）。
    /// 对应表 <c>filler_metal_grades</c>，**一行 = 一个牌号**。
    ///
    /// <para>2026-11-11 用户要求与库列对齐：类名 FillerMetalAlias → FillerMetalGrade、
    /// 属性 Alias → Grade（库列 alias 同批改名为 grade）。</para>
    ///
    /// <para><b>2026-11-16 拆成「牌号 + 标准」两层</b>：一个牌号往往对应多套标准与多个冲击试验条件 ——
    /// 例如 J507 在 GB/T 5117 里是 E5015、在 AWS A5.1 里是 E7015；冲击试验可能是
    /// 「-20℃ / 47J」与「-46℃ / 27J」两组。这些**标准级**信息放在
    /// <see cref="Standards"/>（表 <c>filler_metal_grade_standards</c>），本类只留**牌号级**属性
    /// （分类代号 / 药皮 / 焊剂 / 备注对同一牌号恒定）。</para>
    /// </summary>
    public class FillerMetalGrade
    {
        public int Id { get; set; }

        /// <summary>
        /// 商业牌号(如 J507、ER50-6、H08A+HJ431)，唯一。对应库列 <c>grade</c>。
        ///
        /// <para><b>允许为空</b>（2026-11-16 用户要求）：厂内不少焊材只有标准型号（GB/T 5117 E5015）
        /// 而没有商业牌号。留空时靠 <see cref="Standards"/> 里的标准型号识别，
        /// 唯一约束由部分索引只覆盖非空值，所以「多条没有牌号的焊材」是合法的。
        /// 展示请用 <see cref="DisplayName"/>（会自动兜底），不要去读裸的 <c>Grade</c>。</para>
        /// </summary>
        public string Grade { get; set; }

        /// <summary>分类代号(如 FeT-1-2)。**解析的唯一产出就是它**，所以新建牌号时必填</summary>
        public string ClassificationCode { get; set; }

        /// <summary>填充金属类型(焊条/焊丝/填充丝/焊丝-焊剂组合等)</summary>
        public string FillerType { get; set; }

        // === 牌号级评定属性（6.1.3.3 / 6.1.3.4；原置于分类目录，语义上属具体牌号）===
        /// <summary>药皮类型（碱性药皮/非碱性药皮等；仅焊条）。6.1.3.3 判断“碱性药皮焊条 → 非碱性药皮焊条”</summary>
        public string CoatingType { get; set; }

        /// <summary>焊剂制造方法（熔炼焊剂/烧结焊剂；仅埋弧焊焊丝-焊剂组合）。6.1.3.4 判断变更</summary>
        public string FluxMethod { get; set; }

        /// <summary>备注</summary>
        public string Remarks { get; set; }

        /// <summary>标准型号清单（标准 / 标准型号），一个牌号可有多条 —— 只用于解析与展示。</summary>
        public List<FillerMetalGradeStandard> Standards { get; set; } = new List<FillerMetalGradeStandard>();

        /// <summary>
        /// 冲击试验条件清单（试验温度 / 冲击吸收能量），一个牌号可有多组 —— 与 <see cref="Standards"/> **平级**，
        /// 不挂在某个标准型号下：冲击是熔敷金属的属性，跟按哪个标准称呼它无关。
        /// </summary>
        public List<FillerMetalGradeImpact> Impacts { get; set; } = new List<FillerMetalGradeImpact>();

        /// <summary>
        /// 列表/下拉里显示的"名字"：商业牌号 → 第一个标准型号 → 分类代号，逐级兜底。
        ///
        /// <para>商业牌号允许为空（只有标准型号的焊材），直接显示 <see cref="Grade"/> 会得到一片空白，
        /// 既选不中也认不出。取值口径与仓储的 <c>GradeListSelect.grade_display</c> 保持一致。</para>
        /// </summary>
        public string DisplayName
        {
            get
            {
                if (!string.IsNullOrWhiteSpace(Grade)) return Grade.Trim();
                string model = PrimaryStandardModel;
                if (!string.IsNullOrWhiteSpace(model)) return model;
                return ClassificationCode ?? "";
            }
        }

        /// <summary>
        /// 该牌号**全部冲击条件里的最低冲击吸收能量**（只看 &gt;0 的值；一条都没有则为 null）。
        ///
        /// <para>6.1.3.3「低冲击指标替代」用它比较：一个牌号有 -20℃/47J 与 -46℃/27J 两组时取 27J。</para>
        ///
        /// <para>⚠ 取最低值的实际效果是**偏宽松、不是偏保守**：同一牌号跨温度永远不会被判成
        /// 「指标降低」（两侧取到同一个 min），但不同牌号之间可能**漏判**补加 ——
        /// 一个 -20℃/47J 的牌号会被它自己的低温档拉低到 27J，跟真正的 27J 级焊材比就成了"相等"。
        /// 漏判由评定查询的 <c>PENDING</c>（待人工确认）行着色与人工核对兜底。
        /// 要更严就改成「按试验温度匹配同温度的值比较，匹配不到再退回最低值」（改
        /// <c>PqrApplicabilityService.EvaluateFillerRecord</c> 一处即可）。</para>
        /// </summary>
        public double? LowestImpactEnergyJ
        {
            get
            {
                double? min = null;
                if (Impacts == null) return null;
                foreach (var i in Impacts)
                {
                    if (!i.ImpactEnergyJ.HasValue || i.ImpactEnergyJ.Value <= 0) continue;
                    if (!min.HasValue || i.ImpactEnergyJ.Value < min.Value) min = i.ImpactEnergyJ.Value;
                }
                return min;
            }
        }

        /// <summary>第一个非空的标准型号（下拉显示 / 简要展示用，完整清单在 <see cref="Standards"/>）。</summary>
        public string PrimaryStandardModel
        {
            get
            {
                if (Standards == null) return null;
                foreach (var s in Standards)
                    if (!string.IsNullOrWhiteSpace(s.StandardModel)) return s.StandardModel.Trim();
                return null;
            }
        }

        /// <summary>第一个非空的标准。</summary>
        public string PrimaryStandard
        {
            get
            {
                if (Standards == null) return null;
                foreach (var s in Standards)
                    if (!string.IsNullOrWhiteSpace(s.Standard)) return s.Standard.Trim();
                return null;
            }
        }

        /// <summary>该牌号**全部标准**，按录入顺序用「、」拼接（2026-11-17，写入 pqr/pwps 的「标准」）。</summary>
        public string AllStandards => JoinStandards(s => s.Standard);

        /// <summary>该牌号**全部标准型号**，与上一条同序同分隔（2026-11-17，写入新列 standard_model）。</summary>
        public string AllStandardModels => JoinStandards(s => s.StandardModel);

        private string JoinStandards(Func<FillerMetalGradeStandard, string> pick)
        {
            if (Standards == null) return null;
            var parts = new List<string>();
            foreach (var s in Standards)
            {
                string v = pick(s);
                if (string.IsNullOrWhiteSpace(v)) continue;
                v = v.Trim();
                if (!parts.Contains(v)) parts.Add(v);
            }
            return parts.Count == 0 ? null : string.Join("、", parts);
        }

        public override string ToString()
        {
            string model = PrimaryStandardModel;
            return string.Format("{0} → {1}", DisplayName,
                string.IsNullOrWhiteSpace(model) ? ClassificationCode : model);
        }
    }
}
