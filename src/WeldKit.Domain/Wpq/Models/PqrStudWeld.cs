namespace WeldKit.Domain.Wpq.Models
{
    /// <summary>
    /// 附录F 螺柱电弧焊评定的**专属**参数（与 <see cref="Pqr"/> 1:1，存 `pqr_stud_weld`）。
    ///
    /// <para>2026-11-27 起附录F 与附录E（<see cref="PqrTubeSheet"/>）同构：评定本身仍是一条
    /// `pqr` 记录，靠 <see cref="Pqr.IsStudWeld"/> 标识，本类只放**表G.2 没有的**栏目 ——</para>
    /// <list type="bullet">
    /// <item>底板母材（含类别/组别/标准/厚度）= 母材1；螺柱材料 = 母材2，螺柱直径 = 母材2 外径</item>
    /// <item>焊接电流/电弧电压 = <see cref="Pqr.Processes"/> 第一行（螺柱焊单道）</item>
    /// <item>焊后热处理 = 主表 `pwht_*`；评定结果/批准 = 主表</item>
    /// <item>本类：螺柱规格与端部形式、焊接时间/提升高度、焊枪与瓷环、保护气、试件信息，
    /// 以及 F.4 的逐项检验结论与 F.5 的适用类别</item>
    /// </list>
    ///
    /// <para>为什么检验细项这次入库（与附录E 的做法相反）：E 的检验项不是判定输入，
    /// 而 F 的折弯/扭转/拉伸/宏观结论与合格数直接是 F.4 的判定依据，阈值比对要用到。</para>
    ///
    /// <para>数值一律可空：**NULL = 未记录**，不要用 0 冒充（会被判成"小于规定值"）。
    /// 保护气流量是文本（2026-11-27 全库统一口径），可存「11-15」这种范围。</para>
    /// </summary>
    public sealed class PqrStudWeld
    {
        // === 螺柱 (F.2.2) ===
        /// <summary>螺柱长度 (mm)</summary>
        public double? StudLength { get; set; }

        /// <summary>螺柱端部形式（F.2.2：平端 / 尖头 / 其他）</summary>
        public string StudEndShape { get; set; }

        /// <summary>是否带螺纹（决定做扭转试验还是拉伸试验，F.4.2）</summary>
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

        // === 试件信息 (F.3) ===
        /// <summary>焊接螺柱总数（标准要求 10 或 15）</summary>
        public int? TotalStudCount { get; set; }

        /// <summary>是否用于保温层</summary>
        public bool IsForInsulation { get; set; }

        // === F.4.1 锤击/折弯试验 ===
        public string BendTestResult { get; set; }
        public int? BendTestPassCount { get; set; }
        public double? BendAngle { get; set; }

        // === F.4.2 扭转试验（有螺纹）===
        public string TorqueTestResult { get; set; }
        public int? TorqueTestPassCount { get; set; }
        /// <summary>各螺柱实测扭矩（JSON 数组原文）</summary>
        public string TorqueTestValues { get; set; }
        /// <summary>规定最低扭矩（表F.1 / 表F.2）</summary>
        public double? RequiredTorque { get; set; }

        // === F.4.2 拉伸试验（无螺纹）===
        public string TensileTestResult { get; set; }
        public int? TensileTestPassCount { get; set; }
        public double? MeasuredFractureStrength { get; set; }
        public double? RequiredFractureStrength { get; set; }

        // === F.4.3 宏观检验（底板非 Fe-1 时）===
        public bool MacroRequired { get; set; }
        public string MacroTestResult { get; set; }
        public int? MacroTestPassCount { get; set; }

        // === F.5 评定适用范围 ===
        /// <summary>适用于底板母材类别组合（JSON 原文）</summary>
        public string QualifiedBasePlateCategories { get; set; }
        /// <summary>适用于螺柱材料类别（JSON 原文）</summary>
        public string QualifiedStudCategories { get; set; }
    }
}
