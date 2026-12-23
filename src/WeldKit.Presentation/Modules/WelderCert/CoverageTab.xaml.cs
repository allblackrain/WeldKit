using System;
using System.Text;
using System.Windows.Controls;

namespace WeldKit.Presentation.Modules.WelderCert
{
    /// <summary>
    /// 覆盖规则速查 —— 复刻原 TSG Z6002 参考实现 的 <c>Forms/MainForm.cs</c> 中
    /// <c>#region 覆盖规则</c> / <c>LoadCoverageRules()</c>（panelCoverageMain → tabCoverageInner）。
    ///
    /// 内层 5 个子页：位置覆盖(表A-6) / 材料覆盖(A4.3.2) / 厚度覆盖(表A-7) /
    /// 外径覆盖(表A-8、表A-9) / 堆焊覆盖(表A-12)，各页一个只读多行文本框。
    ///
    /// 文本排版逐行照抄原版运行期逻辑（<c>LoadCoverageRules()</c> 的硬编码文案）。
    /// **纯静态条文展示**：原版另有的 4 张「覆盖规则表」两版都是空表、从未参与判定，
    /// 2026-11-26 已删除（判定实际走 <c>CoverageRuleService</c>）。
    /// </summary>
    public partial class CoverageTab : UserControl
    {
        public CoverageTab()
        {
            InitializeComponent();
            LoadCoverageRules();
        }

        /// <summary>填充 5 个覆盖规则文本框（对应原版 LoadCoverageRules）。</summary>
        private void LoadCoverageRules()
        {
            // ==================== 位置覆盖 ====================
            var posSb = new StringBuilder();
            posSb.AppendLine("═══════════════════════════════════════════════════════════");
            posSb.AppendLine("  表A-6 试件适用焊件焊缝和焊件位置（TSG Z6002-2026）");
            posSb.AppendLine("═══════════════════════════════════════════════════════════");
            posSb.AppendLine();

            posSb.AppendLine("【板材对接焊缝试件】");
            posSb.AppendLine("  1G → 对接:平; 角焊缝:平");
            posSb.AppendLine("  2G → 对接:平、横; 角焊缝:平、横");
            posSb.AppendLine("  3G → 对接:平、立; 角焊缝:平、横、立");
            posSb.AppendLine("  4G → 对接:平、仰; 角焊缝:平、横、仰");
            posSb.AppendLine();

            posSb.AppendLine("【管材对接焊缝试件】");
            posSb.AppendLine("  1G → 对接:平; 角焊缝:平");
            posSb.AppendLine("  2G → 对接:平、横; 角焊缝:平、横; 管板:2FRG、2FG");
            posSb.AppendLine("  5G → 对接:平、立、仰; 角焊缝:平、立、仰; 管板:5FG、2FRG、2FG");
            posSb.AppendLine("  5GX → 对接:平、立向下、仰; 角焊缝:平、立向下、仰");
            posSb.AppendLine("  6G → 对接:平、横、立、仰; 角焊缝:平、横、立、仰; 管板:所有位置");
            posSb.AppendLine("  6GX → 对接:平、立向下、横、仰; 角焊缝:平、立向下、横、仰");
            posSb.AppendLine();

            posSb.AppendLine("【管板角接头试件】");
            posSb.AppendLine("  2FG → 角焊缝:平、横; 管板:2FG");
            posSb.AppendLine("  2FRG → 角焊缝:平、横; 管板:2FRG、2FG");
            posSb.AppendLine("  4FG → 角焊缝:平、横、仰; 管板:4FG、2FG");
            posSb.AppendLine("  5FG → 角焊缝:平、横、立、仰; 管板:5FG、2FRG、2FG");
            posSb.AppendLine("  6FG → 角焊缝:平、横、立、仰; 管板:所有位置");
            posSb.AppendLine();

            posSb.AppendLine("【板材角焊缝试件】");
            posSb.AppendLine("  1F → 角焊缝:平 (注:管外径≥76mm)");
            posSb.AppendLine("  2F → 角焊缝:平、横 (注:管外径≥76mm)");
            posSb.AppendLine("  3F → 角焊缝:平、横、立 (注:管外径≥76mm)");
            posSb.AppendLine("  4F → 角焊缝:平、横、仰 (注:管外径≥76mm)");
            posSb.AppendLine();

            posSb.AppendLine("【管材角焊缝试件】");
            posSb.AppendLine("  1F → 角焊缝:平");
            posSb.AppendLine("  2F → 角焊缝:平、横");
            posSb.AppendLine("  2FR → 角焊缝:平、横");
            posSb.AppendLine("  4F → 角焊缝:平、横、仰");
            posSb.AppendLine("  5F → 角焊缝:平、横、立、仰");
            posSb.AppendLine();
            posSb.AppendLine("注A-1: \"立\"表示向上立焊; \"立向下\"表示向下立焊");
            posSb.AppendLine("注A-2: 手工焊板材对接→管材对接时，管外径≥76mm");
            posSb.AppendLine("注A-3: 手工焊板材角焊缝→管材角焊缝时，管外径≥76mm");
            posSb.AppendLine("注A-4: 管材向下焊试件");

            txtCovPosition.Text = posSb.ToString();

            // ==================== 材料覆盖 ====================
            var matSb = new StringBuilder();
            matSb.AppendLine("═══════════════════════════════════════════════════════════");
            matSb.AppendLine("  金属材料类别覆盖规则（TSG Z6002-2026 A4.3.2条）");
            matSb.AppendLine("═══════════════════════════════════════════════════════════");
            matSb.AppendLine();
            matSb.AppendLine("【手工焊焊工 - 钢】");
            matSb.AppendLine("  • 考FeⅠ/FeⅡ/FeⅢ中任一类 → 覆盖FeⅠ/FeⅡ/FeⅢ中任一类");
            matSb.AppendLine("  • 考FeⅣ → 覆盖FeⅣ及FeⅣ与FeⅠ/FeⅡ/FeⅢ异种钢");
            matSb.AppendLine();
            matSb.AppendLine("【手工焊焊工 - 铜与铜合金】");
            matSb.AppendLine("  • 考某类别 → 覆盖该类别其他牌号");
            matSb.AppendLine();
            matSb.AppendLine("【手工焊焊工 - 镍与镍合金、铝与铝合金、钛与钛合金】");
            matSb.AppendLine("  • 考某种类中某类别 → 覆盖该种类各类别其他牌号");
            matSb.AppendLine("  • 镍与镍合金试件母材可用奥氏体不锈钢代替");
            matSb.AppendLine("  • 考镍合金 → 与FeⅠ~FeⅣ异种材料焊接(用镍合金填充金属)不需重考");
            matSb.AppendLine();
            matSb.AppendLine("【手工焊焊工 - 锆与锆合金】");
            matSb.AppendLine("  • 考ZrⅠ → 仅覆盖ZrⅠ");
            matSb.AppendLine("  • 考ZrⅡ → 覆盖ZrⅠ和ZrⅡ");
            matSb.AppendLine();
            matSb.AppendLine("【焊机操作工】");
            matSb.AppendLine("  • 考某种类中某类别 → 覆盖任一种类中各类别");
            matSb.AppendLine("  • 镍与镍合金试件母材可用奥氏体不锈钢代替");

            txtCovMaterial.Text = matSb.ToString();

            // ==================== 厚度覆盖 ====================
            var thickSb = new StringBuilder();
            thickSb.AppendLine("═══════════════════════════════════════════════════════════");
            thickSb.AppendLine("  焊缝金属厚度覆盖规则（TSG Z6002-2026 A4.3.7条）");
            thickSb.AppendLine("═══════════════════════════════════════════════════════════");
            thickSb.AppendLine();
            thickSb.AppendLine("【手工焊焊工 - 对接焊缝试件】");
            thickSb.AppendLine("  表A-7:");
            thickSb.AppendLine("  ┌─────────────┬─────────────┬─────────────┐");
            thickSb.AppendLine("  │ 试件厚度T   │ 最小值      │ 最大值      │");
            thickSb.AppendLine("  ├─────────────┼─────────────┼─────────────┤");
            thickSb.AppendLine("  │ T < 12mm    │ 不限        │ 2t          │");
            thickSb.AppendLine("  │ T ≥ 12mm    │ 不限        │ 不限        │");
            thickSb.AppendLine("  │ (t≥12,≥3层) │             │             │");
            thickSb.AppendLine("  └─────────────┴─────────────┴─────────────┘");
            thickSb.AppendLine();
            thickSb.AppendLine("  注: t = 每名焊工每种焊接方法在试件上的对接焊缝金属厚度(余高不计)");
            thickSb.AppendLine();
            thickSb.AppendLine("【气焊手工焊焊工】");
            thickSb.AppendLine("  适用焊件母材和焊缝金属厚度 ≤ 试件母材和焊缝金属厚度");
            thickSb.AppendLine();
            thickSb.AppendLine("【焊机操作工】");
            thickSb.AppendLine("  母材厚度T由考试机构自定");
            thickSb.AppendLine("  适用焊件焊缝金属厚度: 不限");

            txtCovThickness.Text = thickSb.ToString();

            // ==================== 外径覆盖 ====================
            var diamSb = new StringBuilder();
            diamSb.AppendLine("═══════════════════════════════════════════════════════════");
            diamSb.AppendLine("  管材外径覆盖规则（TSG Z6002-2026 A4.3.8条）");
            diamSb.AppendLine("═══════════════════════════════════════════════════════════");
            diamSb.AppendLine();
            diamSb.AppendLine("【手工焊焊工 - 管材对接焊缝试件】");
            diamSb.AppendLine("  表A-8:");
            diamSb.AppendLine("  ┌────────┬───────┬──────┐");
            diamSb.AppendLine("  │ 试件外径D      │ 最小值       │ 最大值     │");
            diamSb.AppendLine("  ├────────┼───────┼──────┤");
            diamSb.AppendLine("  │ D < 25mm       │ D            │ 不限       │");
            diamSb.AppendLine("  │ 25≤D < 76     │ 25           │ 不限       │");
            diamSb.AppendLine("  │ D ≥ 76mm      │ 76           │ 不限       │");
            diamSb.AppendLine("  │ D ≥ 300(向下) │ 76           │ 不限       │");
            diamSb.AppendLine("  └────────┴───────┴──────┘");
            diamSb.AppendLine();
            diamSb.AppendLine("【手工焊焊工 - 管板角接头试件】");
            diamSb.AppendLine("  表A-9:");
            diamSb.AppendLine("  ┌─────────────┬─────────────┬─────────────┬─────────────┐");
            diamSb.AppendLine("  │ 试件管外径D │ 管外径范围  │ 管壁厚度    │ 焊缝厚度    │");
            diamSb.AppendLine("  ├─────────────┼─────────────┼─────────────┼─────────────┤");
            diamSb.AppendLine("  │ D < 25mm    │ D~不限      │ 不限        │ S₀<12: 2t   │");
            diamSb.AppendLine("  │ 25≤D < 76   │ 25~不限     │ 不限        │ S₀≥12: 不限 │");
            diamSb.AppendLine("  │ D ≥ 76mm    │ 76~不限     │ 不限        │ (t≥12,≥3层) │");
            diamSb.AppendLine("  └─────────────┴─────────────┴─────────────┴─────────────┘");
            diamSb.AppendLine();
            diamSb.AppendLine("【焊机操作工】");
            diamSb.AppendLine("  管外径由考试机构自定");
            diamSb.AppendLine("  适用焊件管材对接/管板角接头外径: 不限");

            txtCovDiameter.Text = diamSb.ToString();

            // ==================== 堆焊覆盖 ====================
            var stackSb = new StringBuilder();
            stackSb.AppendLine("═══════════════════════════════════════════════════════════");
            stackSb.AppendLine("  堆焊覆盖规则（TSG Z6002-2026 A4.3.10条）");
            stackSb.AppendLine("═══════════════════════════════════════════════════════════");
            stackSb.AppendLine();
            stackSb.AppendLine("【堆焊试件适用焊件母材厚度范围】");
            stackSb.AppendLine("  表A-12:");
            stackSb.AppendLine("  ┌─────────────┬─────────────┬─────────────┐");
            stackSb.AppendLine("  │ 试件厚度T   │ 最小值      │ 最大值      │");
            stackSb.AppendLine("  ├─────────────┼─────────────┼─────────────┤");
            stackSb.AppendLine("  │ T < 25mm    │ T           │ 不限        │");
            stackSb.AppendLine("  │ T ≥ 25mm    │ 25          │ 不限        │");
            stackSb.AppendLine("  └─────────────┴─────────────┴─────────────┘");
            stackSb.AppendLine();
            stackSb.AppendLine("【其他规定】");
            stackSb.AppendLine("  • 堆焊层厚度: 不限");
            stackSb.AppendLine("  • 各种焊接方法的实际操作技能考试规定也适用于堆焊");
            stackSb.AppendLine("  • 焊接不锈钢复合钢复层及过渡焊缝→应取得耐蚀堆焊资格");
            stackSb.AppendLine("  • 镍及镍合金/不锈钢对接试件(12≤T≤25)→适用堆焊母材厚度不限");
            stackSb.AppendLine();
            stackSb.AppendLine("【堆焊代号标识】");
            stackSb.AppendLine("  • 耐蚀堆焊: 焊接方法+NS+试件母材厚度");
            stackSb.AppendLine("  • 耐磨堆焊: 焊接方法+NM+试件母材厚度");

            txtCovStack.Text = stackSb.ToString();
        }
    }
}
