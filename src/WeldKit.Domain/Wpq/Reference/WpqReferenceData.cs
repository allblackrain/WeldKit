using System.Collections.Generic;
using WeldKit.Domain.Wpq.Models;

namespace WeldKit.Domain.Wpq.Reference
{
    /// <summary>
    /// 参考数据目录（焊后热处理状态 / 焊接位置 / 保护气体）——**这里是唯一来源**。
    ///
    /// 三处共用这一份定义，避免"种子里一份、界面里一份、显示里一份"各写一遍：
    /// · 建库播种：`WpqSchema` 直接遍历这些列表写库；
    /// · 界面下拉：优先读库（可在库里增删停用），库读不到时回退到本目录；
    /// · 列表显示：热处理状态名取本目录的 <see cref="PwhtStateDef.ShortName"/>，与库里 `pwht_states.short_name` 一致。
    ///
    /// 注意：这些是**参考数据**，不是外键。PQR/pWPS 仍按值存快照（`pwht_category` 存代码、
    /// 位置与气体存文本），因为评定记录是历史事实——五年后改了显示名，旧评定仍应显示当年那个值。
    /// </summary>
    public static class WpqReferenceData
    {
        /// <summary>焊后热处理状态（对应 NB/T 47014-2023 5.1.4 的六种，代码即 `pwht_category` 的取值）。</summary>
        /// <remarks>
        /// 短名统一取 <see cref="PwhtLabels.ShortName"/>（2026-11-13 用户定名），
        /// 不在这里另抄一份字面量 —— 否则界面里一份、报告里一份，改名必然不同步。
        /// 长名（Name）保留标准表述，供报告/详情展开说明用。
        /// </remarks>
        public static IReadOnlyList<PwhtStateDef> PwhtStates { get; } = new List<PwhtStateDef>
        {
            new PwhtStateDef(0, "不进行焊后热处理", PwhtLabels.ShortName(PwhtCategory.None), "焊态使用"),
            new PwhtStateDef(1, "低于下转变温度进行焊后热处理", PwhtLabels.ShortName(PwhtCategory.BelowLowerTransformation), "消除应力退火等"),
            new PwhtStateDef(2, "高于上转变温度进行焊后热处理", PwhtLabels.ShortName(PwhtCategory.AboveUpperTransformation), "如正火"),
            new PwhtStateDef(3, "先高于上转变温度、而后低于下转变温度进行", PwhtLabels.ShortName(PwhtCategory.AboveThenBelow), "正火或淬火后回火"),
            new PwhtStateDef(4, "在上下转变温度之间进行焊后热处理", PwhtLabels.ShortName(PwhtCategory.BetweenTemperatures), ""),
            new PwhtStateDef(5, "在规定的温度范围内进行焊后热处理", PwhtLabels.ShortName(PwhtCategory.SpecifiedRange), "非铁基金属"),
            new PwhtStateDef(6, "固溶热处理", PwhtLabels.ShortName(PwhtCategory.SolutionAnnealing), "不锈钢加热到固溶温度后快冷")
        };

        /// <summary>焊接位置（`Group` 决定出现在哪个下拉：对接 / 角接 / 管板）。</summary>
        public static IReadOnlyList<WeldPositionDef> WeldPositions { get; } = new List<WeldPositionDef>
        {
            new WeldPositionDef("1G", "平焊", "对接", 10),
            new WeldPositionDef("2G", "横焊", "对接", 20),
            new WeldPositionDef("3G", "立焊", "对接", 30),
            new WeldPositionDef("4G", "仰焊", "对接", 40),
            new WeldPositionDef("5G", "水平固定（管）", "管板", 50, "换热管与管板常用"),
            new WeldPositionDef("6G", "45°固定（管）", "管板", 60, "换热管与管板常用"),
            new WeldPositionDef("1F", "平角焊", "角接", 70),
            new WeldPositionDef("2F", "横角焊", "角接", 80),
            new WeldPositionDef("3F", "立角焊", "角接", 90),
            new WeldPositionDef("4F", "仰角焊", "角接", 100),
            new WeldPositionDef("5F", "仰角焊（管板）", "角接", 110, "沿用写法，保留以兼容历史录入")
        };

        /// <summary>坡口形式（`Code` 即录入文本；界面下拉可编辑，允许补充非标准写法）。</summary>
        public static IReadOnlyList<GrooveTypeDef> GrooveTypes { get; } = new List<GrooveTypeDef>
        {
            new GrooveTypeDef("I形", "不开坡口"),
            new GrooveTypeDef("V形", ""),
            new GrooveTypeDef("单边V形", ""),
            new GrooveTypeDef("X形", "双面V形"),
            new GrooveTypeDef("U形", ""),
            new GrooveTypeDef("双U形", ""),
            new GrooveTypeDef("J形", ""),
            new GrooveTypeDef("K形", "")
        };

        /// <summary>保护气体（`Code` 即录入时写进 PQR/pWPS 的文本，归一化后与之一致）。</summary>
        public static IReadOnlyList<ShieldingGasDef> ShieldingGases { get; } = new List<ShieldingGasDef>
        {
            new ShieldingGasDef("Ar", "氩气", "单一", "GB/T 4842"),
            new ShieldingGasDef("He", "氦气", "单一", ""),
            new ShieldingGasDef("CO2", "二氧化碳", "单一", "GB/T 6052"),
            new ShieldingGasDef("O2", "氧气", "单一", "GB/T 3863"),
            new ShieldingGasDef("N2", "氮气", "单一", "GB/T 3864"),
            new ShieldingGasDef("H2", "氢气", "单一", "GB/T 3634"),
            new ShieldingGasDef("Ar+CO2", "氩气+二氧化碳", "混合", "GB/T 39255"),
            new ShieldingGasDef("Ar+O2", "氩气+氧气", "混合", "GB/T 39255"),
            new ShieldingGasDef("Ar+He", "氩气+氦气", "混合", "GB/T 39255")
        };
    }

    /// <summary>焊后热处理状态。</summary>
    public sealed class PwhtStateDef
    {
        public PwhtStateDef(int code, string name, string shortName, string note)
        {
            Code = code; Name = name; ShortName = shortName; Note = note;
        }

        /// <summary>代码 = `pqr/pwps.pwht_category` 的取值（0~5）。</summary>
        public int Code { get; private set; }
        /// <summary>标准表述（长）。</summary>
        public string Name { get; private set; }
        /// <summary>下拉与列表用的短名。</summary>
        public string ShortName { get; private set; }
        public string Note { get; private set; }
    }

    /// <summary>焊接位置。</summary>
    public sealed class WeldPositionDef
    {
        public WeldPositionDef(string code, string name, string group, int sortNo, string note = null)
        {
            Code = code; Name = name; Group = group; SortNo = sortNo; Note = note;
        }

        /// <summary>位置代号（1G / 2G …），即录入的文本值。</summary>
        public string Code { get; private set; }
        /// <summary>中文名（平焊 / 横焊 …）。</summary>
        public string Name { get; private set; }
        /// <summary>适用接头：对接 / 角接 / 管板。</summary>
        public string Group { get; private set; }
        public int SortNo { get; private set; }
        public string Note { get; private set; }
    }

    /// <summary>坡口形式。</summary>
    public sealed class GrooveTypeDef
    {
        public GrooveTypeDef(string code, string name)
        {
            Code = code; Name = name;
        }

        /// <summary>坡口形式（V形 / 单边V形 / X形…），即录入的文本值。</summary>
        public string Code { get; private set; }
        /// <summary>补充说明（可空）。</summary>
        public string Name { get; private set; }
    }

    /// <summary>保护气体。</summary>
    public sealed class ShieldingGasDef
    {
        public ShieldingGasDef(string code, string name, string kind, string standard)
        {
            Code = code; Name = name; Kind = kind; Standard = standard;
        }

        /// <summary>气体代号（Ar / CO2 / Ar+CO2），即录入的文本值。</summary>
        public string Code { get; private set; }
        public string Name { get; private set; }
        /// <summary>单一 / 混合。</summary>
        public string Kind { get; private set; }
        public string Standard { get; private set; }
    }
}
