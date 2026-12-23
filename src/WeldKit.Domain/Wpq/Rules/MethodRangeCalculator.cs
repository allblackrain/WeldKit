using WeldKit.Domain.Wpq.Models;

namespace WeldKit.Domain.Wpq.Rules
{
    /// <summary>
    /// 「每种焊接方法的厚度覆盖范围」的**唯一计算入口**（2026-11-06 抽出）。
    ///
    /// <para>2026-11-09 起 PQR 与 pWPS 适用范围逻辑统一：这两个方法退化为薄包装，
    /// 实际算法在 <see cref="WpqApplicabilityCalculator.ForMethod"/> 只写一次。
    /// 母材厚度范围由 T 与评定条件决定，焊缝金属范围由该行自己的 t 决定；
    /// 下方汇总行取同一个母材范围（<see cref="WpqApplicabilityCalculator.Overall"/>）。</para>
    ///
    /// <para>不适用时返回 null（附录E 走 E.5.1.2、缺母材厚度、缺焊缝金属厚度），
    /// 调用方保持该行原值，不要写成 0。</para>
    /// </summary>
    public static class MethodRangeCalculator
    {
        /// <summary>PQR 侧的逐方法范围。</summary>
        public static QualificationRange ForPqr(Pqr pqr, double weldMetalThickness,
            string weldingMethodName, string cladLayerSide = null)
            => WpqApplicabilityCalculator.ForMethod(
                WpqRangeInput.FromPqr(pqr), weldMetalThickness, weldingMethodName, cladLayerSide);

        /// <summary>pWPS 侧的逐方法范围（与 PQR 同一套算法，只换模型来源）。</summary>
        public static QualificationRange ForPwps(Pwps pwps, double weldMetalThickness,
            string weldingMethodName, string cladLayerSide = null)
            => WpqApplicabilityCalculator.ForMethod(
                WpqRangeInput.FromPwps(pwps), weldMetalThickness, weldingMethodName, cladLayerSide);
    }
}
