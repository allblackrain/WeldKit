using WeldKit.Domain.Wpq.Models;

namespace WeldKit.Domain.Wpq.Rules
{
    /// <summary>
    /// 场景字段归一（2026-11-13 用户要求）：**不属于当前场景的字段一律清空**。
    ///
    /// <para>
    /// 四个场景各有专属列：不锈钢-钢复合板（附录D）、耐蚀堆焊（第7章）、
    /// 带堆焊隔离层（附录C）、换热管-管板（附录E，子表）。
    /// 表单是「勾选驱动」的 —— 先勾上填一遍、再取消勾选保存，界面上那些格子已经不见了，
    /// 模型里却还留着上一次的值，会原样写回库：报告里打印出与本次评定无关的覆层/堆焊数据，
    /// 适用性查询也会拿它当真实输入。所以保存前统一过一遍这里。
    /// </para>
    ///
    /// <para>
    /// 清成「未记录」的形态是有讲究的：数值 <c>null</c>、字符串 <c>null</c>、布尔 <c>false</c>，
    /// **不是** 0 —— 0 在厚度范围里有「不限」的含义，两者不能混。
    /// <c>WeldOrder</c> 于 2026-11-13 改为非复合板一律 <c>null</c>（用户要求「对焊时不该填值」），
    /// 不再写「先焊基层」这个看似记录过的默认值。
    /// 附录E 的子表不在这里处理：仓储的覆盖式保存已经做到「非附录E 直接 DELETE」。
    /// </para>
    /// </summary>
    public static class ScenarioFieldNormalizer
    {
        // ==================== PQR ====================

        public static void Apply(Pqr p)
        {
            if (p == null) return;

            bool surfacing = p.JointType == "堆焊";
            bool clad = p.IsCladPlate && !surfacing && !p.IsTubeSheet;
            bool buttering = !surfacing && !p.IsTubeSheet && p.JointVariant == "带堆焊隔离层";

            // 母材2：堆焊只有基层一个母材；牌号空 = 未记录（不要保留上一次编辑的旧值）
            if (surfacing || string.IsNullOrWhiteSpace(p.BaseMetal2Grade))
                ClearBaseMetal2(p);

            // ---------- 附录E 留在主表上的四列 ----------
            // 换热管与管板的连接方式/管孔清理/金属插入物只在附录E 成立；
            // 子表 pqr_tube_sheet 由仓储覆盖式保存（非 E 直接 DELETE），主表这四列得自己清。
            if (!p.IsTubeSheet)
            {
                p.TubeToTubesheetConnection = null;
                p.TubeToTubesheetCleaning = null;
                p.HasMetalInsert = false;
                p.MetalInsertShapeSize = null;
            }

            // ---------- 附录D 复合板 ----------
            // 2026-11-13 用户要求：weld_order 不该在对焊时填值 —— 非复合板一律 NULL
            // （原实现给的是 "先焊基层" 这个默认值，报告里会以为记录过焊接顺序）。
            if (!clad)
            {
                p.CladStrengthParticipates = false;
                p.WeldOrder = null;
                p.QualifiedCladThicknessMin = null;
                p.QualifiedCladThicknessMax = null;
                p.QualifiedCladWeldMetalThicknessMin = null;
                p.QualifiedCladWeldMetalThicknessMax = null;
            }

            // ---------- 附录C 带堆焊隔离层 ----------
            // 2026-11-13：隔离层方法/填充金属/热输入、后续焊缝热输入 已从模型删除，不再清理。
            if (!buttering)
            {
                p.ButteringThickness = 0;
                p.ButteringPwhtRequired = false;
                p.ButteringPwhtTemperature = null;
                p.ButteringPwhtHoldTime = null;
                p.QualifiedButteringThicknessMin = null;

                p.SubsequentWeldMethodId = 0;
                p.SubsequentWeldMethodName = null;
                p.SubsequentFillerMetalId = 0;
                p.SubsequentFillerMetalGrade = null;
                p.SubsequentFillerMetalClassification = null;
                p.SubsequentWeldMetalThickness = 0;
                p.SubsequentWeldPosition = null;
            }

            // ---------- 两场景共用的「评定最小厚度 b」 ----------
            // 复合板 D.2.3 a) 与堆焊 7.3.2 共用 surfacing_min_thickness 这一列，
            // 两个场景都不成立时它没有意义（化学成分报告编号列已于 2026-11-13 删除）。
            if (!clad && !surfacing)
            {
                p.SurfacingMinThickness = null;
                p.QualifiedSurfacingThicknessMin = null;
            }
        }

        // ==================== pWPS ====================

        public static void Apply(Pwps p)
        {
            if (p == null) return;

            bool surfacing = p.JointType == "堆焊";
            bool clad = p.IsCladPlate && !surfacing && !p.IsTubeSheet;
            bool buttering = !surfacing && !p.IsTubeSheet && p.JointVariant == "带堆焊隔离层";

            if (surfacing || string.IsNullOrWhiteSpace(p.BaseMetal2Grade))
                ClearBaseMetal2(p);

            if (!p.IsTubeSheet)
            {
                p.TubeToTubesheetConnection = null;
                p.TubeToTubesheetCleaning = null;
                p.HasMetalInsert = false;
                p.MetalInsertShapeSize = null;
            }

            if (!clad)
            {
                p.CladStrengthParticipates = false;
                p.WeldOrder = null;      // 2026-11-13：非复合板不写值
                p.QualifiedCladThicknessMin = null;
                p.QualifiedCladThicknessMax = null;
                p.QualifiedCladWeldMetalThicknessMin = null;
                p.QualifiedCladWeldMetalThicknessMax = null;
            }

            // 2026-11-13：堆焊录入项与隔离层方法/填充金属/热输入均已删除，这里只剩厚度与 PWHT。
            if (!buttering)
            {
                p.ButteringThickness = 0;
                p.ButteringPwhtRequired = false;
                p.ButteringPwhtTemperature = null;
                p.ButteringPwhtHoldTime = null;
                p.SubsequentWeldPosition = null;
            }

            if (!clad && !surfacing)
            {
                p.SurfacingMinThickness = null;
                p.QualifiedSurfacingThicknessMin = null;
            }
        }

        /// <summary>母材2 整组清空 —— 堆焊只有基层一个母材，牌号空则整条"未记录"。</summary>
        private static void ClearBaseMetal2(Pqr p)
        {
            p.BaseMetal2Id = null;
            p.BaseMetal2Grade = null;
            p.BaseMetal2Category = null;
            p.BaseMetal2Group = null;
            p.BaseMetal2Standard = null;
            p.BaseMetal2Thickness = null;
            p.BaseMetal2OuterDiameter = null;
            p.BaseMetal2WallThickness = null;
            p.BaseMetal2Other = null;
        }

        private static void ClearBaseMetal2(Pwps p)
        {
            p.BaseMetal2Id = null;
            p.BaseMetal2Grade = null;
            p.BaseMetal2Category = null;
            p.BaseMetal2Group = null;
            p.BaseMetal2Standard = null;
            p.BaseMetal2Thickness = null;
            p.BaseMetal2OuterDiameter = null;
            p.BaseMetal2WallThickness = null;
            p.BaseMetal2Other = null;
        }
    }
}
