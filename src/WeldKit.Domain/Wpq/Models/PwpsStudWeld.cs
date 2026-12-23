namespace WeldKit.Domain.Wpq.Models
{
    /// <summary>
    /// 附录F 螺柱电弧焊 pWPS 的**专属**参数（与 <see cref="Pwps"/> 1:1，存 `pwps_stud_weld`）。
    ///
    /// <para>2026-11-27 与附录E（<see cref="PwpsTubeSheet"/>）同构：规程本身仍是一条 `pwps` 记录，
    /// 靠 <see cref="Pwps.IsStudWeld"/> 标识，本类只放**表G.1 没有的**栏目 ——</para>
    /// <list type="bullet">
    /// <item>底板母材 = <see cref="Pwps.BaseMetal1Grade"/> 等；螺柱材料 = <see cref="Pwps.BaseMetal2Grade"/> 等，
    /// 螺柱直径 = <see cref="Pwps.BaseMetal2OuterDiameter"/></item>
    /// <item>焊接电流/电弧电压 = <see cref="Pwps.Processes"/> 第一行（螺柱焊单道）</item>
    /// <item>预热/道间、清理、保护气种类等通用栏目 = 主表；本类不再存第二份</item>
    /// </list>
    ///
    /// <para><b>为什么不跟 <see cref="PqrStudWeld"/> 一样全</b>：F.4 的折弯/扭转/拉伸/宏观结论与
    /// F.5 的评定适用类别都是**评定做出来之后才有的结果**，pWPS 阶段不存在，存进来只会是空列。
    /// 与附录E 的做法一致 —— `pwps_tube_sheet` 只记设计要求的焊脚高度 l，实测值留在 `pqr_tube_sheet`。
    /// 本类记"拟采用"：螺柱规格、焊接时间/提升高度、焊枪与瓷环、保护气、拟做试件的螺柱数与用途。</para>
    ///
    /// <para>数值一律可空：**NULL = 未记录**，不要用 0 冒充。
    /// 保护气流量是文本（2026-11-27 全库统一口径），可存「11-15」这种范围。</para>
    /// </summary>
    public sealed class PwpsStudWeld
    {
        // === 螺柱 (F.2.2) ===
        /// <summary>螺柱长度 (mm)</summary>
        public double? StudLength { get; set; }

        /// <summary>螺柱端部形式（F.2.2：平端 / 尖头 / 其他）</summary>
        public string StudEndShape { get; set; }

        /// <summary>是否带螺纹（决定评定做扭转试验还是拉伸试验，F.4.2）</summary>
        public bool HasThread { get; set; }

        /// <summary>螺纹规格</summary>
        public string ThreadSpec { get; set; }

        // === 焊接参数 ===
        /// <summary>焊接时间 (s)</summary>
        public double? WeldingTime { get; set; }

        /// <summary>提升高度 (mm)</summary>
        public double? LiftHeight { get; set; }

        /// <summary>焊枪型号</summary>
        public string WeldingGunModel { get; set; }

        /// <summary>瓷环（保护套圈）型号</summary>
        public string FerruleModel { get; set; }

        /// <summary>保护气体</summary>
        public string ShieldingGas { get; set; }

        /// <summary>保护气体流量 —— 文本，可存「11-15」</summary>
        public string ShieldingGasFlow { get; set; }

        // === 拟做试件 (F.3) ===
        /// <summary>试件螺柱总数（标准要求 10 或 15）</summary>
        public int? TotalStudCount { get; set; }

        /// <summary>试件是否用于保温层</summary>
        public bool IsForInsulation { get; set; }
    }
}
