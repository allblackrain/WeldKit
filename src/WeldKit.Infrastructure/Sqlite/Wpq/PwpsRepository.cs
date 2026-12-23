using System;
using System.Collections.Generic;
using System.Data;
using Microsoft.Data.Sqlite;
using WeldKit.Application.Abstractions.Wpq;
using WeldKit.Domain.Wpq.Models;

namespace WeldKit.Infrastructure.Sqlite.Wpq
{
    public class PwpsRepository : WpqRepositoryBase, IWpqPwpsRepository
    {
        /// <summary>焊接评定数据仓储（独立库 WeldKit_Wpq.db）。</summary>
        public PwpsRepository(WpqDbFactory factory) : base(factory) { }

        public DataTable GetAll()
        {
            // joint_type_label：列表里要能一眼看出哪条是附录E 的规程。
            // 接头形式都是"角接"，只存 joint_type 的话两者在列表上完全一样。
            return ExecuteQuery(@"SELECT id, pwps_no, create_date, created_by, welding_method_name,
                  joint_type, is_tube_sheet, is_stud_weld,
                  CASE WHEN is_tube_sheet = 1 THEN '角接（换热管-管板）'
                       WHEN is_stud_weld = 1 THEN '角接（螺柱电弧焊）'
                       ELSE joint_type END AS joint_type_label,
                  base_metal1_grade, base_metal2_grade, base_metal1_thickness,
                  status
                  FROM pwps ORDER BY id DESC");
        }

        /// <summary>所有记录引用的接头简图相对路径（2026-11-13），供「清理无主简图」算差集。</summary>
        public IEnumerable<string> GetAllSketchPaths()
        {
            var list = new List<string>();
            DataTable dt = ExecuteQuery(
                "SELECT joint_sketch_path FROM pwps WHERE joint_sketch_path IS NOT NULL AND TRIM(joint_sketch_path) <> ''");
            foreach (DataRow r in dt.Rows)
            {
                string p = r[0] as string;
                if (!string.IsNullOrWhiteSpace(p)) list.Add(p);
            }
            return list;
        }

        public DataTable GetByStatus(string status)
        {
            return ExecuteQuery("SELECT id, pwps_no, create_date, created_by, welding_method_name, joint_type, base_metal1_grade, base_metal2_grade, base_metal1_thickness, status FROM pwps WHERE status=@st ORDER BY id DESC",
                new Dictionary<string, object> { { "@st", status } });
        }

        public Pwps GetById(int id)
        {
            var dt = ExecuteQuery("SELECT * FROM pwps WHERE id=@id",
                new Dictionary<string, object> { { "@id", id } });
            if (dt.Rows.Count == 0) return null;
            var p = MapPwps(dt.Rows[0]);
            p.Processes = GetProcessList(id);
            p.MethodRanges = GetMethodRangeList(id);
            p.TubeSheet = GetTubeSheet(id);
            if (p.IsStudWeld) p.StudWeld = GetStudWeld(id);
            return p;
        }

        private System.Collections.Generic.List<PwpsProcess> GetProcessList(int pwpsId)
        {
            var dt = GetProcesses(pwpsId);
            var list = new System.Collections.Generic.List<PwpsProcess>();
            foreach (DataRow r in dt.Rows)
            {
                list.Add(new PwpsProcess
                {
                    Id = (int)(long)r["id"],
                    PwpsId = pwpsId,
                    Seq = GetInt(r["seq"]) ?? 0,
                    WeldLayer = GetString(r["weld_layer"]),
                    WeldPass = GetString(r["weld_pass"]),
                    WeldingMethodId = GetInt(r["welding_method_id"]) ?? 0,
                    WeldingMethodName = GetString(r["welding_method_name"]),
                    MechanizationLevel = GetString(r["mechanization_level"]),
                    FillerMetalId = GetInt(r["filler_metal_id"]) ?? 0,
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

        public Pwps GetByNo(string pwpsNo)
        {
            var dt = ExecuteQuery("SELECT * FROM pwps WHERE pwps_no=@no",
                new Dictionary<string, object> { { "@no", pwpsNo } });
            if (dt.Rows.Count == 0) return null;
            return MapPwps(dt.Rows[0]);
        }

        public int Insert(Pwps p)
        {
            string sql = @"INSERT INTO pwps (
                          pwps_no, create_date, created_by, reviewed_by, review_date, approved_by,
                          approval_date, welding_method_id, welding_method_name, mechanization_level, joint_type, is_tube_sheet, is_stud_weld,
                          groove_type, groove_angle, root_gap, root_face, has_backing, backing_material,
                          joint_sketch_path, joint_variant, buttering_thickness, buttering_pwht_required, buttering_pwht_temperature, buttering_pwht_hold_time,
                          subsequent_weld_position, qualified_buttering_thickness_min, qualified_base_metal_thickness_min, qualified_base_metal_thickness_max, qualified_fillet_base_metal_thickness_min, qualified_fillet_base_metal_thickness_max,
                          qualified_range_manual, base_metal1_id, base_metal1_grade, base_metal1_category, base_metal1_group, base_metal1_standard,
                          base_metal1_thickness, base_metal1_outer_diameter, base_metal1_wall_thickness, base_metal1_other, base_metal2_id, base_metal2_grade,
                          base_metal2_category, base_metal2_group, base_metal2_standard, base_metal2_thickness, base_metal2_outer_diameter, base_metal2_wall_thickness,
                          base_metal2_other, filler_metal_id, filler_metal_grade, filler_metal_classification, filler_metal_standard, filler_metal_standard_model, filler_metal_type,
                          filler_metal_spec, flux_grade, filler_metal_other, min_preheat_temp, max_interpass_temp, postheat_temp,
                          postheat_hold_time, pwht_category, pwht_temperature, pwht_hold_time, butt_weld_position, fillet_weld_position,
                          welding_direction, shielding_gas_type, shielding_gas_mix_ratio, shielding_gas_flow, tailing_gas_type, tailing_gas_flow,
                          tailing_gas_mix_ratio, backing_gas_type, backing_gas_flow, backing_gas_mix_ratio, is_weaving, weaving_params,
                          cleaning_method, back_gouging_method, is_single_pass_per_side, single_wire_mode, contact_tip_to_work_distance, is_peening,
                          tube_to_tubesheet_connection, tube_to_tubesheet_cleaning, has_metal_insert, metal_insert_shape_size, other_measures, bend_test_type,
                          has_impact_test, has_pass_over_13mm, table8_case, status, remarks, inspection_requirements,
                          is_clad_plate, clad_strength_participates, weld_order, surfacing_min_thickness, qualified_clad_thickness_min,
                          qualified_clad_thickness_max, qualified_clad_weld_metal_thickness_min, qualified_clad_weld_metal_thickness_max, qualified_surfacing_thickness_min)
                          VALUES (
                          @no, @date, @created, @reviewed, @rdate, @approved,
                          @adate, @wm_id, @wm_name, @mech, @jt, @its, @studw,
                          @gt, @ga, @rg, @rf, @hb, @bm,
                          @jsp, @jv, @bthick, @bpwht_req, @bpwht_temp, @bpwht_hold,
                          @swpos, @qbtmin2, @qrbmin, @qrbmax, @qrfmin, @qrfmax,
                          @qrmanual, @bm1id, @bm1g, @bm1c, @bm1gr, @bm1s,
                          @bm1t, @bm1od, @bm1wt, @bm1o, @bm2id, @bm2g,
                          @bm2c, @bm2gr, @bm2s, @bm2t, @bm2od, @bm2wt,
                          @bm2o, @fm_id, @fmg, @fmc, @fms, @fmsm, @fmt,
                          @fmd, @fg, @fmo, @mpt, @mit, @pht,
                          @phtt, @pwc, @pwtemp, @pwht, @bwp, @fwp,
                          @wd, @sgt, @sgmr, @sgf, @tgt, @tgf,
                          @tgmr, @bgt, @bgf, @bgmr, @iw, @wp,
                          @cm, @bgm, @ispp, @isw, @ctd, @ip,
                          @ttc, @ttcl, @hmi, @miss, @om, @btt,
                          @hit, @hpo13, @t8c, @status, @rem, @insp,
                          @isclad, @csp, @weldorder, @surfminthick, @qcladmin,
                          @qcladmax, @qcladwmin, @qcladwmax, @qsurfmin);
                          SELECT last_insert_rowid();";
            var parms = new Dictionary<string, object>
            {
                { "@no", p.PwpsNo }, { "@date", p.CreateDate.ToString("yyyy-MM-dd") },
                { "@created", p.CreatedBy }, { "@reviewed", p.ReviewedBy }, { "@approved", p.ApprovedBy },
                { "@rdate", (object)p.ReviewDate?.ToString("yyyy-MM-dd") ?? DBNull.Value },
                { "@adate", (object)p.ApprovalDate?.ToString("yyyy-MM-dd") ?? DBNull.Value },
                { "@wm_id", RefId(p.WeldingMethodId) }, { "@wm_name", p.WeldingMethodName }, { "@mech", (object)p.MechanizationLevel ?? DBNull.Value },
                { "@jt", p.JointType }, { "@its", p.IsTubeSheet ? 1 : 0 }, { "@studw", p.IsStudWeld ? 1 : 0 },
                { "@gt", (object)p.GrooveType ?? DBNull.Value },
                { "@ga", (object)p.GrooveAngle ?? DBNull.Value }, { "@rg", (object)p.RootGap ?? DBNull.Value },
                { "@rf", (object)p.RootFace ?? DBNull.Value }, { "@hb", p.HasBacking ? 1 : 0 },
                { "@bm", (object)p.BackingMaterial ?? DBNull.Value }, { "@jsp", (object)p.JointSketchPath ?? DBNull.Value },
                { "@jv", (object)p.JointVariant ?? "普通" },
                { "@bthick", p.ButteringThickness },                { "@bpwht_req", p.ButteringPwhtRequired ? 1 : 0 },
                { "@bpwht_temp", (object)p.ButteringPwhtTemperature ?? DBNull.Value },
                { "@bpwht_hold", (object)p.ButteringPwhtHoldTime ?? DBNull.Value },
                { "@swpos", (object)p.SubsequentWeldPosition ?? DBNull.Value },
                { "@qbtmin2", (object)p.QualifiedButteringThicknessMin ?? DBNull.Value },
                { "@qrbmin", (object)p.QualifiedBaseMetalThicknessMin ?? DBNull.Value },
                { "@qrbmax", (object)p.QualifiedBaseMetalThicknessMax ?? DBNull.Value },
                { "@qrfmin", (object)p.QualifiedFilletBaseMetalThicknessMin ?? DBNull.Value },
                { "@qrfmax", (object)p.QualifiedFilletBaseMetalThicknessMax ?? DBNull.Value },
                { "@qrmanual", p.QualifiedRangeManual ? 1 : 0 },
                { "@bm1id", RefId(p.BaseMetal1Id) }, { "@bm1g", p.BaseMetal1Grade },
                { "@bm1c", p.BaseMetal1Category }, { "@bm1gr", p.BaseMetal1Group },
                { "@bm1s", (object)p.BaseMetal1Standard ?? DBNull.Value }, { "@bm1t", (object)p.BaseMetal1Thickness ?? DBNull.Value },
                { "@bm1od", (object)p.BaseMetal1OuterDiameter ?? DBNull.Value }, { "@bm1wt", (object)p.BaseMetal1WallThickness ?? DBNull.Value },
                { "@bm1o", (object)p.BaseMetal1Other ?? DBNull.Value },
                { "@bm2id", (object)p.BaseMetal2Id ?? DBNull.Value }, { "@bm2g", (object)p.BaseMetal2Grade ?? DBNull.Value },
                { "@bm2c", (object)p.BaseMetal2Category ?? DBNull.Value }, { "@bm2gr", (object)p.BaseMetal2Group ?? DBNull.Value },
                { "@bm2s", (object)p.BaseMetal2Standard ?? DBNull.Value }, { "@bm2t", (object)p.BaseMetal2Thickness ?? DBNull.Value },
                { "@bm2od", (object)p.BaseMetal2OuterDiameter ?? DBNull.Value }, { "@bm2wt", (object)p.BaseMetal2WallThickness ?? DBNull.Value },
                { "@bm2o", (object)p.BaseMetal2Other ?? DBNull.Value },
                { "@fm_id", RefId(p.FillerMetalId) }, { "@fmg", p.FillerMetalGrade },
                { "@fmc", p.FillerMetalClassification }, { "@fms", p.FillerMetalStandard }, { "@fmsm", p.FillerMetalStandardModel },
                { "@fmt", p.FillerMetalType }, { "@fmd", TextOrNull(p.FillerMetalSpec) },
                { "@fg", (object)p.FluxGrade ?? DBNull.Value },
                { "@fmo", (object)p.FillerMetalOther ?? DBNull.Value },
                { "@mpt", (object)p.MinPreheatTemp ?? DBNull.Value }, { "@mit", (object)p.MaxInterpassTemp ?? DBNull.Value },
                { "@pht", (object)p.PostheatTemp ?? DBNull.Value }, { "@phtt", (object)p.PostheatHoldTime ?? DBNull.Value },
                { "@pwc", (int)p.PwhtCategory }, { "@pwtemp", (object)p.PwhtTemperature ?? DBNull.Value },
                { "@pwht", (object)p.PwhtHoldTime ?? DBNull.Value },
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
                { "@ip", p.IsPeening ? 1 : 0 },
                { "@ttc", (object)p.TubeToTubesheetConnection ?? DBNull.Value },
                { "@ttcl", (object)p.TubeToTubesheetCleaning ?? DBNull.Value },
                { "@hmi", p.HasMetalInsert ? 1 : 0 },
                { "@miss", (object)p.MetalInsertShapeSize ?? DBNull.Value },
                { "@om", (object)p.OtherMeasures ?? DBNull.Value },
                { "@btt", (object)p.BendTestType ?? DBNull.Value },
                { "@hit", p.HasImpactTest ? 1 : 0 },
                { "@hpo13", p.HasPassOver13mm ? 1 : 0 },
                { "@t8c", p.Table8Case },
                { "@status", p.Status }, { "@rem", (object)p.Remarks ?? DBNull.Value },
                { "@insp", (object)p.InspectionRequirements ?? DBNull.Value },
                { "@isclad", p.IsCladPlate ? 1 : 0 }, { "@csp", p.CladStrengthParticipates ? 1 : 0 },
                { "@weldorder", TextOrNull(p.WeldOrder) },
                { "@surfminthick", (object)p.SurfacingMinThickness ?? DBNull.Value },
                { "@qcladmin", (object)p.QualifiedCladThicknessMin ?? DBNull.Value },
                { "@qcladmax", (object)p.QualifiedCladThicknessMax ?? DBNull.Value },
                { "@qcladwmin", (object)p.QualifiedCladWeldMetalThicknessMin ?? DBNull.Value },
                { "@qcladwmax", (object)p.QualifiedCladWeldMetalThicknessMax ?? DBNull.Value },
                { "@qsurfmin", (object)p.QualifiedSurfacingThicknessMin ?? DBNull.Value }
            };
            // 主表 + 工艺参数子表 + 每方法厚度范围子表 必须原子写入
            int newId = 0;
            ExecuteInTransaction((conn, tran) =>
            {
                newId = Convert.ToInt32(ExecuteScalar(conn, tran, sql, parms));
                SaveProcesses(conn, tran, newId, p.Processes);
                SaveMethodRanges(conn, tran, newId, p.MethodRanges);
                SaveTubeSheet(conn, tran, newId, p.TubeSheet);
                SaveStudWeld(conn, tran, newId, p);
            });
            return newId;
        }

        public void Update(Pwps p)
        {
            string sql = @"UPDATE pwps SET
                pwps_no=@no, create_date=@date, created_by=@created, reviewed_by=@reviewed, review_date=@rdate,
                approved_by=@approved, approval_date=@adate,
                welding_method_id=@wm_id, welding_method_name=@wm_name, mechanization_level=@mech,
                joint_type=@jt, is_tube_sheet=@its, is_stud_weld=@studw, groove_type=@gt, groove_angle=@ga, root_gap=@rg, root_face=@rf,
                has_backing=@hb, backing_material=@bm, joint_sketch_path=@jsp,
                joint_variant=@jv, buttering_thickness=@bthick,
                buttering_pwht_required=@bpwht_req,
                buttering_pwht_temperature=@bpwht_temp, buttering_pwht_hold_time=@bpwht_hold,
                subsequent_weld_position=@swpos,
                qualified_buttering_thickness_min=@qbtmin2,
                qualified_base_metal_thickness_min=@qrbmin, qualified_base_metal_thickness_max=@qrbmax,
                qualified_fillet_base_metal_thickness_min=@qrfmin, qualified_fillet_base_metal_thickness_max=@qrfmax,
                qualified_range_manual=@qrmanual,
                base_metal1_id=@bm1id, base_metal1_grade=@bm1g, base_metal1_category=@bm1c,
                base_metal1_group=@bm1gr, base_metal1_standard=@bm1s, base_metal1_thickness=@bm1t,
                base_metal1_outer_diameter=@bm1od, base_metal1_wall_thickness=@bm1wt, base_metal1_other=@bm1o,
                base_metal2_id=@bm2id, base_metal2_grade=@bm2g, base_metal2_category=@bm2c,
                base_metal2_group=@bm2gr, base_metal2_standard=@bm2s, base_metal2_thickness=@bm2t,
                base_metal2_outer_diameter=@bm2od, base_metal2_wall_thickness=@bm2wt, base_metal2_other=@bm2o,
                filler_metal_id=@fm_id, filler_metal_grade=@fmg, filler_metal_classification=@fmc,
                filler_metal_standard=@fms, filler_metal_standard_model=@fmsm, filler_metal_type=@fmt,
                filler_metal_spec=@fmd, flux_grade=@fg, filler_metal_other=@fmo,
                min_preheat_temp=@mpt, max_interpass_temp=@mit,
                postheat_temp=@pht, postheat_hold_time=@phtt,
                pwht_category=@pwc, pwht_temperature=@pwtemp, pwht_hold_time=@pwht,
                butt_weld_position=@bwp, fillet_weld_position=@fwp, welding_direction=@wd,
                shielding_gas_type=@sgt, shielding_gas_mix_ratio=@sgmr, shielding_gas_flow=@sgf,
                tailing_gas_type=@tgt, tailing_gas_flow=@tgf, tailing_gas_mix_ratio=@tgmr,
                backing_gas_type=@bgt, backing_gas_flow=@bgf, backing_gas_mix_ratio=@bgmr,
                is_weaving=@iw, weaving_params=@wp, cleaning_method=@cm, back_gouging_method=@bgm,
                is_single_pass_per_side=@ispp, single_wire_mode=@isw,
                contact_tip_to_work_distance=@ctd, is_peening=@ip,
                tube_to_tubesheet_connection=@ttc, tube_to_tubesheet_cleaning=@ttcl,
                has_metal_insert=@hmi, metal_insert_shape_size=@miss,
                other_measures=@om,
                bend_test_type=@btt, has_impact_test=@hit,
                has_pass_over_13mm=@hpo13, table8_case=@t8c,
                is_clad_plate=@isclad, clad_strength_participates=@csp,
                weld_order=@weldorder,
                surfacing_min_thickness=@surfminthick,
                qualified_clad_thickness_min=@qcladmin, qualified_clad_thickness_max=@qcladmax,
                qualified_clad_weld_metal_thickness_min=@qcladwmin, qualified_clad_weld_metal_thickness_max=@qcladwmax,
                qualified_surfacing_thickness_min=@qsurfmin,
                status=@status, remarks=@rem, inspection_requirements=@insp,
                updated_at=datetime('now','localtime')
                WHERE id=@id";
            var parms = new Dictionary<string, object>
            {
                { "@id", p.Id }, { "@no", p.PwpsNo }, { "@date", p.CreateDate.ToString("yyyy-MM-dd") },
                { "@created", p.CreatedBy }, { "@reviewed", (object)p.ReviewedBy ?? DBNull.Value },
                { "@approved", (object)p.ApprovedBy ?? DBNull.Value },
                { "@rdate", (object)p.ReviewDate?.ToString("yyyy-MM-dd") ?? DBNull.Value },
                { "@adate", (object)p.ApprovalDate?.ToString("yyyy-MM-dd") ?? DBNull.Value },
                { "@wm_id", RefId(p.WeldingMethodId) }, { "@wm_name", p.WeldingMethodName },
                { "@mech", (object)p.MechanizationLevel ?? DBNull.Value },
                { "@jt", p.JointType }, { "@its", p.IsTubeSheet ? 1 : 0 }, { "@studw", p.IsStudWeld ? 1 : 0 },
                { "@gt", (object)p.GrooveType ?? DBNull.Value },
                { "@ga", (object)p.GrooveAngle ?? DBNull.Value }, { "@rg", (object)p.RootGap ?? DBNull.Value },
                { "@rf", (object)p.RootFace ?? DBNull.Value }, { "@hb", p.HasBacking ? 1 : 0 },
                { "@bm", (object)p.BackingMaterial ?? DBNull.Value },
                { "@jsp", (object)p.JointSketchPath ?? DBNull.Value },
                { "@jv", (object)p.JointVariant ?? "普通" },
                { "@bthick", p.ButteringThickness },                { "@bpwht_req", p.ButteringPwhtRequired ? 1 : 0 },
                { "@bpwht_temp", (object)p.ButteringPwhtTemperature ?? DBNull.Value },
                { "@bpwht_hold", (object)p.ButteringPwhtHoldTime ?? DBNull.Value },
                { "@swpos", (object)p.SubsequentWeldPosition ?? DBNull.Value },
                { "@qbtmin2", (object)p.QualifiedButteringThicknessMin ?? DBNull.Value },
                { "@qrbmin", (object)p.QualifiedBaseMetalThicknessMin ?? DBNull.Value },
                { "@qrbmax", (object)p.QualifiedBaseMetalThicknessMax ?? DBNull.Value },
                { "@qrfmin", (object)p.QualifiedFilletBaseMetalThicknessMin ?? DBNull.Value },
                { "@qrfmax", (object)p.QualifiedFilletBaseMetalThicknessMax ?? DBNull.Value },
                { "@qrmanual", p.QualifiedRangeManual ? 1 : 0 },
                { "@bm1id", RefId(p.BaseMetal1Id) }, { "@bm1g", p.BaseMetal1Grade },
                { "@bm1c", p.BaseMetal1Category }, { "@bm1gr", p.BaseMetal1Group },
                { "@bm1s", (object)p.BaseMetal1Standard ?? DBNull.Value }, { "@bm1t", (object)p.BaseMetal1Thickness ?? DBNull.Value },
                { "@bm1od", (object)p.BaseMetal1OuterDiameter ?? DBNull.Value }, { "@bm1wt", (object)p.BaseMetal1WallThickness ?? DBNull.Value },
                { "@bm1o", (object)p.BaseMetal1Other ?? DBNull.Value },
                { "@bm2id", (object)p.BaseMetal2Id ?? DBNull.Value }, { "@bm2g", (object)p.BaseMetal2Grade ?? DBNull.Value },
                { "@bm2c", (object)p.BaseMetal2Category ?? DBNull.Value }, { "@bm2gr", (object)p.BaseMetal2Group ?? DBNull.Value },
                { "@bm2s", (object)p.BaseMetal2Standard ?? DBNull.Value }, { "@bm2t", (object)p.BaseMetal2Thickness ?? DBNull.Value },
                { "@bm2od", (object)p.BaseMetal2OuterDiameter ?? DBNull.Value }, { "@bm2wt", (object)p.BaseMetal2WallThickness ?? DBNull.Value },
                { "@bm2o", (object)p.BaseMetal2Other ?? DBNull.Value },
                { "@fm_id", RefId(p.FillerMetalId) }, { "@fmg", p.FillerMetalGrade },
                { "@fmc", p.FillerMetalClassification },
                { "@fms", (object)p.FillerMetalStandard ?? DBNull.Value },
                { "@fmsm", (object)p.FillerMetalStandardModel ?? DBNull.Value },
                { "@fmt", (object)p.FillerMetalType ?? DBNull.Value },
                { "@fmd", TextOrNull(p.FillerMetalSpec) },
                { "@fg", (object)p.FluxGrade ?? DBNull.Value },
                { "@fmo", (object)p.FillerMetalOther ?? DBNull.Value },
                { "@mpt", (object)p.MinPreheatTemp ?? DBNull.Value }, { "@mit", (object)p.MaxInterpassTemp ?? DBNull.Value },
                { "@pht", (object)p.PostheatTemp ?? DBNull.Value }, { "@phtt", (object)p.PostheatHoldTime ?? DBNull.Value },
                { "@pwc", (int)p.PwhtCategory }, { "@pwtemp", (object)p.PwhtTemperature ?? DBNull.Value },
                { "@pwht", (object)p.PwhtHoldTime ?? DBNull.Value },
                { "@bwp", (object)p.ButtWeldPosition ?? DBNull.Value }, { "@fwp", (object)p.FilletWeldPosition ?? DBNull.Value },
                { "@wd", (object)p.WeldingDirection ?? DBNull.Value },
                { "@sgt", (object)p.ShieldingGasType ?? DBNull.Value }, { "@sgmr", (object)p.ShieldingGasMixRatio ?? DBNull.Value }, { "@sgf", TextOrNull(p.ShieldingGasFlow) },
                { "@tgt", (object)p.TailingGasType ?? DBNull.Value }, { "@tgf", TextOrNull(p.TailingGasFlow) }, { "@tgmr", (object)p.TailingGasMixRatio ?? DBNull.Value },
                { "@bgt", (object)p.BackingGasType ?? DBNull.Value }, { "@bgf", TextOrNull(p.BackingGasFlow) },                 { "@bgmr", (object)p.BackingGasMixRatio ?? DBNull.Value },
                { "@iw", p.IsWeaving ? 1 : 0 },
                { "@wp", (object)p.WeavingParams ?? DBNull.Value },
                { "@cm", (object)p.CleaningMethod ?? DBNull.Value }, { "@bgm", (object)p.BackGougingMethod ?? DBNull.Value },
                { "@ispp", TriState(p.IsSinglePassPerSide) }, { "@isw", TextOrNull(p.SingleWireMode) },
                { "@ctd", (object)p.ContactTipToWorkDistance ?? DBNull.Value },
                { "@ip", p.IsPeening ? 1 : 0 },
                { "@ttc", (object)p.TubeToTubesheetConnection ?? DBNull.Value },
                { "@ttcl", (object)p.TubeToTubesheetCleaning ?? DBNull.Value },
                { "@hmi", p.HasMetalInsert ? 1 : 0 },
                { "@miss", (object)p.MetalInsertShapeSize ?? DBNull.Value },
                { "@om", (object)p.OtherMeasures ?? DBNull.Value },
                { "@btt", (object)p.BendTestType ?? DBNull.Value },
                { "@hit", p.HasImpactTest ? 1 : 0 },
                { "@hpo13", p.HasPassOver13mm ? 1 : 0 },
                { "@t8c", p.Table8Case },
                { "@status", p.Status }, { "@rem", (object)p.Remarks ?? DBNull.Value },
                { "@insp", (object)p.InspectionRequirements ?? DBNull.Value },
                { "@isclad", p.IsCladPlate ? 1 : 0 }, { "@csp", p.CladStrengthParticipates ? 1 : 0 },
                { "@weldorder", TextOrNull(p.WeldOrder) },
                { "@surfminthick", (object)p.SurfacingMinThickness ?? DBNull.Value },
                { "@qcladmin", (object)p.QualifiedCladThicknessMin ?? DBNull.Value },
                { "@qcladmax", (object)p.QualifiedCladThicknessMax ?? DBNull.Value },
                { "@qcladwmin", (object)p.QualifiedCladWeldMetalThicknessMin ?? DBNull.Value },
                { "@qcladwmax", (object)p.QualifiedCladWeldMetalThicknessMax ?? DBNull.Value },
                { "@qsurfmin", (object)p.QualifiedSurfacingThicknessMin ?? DBNull.Value }
            };
            // 原实现只重写了“每方法厚度范围”子表，工艺参数子表(pwps_process)从未保存，
            // 导致编辑 pWPS 时对“按焊层/焊道的焊接工艺参数”的修改被静默丢弃。现一并纳入同一事务。
            ExecuteInTransaction((conn, tran) =>
            {
                ExecuteNonQuery(conn, tran, sql, parms);
                SaveProcesses(conn, tran, p.Id, p.Processes);
                SaveMethodRanges(conn, tran, p.Id, p.MethodRanges);
                SaveTubeSheet(conn, tran, p.Id, p.TubeSheet);
                SaveStudWeld(conn, tran, p.Id, p);
            });
        }

        public void UpdateStatus(int id, string status)
        {
            ExecuteNonQuery("UPDATE pwps SET status=@st, updated_at=datetime('now','localtime') WHERE id=@id",
                new Dictionary<string, object> { { "@id", id }, { "@st", status } });
        }

        public void Delete(int id)
        {
            // 按“子表 → 主表”顺序在单一事务内清理，避免中途失败留下半截数据
            ExecuteInTransaction((conn, tran) =>
            {
                ExecuteNonQuery(conn, tran, "DELETE FROM pwps_process WHERE pwps_id=@id",
                    new Dictionary<string, object> { { "@id", id } });
                ExecuteNonQuery(conn, tran, "DELETE FROM pwps_method_range WHERE pwps_id=@id",
                    new Dictionary<string, object> { { "@id", id } });
                ExecuteNonQuery(conn, tran, "DELETE FROM pwps_tube_sheet WHERE pwps_id=@id",
                    new Dictionary<string, object> { { "@id", id } });
                ExecuteNonQuery(conn, tran, "DELETE FROM pwps_stud_weld WHERE pwps_id=@id",
                    new Dictionary<string, object> { { "@id", id } });
                ExecuteNonQuery(conn, tran, "DELETE FROM pwps WHERE id=@id",
                    new Dictionary<string, object> { { "@id", id } });
            });
        }

        public DataTable GetProcesses(int pwpsId)
        {
            return ExecuteQuery("SELECT * FROM pwps_process WHERE pwps_id=@id ORDER BY seq, id",
                new Dictionary<string, object> { { "@id", pwpsId } });
        }

        /// <summary>每种焊接方法的厚度覆盖范围（表G.1）</summary>
        public DataTable GetMethodRanges(int pwpsId)
        {
            return ExecuteQuery("SELECT * FROM pwps_method_range WHERE pwps_id=@id ORDER BY seq, id",
                new Dictionary<string, object> { { "@id", pwpsId } });
        }

        private System.Collections.Generic.List<PwpsMethodRange> GetMethodRangeList(int pwpsId)
        {
            var list = new System.Collections.Generic.List<PwpsMethodRange>();
            foreach (DataRow r in GetMethodRanges(pwpsId).Rows)
            {
                list.Add(new PwpsMethodRange
                {
                    Id = (int)(long)r["id"],
                    PwpsId = pwpsId,
                    Seq = GetInt(r["seq"]) ?? 0,
                    WeldingMethodId = GetInt(r["welding_method_id"]) ?? 0,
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

        /// <summary>整体重写某 pWPS 的“每种焊接方法厚度覆盖范围”子表</summary>
        public void SaveMethodRanges(int pwpsId, System.Collections.Generic.List<PwpsMethodRange> ranges)
        {
            ExecuteInTransaction((conn, tran) => SaveMethodRanges(conn, tran, pwpsId, ranges));
        }

        /// <summary>整体重写某 pWPS 的“每种焊接方法厚度覆盖范围”子表（在调用方事务内执行）</summary>
        public void SaveMethodRanges(SqliteConnection conn, SqliteTransaction tran, int pwpsId, System.Collections.Generic.List<PwpsMethodRange> ranges)
        {
            ExecuteNonQuery(conn, tran, "DELETE FROM pwps_method_range WHERE pwps_id=@id",
                new Dictionary<string, object> { { "@id", pwpsId } });
            if (ranges == null) return;
            int seq = 0;
            foreach (var mr in ranges)
            {
                seq++;
                string sql = @"INSERT INTO pwps_method_range (pwps_id, seq, welding_method_id, welding_method_name,
                              filler_metal_classification, clad_layer_side, weld_metal_thickness,
                              base_metal_thickness_min, base_metal_thickness_max,
                              weld_metal_thickness_min, weld_metal_thickness_max, range_manual, remarks)
                              VALUES (@pid, @seq, @wmid, @wmname,
                              @fmc, @side, @wmt,
                              @bmin, @bmax, @wmin, @wmax, @rm, @rem)";
                ExecuteNonQuery(conn, tran, sql, new Dictionary<string, object>
                {
                    { "@pid", pwpsId }, { "@seq", seq },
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

        public void SaveProcesses(int pwpsId, System.Collections.Generic.List<PwpsProcess> processes)
        {
            ExecuteInTransaction((conn, tran) => SaveProcesses(conn, tran, pwpsId, processes));
        }

        /// <summary>整体重写工艺参数子表（在调用方事务内执行）</summary>
        public void SaveProcesses(SqliteConnection conn, SqliteTransaction tran, int pwpsId, System.Collections.Generic.List<PwpsProcess> processes)
        {
            ExecuteNonQuery(conn, tran, "DELETE FROM pwps_process WHERE pwps_id=@id",
                new Dictionary<string, object> { { "@id", pwpsId } });
            if (processes == null) return;
            int seq = 0;
            foreach (var pr in processes)
            {
                seq++;
                string sql = @"INSERT INTO pwps_process (pwps_id, seq, weld_layer, weld_pass,
                              welding_method_id, welding_method_name, mechanization_level,
                              filler_metal_id, filler_metal_grade, filler_metal_classification, filler_metal_standard, filler_metal_standard_model,
                              filler_metal_type, filler_metal_spec, flux_grade,
                              current_type, welding_current_min, welding_current_max,
                              welding_current_base_min, welding_current_base_max,
                              arc_voltage_min, arc_voltage_max, welding_speed_min, welding_speed_max,
                              heat_input, tungsten_type, tungsten_diameter, nozzle_diameter,
                              metal_transfer_mode, contact_tip_to_work_distance)
                              VALUES (@pid, @seq, @wl, @wp, @wmid, @wmname, @mech,
                              @fmid, @fmg, @fmc, @fms, @fmsm, @fmt, @fmd, @fg,
                              @ct, @wcm, @wcx, @wcbm, @wcbx, @avm, @avx, @wsm, @wsx, @hi,
                              @tt, @td, @nd, @mtm, @ctd)";
                ExecuteNonQuery(conn, tran, sql, new Dictionary<string, object>
                {
                    { "@pid", pwpsId }, { "@seq", seq },
                    { "@wl", (object)pr.WeldLayer ?? DBNull.Value }, { "@wp", (object)pr.WeldPass ?? DBNull.Value },
                    { "@wmid", (object)pr.WeldingMethodId ?? DBNull.Value }, { "@wmname", (object)pr.WeldingMethodName ?? DBNull.Value }, { "@mech", (object)pr.MechanizationLevel ?? DBNull.Value },
                    { "@fmid", (object)pr.FillerMetalId ?? DBNull.Value }, { "@fmg", (object)pr.FillerMetalGrade ?? DBNull.Value },
                    { "@fmc", (object)pr.FillerMetalClassification ?? DBNull.Value }, { "@fms", (object)pr.FillerMetalStandard ?? DBNull.Value }, { "@fmsm", (object)pr.FillerMetalStandardModel ?? DBNull.Value }, { "@fmt", (object)pr.FillerMetalType ?? DBNull.Value },
                    { "@fmd", TextOrNull(pr.FillerMetalSpec) }, { "@fg", (object)pr.FluxGrade ?? DBNull.Value },
                    { "@ct", (object)pr.CurrentType ?? DBNull.Value },
                    { "@wcm", (object)pr.WeldingCurrentMin ?? DBNull.Value }, { "@wcx", (object)pr.WeldingCurrentMax ?? DBNull.Value },
                    { "@wcbm", (object)pr.WeldingCurrentBaseMin ?? DBNull.Value }, { "@wcbx", (object)pr.WeldingCurrentBaseMax ?? DBNull.Value },
                    { "@avm", (object)pr.ArcVoltageMin ?? DBNull.Value }, { "@avx", (object)pr.ArcVoltageMax ?? DBNull.Value },
                    { "@wsm", (object)pr.WeldingSpeedMin ?? DBNull.Value }, { "@wsx", (object)pr.WeldingSpeedMax ?? DBNull.Value },
                    { "@hi", (object)pr.HeatInput ?? DBNull.Value },
                    { "@tt", (object)pr.TungstenType ?? DBNull.Value }, { "@td", (object)pr.TungstenDiameter ?? DBNull.Value },
                    { "@nd", (object)pr.NozzleDiameter ?? DBNull.Value }, { "@mtm", (object)pr.MetalTransferMode ?? DBNull.Value },
                    { "@ctd", (object)pr.ContactTipToWorkDistance ?? DBNull.Value }
                });
            }
        }

        public DataTable Search(string keyword)
        {
            return ExecuteQuery(
                @"SELECT id, pwps_no, create_date, created_by, welding_method_name, joint_type,
                  base_metal1_grade, base_metal2_grade, base_metal1_thickness, status
                  FROM pwps WHERE pwps_no LIKE @kw OR base_metal1_grade LIKE @kw OR welding_method_name LIKE @kw
                  ORDER BY id DESC",
                new Dictionary<string, object> { { "@kw", $"%{keyword}%" } });
        }

        private Pwps MapPwps(DataRow r)
        {
            return new Pwps
            {
                Id = (int)(long)r["id"],
                PwpsNo = GetString(r["pwps_no"]),
                CreateDate = DateTime.Parse(GetString(r["create_date"])),
                CreatedBy = GetString(r["created_by"]),
                ReviewedBy = GetString(r["reviewed_by"]),
                ReviewDate = ParseDateOrNull(GetString(r["review_date"])),
                ApprovedBy = GetString(r["approved_by"]),
                ApprovalDate = ParseDateOrNull(GetString(r["approval_date"])),
                WeldingMethodId = GetInt(r["welding_method_id"]) ?? 0,
                WeldingMethodName = GetString(r["welding_method_name"]),
                MechanizationLevel = GetString(r["mechanization_level"]),
                JointType = GetString(r["joint_type"]),
                IsTubeSheet = GetBool(r["is_tube_sheet"]),
                IsStudWeld = r.Table.Columns.Contains("is_stud_weld") && GetBool(r["is_stud_weld"]),
                GrooveType = GetString(r["groove_type"]),
                GrooveAngle = GetDouble(r["groove_angle"]),
                RootGap = GetDouble(r["root_gap"]),
                RootFace = GetDouble(r["root_face"]),
                HasBacking = GetBool(r["has_backing"]),
                BackingMaterial = GetString(r["backing_material"]),
                JointSketchPath = GetString(r["joint_sketch_path"]),
                JointVariant = GetString(r["joint_variant"]),
                ButteringThickness = GetDouble(r["buttering_thickness"]) ?? 0,
                ButteringPwhtRequired = GetBool(r["buttering_pwht_required"]),
                ButteringPwhtTemperature = GetString(r["buttering_pwht_temperature"]),
                ButteringPwhtHoldTime = GetDouble(r["buttering_pwht_hold_time"]),
                SubsequentWeldPosition = GetString(r["subsequent_weld_position"]),
                QualifiedButteringThicknessMin = GetDouble(r["qualified_buttering_thickness_min"]),
                QualifiedBaseMetalThicknessMin = GetDouble(r["qualified_base_metal_thickness_min"]),
                QualifiedBaseMetalThicknessMax = GetDouble(r["qualified_base_metal_thickness_max"]),
                QualifiedFilletBaseMetalThicknessMin = GetDouble(r["qualified_fillet_base_metal_thickness_min"]),
                QualifiedFilletBaseMetalThicknessMax = GetDouble(r["qualified_fillet_base_metal_thickness_max"]),
                QualifiedRangeManual = GetNullableBool(r["qualified_range_manual"]) ?? false,
                BaseMetal1Id = GetInt(r["base_metal1_id"]) ?? 0,
                BaseMetal1Grade = GetString(r["base_metal1_grade"]),
                BaseMetal1Category = GetString(r["base_metal1_category"]),
                BaseMetal1Group = GetString(r["base_metal1_group"]),
                BaseMetal1Standard = GetString(r["base_metal1_standard"]),
                BaseMetal1Thickness = GetDouble(r["base_metal1_thickness"]),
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
                MinPreheatTemp = GetDouble(r["min_preheat_temp"]),
                MaxInterpassTemp = GetDouble(r["max_interpass_temp"]),
                PostheatTemp = GetDouble(r["postheat_temp"]),
                PostheatHoldTime = GetDouble(r["postheat_hold_time"]),
                PwhtCategory = (PwhtCategory)(int)(long)r["pwht_category"],
                PwhtTemperature = GetString(r["pwht_temperature"]),
                PwhtHoldTime = GetDouble(r["pwht_hold_time"]),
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
                IsWeaving = GetBool(r["is_weaving"]),
                WeavingParams = GetString(r["weaving_params"]),
                CleaningMethod = GetString(r["cleaning_method"]),
                BackGougingMethod = GetString(r["back_gouging_method"]),
                IsSinglePassPerSide = GetNullableBool(r["is_single_pass_per_side"]),
                SingleWireMode = GetString(r["single_wire_mode"]),
                ContactTipToWorkDistance = GetDouble(r["contact_tip_to_work_distance"]),
                IsPeening = GetBool(r["is_peening"]),
                TubeToTubesheetConnection = GetString(r["tube_to_tubesheet_connection"]),
                TubeToTubesheetCleaning = GetString(r["tube_to_tubesheet_cleaning"]),
                HasMetalInsert = GetBool(r["has_metal_insert"]),
                MetalInsertShapeSize = GetString(r["metal_insert_shape_size"]),
                OtherMeasures = GetString(r["other_measures"]),
                BendTestType = string.IsNullOrEmpty(GetString(r["bend_test_type"])) ? "横向弯曲" : GetString(r["bend_test_type"]),
                HasImpactTest = GetBool(r["has_impact_test"]),
                HasPassOver13mm = GetBool(r["has_pass_over_13mm"]),
                Table8Case = GetInt(r["table8_case"]) ?? 0,
                Status = GetString(r["status"]),
                Remarks = GetString(r["remarks"]),
                InspectionRequirements = GetString(r["inspection_requirements"]),
                IsCladPlate = GetBool(r["is_clad_plate"]),
                CladStrengthParticipates = GetBool(r["clad_strength_participates"]),
                SurfacingMinThickness = GetDouble(r["surfacing_min_thickness"]),
                QualifiedCladThicknessMin = GetDouble(r["qualified_clad_thickness_min"]),
                QualifiedCladThicknessMax = GetDouble(r["qualified_clad_thickness_max"]),
                QualifiedCladWeldMetalThicknessMin = GetDouble(r["qualified_clad_weld_metal_thickness_min"]),
                QualifiedCladWeldMetalThicknessMax = GetDouble(r["qualified_clad_weld_metal_thickness_max"]),
                QualifiedSurfacingThicknessMin = GetDouble(r["qualified_surfacing_thickness_min"]),
                WeldOrder = GetString(r["weld_order"])
            };
        }

        // ==================================================================
        // 附录E 换热管-管板专属参数（pwps_tube_sheet，1:1 子表）
        // 单独一张表而不是往 pwps 主表加列：主表是表G.1 的通用栏，
        // 附录E 的管板/换热管/管孔/孔桥/焊脚高度 l 是另一套接头形态（角接 + 单V），
        // 塞进主表既会与第6章的 base_metal2_outer_diameter 混淆，也会让主表那条上百列的 INSERT 更难维护。
        // ==================================================================

        /// <summary>读取附录E 专属参数；没有记录返回 null（界面按"未记录"处理，不造 0 值）。</summary>
        public PwpsTubeSheet GetTubeSheet(int pwpsId)
        {
            var dt = ExecuteQuery("SELECT * FROM pwps_tube_sheet WHERE pwps_id=@id",
                new Dictionary<string, object> { { "@id", pwpsId } });
            if (dt.Rows.Count == 0) return null;
            var r = dt.Rows[0];
            return new PwpsTubeSheet
            {
                // coupon_type 2026-11-27 新增；老库未补列时 SELECT * 里没有它
                CouponType = dt.Columns.Contains("coupon_type") ? GetString(r["coupon_type"]) : null,
                GrooveDepth = GetDouble(r["groove_depth"]),
                BridgeWidth = GetDouble(r["bridge_width"]),
                WeldHeightL = GetDouble(r["weld_height_l"]),
                QualifiedTubeWallThicknessMin = GetDouble(r["qualified_tube_wall_thickness_min"]),
                QualifiedTubeWallThicknessMax = GetDouble(r["qualified_tube_wall_thickness_max"]),
                QualifiedBridgeWidthMax = GetDouble(r["qualified_bridge_width_max"])
            };
        }

        /// <summary>
        /// 保存附录E 专属参数（1:1 子表，先删后插，与主表同事务）。
        ///
        /// 只写表G.1 里没有的栏目。母材/管径壁厚/坡口角度/预热道间/清理/方向/位置/单道多道
        /// 都在 pwps 主表，电流走 pwps_process —— 同一事实不在两处存（2026-11-03 修正）。
        /// </summary>
        private void SaveTubeSheet(SqliteConnection conn, SqliteTransaction tran, int pwpsId, PwpsTubeSheet t)
        {
            ExecuteNonQuery(conn, tran, "DELETE FROM pwps_tube_sheet WHERE pwps_id=@id",
                new Dictionary<string, object> { { "@id", pwpsId } });
            if (t == null) return;

            string sql = @"INSERT INTO pwps_tube_sheet (
                pwps_id, coupon_type, groove_depth, bridge_width, weld_height_l,
                qualified_tube_wall_thickness_min, qualified_tube_wall_thickness_max,
                qualified_bridge_width_max)
                VALUES (@id, @ct, @gd, @bw, @whl, @qtmin, @qtmax, @qbwmax)";

            ExecuteNonQuery(conn, tran, sql, new Dictionary<string, object>
            {
                { "@id", pwpsId },
                { "@ct", TextOrNull(t.CouponType) },
                { "@gd", (object)t.GrooveDepth ?? DBNull.Value },
                { "@bw", (object)t.BridgeWidth ?? DBNull.Value },
                { "@whl", (object)t.WeldHeightL ?? DBNull.Value },
                { "@qtmin", (object)t.QualifiedTubeWallThicknessMin ?? DBNull.Value },
                { "@qtmax", (object)t.QualifiedTubeWallThicknessMax ?? DBNull.Value },
                { "@qbwmax", (object)t.QualifiedBridgeWidthMax ?? DBNull.Value }
            });
        }

        // ==================================================================
        // 附录F 螺柱电弧焊专属参数（pwps_stud_weld，1:1 子表，2026-11-27）
        // 与 pqr_stud_weld 同列名：pWPS 侧记"拟采用"，PQR 侧记"实际/结果"。
        // 只放表G.1 没有的栏目；F.4 检验结论与 F.5 适用类别属于评定结果，不在本表。
        // ==================================================================

        /// <summary>读取附录F 专属参数；没有记录返回 null（界面按"未记录"处理，不造 0 值）。</summary>
        public PwpsStudWeld GetStudWeld(int pwpsId)
        {
            var dt = ExecuteQuery("SELECT * FROM pwps_stud_weld WHERE pwps_id=@id",
                new Dictionary<string, object> { { "@id", pwpsId } });
            if (dt.Rows.Count == 0) return null;
            var r = dt.Rows[0];
            return new PwpsStudWeld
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
                IsForInsulation = GetBool(r["is_for_insulation"])
            };
        }

        /// <summary>
        /// 覆盖式保存附录F 专属参数（在调用方事务内执行）。
        /// 非附录F 的规程也执行 DELETE —— 取消勾选后不留孤儿行（与 SaveTubeSheet 同一口径）。
        /// </summary>
        private void SaveStudWeld(SqliteConnection conn, SqliteTransaction tran, int pwpsId, Pwps p)
        {
            ExecuteNonQuery(conn, tran, "DELETE FROM pwps_stud_weld WHERE pwps_id=@id",
                new Dictionary<string, object> { { "@id", pwpsId } });
            if (p == null || !p.IsStudWeld) return;

            var s = p.StudWeld ?? new PwpsStudWeld();
            ExecuteNonQuery(conn, tran, @"INSERT INTO pwps_stud_weld (
                pwps_id, stud_length, stud_end_shape, has_thread, thread_spec,
                welding_time, lift_height, welding_gun_model, ferrule_model, shielding_gas, shielding_gas_flow,
                total_stud_count, is_for_insulation)
                VALUES (@pid, @sl, @ses, @ht, @ts,
                        @wt, @lh, @gun, @fer, @gas, @gasflow,
                        @total, @ins)",
                new Dictionary<string, object>
                {
                    { "@pid", pwpsId },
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
                    { "@ins", s.IsForInsulation ? 1 : 0 }
                });
        }
    }
}
