namespace WeldKit.Domain.Wpq.Models
{
    /// <summary>
    /// 焊后热处理类别 - 按NB/T 47014-2023 5.1.4
    /// </summary>
    public enum PwhtCategory
    {
        /// <summary>不进行焊后热处理</summary>
        None = 0,
        /// <summary>低于下转变温度进行焊后热处理</summary>
        BelowLowerTransformation = 1,
        /// <summary>高于上转变温度进行焊后热处理(如正火)</summary>
        AboveUpperTransformation = 2,
        /// <summary>先在高于上转变温度,而后在低于下转变温度进行(正火或淬火后回火)</summary>
        AboveThenBelow = 3,
        /// <summary>在上下转变温度之间进行焊后热处理</summary>
        BetweenTemperatures = 4,
        /// <summary>在规定的温度范围内进行焊后热处理 (非铁基金属)</summary>
        SpecifiedRange = 5,
        /// <summary>固溶热处理（不锈钢：加热到固溶温度后快冷）</summary>
        SolutionAnnealing = 6
    }

    /// <summary>
    /// 6.1.5.2 豁免口径：「试件经高于上转变温度的焊后热处理」。
    ///
    /// <para>2026-11-13 修：原先各调用方都写成 <c>== PwhtCategory.AboveUpperTransformation</c>，
    /// 而界面的热处理下拉在 2026-11 新增了独立的「固溶处理」(6) 选项，
    /// 于是奥氏体接头选固溶处理后拿不到豁免，母材厚度下限被错误收紧到 min(T,16)（T≥6 时），
    /// 查询侧表现为「明明做过固溶，薄板却查不到这条评定」。</para>
    ///
    /// <para>固溶处理（加热到固溶温度后快冷）同样是把接头加热到上转变温度以上，
    /// 与「高于上转变温度进行焊后热处理」属同一豁免类别。</para>
    ///
    /// <para>2026-11-13 用户定：<c>AboveThenBelow(3)</c>（先高于上转变温度、而后低于下转变温度，
    /// 即正火+回火）也要算「经高于上转变温度」—— 这种工艺的第一段同样加热到了上转变温度以上。
    /// 原先未纳入，下限被多收紧一档（T=20 时 16 而不是 5）。</para>
    /// </summary>
    public static class PwhtCategoryExtensions
    {
        /// <summary>是否属于「经高于上转变温度的焊后热处理」（6.1.5.2 的豁免情形之一）。</summary>
        public static bool IsAboveUpperTransformation(this PwhtCategory category)
        {
            return category == PwhtCategory.AboveUpperTransformation   // 2 高于上转变温度(正火)
                || category == PwhtCategory.AboveThenBelow             // 3 先高后低(正火+回火)
                || category == PwhtCategory.SolutionAnnealing;         // 6 固溶处理
        }
    }

    /// <summary>
    /// 热处理状态的**显示名唯一来源**（2026-11-13 用户定名）。
    ///
    /// <para>下拉（参考数据 `pwht_states.short_name`）、列表、详情卡、报告、查询条件摘要
    /// 全部调这里，不要在各自的文件里再写一套 switch —— 原先 4 处各写一份，
    /// 改名时必然漏掉一两处（查询条件那份还漏了「固溶处理」这一项）。</para>
    /// </summary>
    public static class PwhtLabels
    {
        /// <summary>下拉/列表显示的短名。</summary>
        public static string ShortName(PwhtCategory category)
        {
            switch (category)
            {
                case PwhtCategory.BelowLowerTransformation: return "低于下转变温度(消应力)";
                case PwhtCategory.AboveUpperTransformation: return "高于上转变温度(正火)";
                case PwhtCategory.AboveThenBelow: return "先高于上，后低于下(正火+回火)";
                case PwhtCategory.BetweenTemperatures: return "上下转变温度之间";
                case PwhtCategory.SpecifiedRange: return "规定温度范围(非铁基)";
                case PwhtCategory.SolutionAnnealing: return "固溶热处理";
                default: return "不热处理";
            }
        }

        /// <summary>按代码取短名；库里的代码超出枚举时返回占位符，不静默当成"不热处理"。</summary>
        public static string ShortName(int code)
        {
            return System.Enum.IsDefined(typeof(PwhtCategory), code)
                ? ShortName((PwhtCategory)code)
                : "—";
        }
    }

    /// <summary>
    /// 焊后热处理记录
    /// </summary>
    public class PwhtRecord
    {
        public int Id { get; set; }
        public PwhtCategory Category { get; set; }
        /// <summary>保温温度 ℃</summary>
        public double? SoakTemperature { get; set; }
        /// <summary>保温时间 h</summary>
        public double? SoakTime { get; set; }
        /// <summary>升温速率 ℃/h</summary>
        public double? HeatingRate { get; set; }
        /// <summary>冷却方式</summary>
        public string CoolingMethod { get; set; }
        /// <summary>备注</summary>
        public string Remarks { get; set; }

        public string GetCategoryName()
        {
            return PwhtLabels.ShortName(Category);
        }
    }
}
