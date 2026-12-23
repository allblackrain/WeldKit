using System.Collections.Generic;
using System.Linq;
using WeldKit.Domain.Wpq.Models;
using WeldKit.Domain.Wpq.Rules;
using Xunit;

namespace WeldKit.Tests
{
    /// <summary>
    /// 附录E E.5.1.1 —— 换热管与管板评定「重新评定」因素判定（a~p 共 16 条）。
    ///
    /// 重点验证三件事：
    /// 1) **方向性**：条款写的是"降低 55℃ 以上""增加超过 10%""电流改变超过 10%"，
    ///    反方向的同等变化不该判重评（预热升高、坡口深度减小都不是"接头结构改变"）；
    /// 2) **边界**：正好 10%、正好 55℃、正好 5° 都不算"超过"；
    /// 3) **缺值**：任一侧没记录 → 待确认，绝不放行成"符合"。
    /// </summary>
    public sealed class TtsRequalificationValidatorTests
    {
        private readonly TtsRequalificationValidator _v = new TtsRequalificationValidator();

        /// <summary>一条"全部对得上"的基准记录（换热管-管板，角接 + 单V）。</summary>
        private static TubeToTubeSheetPqr BaselinePqr() => new TubeToTubeSheetPqr
        {
            WeldingMethodName = "焊条电弧焊",
            MechanizationLevel = "手工",
            TubeSheetBaseMetalCategory = "Fe-1",
            TubeBaseMetalCategory = "Fe-4",
            FillerMetalClassification = "FeT-1",
            FillerMetalSpec = "φ2.5",
            MinFilletLegSizeRequired = 3.0,
            GrooveType = "单V",
            TubeHoleGrooveDepth = 2.0,
            TubeHoleGrooveAngle = 45,
            PwhtCategory = PwhtCategory.None,
            CleaningMethod = "打磨",
            CurrentType = "直流正接(DCEN)",
            PreheatTemp = 100,
            InterpassTemp = 150,
            WeldingCurrent = 120,
            WeldPosition = "5G",
            WeldingDirection = "向上",
            IsSinglePass = false,
            HasPresetFillerMetal = false,
            IsRootSelfFusion = false,
            IsTubeExpanded = false
        };

        /// <summary>
        /// 拟采用的 pWPS：表G.1 的通用栏（母材/坡口/预热/清理/位置/方向/道数）都在主表，
        /// 电流种类与电流值在 pwps_process 第一行 —— 与界面录入的落点一致。
        /// </summary>
        private static Pwps BaselineTarget() => new Pwps
        {
            JointType = "换热管-管板",
            WeldingMethodName = "焊条电弧焊",
            MechanizationLevel = "手工",
            FillerMetalClassification = "FeT-1",
            FillerMetalSpec = "φ2.5",
            PwhtCategory = PwhtCategory.None,
            BaseMetal1Category = "Fe-1",          // 管板
            BaseMetal2Category = "Fe-4",          // 换热管
            GrooveType = "单V",
            GrooveAngle = 45,
            CleaningMethod = "打磨",
            MinPreheatTemp = 100,
            MaxInterpassTemp = 150,
            FilletWeldPosition = "5G",
            WeldingDirection = "向上",
            IsSinglePassPerSide = false,
            Processes = new System.Collections.Generic.List<PwpsProcess>
            {
                new PwpsProcess { CurrentType = "直流正接(DCEN)", WeldingCurrentMin = 120 }
            }
        };

        /// <summary>附录E 专属参数：只剩表G.1 没有的 8 个几何/管孔栏目。</summary>
        private static PwpsTubeSheet BaselineTargetTs() => new PwpsTubeSheet
        {
            GrooveDepth = 2.0,
            WeldHeightL = 3.0,
            BridgeWidth = 12
        };

        private TtsRequalResult Eval(System.Action<PwpsTubeSheet> tweakTs = null,
                                    System.Action<Pwps> tweakPwps = null,
                                    System.Action<TubeToTubeSheetPqr> tweakPqr = null)
        {
            var pqr = BaselinePqr();
            var target = BaselineTarget();
            var ts = BaselineTargetTs();
            if (tweakPqr != null) tweakPqr(pqr);
            if (tweakPwps != null) tweakPwps(target);
            if (tweakTs != null) tweakTs(ts);
            return _v.Evaluate(pqr, target, ts);
        }

        private static TtsRequalItem Item(TtsRequalResult r, string code)
            => r.Items.First(i => i.Code == code);

        [Fact]
        public void Baseline_IsFullyCompliant()
        {
            var r = Eval();
            // 16 条条款，其中 b) 拆成管板 / 换热管 / 填充金属三处分别比对 → 共 18 个条目
            Assert.Equal(18, r.Items.Count);
            Assert.Equal(16, r.Items.Select(i => i.Code).Distinct().Count());
            Assert.False(r.RequiresRequalification);
            Assert.False(r.HasPending);
            // 3 条本厂不涉及（j/o/p）既不算"符合"也不算"待确认"，但要在结论里写清楚，
            // 免得用户以为系统少判了三条。
            Assert.Equal(3, r.Items.Count(i => i.Verdict == TtsRequalVerdict.NotApplicable));
            Assert.Equal("E.5.1.1 全部符合（另有 3 项本厂不涉及）", r.Summary);
            Assert.Contains("本厂不涉及", r.DetailText);
        }

        [Fact]
        public void WeldingMethodChange_RequiresRequalification()
        {
            var byMethod = Eval(tweakPwps: t => t.WeldingMethodName = "钨极气体保护焊");
            Assert.Equal(TtsRequalVerdict.Requal, Item(byMethod, "a").Verdict);

            // a) 同时管「焊接方法」与「机械化程度」
            var byMechanization = Eval(tweakPwps: t => t.MechanizationLevel = "自动");
            Assert.Equal(TtsRequalVerdict.Requal, Item(byMechanization, "a").Verdict);
        }

        [Fact]
        public void MaterialCategoryChange_RequiresRequalification()
        {
            var r = Eval(tweakPwps: t => t.BaseMetal2Category = "Fe-1");
            // b) 分三处（管板 / 换热管 / 填充金属），任一处变化即命中
            Assert.Contains(r.Items, i => i.Code == "b" && i.Verdict == TtsRequalVerdict.Requal);
            Assert.True(r.RequiresRequalification);
        }

        [Fact]
        public void WeldHeightL_OnlySmaller_RequiresRequalification()
        {
            // 条款是「焊脚尺寸减小」，加大不触发
            Assert.Equal(TtsRequalVerdict.Requal, Item(Eval(tweakTs: t => t.WeldHeightL = 2.5), "c").Verdict);
            Assert.Equal(TtsRequalVerdict.Ok, Item(Eval(tweakTs: t => t.WeldHeightL = 4.0), "c").Verdict);
        }

        [Fact]
        public void GrooveDepth_OnlyIncreaseOver10Percent_RequiresRequalification()
        {
            // 基线 2.0：+10.5% 超限；正好 +10% 与减小都不算
            Assert.Equal(TtsRequalVerdict.Requal, Item(Eval(tweakTs: t => t.GrooveDepth = 2.21), "d").Verdict);
            Assert.NotEqual(TtsRequalVerdict.Requal, Item(Eval(tweakTs: t => t.GrooveDepth = 2.20), "d").Verdict);
            Assert.NotEqual(TtsRequalVerdict.Requal, Item(Eval(tweakTs: t => t.GrooveDepth = 1.2), "d").Verdict);
        }

        [Fact]
        public void GrooveAngle_ChangeOver5Degrees_RequiresRequalification()
        {
            Assert.Equal(TtsRequalVerdict.Requal, Item(Eval(tweakPwps: t => t.GrooveAngle = 51), "d").Verdict);
            Assert.NotEqual(TtsRequalVerdict.Requal, Item(Eval(tweakPwps: t => t.GrooveAngle = 50), "d").Verdict);
        }

        [Fact]
        public void GrooveType_Change_RequiresRequalification_ButSynonymIsNot()
        {
            Assert.Equal(TtsRequalVerdict.Requal, Item(Eval(tweakPwps: t => t.GrooveType = "U形"), "d").Verdict);
            // 「单V」与「单边V形」是同一形式的两种写法（WpqTextNormalizer 归并）
            Assert.NotEqual(TtsRequalVerdict.Requal,
                Item(Eval(tweakPwps: t => t.GrooveType = "单边V形"), "d").Verdict);
        }

        [Fact]
        public void PwhtCleaningAndCurrentTypeChanges_HitTheirOwnClauses()
        {
            Assert.Equal(TtsRequalVerdict.Requal,
                Item(Eval(tweakPwps: t => t.PwhtCategory = PwhtCategory.BelowLowerTransformation), "e").Verdict);
            Assert.Equal(TtsRequalVerdict.Requal,
                Item(Eval(tweakPwps: t => t.CleaningMethod = "钢丝刷清理"), "f").Verdict);
            Assert.Equal(TtsRequalVerdict.Requal,
                Item(Eval(tweakPwps: t => t.Processes[0].CurrentType = "交流(AC)"), "g").Verdict);
        }

        [Fact]
        public void PreheatAndInterpass_OnlyOver55Degrees_RequiresRequalification()
        {
            // 预热下降 56℃ 触发，正好 55℃ 不触发；层间温度上升同理
            Assert.Equal(TtsRequalVerdict.Requal,
                Item(Eval(tweakPwps: t => t.MinPreheatTemp = 44), "h").Verdict);
            Assert.NotEqual(TtsRequalVerdict.Requal,
                Item(Eval(tweakPwps: t => t.MinPreheatTemp = 45), "h").Verdict);
            Assert.Equal(TtsRequalVerdict.Requal,
                Item(Eval(tweakPwps: t => t.MaxInterpassTemp = 206), "h").Verdict);
        }

        [Fact]
        public void FillerDiameter_OnlyIncrease_RequiresRequalification()
        {
            Assert.Equal(TtsRequalVerdict.Requal,
                Item(Eval(tweakPwps: t => t.FillerMetalSpec = "φ3.2"), "i").Verdict);
            Assert.NotEqual(TtsRequalVerdict.Requal,
                Item(Eval(tweakPwps: t => t.FillerMetalSpec = "φ2.0"), "i").Verdict);
        }

        /// <summary>
        /// j)、o)、p) 三条固定为「本厂不涉及」：pWPS 不再记录焊前胀接、
        /// 预置填充金属、根部自熔焊。**不能判成 Ok**（那是替用户下"已核对未变更"的结论），
        /// 也**不能判成 Pending**（那会让每条评定常挂 3 个待确认，等于假装漏填）。
        /// </summary>
        [Fact]
        public void LocalScopeFactors_AreNotApplicable_NeitherOkNorPending()
        {
            var r = Eval();
            foreach (var code in new[] { "j", "o", "p" })
            {
                var item = Item(r, code);
                Assert.Equal(TtsRequalVerdict.NotApplicable, item.Verdict);
                Assert.Contains("本厂不涉及", item.Detail);
            }
        }

        [Fact]
        public void PassTypeChange_RequiresRequalification()
        {
            var r = Eval(tweakPwps: t => t.IsSinglePassPerSide = true);
            Assert.Equal(TtsRequalVerdict.Requal, Item(r, "k").Verdict);
        }

        [Fact]
        public void Current_OnlyChangeOver10Percent_RequiresRequalification()
        {
            Assert.Equal(TtsRequalVerdict.Requal,
                Item(Eval(tweakPwps: t => t.Processes[0].WeldingCurrentMin = 133), "l").Verdict);   // +10.8%
            Assert.NotEqual(TtsRequalVerdict.Requal,
                Item(Eval(tweakPwps: t => t.Processes[0].WeldingCurrentMin = 130), "l").Verdict);   // +8.3%
        }

        [Fact]
        public void WeldingDirection_ChangeOnlyMattersForManualWelding()
        {
            Assert.Equal(TtsRequalVerdict.Requal,
                Item(Eval(tweakPwps: t => t.WeldingDirection = "向下"), "m").Verdict);

            // 自动焊不判方向
            var auto = Eval(tweakPwps: t =>
            {
                t.MechanizationLevel = "自动";
                t.WeldingDirection = "向下";
            });
            Assert.Equal(TtsRequalVerdict.Ok, Item(auto, "m").Verdict);
        }

        [Fact]
        public void WeldPositionChange_RequiresRequalification()
        {
            var r = Eval(tweakPwps: t => t.FilletWeldPosition = "6G");
            Assert.Equal(TtsRequalVerdict.Requal, Item(r, "n").Verdict);
        }

        [Fact]
        public void MissingTargetValue_IsPending_NotOk()
        {
            // 目标没记预热温度：不能当"没变"，也不能当"需重评"
            var r = Eval(tweakPwps: t => t.MinPreheatTemp = null);
            Assert.Equal(TtsRequalVerdict.Pending, Item(r, "h").Verdict);
            Assert.True(r.HasPending);
            Assert.False(r.RequiresRequalification);

            // 「单面焊双面成型」标志没记，同样只能待确认
            Assert.Equal(TtsRequalVerdict.Pending,
                Item(Eval(tweakPwps: t => t.IsSinglePassPerSide = null), "k").Verdict);
        }

        [Fact]
        public void Summary_ListsEveryHitClause_AndNullTargetGivesEmptyResult()
        {
            var r = Eval(tweakPwps: t =>
            {
                t.FilletWeldPosition = "6G";
                t.CleaningMethod = "不清理";
            });
            Assert.Contains("n)", r.Summary);
            Assert.Contains("f)", r.Summary);
            Assert.Contains("需重新评定", r.Summary);

            // 没有目标 pWPS 就没有可比项
            var empty = _v.Evaluate(BaselinePqr(), null, null);
            Assert.Empty(empty.Items);
            Assert.False(empty.RequiresRequalification);
        }
    }
}
