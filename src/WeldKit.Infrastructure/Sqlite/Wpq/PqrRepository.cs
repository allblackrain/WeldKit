using System;
using System.Collections.Generic;
using System.Data;
using Microsoft.Data.Sqlite;
using WeldKit.Application.Abstractions.Wpq;
using WeldKit.Domain.Wpq.Models;

namespace WeldKit.Infrastructure.Sqlite.Wpq
{
    public class PqrRepository : WpqRepositoryBase, IWpqPqrRepository
    {
        /// <summary>焊接评定数据仓储（独立库 WeldKit_Wpq.db）。</summary>
        public PqrRepository(WpqDbFactory factory) : base(factory) { }

        public DataTable GetAll()
        {
            return ExecuteQuery(@"SELECT id, pqr_no, pwps_no, welding_date, welder_name, welding_method_name,
                joint_type, joint_variant, base_metal1_grade, base_metal2_grade, base_metal1_thickness, weld_metal_thickness,
                result, approval_date FROM pqr ORDER BY id DESC");
        }

        /// <summary>
        /// 所有记录引用的接头简图相对路径（2026-11-13）。「清理无主简图」拿它和磁盘上的文件算差集；
        /// 只查一列，不为了几张图把整表业务列都拉出来。
        /// </summary>
        public IEnumerable<string> GetAllSketchPaths()
        {
            var list = new List<string>();
            DataTable dt = ExecuteQuery(
                "SELECT joint_sketch_path FROM pqr WHERE joint_sketch_path IS NOT NULL AND TRIM(joint_sketch_path) <> ''");
            foreach (DataRow r in dt.Rows)
            {
                string p = r[0] as string;
                if (!string.IsNullOrWhiteSpace(p)) list.Add(p);
            }
            return list;
        }

        /// <summary>
        /// 统一评定台账：第6/7章 PQR（含附录E 换热管-管板） + 附录F 螺柱焊。
        ///
        /// 附录E 评定就是表G.2 的一种，已经在 pqr 表里（<c>is_tube_sheet=1</c>，接头形式仍记角接），
        /// 所以这里只剩两段 UNION —— 不再有"三张表列语义各不同、要在 SQL 里编造统一列名"的问题。
        /// 列语义：
        /// · base1/base2        —— 母材1/母材2；附录E：管板/换热管；附录F：底板/螺柱
        /// · base_thickness     —— 母材1 厚度；附录E：管板厚度；附录F：底板厚度
        /// · weld_thickness     —— 焊缝金属厚度；附录E：换热管壁厚；附录F：螺柱直径
        /// · bridge_width       —— 仅附录E 有（孔桥宽度 B）
        ///
        /// 主键列改名（rec_id）并 CAST：三张来源的 id 都从 1 开始，若沿用 `id` 名字，
        /// Microsoft.Data.Sqlite 会把第一个结果集的主键元数据带进 DataTable，
        /// 合并后重复 id 触发 "Failed to enable constraints"。
        /// </summary>
        public DataTable GetLedger()
        {
            // 2026-11-27：附录F 并入 pqr（is_stud_weld=1），不再 UNION 独立的 stud_weld_pqr。
            // 台账从此只有一张来源表，类型由 type_label 区分。
            return ExecuteQueryUnconstrained(@"
SELECT * FROM (
    SELECT 'pqr' AS rec_src,
           CASE WHEN pqr.is_tube_sheet = 1 THEN '附录E 换热管-管板'
                WHEN pqr.is_stud_weld = 1 THEN '附录F 螺柱电弧焊'
                WHEN pqr.joint_type = '堆焊' THEN '第7章 耐蚀堆焊'
                WHEN pqr.joint_type = '角接' THEN '第6章 角接'
                ELSE '第6章 对接' END AS type_label,
           pqr.is_tube_sheet AS is_tube_sheet,
           pqr.is_stud_weld AS is_stud_weld,
           CAST(pqr.id AS INTEGER) AS rec_id, pqr.pqr_no, pqr.pwps_no, pqr.welding_date, pqr.welder_name,
           pqr.welding_method_name, pqr.joint_type,
           -- 变体/试件类别（2026-11-27）：附录E 读子表存的试件类别，缺省才兜底「模拟组件」；
           -- 附录F 显示螺柱端部形式；其余接头仍是 joint_variant（普通 / 带堆焊隔离层）
           CASE WHEN pqr.is_tube_sheet = 1 THEN ifnull(ts.coupon_type, '模拟组件')
                WHEN pqr.is_stud_weld = 1 THEN ifnull(sw.stud_end_shape, '螺柱焊')
                ELSE pqr.joint_variant END AS sub_type,
           pqr.base_metal1_grade AS base1, pqr.base_metal2_grade AS base2,
           -- 附录E 下母材1=换热管、母材2=管板（2026-11-05 与 pWPS 同口径）：
           -- 台账「母材厚度」列放管板厚度，「焊缝金属厚度」列放换热管壁厚。
           -- 附录F 下母材1=底板、母材2=螺柱，厚度列放底板厚、螺柱直径。
           CASE WHEN pqr.is_tube_sheet = 1 THEN pqr.base_metal2_thickness
                ELSE pqr.base_metal1_thickness END AS base_thickness,
           CASE WHEN pqr.is_tube_sheet = 1 THEN pqr.base_metal1_thickness
                WHEN pqr.is_stud_weld = 1 THEN pqr.base_metal2_outer_diameter
                ELSE pqr.weld_metal_thickness END AS weld_thickness,
           ts.bridge_width AS bridge_width, pqr.result, pqr.approval_date
    FROM pqr
    LEFT JOIN pqr_tube_sheet ts ON ts.pqr_id = pqr.id
    LEFT JOIN pqr_stud_weld sw ON sw.pqr_id = pqr.id
)
ORDER BY approval_date DESC, rec_id DESC");
        }

        public DataTable GetByResult(string result)
        {
            return ExecuteQuery(@"SELECT id, pqr_no, pwps_no, welding_date, welder_name, welding_method_name,
                joint_type, joint_variant, base_metal1_grade, base_metal2_grade, base_metal1_thickness, weld_metal_thickness,
                result, approval_date FROM pqr WHERE result=@r ORDER BY id DESC",
                new Dictionary<string, object> { { "@r", result } });
        }

        public Pqr GetById(int id)
        {
            var dt = ExecuteQuery("SELECT * FROM pqr WHERE id=@id",
                new Dictionary<string, object> { { "@id", id } });
            if (dt.Rows.Count == 0) return null;
            var p = MapPqr(dt.Rows[0]);
            p.Processes = GetProcessList(id);
            p.MethodRanges = GetMethodRanges(id);
            if (p.IsTubeSheet) p.TubeSheet = GetTubeSheet(id);
            if (p.IsStudWeld) p.StudWeld = GetStudWeld(id);
            return p;
        }

        /// <summary>
        /// 全部已合格 PQR 的强类型列表（含工艺参数子表），供 NB/T 47014 覆盖查询使用。
        /// 复用 GetById 的同一套 MapPqr 映射，保证与界面看到的字段值完全一致。
        /// </summary>
        public System.Collections.Generic.List<Pqr> GetQualifiedPqrModels()
        {
            var list = new System.Collections.Generic.List<Pqr>();
            var dt = GetQualifiedPqrs();
            foreach (DataRow r in dt.Rows)
            {
                var p = MapPqr(r);
                p.Processes = GetProcessList(p.Id);
                p.MethodRanges = GetMethodRanges(p.Id);
                if (p.IsTubeSheet) p.TubeSheet = GetTubeSheet(p.Id);
                list.Add(p);
            }
            return list;
        }

        private System.Collections.Generic.List<PqrProcess> GetProcessList(int pqrId)
        {
            var dt = GetProcesses(pqrId);
            var list = new System.Collections.Generic.List<PqrProcess>();
            foreach (DataRow r in dt.Rows)
            {
                list.Add(new PqrProcess
                {
                    Id = (int)(long)r["id"],
                    PqrId = pqrId,
                    Seq = GetInt(r["seq"]) ?? 0,
                    WeldLayer = GetString(r["weld_layer"]),
                    WeldPass = GetString(r["weld_pass"]),
                    WeldingMethodId = GetInt(r["welding_method_id"]),
                    WeldingMethodName = GetString(r["welding_method_name"]),
                    MechanizationLevel = GetString(r["mechanization_level"]),
                    FillerMetalId = GetInt(r["filler_metal_id"]),
                    FillerMetalGrade = GetString(r["filler_metal_grade"]),
                    FillerMetalClassification = GetString(r["filler_metal_classification"]),
                    FillerMetalStandard = GetString(r["filler_metal_standard"]),
                    FillerMetalStandardModel = GetString(r["filler_metal_standard_model"]),
                    FillerMetalType = GetString(r["filler_metal_type"]),
                    FillerMetalSpec = GetString(r["filler_metal_spec"]),
                    FluxGrade = GetString(r["flux_grade"]),
                    CurrentType = WeldKit.Domain.Wpq.Rules.WpqTextNormalizer.CurrentType(GetString(r["current_type"])),
                    WeldingCurrentMin = GetDouble(r["welding_current_min"]),
                    WeldingCurrentMax = GetDouble(r["welding_current_max"]),
                    WeldingCurrentBaseMin = GetDouble(r["welding_current_base_min"]),
                    WeldingCurrentBaseMax = GetDouble(r["welding_current_base_max"]),
                    ArcVoltageMin = GetDouble(r["arc_voltage_min"]),
                    ArcVoltageMax = GetDouble(r["arc_voltage_max"]),
                    WeldingSpeedMin = GetDouble(r["welding_speed_min"]),
                    WeldingSpeedMax = GetDouble(r["welding_speed_max"]),
                    HeatInput = GetDouble(r["heat_input"]),
                    TungstenType = GetString(r["tungsten_type"]),
                    TungstenDiameter = GetDouble(r["tungsten_diameter"]),
                    NozzleDiameter = GetDouble(r["nozzle_diameter"]),
                    MetalTransferMode = GetString(r["metal_transfer_mode"]),
                    ContactTipToWorkDistance = GetDouble(r["contact_tip_to_work_distance"])
                });
            }
            return list;
        }

        public int Insert(Pqr p)
        {
            string sql = @"INSERT INTO pqr (
                          pqr_no, pwps_id, pwps_no, welding_date, welder_name, welder_id_no,
                          welding_method_id, welding_method_name, mechanization_level, joint_type, is_tube_sheet, is_stud_weld, base_metal1_id,
                          base_metal1_grade, base_metal1_category, base_metal1_group, base_metal1_standard, base_metal1_thickness, base_metal1_outer_diameter,
                          base_metal1_wall_thickness, base_metal1_other, base_metal2_id, base_metal2_grade, base_metal2_category, base_metal2_group,
                          base_metal2_standard, base_metal2_thickness, base_metal2_outer_diameter, base_metal2_wall_thickness, base_metal2_other, filler_metal_id,
                          filler_metal_grade, filler_metal_classification, filler_metal_standard, filler_metal_standard_model, filler_metal_type, filler_metal_spec, flux_grade,
                          filler_metal_other, weld_metal_thickness, actual_preheat_temp, actual_max_interpass_temp, actual_postheat_temp, actual_postheat_hold_time,
                          pwht_category, actual_pwht_temperature, actual_pwht_hold_time, butt_weld_position, fillet_weld_position, welding_direction,
                          shielding_gas_type, shielding_gas_mix_ratio, shielding_gas_flow, tailing_gas_type, tailing_gas_flow, tailing_gas_mix_ratio,
                          backing_gas_type, backing_gas_flow, backing_gas_mix_ratio, is_weaving, weaving_params, cleaning_method,
                          back_gouging_method, is_single_pass_per_side, single_wire_mode, contact_tip_to_work_distance, is_peening, other_measures,
                          joint_sketch_path, tube_to_tubesheet_connection, tube_to_tubesheet_cleaning, has_metal_insert, metal_insert_shape_size, result,
                          remarks, prepared_by, prepared_date, review_date, reviewed_by, approval_date,
                          approved_by, third_party_inspector, third_party_inspection_date, qualified_base_metal_thickness_min, qualified_base_metal_thickness_max, qualified_fillet_base_metal_thickness_min,
                          qualified_fillet_base_metal_thickness_max, qualified_range_manual, tensile_test_report_no, bend_test_report_no, impact_test_report_no, macro_test_report_no,
                          micro_test_report_no, vt_result, pt_result, mt_result, ut_result, rt_result,
                          has_backing, backing_material, groove_type, groove_angle, root_gap, root_face,
                          bend_test_type, has_impact_test, has_pass_over_13mm, table8_case, joint_variant, buttering_thickness,
                          buttering_pwht_required, buttering_pwht_temperature, buttering_pwht_hold_time, subsequent_weld_method_id, subsequent_weld_method_name, subsequent_filler_metal_id,
                          subsequent_filler_metal_grade, subsequent_filler_metal_classification, subsequent_weld_metal_thickness, subsequent_weld_position, qualified_buttering_thickness_min, surfacing_min_thickness,
                          qualified_surfacing_thickness_min, is_clad_plate, clad_strength_participates, qualified_clad_thickness_min, qualified_clad_thickness_max,
                          qualified_clad_weld_metal_thickness_min, qualified_clad_weld_metal_thickness_max, weld_order)
                          VALUES (
                          @no, @pwpsid, @pwpsno, @wdate, @wname, @widno,
                          @wmid, @wmname, @mech, @jt, @its, @studw, @bm1id,
                          @bm1g, @bm1c, @bm1gr, @bm1s, @bm1t, @bm1od,
                          @bm1wt, @bm1o, @bm2id, @bm2g, @bm2c, @bm2gr,
                          @bm2s, @bm2t, @bm2od, @bm2wt, @bm2o, @fmid,
                          @fmg, @fmc, @fms, @fmsm, @fmt, @fmd, @fg,
                          @fmo, @wmt, @apt, @ait, @apht, @aphold,
                          @pwc, @apwtemp, @apwhold, @bwp, @fwp, @wd,
                          @sgt, @sgmr, @sgf, @tgt, @tgf, @tgmr,
                          @bgt, @bgf, @bgmr, @iw, @wp, @cm,
                          @bgm, @ispp, @isw, @ctd, @ip, @om,
                          @jsp2, @ttsc, @ttscln, @hmi, @miss, @result,
                          @rem, @pby, @pdate, @rdate, @rby, @adate,
                          @aby, @tpi, @tpid, @qbtmin, @qbtmax, @qfbmin,
                          @qfbmax, @qrman, @tensile, @bendres, @impact, @macrores,
                          @microres, @vt, @pt, @mt, @ut, @rt,
                          @hb2, @bkmaterial, @gt, @ga, @rg2, @rf,
                          @btt, @hit, @hpo13, @t8, @jv, @bthick,
                          @bpwht_req, @bpwht_temp, @bpwht_hold, @swmid, @swmname, @sfmid,
                          @sfmg, @sfmc, @swmt, @spos, @qbtmin2, @surfminthick,
                          @qsurfmin, @isclad, @csp, @qcladmin, @qcladmax,
                          @qcladwmin, @qcladwmax, @weldorder);
                          SELECT last_insert_rowid();";
            var parms = new Dictionary<string, object>
            {
                { "@no", p.PqrNo }, { "@pwpsid", (object)p.PwpsId ?? DBNull.Value }, { "@pwpsno", (object)p.PwpsNo ?? DBNull.Value },
                { "@wdate", p.WeldingDate.ToString("yyyy-MM-dd") }, { "@wname", p.WelderName }, { "@widno", (object)p.WelderIdNo ?? DBNull.Value },
                { "@wmid", RefId(p.WeldingMethodId) }, { "@wmname", p.WeldingMethodName }, { "@mech", (object)p.MechanizationLevel ?? DBNull.Value },
                { "@jt", p.JointType }, { "@its", p.IsTubeSheet ? 1 : 0 }, { "@studw", p.IsStudWeld ? 1 : 0 },
                { "@bm1id", RefId(p.BaseMetal1Id) }, { "@bm1g", p.BaseMetal1Grade }, { "@bm1c", p.BaseMetal1Category },
                { "@bm1gr", p.BaseMetal1Group }, { "@bm1s", (object)p.BaseMetal1Standard ?? DBNull.Value },
                { "@bm1t", p.BaseMetal1Thickness },
                { "@bm1od", (object)p.BaseMetal1OuterDiameter ?? DBNull.Value },
                { "@bm1wt", (object)p.BaseMetal1WallThickness ?? DBNull.Value },
                { "@bm1o", (object)p.BaseMetal1Other ?? DBNull.Value },
                { "@bm2id", (object)p.BaseMetal2Id ?? DBNull.Value }, { "@bm2g", (object)p.BaseMetal2Grade ?? DBNull.Value },
                { "@bm2c", (object)p.BaseMetal2Category ?? DBNull.Value }, { "@bm2gr", (object)p.BaseMetal2Group ?? DBNull.Value },
                { "@bm2s", (object)p.BaseMetal2Standard ?? DBNull.Value }, { "@bm2t", (object)p.BaseMetal2Thickness ?? DBNull.Value },
                { "@bm2od", (object)p.BaseMetal2OuterDiameter ?? DBNull.Value },
                { "@bm2wt", (object)p.BaseMetal2WallThickness ?? DBNull.Value },
                { "@bm2o", (object)p.BaseMetal2Other ?? DBNull.Value },
                { "@fmid", RefId(p.FillerMetalId) }, { "@fmg", p.FillerMetalGrade }, { "@fmc", p.FillerMetalClassification },
                { "@fms", p.FillerMetalStandard }, { "@fmsm", p.FillerMetalStandardModel }, { "@fmt", p.FillerMetalType },
                { "@fmd", TextOrNull(p.FillerMetalSpec) }, { "@fg", (object)p.FluxGrade ?? DBNull.Value },
                { "@fmo", (object)p.FillerMetalOther ?? DBNull.Value },
                { "@wmt", p.WeldMetalThickness },
                { "@apt", (object)p.ActualPreheatTemp ?? DBNull.Value }, { "@ait", (object)p.ActualMaxInterpassTemp ?? DBNull.Value },
                { "@apht", (object)p.ActualPostheatTemp ?? DBNull.Value }, { "@aphold", (object)p.ActualPostheatHoldTime ?? DBNull.Value },
                { "@pwc", (int)p.PwhtCategory }, { "@apwtemp", (object)p.ActualPwhtTemperature ?? DBNull.Value },
                { "@apwhold", (object)p.ActualPwhtHoldTime ?? DBNull.Value },
                { "@bwp", (object)p.ButtWeldPosition ?? DBNull.Value }, { "@fwp", (object)p.FilletWeldPosition ?? DBNull.Value },
                { "@wd", (object)p.WeldingDirection ?? DBNull.Value },
                { "@sgt", (object)p.ShieldingGasType ?? DBNull.Value }, { "@sgmr", (object)p.ShieldingGasMixRatio ?? DBNull.Value },
                { "@sgf", TextOrNull(p.ShieldingGasFlow) },
                { "@tgt", (object)p.TailingGasType ?? DBNull.Value }, { "@tgf", TextOrNull(p.TailingGasFlow) },
                { "@tgmr", (object)p.TailingGasMixRatio ?? DBNull.Value },
                { "@bgt", (object)p.BackingGasType ?? DBNull.Value }, { "@bgf", TextOrNull(p.BackingGasFlow) },
                { "@bgmr", (object)p.BackingGasMixRatio ?? DBNull.Value },
                { "@iw", p.IsWeaving ? 1 : 0 }, { "@wp", (object)p.WeavingParams ?? DBNull.Value },
                { "@cm", (object)p.CleaningMethod ?? DBNull.Value }, { "@bgm", (object)p.BackGougingMethod ?? DBNull.Value },
                { "@ispp", TriState(p.IsSinglePassPerSide) }, { "@isw", TextOrNull(p.SingleWireMode) },
                { "@ctd", (object)p.ContactTipToWorkDistance ?? DBNull.Value },
                { "@ip", p.IsPeening ? 1 : 0 }, { "@om", (object)p.OtherMeasures ?? DBNull.Value },
                { "@ttsc", (object)p.TubeToTubesheetConnection ?? DBNull.Value },
                { "@ttscln", (object)p.TubeToTubesheetCleaning ?? DBNull.Value },
                { "@hmi", p.HasMetalInsert ? 1 : 0 },
                { "@miss", (object)p.MetalInsertShapeSize ?? DBNull.Value },
                { "@result", p.Result }, { "@rem", (object)p.Remarks ?? DBNull.Value },
                { "@pby", (object)p.PreparedBy ?? DBNull.Value },
                { "@pdate", (object)p.PreparedDate?.ToString("yyyy-MM-dd") ?? DBNull.Value },
                { "@rdate", (object)p.ReviewDate?.ToString("yyyy-MM-dd") ?? DBNull.Value },
                { "@rby", (object)p.ReviewedBy ?? DBNull.Value },
                { "@adate", (object)p.ApprovalDate?.ToString("yyyy-MM-dd") ?? DBNull.Value },
                { "@aby", (object)p.ApprovedBy ?? DBNull.Value },
                { "@tpi", (object)p.ThirdPartyInspector ?? DBNull.Value },
                { "@tpid", (object)p.ThirdPartyInspectionDate?.ToString("yyyy-MM-dd") ?? DBNull.Value },
                { "@qbtmin", (object)p.QualifiedBaseMetalThicknessMin ?? DBNull.Value },
                { "@qbtmax", (object)p.QualifiedBaseMetalThicknessMax ?? DBNull.Value },
                { "@qfbmin", (object)p.QualifiedFilletBaseMetalThicknessMin ?? DBNull.Value },
                { "@qfbmax", (object)p.QualifiedFilletBaseMetalThicknessMax ?? DBNull.Value },
                { "@qrman", p.QualifiedRangeManual ? 1 : 0 },
                { "@tensile", (object)p.TensileTestReportNo ?? DBNull.Value },
                { "@bendres", (object)p.BendTestReportNo ?? DBNull.Value },
                { "@impact", (object)p.ImpactTestReportNo ?? DBNull.Value },
                { "@macrores", (object)p.MacroTestReportNo ?? DBNull.Value },
                { "@microres", (object)p.MicroTestReportNo ?? DBNull.Value },
                { "@vt", (object)p.VtResult ?? DBNull.Value }, { "@pt", (object)p.PtResult ?? DBNull.Value },
                { "@mt", (object)p.MtResult ?? DBNull.Value }, { "@ut", (object)p.UtResult ?? DBNull.Value },
                { "@rt", (object)p.RtResult ?? DBNull.Value },
                { "@hb2", p.HasBacking ? 1 : 0 },
                { "@bkmaterial", (object)p.BackingMaterial ?? DBNull.Value },
                { "@gt", (object)p.GrooveType ?? DBNull.Value },
                { "@ga", (object)p.GrooveAngle ?? DBNull.Value },
                { "@rf", (object)p.RootFace ?? DBNull.Value },
                { "@rg2", (object)p.RootGap ?? DBNull.Value },
                { "@btt", (object)p.BendTestType ?? DBNull.Value },
                { "@hit", p.HasImpactTest ? 1 : 0 },
                { "@hpo13", p.HasPassOver13mm ? 1 : 0 },
                { "@t8", p.Table8Case },
                { "@jv", (object)p.JointVariant ?? DBNull.Value },
                { "@bthick", p.ButteringThickness },                { "@bpwht_req", p.ButteringPwhtRequired ? 1 : 0 },
                { "@bpwht_temp", (object)p.ButteringPwhtTemperature ?? DBNull.Value },
                { "@bpwht_hold", (object)p.ButteringPwhtHoldTime ?? DBNull.Value },
                { "@swmid", p.SubsequentWeldMethodId }, { "@swmname", (object)p.SubsequentWeldMethodName ?? DBNull.Value },
                { "@sfmid", p.SubsequentFillerMetalId }, { "@sfmg", (object)p.SubsequentFillerMetalGrade ?? DBNull.Value },
                { "@sfmc", (object)p.SubsequentFillerMetalClassification ?? DBNull.Value },
                { "@swmt", p.SubsequentWeldMetalThickness },                { "@spos", (object)p.SubsequentWeldPosition ?? DBNull.Value },
                { "@jsp2", (object)p.JointSketchPath ?? DBNull.Value },
                { "@qbtmin2", (object)p.QualifiedButteringThicknessMin ?? DBNull.Value },
                { "@surfminthick", (object)p.SurfacingMinThickness ?? DBNull.Value },
                { "@qsurfmin", (object)p.QualifiedSurfacingThicknessMin ?? DBNull.Value },
                { "@isclad", p.IsCladPlate ? 1 : 0 }, { "@csp", p.CladStrengthParticipates ? 1 : 0 },
                { "@qcladmin", (object)p.QualifiedCladThicknessMin ?? DBNull.Value },
                { "@qcladmax", (object)p.QualifiedCladThicknessMax ?? DBNull.Value },
                { "@qcladwmin", (object)p.QualifiedCladWeldMetalThicknessMin ?? DBNull.Value },
                { "@qcladwmax", (object)p.QualifiedCladWeldMetalThicknessMax ?? DBNull.Value },
                { "@weldorder", TextOrNull(p.WeldOrder) }
            };
            // 主表与工艺参数子表必须原子写入：旧实现分两次独立连接提交，
            // 子表写入失败会留下“主表已插入但没有工艺参数”的半截记录。
            int newId = 0;
            ExecuteInTransaction((conn, tran) =>
            {
                newId = Convert.ToInt32(ExecuteScalar(conn, tran, sql, parms));
                SaveProcesses(conn, tran, newId, p.Processes);
                SaveMethodRanges(conn, tran, newId, p.MethodRanges);
                SaveTubeSheet(conn, tran, newId, p);
                SaveStudWeld(conn, tran, newId, p);
            });
            return newId;
        }

        public void Update(Pqr p)
        {
            string sql = @"UPDATE pqr SET
                pqr_no=@no, pwps_id=@pwpsid, pwps_no=@pwpsno, welding_date=@wdate, welder_name=@wname, welder_id_no=@widno,
                welding_method_id=@wmid, welding_method_name=@wmname, mechanization_level=@mech, joint_type=@jt, is_tube_sheet=@its, is_stud_weld=@studw,
                base_metal1_id=@bm1id, base_metal1_grade=@bm1g, base_metal1_category=@bm1c, base_metal1_group=@bm1gr, base_metal1_standard=@bm1s, base_metal1_thickness=@bm1t,
                base_metal1_outer_diameter=@bm1od, base_metal1_wall_thickness=@bm1wt, base_metal1_other=@bm1o,
                base_metal2_id=@bm2id, base_metal2_grade=@bm2g, base_metal2_category=@bm2c, base_metal2_group=@bm2gr, base_metal2_standard=@bm2s, base_metal2_thickness=@bm2t,
                base_metal2_outer_diameter=@bm2od, base_metal2_wall_thickness=@bm2wt, base_metal2_other=@bm2o,
                filler_metal_id=@fmid, filler_metal_grade=@fmg, filler_metal_classification=@fmc, filler_metal_standard=@fms, filler_metal_standard_model=@fmsm, filler_metal_type=@fmt, filler_metal_spec=@fmd, flux_grade=@fg,
                filler_metal_other=@fmo,
                weld_metal_thickness=@wmt,
                actual_preheat_temp=@apt, actual_max_interpass_temp=@ait, actual_postheat_temp=@apht, actual_postheat_hold_time=@aphold,
                pwht_category=@pwc, actual_pwht_temperature=@apwtemp, actual_pwht_hold_time=@apwhold,
                butt_weld_position=@bwp, fillet_weld_position=@fwp, welding_direction=@wd,
                shielding_gas_type=@sgt, shielding_gas_mix_ratio=@sgmr, shielding_gas_flow=@sgf,
                tailing_gas_type=@tgt, tailing_gas_flow=@tgf, tailing_gas_mix_ratio=@tgmr, backing_gas_type=@bgt, backing_gas_flow=@bgf, backing_gas_mix_ratio=@bgmr,
                is_weaving=@iw, weaving_params=@wp, cleaning_method=@cm, back_gouging_method=@bgm,
                is_single_pass_per_side=@ispp, single_wire_mode=@isw, contact_tip_to_work_distance=@ctd, is_peening=@ip, other_measures=@om, joint_sketch_path=@jsp2,
                tube_to_tubesheet_connection=@ttsc, tube_to_tubesheet_cleaning=@ttscln, has_metal_insert=@hmi, metal_insert_shape_size=@miss,
                result=@result, remarks=@rem, prepared_by=@pby, prepared_date=@pdate,
                review_date=@rdate, reviewed_by=@rby, approval_date=@adate, approved_by=@aby,
                third_party_inspector=@tpi, third_party_inspection_date=@tpid,
                qualified_base_metal_thickness_min=@qbtmin, qualified_base_metal_thickness_max=@qbtmax,
                qualified_fillet_base_metal_thickness_min=@qfbmin, qualified_fillet_base_metal_thickness_max=@qfbmax,
                qualified_range_manual=@qrman,
                tensile_test_report_no=@tensile, bend_test_report_no=@bendres, impact_test_report_no=@impact,
                macro_test_report_no=@macrores, micro_test_report_no=@microres,
                vt_result=@vt, pt_result=@pt, mt_result=@mt, ut_result=@ut, rt_result=@rt, has_backing=@hb2, backing_material=@bkmaterial, groove_type=@gt, groove_angle=@ga, root_gap=@rg2, root_face=@rf, bend_test_type=@btt,
                has_impact_test=@hit, has_pass_over_13mm=@hpo13, table8_case=@t8,
                joint_variant=@jv, buttering_thickness=@bthick,
                buttering_pwht_required=@bpwht_req, buttering_pwht_temperature=@bpwht_temp, buttering_pwht_hold_time=@bpwht_hold,
                subsequent_weld_method_id=@swmid, subsequent_weld_method_name=@swmname, subsequent_filler_metal_id=@sfmid,
                subsequent_filler_metal_grade=@sfmg, subsequent_filler_metal_classification=@sfmc, subsequent_weld_metal_thickness=@swmt,
                subsequent_weld_position=@spos, qualified_buttering_thickness_min=@qbtmin2,
                surfacing_min_thickness=@surfminthick,
                qualified_surfacing_thickness_min=@qsurfmin,
                is_clad_plate=@isclad, clad_strength_participates=@csp,
                qualified_clad_thickness_min=@qcladmin, qualified_clad_thickness_max=@qcladmax,
                qualified_clad_weld_metal_thickness_min=@qcladwmin, qualified_clad_weld_metal_thickness_max=@qcladwmax,
                weld_order=@weldorder,
                updated_at=datetime('now','localtime')
                WHERE id=@id";
            var parms = new Dictionary<string, object>
            {
                { "@id", p.Id },
                { "@no", p.PqrNo }, { "@pwpsid", (object)p.PwpsId ?? DBNull.Value }, { "@pwpsno", (object)p.PwpsNo ?? DBNull.Value },
                { "@wdate", p.WeldingDate.ToString("yyyy-MM-dd") }, { "@wname", p.WelderName }, { "@widno", (object)p.WelderIdNo ?? DBNull.Value },
                { "@wmid", RefId(p.WeldingMethodId) }, { "@wmname", p.WeldingMethodName }, { "@mech", (object)p.MechanizationLevel ?? DBNull.Value },
                { "@jt", p.JointType }, { "@its", p.IsTubeSheet ? 1 : 0 }, { "@studw", p.IsStudWeld ? 1 : 0 },
                { "@bm1id", RefId(p.BaseMetal1Id) }, { "@bm1g", p.BaseMetal1Grade }, { "@bm1c", p.BaseMetal1Category },
                { "@bm1gr", p.BaseMetal1Group }, { "@bm1s", (object)p.BaseMetal1Standard ?? DBNull.Value },
                { "@bm1t", p.BaseMetal1Thickness },
                { "@bm1od", (object)p.BaseMetal1OuterDiameter ?? DBNull.Value },
                { "@bm1wt", (object)p.BaseMetal1WallThickness ?? DBNull.Value },
                { "@bm1o", (object)p.BaseMetal1Other ?? DBNull.Value },
                { "@bm2id", (object)p.BaseMetal2Id ?? DBNull.Value }, { "@bm2g", (object)p.BaseMetal2Grade ?? DBNull.Value },
                { "@bm2c", (object)p.BaseMetal2Category ?? DBNull.Value }, { "@bm2gr", (object)p.BaseMetal2Group ?? DBNull.Value },
                { "@bm2s", (object)p.BaseMetal2Standard ?? DBNull.Value }, { "@bm2t", (object)p.BaseMetal2Thickness ?? DBNull.Value },
                { "@bm2od", (object)p.BaseMetal2OuterDiameter ?? DBNull.Value },
                { "@bm2wt", (object)p.BaseMetal2WallThickness ?? DBNull.Value },
                { "@bm2o", (object)p.BaseMetal2Other ?? DBNull.Value },
                { "@fmid", RefId(p.FillerMetalId) }, { "@fmg", p.FillerMetalGrade }, { "@fmc", p.FillerMetalClassification },
                { "@fms", p.FillerMetalStandard }, { "@fmsm", p.FillerMetalStandardModel }, { "@fmt", p.FillerMetalType },
                { "@fmd", TextOrNull(p.FillerMetalSpec) }, { "@fg", (object)p.FluxGrade ?? DBNull.Value },
                { "@fmo", (object)p.FillerMetalOther ?? DBNull.Value },
                { "@wmt", p.WeldMetalThickness },
                { "@apt", (object)p.ActualPreheatTemp ?? DBNull.Value }, { "@ait", (object)p.ActualMaxInterpassTemp ?? DBNull.Value },
                { "@apht", (object)p.ActualPostheatTemp ?? DBNull.Value }, { "@aphold", (object)p.ActualPostheatHoldTime ?? DBNull.Value },
                { "@pwc", (int)p.PwhtCategory }, { "@apwtemp", (object)p.ActualPwhtTemperature ?? DBNull.Value },
                { "@apwhold", (object)p.ActualPwhtHoldTime ?? DBNull.Value },
                { "@bwp", (object)p.ButtWeldPosition ?? DBNull.Value }, { "@fwp", (object)p.FilletWeldPosition ?? DBNull.Value },
                { "@wd", (object)p.WeldingDirection ?? DBNull.Value },
                { "@sgt", (object)p.ShieldingGasType ?? DBNull.Value }, { "@sgmr", (object)p.ShieldingGasMixRatio ?? DBNull.Value },
                { "@sgf", TextOrNull(p.ShieldingGasFlow) },
                { "@tgt", (object)p.TailingGasType ?? DBNull.Value }, { "@tgf", TextOrNull(p.TailingGasFlow) },
                { "@tgmr", (object)p.TailingGasMixRatio ?? DBNull.Value }, { "@bgt", (object)p.BackingGasType ?? DBNull.Value },
                { "@bgf", TextOrNull(p.BackingGasFlow) }, { "@bgmr", (object)p.BackingGasMixRatio ?? DBNull.Value },
                { "@iw", p.IsWeaving ? 1 : 0 }, { "@wp", (object)p.WeavingParams ?? DBNull.Value },
                { "@cm", (object)p.CleaningMethod ?? DBNull.Value }, { "@bgm", (object)p.BackGougingMethod ?? DBNull.Value },
                { "@ispp", TriState(p.IsSinglePassPerSide) }, { "@isw", TextOrNull(p.SingleWireMode) },
                { "@ctd", (object)p.ContactTipToWorkDistance ?? DBNull.Value },
                { "@ip", p.IsPeening ? 1 : 0 }, { "@om", (object)p.OtherMeasures ?? DBNull.Value },
                { "@ttsc", (object)p.TubeToTubesheetConnection ?? DBNull.Value },
                { "@ttscln", (object)p.TubeToTubesheetCleaning ?? DBNull.Value },
                { "@hmi", p.HasMetalInsert ? 1 : 0 },
                { "@miss", (object)p.MetalInsertShapeSize ?? DBNull.Value },
                { "@result", p.Result }, { "@rem", (object)p.Remarks ?? DBNull.Value },
                { "@pby", (object)p.PreparedBy ?? DBNull.Value },
                { "@pdate", (object)p.PreparedDate?.ToString("yyyy-MM-dd") ?? DBNull.Value },
                { "@rdate", (object)p.ReviewDate?.ToString("yyyy-MM-dd") ?? DBNull.Value },
                { "@rby", (object)p.ReviewedBy ?? DBNull.Value },
                { "@adate", (object)p.ApprovalDate?.ToString("yyyy-MM-dd") ?? DBNull.Value },
                { "@aby", (object)p.ApprovedBy ?? DBNull.Value },
                { "@tpi", (object)p.ThirdPartyInspector ?? DBNull.Value },
                { "@tpid", (object)p.ThirdPartyInspectionDate?.ToString("yyyy-MM-dd") ?? DBNull.Value },
                { "@qbtmin", (object)p.QualifiedBaseMetalThicknessMin ?? DBNull.Value },
                { "@qbtmax", (object)p.QualifiedBaseMetalThicknessMax ?? DBNull.Value },
                { "@qfbmin", (object)p.QualifiedFilletBaseMetalThicknessMin ?? DBNull.Value },
                { "@qfbmax", (object)p.QualifiedFilletBaseMetalThicknessMax ?? DBNull.Value },
                { "@qrman", p.QualifiedRangeManual ? 1 : 0 },
                { "@tensile", (object)p.TensileTestReportNo ?? DBNull.Value },
                { "@bendres", (object)p.BendTestReportNo ?? DBNull.Value },
                { "@impact", (object)p.ImpactTestReportNo ?? DBNull.Value },
                { "@macrores", (object)p.MacroTestReportNo ?? DBNull.Value },
                { "@microres", (object)p.MicroTestReportNo ?? DBNull.Value },
                { "@vt", (object)p.VtResult ?? DBNull.Value }, { "@pt", (object)p.PtResult ?? DBNull.Value },
                { "@mt", (object)p.MtResult ?? DBNull.Value }, { "@ut", (object)p.UtResult ?? DBNull.Value },
                { "@rt", (object)p.RtResult ?? DBNull.Value },
                { "@hb2", p.HasBacking ? 1 : 0 },
                { "@bkmaterial", (object)p.BackingMaterial ?? DBNull.Value },
                { "@gt", (object)p.GrooveType ?? DBNull.Value },
                { "@ga", (object)p.GrooveAngle ?? DBNull.Value },
                { "@rf", (object)p.RootFace ?? DBNull.Value },
                { "@rg2", (object)p.RootGap ?? DBNull.Value },
                { "@btt", (object)p.BendTestType ?? DBNull.Value },
                { "@hit", p.HasImpactTest ? 1 : 0 },
                { "@hpo13", p.HasPassOver13mm ? 1 : 0 },
                { "@t8", p.Table8Case },
                { "@jv", (object)p.JointVariant ?? DBNull.Value },
                { "@bthick", p.ButteringThickness },                { "@bpwht_req", p.ButteringPwhtRequired ? 1 : 0 },
                { "@bpwht_temp", (object)p.ButteringPwhtTemperature ?? DBNull.Value },
                { "@bpwht_hold", (object)p.ButteringPwhtHoldTime ?? DBNull.Value },
                { "@swmid", p.SubsequentWeldMethodId }, { "@swmname", (object)p.SubsequentWeldMethodName ?? DBNull.Value },
                { "@sfmid", p.SubsequentFillerMetalId }, { "@sfmg", (object)p.SubsequentFillerMetalGrade ?? DBNull.Value },
                { "@sfmc", (object)p.SubsequentFillerMetalClassification ?? DBNull.Value },
                { "@swmt", p.SubsequentWeldMetalThickness },                { "@spos", (object)p.SubsequentWeldPosition ?? DBNull.Value },
                { "@jsp2", (object)p.JointSketchPath ?? DBNull.Value },
                { "@qbtmin2", (object)p.QualifiedButteringThicknessMin ?? DBNull.Value },
                { "@surfminthick", (object)p.SurfacingMinThickness ?? DBNull.Value },
                { "@qsurfmin", (object)p.QualifiedSurfacingThicknessMin ?? DBNull.Value },
                { "@isclad", p.IsCladPlate ? 1 : 0 }, { "@csp", p.CladStrengthParticipates ? 1 : 0 },
                { "@qcladmin", (object)p.QualifiedCladThicknessMin ?? DBNull.Value },
                { "@qcladmax", (object)p.QualifiedCladThicknessMax ?? DBNull.Value },
                { "@qcladwmin", (object)p.QualifiedCladWeldMetalThicknessMin ?? DBNull.Value },
                { "@qcladwmax", (object)p.QualifiedCladWeldMetalThicknessMax ?? DBNull.Value },
                { "@weldorder", TextOrNull(p.WeldOrder) }
            };
            // 子表采用“先整表 DELETE、再逐条 INSERT”，必须与主表更新处于同一事务，
            // 否则中途失败会出现“旧子表已删除、新子表写了一半”且无法回滚的状态。
            ExecuteInTransaction((conn, tran) =>
            {
                ExecuteNonQuery(conn, tran, sql, parms);
                SaveProcesses(conn, tran, p.Id, p.Processes);
                SaveMethodRanges(conn, tran, p.Id, p.MethodRanges);
                SaveTubeSheet(conn, tran, p.Id, p);
                SaveStudWeld(conn, tran, p.Id, p);
            });
        }

        /// <summary>
        /// 附录D D.2.2：更新复合板覆层适用范围 —— 覆层母材厚度 T1 与覆层焊缝金属厚度
        /// 分别算，两组都要写（2026-11-05 起覆层焊缝金属范围不再借用基层那一组）。
        /// </summary>
        public void UpdateCladThicknessRange(int id, double? min, double? max,
            double? weldMin = null, double? weldMax = null, bool preserveCladBase = false)
        {
            // 2026-11-09：汇总区复合板的「基层/覆层」改成可手填后，
            // 台账「评定合格」重算也要尊重手填标记 —— 只保住覆层母材两列，
            // 覆层焊缝金属两列仍照常自动重算（那两组界面上不填）。
            ExecuteNonQuery(@"UPDATE pqr SET
                qualified_clad_thickness_min=CASE WHEN @keep=1 THEN qualified_clad_thickness_min ELSE @min END,
                qualified_clad_thickness_max=CASE WHEN @keep=1 THEN qualified_clad_thickness_max ELSE @max END,
                qualified_clad_weld_metal_thickness_min=@wmin,
                qualified_clad_weld_metal_thickness_max=@wmax,
                updated_at=datetime('now','localtime') WHERE id=@id",
                new Dictionary<string, object>
                {
                    { "@id", id },
                    { "@keep", preserveCladBase ? 1 : 0 },
                    { "@min", (object)min ?? DBNull.Value },
                    { "@max", (object)max ?? DBNull.Value },
                    { "@wmin", (object)weldMin ?? DBNull.Value },
                    { "@wmax", (object)weldMax ?? DBNull.Value }
                });
        }

        /// <summary>第7章 7.3.2：更新评定最小堆焊层厚度</summary>
        public void UpdateSurfacingMinThickness(int id, double? value)
        {
            ExecuteNonQuery(@"UPDATE pqr SET qualified_surfacing_thickness_min=@v,
                updated_at=datetime('now','localtime') WHERE id=@id",
                new Dictionary<string, object> { { "@id", id }, { "@v", (object)value ?? DBNull.Value } });
        }

        public void UpdateResult(int id, string result, string approvedBy)
        {
            // 2026-11-09：批准栏可以在 PQR 弹窗手填，手填优先，不被「评定合格」冲掉。
            // 没填（NULL 或空串）时才沿用老行为：写 approvedBy（目前是「系统管理员」）+ 当前时间。
            ExecuteNonQuery(@"UPDATE pqr SET result=@r,
                          approved_by=COALESCE(NULLIF(TRIM(approved_by), ''), @ab),
                          approval_date=COALESCE(NULLIF(TRIM(approval_date), ''), datetime('now','localtime')),
                          updated_at=datetime('now','localtime') WHERE id=@id",
                new Dictionary<string, object> { { "@id", id }, { "@r", result }, { "@ab", approvedBy } });
        }

        /// <summary>
        /// 写入评定厚度范围（「评定合格」时用）。上限 null = 上限不限；下限 0 = 下限也不限。
        /// 角接那一组按 6.1.5.5 默认全「不限」，所以参数可省。
        /// </summary>
        public void UpdateQualificationRange(int id, double btMin, double? btMax,
            double? butteringMin = null, double? filletBaseMin = null, double? filletBaseMax = null)
        {
            ExecuteNonQuery(@"UPDATE pqr SET qualified_base_metal_thickness_min=@btmin,
                          qualified_base_metal_thickness_max=@btmax,
                          qualified_fillet_base_metal_thickness_min=@fbmin,
                          qualified_fillet_base_metal_thickness_max=@fbmax,
                          qualified_buttering_thickness_min=@bmin,
                          updated_at=datetime('now','localtime') WHERE id=@id
                          ",
                new Dictionary<string, object>
                {
                    { "@id", id }, { "@btmin", btMin }, { "@btmax", (object)btMax ?? DBNull.Value },
                    { "@fbmin", (object)filletBaseMin ?? DBNull.Value }, { "@fbmax", (object)filletBaseMax ?? DBNull.Value },
                    { "@bmin", (object)butteringMin ?? DBNull.Value }
                });
        }

        public DataTable Search(string keyword)
        {
            return ExecuteQuery(@"SELECT id, pqr_no, pwps_no, welding_date, welder_name, welding_method_name,
                joint_type, joint_variant, base_metal1_grade, base_metal2_grade, base_metal1_thickness, weld_metal_thickness,
                result, approval_date FROM pqr
                WHERE pqr_no LIKE @kw OR pwps_no LIKE @kw OR base_metal1_grade LIKE @kw OR welder_name LIKE @kw
                ORDER BY id DESC",
                new Dictionary<string, object> { { "@kw", $"%{keyword}%" } });
        }

        /// <summary>
        /// 获取所有已合格的PQR
        /// </summary>
        public DataTable GetQualifiedPqrs()
        {
            // process_* 三列：把工艺参数子表(pqr_process)里的多焊接方法/多焊材聚合进来，
            // 供“按第二(三)种方法/焊材”的覆盖查询与表5比对使用（表头字段仍作为“主方法/主焊材”保留）。
            //
            // ★ 必须用 pqr.*：这份结果集会被 MapPqr 映射成强类型 Pqr（GetQualifiedPqrModels），
            //   MapPqr 读的是整行字段（pwps_id / welding_method_id / base_metal1_id / welder_name…）。
            //   原来手写列清单漏了 pwps_id 等列 → 只要库里有合格 PQR，推荐评定就抛
            //   「Column 'pwps_id' does not belong to table pqr」（2026-10-28 用测试库复现并修正）。
            return ExecuteQuery(@"SELECT pqr.*,
                (SELECT GROUP_CONCAT(DISTINCT pp.welding_method_name)          FROM pqr_process pp WHERE pp.pqr_id = pqr.id) AS process_methods,
                (SELECT GROUP_CONCAT(DISTINCT pp.filler_metal_classification)  FROM pqr_process pp WHERE pp.pqr_id = pqr.id) AS process_filler_classes,
                (SELECT GROUP_CONCAT(DISTINCT pp.filler_metal_grade)           FROM pqr_process pp WHERE pp.pqr_id = pqr.id) AS process_filler_grades
                FROM pqr WHERE result='合格' ORDER BY pqr.id DESC");
        }

        public void Delete(int id)
        {
            // 开启外键约束后，必须按“子表 → 主表”的顺序清理全部引用，否则 DELETE pqr 会被拒绝。
            //
            // 2026-12-04 用户报「删 PQR 报 FOREIGN KEY constraint failed」：这里原先只删了
            // pqr_process / pqr_tube_sheet，漏掉 pqr_method_range —— 只要该 PQR 保存过
            // 「每种方法的厚度范围」（2026-11-06 新增的那张表），主表就删不掉。
            //
            // 为什么四张子表都显式删、不依赖 ON DELETE CASCADE：
            // pqr_process / pqr_method_range 建表时就没写 CASCADE，而 CREATE TABLE IF NOT EXISTS
            // 不会给已存在的老库补约束 —— 只靠 CASCADE 在旧库上仍然是错的（pqr_stud_weld 同理）。
            // 显式删除对老库新库都成立，也与 PwpsRepository.Delete 的做法保持一致。
            ExecuteInTransaction((conn, tran) =>
            {
                ExecuteNonQuery(conn, tran, "DELETE FROM pqr_process WHERE pqr_id=@id",
                    new Dictionary<string, object> { { "@id", id } });
                ExecuteNonQuery(conn, tran, "DELETE FROM pqr_method_range WHERE pqr_id=@id",
                    new Dictionary<string, object> { { "@id", id } });
                ExecuteNonQuery(conn, tran, "DELETE FROM pqr_tube_sheet WHERE pqr_id=@id",
                    new Dictionary<string, object> { { "@id", id } });
                ExecuteNonQuery(conn, tran, "DELETE FROM pqr_stud_weld WHERE pqr_id=@id",
                    new Dictionary<string, object> { { "@id", id } });
                ExecuteNonQuery(conn, tran, "DELETE FROM pqr WHERE id=@id",
                    new Dictionary<string, object> { { "@id", id } });
            });
        }

        public DataTable GetProcesses(int pqrId)
        {
            return ExecuteQuery("SELECT * FROM pqr_process WHERE pqr_id=@id ORDER BY seq, id",
                new Dictionary<string, object> { { "@id", pqrId } });
        }

        /// <summary>覆盖式保存工艺参数子表（自带事务，供外部单独调用）</summary>
        public void SaveProcesses(int pqrId, System.Collections.Generic.List<PqrProcess> processes)
        {
            ExecuteInTransaction((conn, tran) => SaveProcesses(conn, tran, pqrId, processes));
        }

        /// <summary>
        /// 覆盖式保存工艺参数子表（在调用方事务内执行）。
        /// 采用“先整表 DELETE、再逐条 INSERT”，故必须与主表写入共用同一事务。
        /// </summary>
        public void SaveProcesses(SqliteConnection conn, SqliteTransaction tran, int pqrId, System.Collections.Generic.List<PqrProcess> processes)
        {
            ExecuteNonQuery(conn, tran, "DELETE FROM pqr_process WHERE pqr_id=@id",
                new Dictionary<string, object> { { "@id", pqrId } });
            if (processes == null) return;
            int seq = 0;
            foreach (var pr in processes)
            {
                seq++;
                string sql = @"INSERT INTO pqr_process (pqr_id, seq, weld_layer, weld_pass,
                              welding_method_id, welding_method_name, mechanization_level,
                              filler_metal_id, filler_metal_grade, filler_metal_classification, filler_metal_standard, filler_metal_standard_model,
                              filler_metal_type, filler_metal_spec, flux_grade,
                              current_type, welding_current_min, welding_current_max,
                              welding_current_base_min, welding_current_base_max,
                              arc_voltage_min, arc_voltage_max,
                              welding_speed_min, welding_speed_max,
                              heat_input, tungsten_type, tungsten_diameter,
                              nozzle_diameter, metal_transfer_mode, contact_tip_to_work_distance)
                              VALUES (@pid, @seq, @wl, @wp, @wmid, @wmname, @mech,
                              @fmid, @fmg, @fmc, @fms, @fmsm, @fmt, @fmd, @fg,
                              @ct, @wcmin, @wcmax, @wcbmin, @wcbmax, @avmin, @avmax, @vsmin, @vsmax,
                              @ahi, @tt, @td, @nd, @mtm, @ctd)";
                ExecuteNonQuery(conn, tran, sql, new Dictionary<string, object>
                {
                    { "@pid", pqrId }, { "@seq", seq },
                    { "@wl", (object)pr.WeldLayer ?? DBNull.Value }, { "@wp", (object)pr.WeldPass ?? DBNull.Value },
                    { "@wmid", (object)pr.WeldingMethodId ?? DBNull.Value }, { "@wmname", (object)pr.WeldingMethodName ?? DBNull.Value }, { "@mech", (object)pr.MechanizationLevel ?? DBNull.Value },
                    { "@fmid", (object)pr.FillerMetalId ?? DBNull.Value }, { "@fmg", (object)pr.FillerMetalGrade ?? DBNull.Value },
                    { "@fmc", (object)pr.FillerMetalClassification ?? DBNull.Value }, { "@fms", (object)pr.FillerMetalStandard ?? DBNull.Value }, { "@fmsm", (object)pr.FillerMetalStandardModel ?? DBNull.Value }, { "@fmt", (object)pr.FillerMetalType ?? DBNull.Value },
                    { "@fmd", TextOrNull(pr.FillerMetalSpec) }, { "@fg", (object)pr.FluxGrade ?? DBNull.Value },
                    { "@ct", (object)pr.CurrentType ?? DBNull.Value },
                    { "@wcmin", (object)pr.WeldingCurrentMin ?? DBNull.Value }, { "@wcmax", (object)pr.WeldingCurrentMax ?? DBNull.Value },
                    { "@wcbmin", (object)pr.WeldingCurrentBaseMin ?? DBNull.Value }, { "@wcbmax", (object)pr.WeldingCurrentBaseMax ?? DBNull.Value },
                    { "@avmin", (object)pr.ArcVoltageMin ?? DBNull.Value }, { "@avmax", (object)pr.ArcVoltageMax ?? DBNull.Value },
                    { "@vsmin", (object)pr.WeldingSpeedMin ?? DBNull.Value }, { "@vsmax", (object)pr.WeldingSpeedMax ?? DBNull.Value },
                    { "@ahi", (object)pr.HeatInput ?? DBNull.Value },
                    { "@tt", (object)pr.TungstenType ?? DBNull.Value }, { "@td", (object)pr.TungstenDiameter ?? DBNull.Value },
                    { "@nd", (object)pr.NozzleDiameter ?? DBNull.Value }, { "@mtm", (object)pr.MetalTransferMode ?? DBNull.Value },
                    { "@ctd", (object)pr.ContactTipToWorkDistance ?? DBNull.Value }
                });
            }
        }

        // ==================== 每种焊接方法的厚度覆盖范围（pqr_method_range） ====================
        // 2026-11-06 新增：结构与 pwps_method_range 完全一致，算法共用同一入口。
        // 主表那组 qualified_* 仍写"整体范围"，这里写"逐方法范围"。

        public System.Collections.Generic.List<PqrMethodRange> GetMethodRanges(int pqrId)
        {
            var list = new System.Collections.Generic.List<PqrMethodRange>();
            var dt = ExecuteQuery("SELECT * FROM pqr_method_range WHERE pqr_id=@id ORDER BY seq, id",
                new Dictionary<string, object> { { "@id", pqrId } });
            foreach (DataRow r in dt.Rows)
            {
                list.Add(new PqrMethodRange
                {
                    Id = (int)(long)r["id"],
                    PqrId = pqrId,
                    Seq = GetInt(r["seq"]) ?? 0,
                    WeldingMethodId = GetInt(r["welding_method_id"]),
                    WeldingMethodName = GetString(r["welding_method_name"]),
                    FillerMetalClassification = GetString(r["filler_metal_classification"]),
                    CladLayerSide = GetString(r["clad_layer_side"]),
                    WeldMetalThickness = GetDouble(r["weld_metal_thickness"]),
                    BaseMetalThicknessMin = GetDouble(r["base_metal_thickness_min"]),
                    BaseMetalThicknessMax = GetDouble(r["base_metal_thickness_max"]),
                    WeldMetalThicknessMin = GetDouble(r["weld_metal_thickness_min"]),
                    WeldMetalThicknessMax = GetDouble(r["weld_metal_thickness_max"]),
                    RangeManual = GetInt(r["range_manual"]) == 1,
                    Remarks = GetString(r["remarks"])
                });
            }
            return list;
        }

        /// <summary>整体重写某 PQR 的方法范围子表（自带事务，供台账评定合格时调用）。</summary>
        public void SaveMethodRanges(int pqrId, System.Collections.Generic.List<PqrMethodRange> ranges)
        {
            ExecuteInTransaction((conn, tran) => SaveMethodRanges(conn, tran, pqrId, ranges));
        }

        /// <summary>整体重写某 PQR 的"每种焊接方法厚度覆盖范围"子表（在调用方事务内执行）。</summary>
        public void SaveMethodRanges(SqliteConnection conn, SqliteTransaction tran, int pqrId,
            System.Collections.Generic.List<PqrMethodRange> ranges)
        {
            ExecuteNonQuery(conn, tran, "DELETE FROM pqr_method_range WHERE pqr_id=@id",
                new Dictionary<string, object> { { "@id", pqrId } });
            if (ranges == null) return;
            int seq = 0;
            foreach (var mr in ranges)
            {
                seq++;
                string sql = @"INSERT INTO pqr_method_range (pqr_id, seq, welding_method_id, welding_method_name,
                              filler_metal_classification, clad_layer_side, weld_metal_thickness,
                              base_metal_thickness_min, base_metal_thickness_max,
                              weld_metal_thickness_min, weld_metal_thickness_max, range_manual, remarks)
                              VALUES (@pid, @seq, @wmid, @wmname,
                              @fmc, @side, @wmt,
                              @bmin, @bmax, @wmin, @wmax, @rm, @rem)";
                ExecuteNonQuery(conn, tran, sql, new Dictionary<string, object>
                {
                    { "@pid", pqrId }, { "@seq", seq },
                    { "@wmid", (object)mr.WeldingMethodId ?? DBNull.Value },
                    { "@wmname", (object)mr.WeldingMethodName ?? DBNull.Value },
                    { "@fmc", (object)mr.FillerMetalClassification ?? DBNull.Value },
                    { "@side", (object)mr.CladLayerSide ?? DBNull.Value },
                    { "@wmt", (object)mr.WeldMetalThickness ?? DBNull.Value },
                    { "@bmin", (object)mr.BaseMetalThicknessMin ?? DBNull.Value },
                    { "@bmax", (object)mr.BaseMetalThicknessMax ?? DBNull.Value },
                    { "@wmin", (object)mr.WeldMetalThicknessMin ?? DBNull.Value },
                    { "@wmax", (object)mr.WeldMetalThicknessMax ?? DBNull.Value },
                    { "@rm", mr.RangeManual ? 1 : 0 },
                    { "@rem", (object)mr.Remarks ?? DBNull.Value }
                });
            }
        }

        // ==================== 附录E 换热管-管板专属栏目（pqr_tube_sheet，1:1） ====================

        /// <summary>
        /// 读附录E 专属栏目；该记录没有子表行时返回 null
        /// （"不是附录E"与"是本厂不填的栏"要看 <see cref="Pqr.IsTubeSheet"/> 区分，不看这里）。
        /// </summary>
        public PqrTubeSheet GetTubeSheet(int pqrId)
        {
            var dt = ExecuteQuery("SELECT * FROM pqr_tube_sheet WHERE pqr_id=@id",
                new Dictionary<string, object> { { "@id", pqrId } });
            if (dt.Rows.Count == 0) return null;
            var r = dt.Rows[0];
            return new PqrTubeSheet
            {
                // coupon_type 是 2026-11-27 新加的列；共享盘上的老库若还没补列，
                // SELECT * 里就没有它，这里做一次存在性判断而不是让它抛「列不属于表」
                CouponType = dt.Columns.Contains("coupon_type") ? GetString(r["coupon_type"]) : null,
                GrooveDepth = GetDouble(r["groove_depth"]),
                BridgeWidth = GetDouble(r["bridge_width"]),
                MinFilletLegSizeRequired = GetDouble(r["min_fillet_leg_size_required"]),
                QualifiedTubeWallThicknessMin = GetDouble(r["qualified_tube_wall_thickness_min"]),
                QualifiedTubeWallThicknessMax = GetDouble(r["qualified_tube_wall_thickness_max"]),
                QualifiedBridgeWidthMax = GetDouble(r["qualified_bridge_width_max"])
            };
        }

        /// <summary>
        /// 覆盖式保存附录E 专属栏目（在调用方事务内执行）。
        /// 非附录E 记录也执行 DELETE —— 把勾选取消后残留的子表行一起清掉，不留孤儿数据。
        /// </summary>
        private void SaveTubeSheet(SqliteConnection conn, SqliteTransaction tran, int pqrId, Pqr p)
        {
            ExecuteNonQuery(conn, tran, "DELETE FROM pqr_tube_sheet WHERE pqr_id=@id",
                new Dictionary<string, object> { { "@id", pqrId } });
            if (p == null || !p.IsTubeSheet) return;

            var t = p.TubeSheet ?? new PqrTubeSheet();
            ExecuteNonQuery(conn, tran, @"INSERT INTO pqr_tube_sheet (
                pqr_id, coupon_type, groove_depth, bridge_width, min_fillet_leg_size_required,
                qualified_tube_wall_thickness_min, qualified_tube_wall_thickness_max, qualified_bridge_width_max)
                VALUES (@pid, @ct, @gd, @bw, @flreq, @qtmin, @qtmax, @qbwmax)",
                new Dictionary<string, object>
                {
                    { "@pid", pqrId },
                    { "@ct", TextOrNull(t.CouponType) },
                    { "@gd", (object)t.GrooveDepth ?? DBNull.Value },
                    { "@bw", (object)t.BridgeWidth ?? DBNull.Value },
                    { "@flreq", (object)t.MinFilletLegSizeRequired ?? DBNull.Value },
                    { "@qtmin", (object)t.QualifiedTubeWallThicknessMin ?? DBNull.Value },
                    { "@qtmax", (object)t.QualifiedTubeWallThicknessMax ?? DBNull.Value },
                    { "@qbwmax", (object)t.QualifiedBridgeWidthMax ?? DBNull.Value }
                });
        }

        // ==================== 附录F 螺柱电弧焊专属栏目（pqr_stud_weld，1:1） ====================

        /// <summary>
        /// 读附录F 专属栏目；没有子表行时返回 null
        /// （"不是附录F"看 <see cref="Pqr.IsStudWeld"/>，不看这里）。
        /// </summary>
        public PqrStudWeld GetStudWeld(int pqrId)
        {
            var dt = ExecuteQuery("SELECT * FROM pqr_stud_weld WHERE pqr_id=@id",
                new Dictionary<string, object> { { "@id", pqrId } });
            if (dt.Rows.Count == 0) return null;
            var r = dt.Rows[0];
            return new PqrStudWeld
            {
                StudLength = GetDouble(r["stud_length"]),
                StudEndShape = GetString(r["stud_end_shape"]),
                HasThread = GetBool(r["has_thread"]),
                ThreadSpec = GetString(r["thread_spec"]),
                WeldingTime = GetDouble(r["welding_time"]),
                LiftHeight = GetDouble(r["lift_height"]),
                WeldingGunModel = GetString(r["welding_gun_model"]),
                FerruleModel = GetString(r["ferrule_model"]),
                ShieldingGas = GetString(r["shielding_gas"]),
                ShieldingGasFlow = GetString(r["shielding_gas_flow"]),
                TotalStudCount = GetInt(r["total_stud_count"]),
                IsForInsulation = GetBool(r["is_for_insulation"]),
                BendTestResult = GetString(r["bend_test_result"]),
                BendTestPassCount = GetInt(r["bend_test_pass_count"]),
                BendAngle = GetDouble(r["bend_angle"]),
                TorqueTestResult = GetString(r["torque_test_result"]),
                TorqueTestPassCount = GetInt(r["torque_test_pass_count"]),
                TorqueTestValues = GetString(r["torque_test_values"]),
                RequiredTorque = GetDouble(r["required_torque"]),
                TensileTestResult = GetString(r["tensile_test_result"]),
                TensileTestPassCount = GetInt(r["tensile_test_pass_count"]),
                MeasuredFractureStrength = GetDouble(r["measured_fracture_strength"]),
                RequiredFractureStrength = GetDouble(r["required_fracture_strength"]),
                MacroRequired = GetBool(r["macro_required"]),
                MacroTestResult = GetString(r["macro_test_result"]),
                MacroTestPassCount = GetInt(r["macro_test_pass_count"]),
                QualifiedBasePlateCategories = GetString(r["qualified_base_plate_categories"]),
                QualifiedStudCategories = GetString(r["qualified_stud_categories"])
            };
        }

        /// <summary>
        /// 覆盖式保存附录F 专属栏目（在调用方事务内执行）。
        /// 非附录F 记录也执行 DELETE —— 取消勾选后不留孤儿行（与 SaveTubeSheet 同一口径）。
        /// </summary>
        private void SaveStudWeld(SqliteConnection conn, SqliteTransaction tran, int pqrId, Pqr p)
        {
            ExecuteNonQuery(conn, tran, "DELETE FROM pqr_stud_weld WHERE pqr_id=@id",
                new Dictionary<string, object> { { "@id", pqrId } });
            if (p == null || !p.IsStudWeld) return;

            var s = p.StudWeld ?? new PqrStudWeld();
            ExecuteNonQuery(conn, tran, @"INSERT INTO pqr_stud_weld (
                pqr_id, stud_length, stud_end_shape, has_thread, thread_spec,
                welding_time, lift_height, welding_gun_model, ferrule_model, shielding_gas, shielding_gas_flow,
                total_stud_count, is_for_insulation,
                bend_test_result, bend_test_pass_count, bend_angle,
                torque_test_result, torque_test_pass_count, torque_test_values, required_torque,
                tensile_test_result, tensile_test_pass_count, measured_fracture_strength, required_fracture_strength,
                macro_required, macro_test_result, macro_test_pass_count,
                qualified_base_plate_categories, qualified_stud_categories)
                VALUES (@pid, @sl, @ses, @ht, @ts,
                        @wt, @lh, @gun, @fer, @gas, @gasflow,
                        @total, @ins,
                        @bres, @bpass, @bangle,
                        @tres, @tpass, @tvals, @rtorque,
                        @sres, @spass, @mstr, @rstr,
                        @mreq, @mres, @mpass,
                        @qbp, @qstud)",
                new Dictionary<string, object>
                {
                    { "@pid", pqrId },
                    { "@sl", (object)s.StudLength ?? DBNull.Value },
                    { "@ses", TextOrNull(s.StudEndShape) },
                    { "@ht", s.HasThread ? 1 : 0 },
                    { "@ts", TextOrNull(s.ThreadSpec) },
                    { "@wt", (object)s.WeldingTime ?? DBNull.Value },
                    { "@lh", (object)s.LiftHeight ?? DBNull.Value },
                    { "@gun", TextOrNull(s.WeldingGunModel) },
                    { "@fer", TextOrNull(s.FerruleModel) },
                    { "@gas", TextOrNull(s.ShieldingGas) },
                    { "@gasflow", TextOrNull(s.ShieldingGasFlow) },
                    { "@total", (object)s.TotalStudCount ?? DBNull.Value },
                    { "@ins", s.IsForInsulation ? 1 : 0 },
                    { "@bres", TextOrNull(s.BendTestResult) },
                    { "@bpass", (object)s.BendTestPassCount ?? DBNull.Value },
                    { "@bangle", (object)s.BendAngle ?? DBNull.Value },
                    { "@tres", TextOrNull(s.TorqueTestResult) },
                    { "@tpass", (object)s.TorqueTestPassCount ?? DBNull.Value },
                    { "@tvals", TextOrNull(s.TorqueTestValues) },
                    { "@rtorque", (object)s.RequiredTorque ?? DBNull.Value },
                    { "@sres", TextOrNull(s.TensileTestResult) },
                    { "@spass", (object)s.TensileTestPassCount ?? DBNull.Value },
                    { "@mstr", (object)s.MeasuredFractureStrength ?? DBNull.Value },
                    { "@rstr", (object)s.RequiredFractureStrength ?? DBNull.Value },
                    { "@mreq", s.MacroRequired ? 1 : 0 },
                    { "@mres", TextOrNull(s.MacroTestResult) },
                    { "@mpass", (object)s.MacroTestPassCount ?? DBNull.Value },
                    { "@qbp", TextOrNull(s.QualifiedBasePlateCategories) },
                    { "@qstud", TextOrNull(s.QualifiedStudCategories) }
                });
        }

        /// <summary>
        /// 全部已合格的附录F 评定，供覆盖查询使用（2026-11-27 起数据在 pqr + pqr_stud_weld）。
        ///
        /// <para>列名刻意**沿用原 stud_weld_pqr 的写法**（底板/螺柱用 `base_plate_*` / `stud_*` 别名），
        /// 这样 Application 层 PqrApplicabilityService 里那一段附录F 判定逻辑一行都不用改 ——
        /// 换的只是数据源，判定口径完全不动。</para>
        /// </summary>
        public DataTable GetQualifiedStudWeld()
        {
            return ExecuteQuery(@"
SELECT pqr.id, pqr.pqr_no, pqr.pwps_no, pqr.pwht_category, pqr.result,
       pqr.base_metal1_grade        AS base_plate_metal_grade,
       pqr.base_metal1_category     AS base_plate_metal_category,
       pqr.base_metal1_group        AS base_plate_metal_group,
       pqr.base_metal1_thickness    AS base_plate_thickness,
       pqr.base_metal2_grade        AS stud_base_metal_grade,
       pqr.base_metal2_category     AS stud_base_metal_category,
       pqr.base_metal2_outer_diameter AS stud_diameter,
       s.total_stud_count, s.has_thread, s.stud_end_shape
FROM pqr JOIN pqr_stud_weld s ON s.pqr_id = pqr.id
WHERE pqr.is_stud_weld = 1 AND pqr.result = '合格'
ORDER BY pqr.id DESC");
        }

        /// <summary>
        /// 全部已合格的附录E 评定（含子表与工艺参数），供覆盖查询与 E.5.1.1 判定使用。
        /// 代替原 TtsRepository.GetQualified() + 逐条 GetById 的两次往返。
        /// </summary>
        public System.Collections.Generic.List<Pqr> GetQualifiedTubeSheetPqrs()
        {
            var list = new System.Collections.Generic.List<Pqr>();
            var dt = ExecuteQuery("SELECT * FROM pqr WHERE is_tube_sheet=1 AND result='合格' ORDER BY id DESC");
            foreach (DataRow r in dt.Rows)
            {
                var p = MapPqr(r);
                p.TubeSheet = GetTubeSheet(p.Id);
                p.Processes = GetProcessList(p.Id);
                list.Add(p);
            }
            return list;
        }

        /// <summary>E.5.1：更新附录E 的评定适用范围（换热管壁厚上下限、孔桥宽度上限）。</summary>
        public void UpdateTubeSheetQualificationRange(int id, double? tubeMin, double? tubeMax, double? bwMax)
        {
            ExecuteNonQuery(@"UPDATE pqr_tube_sheet SET
                qualified_tube_wall_thickness_min=@tmin,
                qualified_tube_wall_thickness_max=@tmax,
                qualified_bridge_width_max=@bwmax
                WHERE pqr_id=@id",
                new Dictionary<string, object>
                {
                    { "@id", id }, { "@tmin", (object)tubeMin ?? DBNull.Value },
                    { "@tmax", (object)tubeMax ?? DBNull.Value }, { "@bwmax", (object)bwMax ?? DBNull.Value }
                });
        }

        private Pqr MapPqr(DataRow r)
        {
            return new Pqr
            {
                Id = (int)(long)r["id"],
                PqrNo = GetString(r["pqr_no"]),
                PwpsId = GetInt(r["pwps_id"]),
                PwpsNo = GetString(r["pwps_no"]),
                WeldingDate = DateTime.Parse(GetString(r["welding_date"])),
                WelderName = GetString(r["welder_name"]),
                WelderIdNo = GetString(r["welder_id_no"]),
                WeldingMethodId = GetInt(r["welding_method_id"]) ?? 0,
                WeldingMethodName = GetString(r["welding_method_name"]),
                MechanizationLevel = GetString(r["mechanization_level"]),
                JointType = GetString(r["joint_type"]),
                IsTubeSheet = GetBool(r["is_tube_sheet"]),
                IsStudWeld = r.Table.Columns.Contains("is_stud_weld") && GetBool(r["is_stud_weld"]),
                BaseMetal1Id = GetInt(r["base_metal1_id"]) ?? 0,
                BaseMetal1Grade = GetString(r["base_metal1_grade"]),
                BaseMetal1Category = GetString(r["base_metal1_category"]),
                BaseMetal1Group = GetString(r["base_metal1_group"]),
                BaseMetal1Standard = GetString(r["base_metal1_standard"]),
                BaseMetal1Thickness = GetDouble(r["base_metal1_thickness"]) ?? 0,
                BaseMetal1OuterDiameter = GetDouble(r["base_metal1_outer_diameter"]),
                BaseMetal1WallThickness = GetDouble(r["base_metal1_wall_thickness"]),
                BaseMetal1Other = GetString(r["base_metal1_other"]),
                BaseMetal2Id = GetInt(r["base_metal2_id"]),
                BaseMetal2Grade = GetString(r["base_metal2_grade"]),
                BaseMetal2Category = GetString(r["base_metal2_category"]),
                BaseMetal2Group = GetString(r["base_metal2_group"]),
                BaseMetal2Standard = GetString(r["base_metal2_standard"]),
                BaseMetal2Thickness = GetDouble(r["base_metal2_thickness"]),
                BaseMetal2OuterDiameter = GetDouble(r["base_metal2_outer_diameter"]),
                BaseMetal2WallThickness = GetDouble(r["base_metal2_wall_thickness"]),
                BaseMetal2Other = GetString(r["base_metal2_other"]),
                FillerMetalId = GetInt(r["filler_metal_id"]) ?? 0,
                FillerMetalGrade = GetString(r["filler_metal_grade"]),
                FillerMetalClassification = GetString(r["filler_metal_classification"]),
                FillerMetalStandard = GetString(r["filler_metal_standard"]),
                FillerMetalStandardModel = GetString(r["filler_metal_standard_model"]),
                FillerMetalType = GetString(r["filler_metal_type"]),
                FillerMetalSpec = GetString(r["filler_metal_spec"]),
                FluxGrade = GetString(r["flux_grade"]),
                FillerMetalOther = GetString(r["filler_metal_other"]),
                WeldMetalThickness = GetDouble(r["weld_metal_thickness"]) ?? 0,
                ActualPreheatTemp = GetDouble(r["actual_preheat_temp"]),
                ActualMaxInterpassTemp = GetDouble(r["actual_max_interpass_temp"]),
                ActualPostheatTemp = GetDouble(r["actual_postheat_temp"]),
                ActualPostheatHoldTime = GetDouble(r["actual_postheat_hold_time"]),
                PwhtCategory = (PwhtCategory)(int)(long)r["pwht_category"],
                ActualPwhtTemperature = GetString(r["actual_pwht_temperature"]),
                ActualPwhtHoldTime = GetDouble(r["actual_pwht_hold_time"]),
                ButtWeldPosition = GetString(r["butt_weld_position"]),
                FilletWeldPosition = GetString(r["fillet_weld_position"]),
                WeldingDirection = GetString(r["welding_direction"]),
                ShieldingGasType = GetString(r["shielding_gas_type"]),
                ShieldingGasMixRatio = GetString(r["shielding_gas_mix_ratio"]),
                ShieldingGasFlow = GetString(r["shielding_gas_flow"]),
                TailingGasType = GetString(r["tailing_gas_type"]),
                TailingGasFlow = GetString(r["tailing_gas_flow"]),
                TailingGasMixRatio = GetString(r["tailing_gas_mix_ratio"]),
                BackingGasType = GetString(r["backing_gas_type"]),
                BackingGasFlow = GetString(r["backing_gas_flow"]),
                BackingGasMixRatio = GetString(r["backing_gas_mix_ratio"]),
                Result = GetString(r["result"]),
                QualifiedBaseMetalThicknessMin = GetDouble(r["qualified_base_metal_thickness_min"]),
                QualifiedBaseMetalThicknessMax = GetDouble(r["qualified_base_metal_thickness_max"]),
                QualifiedFilletBaseMetalThicknessMin = GetDouble(r["qualified_fillet_base_metal_thickness_min"]),
                QualifiedFilletBaseMetalThicknessMax = GetDouble(r["qualified_fillet_base_metal_thickness_max"]),
                QualifiedRangeManual = GetBool(r["qualified_range_manual"]),
                TensileTestReportNo = GetString(r["tensile_test_report_no"]),
                BendTestReportNo = GetString(r["bend_test_report_no"]),
                ImpactTestReportNo = GetString(r["impact_test_report_no"]),
                MacroTestReportNo = GetString(r["macro_test_report_no"]),
                MicroTestReportNo = GetString(r["micro_test_report_no"]),
                VtResult = GetString(r["vt_result"]),
                PtResult = GetString(r["pt_result"]),
                MtResult = GetString(r["mt_result"]),
                UtResult = GetString(r["ut_result"]),
                RtResult = GetString(r["rt_result"]),
                Remarks = GetString(r["remarks"]),
                HasBacking = GetBool(r["has_backing"]),
                BackingMaterial = GetString(r["backing_material"]),
                GrooveType = GetString(r["groove_type"]),
                GrooveAngle = GetDouble(r["groove_angle"]),
                RootGap = GetDouble(r["root_gap"]),
                RootFace = GetDouble(r["root_face"]),
                JointSketchPath = GetString(r["joint_sketch_path"]),
                BendTestType = string.IsNullOrEmpty(GetString(r["bend_test_type"])) ? "横向弯曲" : GetString(r["bend_test_type"]),
                HasImpactTest = GetBool(r["has_impact_test"]),
                HasPassOver13mm = GetBool(r["has_pass_over_13mm"]),
                Table8Case = GetInt(r["table8_case"]) ?? 0,
                JointVariant = string.IsNullOrEmpty(GetString(r["joint_variant"])) ? "普通" : GetString(r["joint_variant"]),
                ButteringThickness = GetDouble(r["buttering_thickness"]) ?? 0,
                ButteringPwhtRequired = GetBool(r["buttering_pwht_required"]),
                ButteringPwhtTemperature = GetString(r["buttering_pwht_temperature"]),
                ButteringPwhtHoldTime = GetDouble(r["buttering_pwht_hold_time"]),
                SubsequentWeldMethodId = GetInt(r["subsequent_weld_method_id"]) ?? 0,
                SubsequentWeldMethodName = GetString(r["subsequent_weld_method_name"]),
                SubsequentFillerMetalId = GetInt(r["subsequent_filler_metal_id"]) ?? 0,
                SubsequentFillerMetalGrade = GetString(r["subsequent_filler_metal_grade"]),
                SubsequentFillerMetalClassification = GetString(r["subsequent_filler_metal_classification"]),
                SubsequentWeldMetalThickness = GetDouble(r["subsequent_weld_metal_thickness"]) ?? 0,
                SubsequentWeldPosition = GetString(r["subsequent_weld_position"]),
                QualifiedButteringThicknessMin = GetDouble(r["qualified_buttering_thickness_min"]),
                SurfacingMinThickness = GetDouble(r["surfacing_min_thickness"]),
                QualifiedSurfacingThicknessMin = GetDouble(r["qualified_surfacing_thickness_min"]),
                IsCladPlate = GetBool(r["is_clad_plate"]),
                CladStrengthParticipates = GetBool(r["clad_strength_participates"]),
                QualifiedCladThicknessMin = GetDouble(r["qualified_clad_thickness_min"]),
                QualifiedCladThicknessMax = GetDouble(r["qualified_clad_thickness_max"]),
                QualifiedCladWeldMetalThicknessMin = GetDouble(r["qualified_clad_weld_metal_thickness_min"]),
                QualifiedCladWeldMetalThicknessMax = GetDouble(r["qualified_clad_weld_metal_thickness_max"]),
                WeldOrder = GetString(r["weld_order"]),
                // 技术措施（2026-11-03 补：此前只写不读，表5 T-06/T-08 拿到的永远是 false，
                // 会把"单道改多道""改变摆动参数"一律判成未变更 —— 漏报比误报更危险）
                IsWeaving = GetBool(r["is_weaving"]),
                WeavingParams = GetString(r["weaving_params"]),
                CleaningMethod = GetString(r["cleaning_method"]),
                BackGougingMethod = GetString(r["back_gouging_method"]),
                IsSinglePassPerSide = GetNullableBool(r["is_single_pass_per_side"]),
                SingleWireMode = GetString(r["single_wire_mode"]),
                ContactTipToWorkDistance = GetDouble(r["contact_tip_to_work_distance"]),
                IsPeening = GetBool(r["is_peening"]),
                OtherMeasures = GetString(r["other_measures"]),
                TubeToTubesheetConnection = GetString(r["tube_to_tubesheet_connection"]),
                TubeToTubesheetCleaning = GetString(r["tube_to_tubesheet_cleaning"]),
                HasMetalInsert = GetBool(r["has_metal_insert"]),
                MetalInsertShapeSize = GetString(r["metal_insert_shape_size"]),
                // 签署栏：2026-11-09 起编制/审核/批准三环节都由 PQR 弹窗录入；
                // 「评定合格」只在批准栏为空时补系统值（手填优先）
                PreparedBy = GetString(r["prepared_by"]),
                PreparedDate = ParseDateOrNull(GetString(r["prepared_date"])),
                ReviewDate = ParseDateOrNull(GetString(r["review_date"])),
                ReviewedBy = GetString(r["reviewed_by"]),
                ApprovalDate = ParseDateOrNull(GetString(r["approval_date"])),
                ApprovedBy = GetString(r["approved_by"]),
                ThirdPartyInspector = GetString(r["third_party_inspector"]),
                ThirdPartyInspectionDate = ParseDateOrNull(GetString(r["third_party_inspection_date"]))
            };
        }
    }
}
