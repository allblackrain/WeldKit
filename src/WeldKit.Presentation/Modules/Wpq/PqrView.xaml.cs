using System;
using System.Collections.Generic;
using System.Data;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using WeldKit.Application.Abstractions.Wpq;
using WeldKit.Application.Wpq;
using WeldKit.Domain.Wpq.Models;
using WeldKit.Domain.Wpq.Rules;

namespace WeldKit.Presentation.Modules.Wpq
{
    /// <summary>
    /// 焊接工艺评定台账页（原 PqrForm 的延伸）：标题 +
    /// 工具栏（搜索框 + 搜索 / 新建PQR / ➕ 附录E / ➕ 附录F / 查看 / 编辑 / 评定合格 / 生成报告 / 刷新）
    /// + 数据表（列头与列宽按原版 FormatColumns() 设置，双击行进入编辑）。
    /// 2026-11-27 起台账只有 `pqr` 一张表（附录E 靠 `is_tube_sheet`、附录F 靠 `is_stud_weld` 区分），
    /// 不再有 UNION 分段。
    /// </summary>
    public sealed partial class PqrView : UserControl, IRefreshable
    {
        private readonly IWpqPqrRepository _repo;
        private readonly IWpqMaterialRepository _matRepo;
        private readonly IWpqWeldingMethodRepository _wmRepo;
        private readonly IWpqReferenceRepository _refs;
        private readonly IWpqReportService _report;
        private readonly IWpqPwpsRepository _pwpsRepo;

        /// <summary>删记录时连带删接头简图（2026-11-13）；null 时退回裸删除（只删库行）。</summary>
        private readonly WpqRecordDeletionService _deletion;

        /// <summary>当前台账数据（三类记录合并）；搜索在内存里过滤，避免为每种类型各写一条 LIKE。</summary>
        private DataTable _ledger;

        public PqrView(IWpqPqrRepository repo,
                       IWpqMaterialRepository matRepo,
                       IWpqWeldingMethodRepository wmRepo,
                       IWpqReportService report,
                       IWpqReferenceRepository refs,
                       IWpqPwpsRepository pwpsRepo = null,
                       WpqRecordDeletionService deletion = null)
        {
            if (repo == null) throw new ArgumentNullException("repo");
            if (matRepo == null) throw new ArgumentNullException("matRepo");
            if (wmRepo == null) throw new ArgumentNullException("wmRepo");
            _repo = repo;
            _matRepo = matRepo;
            _wmRepo = wmRepo;
            _refs = refs;
            _report = report ?? throw new ArgumentNullException("report");
            _pwpsRepo = pwpsRepo;
            _deletion = deletion;
            InitializeComponent();
            LoadData();
        }

        public void RefreshData()
        {
            LoadData();
        }

        private void TxtSearch_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Enter) SearchData();
        }

        private void Dgv_MouseDoubleClick(object sender, MouseButtonEventArgs e)
        {
            // 原版 dgv_CellDoubleClick：双击任意行进入编辑
            EditRecord();
        }

        private void SearchData_Click(object sender, RoutedEventArgs e) { SearchData(); }
        private void AddRecord_Click(object sender, RoutedEventArgs e) { AddRecord(); }
        private void ViewRecord_Click(object sender, RoutedEventArgs e) { ViewRecord(); }
        private void EditRecord_Click(object sender, RoutedEventArgs e) { EditRecord(); }
        private void QualifyRecord_Click(object sender, RoutedEventArgs e) { QualifyRecord(); }
        private void GenerateReport_Click(object sender, RoutedEventArgs e) { GenerateReport(); }
        private void DeleteRecord_Click(object sender, RoutedEventArgs e) { DeleteRecord(); }
        private void Refresh_Click(object sender, RoutedEventArgs e) { LoadData(); }

        /// <summary>
        /// 删除当前选中的记录（2026-10-28 用户要求）。
        /// <para>
        /// 级联在仓储里做（子表 → 主表，单事务）：工艺参数 `pqr_process`、附录E `pqr_tube_sheet`、
        /// 附录F `pqr_stud_weld`、厚度范围 `pqr_method_range`。
        /// WPS 三表已于 2026-11-02 移除，不再有焊缝↔评定关联要清。
        /// </para>
        /// </summary>
        private void DeleteRecord()
        {
            var row = dgv.SelectedItem as DataRowView;
            if (row == null)
            {
                MessageBox.Show("请先在列表中选择要删除的 PQR。", "提示", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            int id = SelectedId().Value;
            string no = SelectedNo();
            if (MessageBox.Show(string.Format(
                    "确定要删除 PQR「{0}」吗？\n\n将同时删除：工艺参数、试验结果、接头简图。\n删除后不可恢复（若只是想停用，建议保留记录）。",
                    no),
                "确认删除", MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes)
            {
                return;
            }

            try
            {
                // 2026-11-13：图在 Sketches 目录里，只删库行会留下永远删不掉的无主文件
                if (_deletion != null) _deletion.DeletePqr(id); else _repo.Delete(id);
                LoadData();
            }
            catch (Exception ex)
            {
                MessageBox.Show("删除失败：" + ex.Message, "删除 PQR", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }

        /// <summary>
        /// 台账加载：pqr 单表（含附录E / 附录F 分支，见仓储 GetLedger）。
         /// 2026-11-27 起附录F 也并进 pqr，不再有第二段 UNION。
        /// </summary>
        private void LoadData()
        {
            _ledger = _repo.GetLedger();
            dgv.ItemsSource = _ledger.DefaultView;
        }

        /// <summary>按关键字搜索（编号 / pWPS / 母材 / 焊工 / 方法，客户端过滤）。</summary>
        private void SearchData()
        {
            if (_ledger == null) { LoadData(); return; }

            string kw = (txtSearch.Text ?? "").Trim();
            if (kw.Length == 0) { dgv.ItemsSource = _ledger.DefaultView; return; }

            var view = _ledger.DefaultView;
            var parts = new List<string>();
            foreach (var col in new[] { "pqr_no", "pwps_no", "base1", "base2", "welder_name", "welding_method_name", "type_label" })
            {
                if (_ledger.Columns.Contains(col))
                    parts.Add(string.Format("Convert([{0}], 'System.String') LIKE '%{1}%'", col, kw.Replace("'", "''")));
            }
            try
            {
                view.RowFilter = string.Join(" OR ", parts);
            }
            catch
            {
                view.RowFilter = "";
            }
            dgv.ItemsSource = view;
        }

        /// <summary>当前选中行的记录来源（pqr / tts / stud）。旧单表模式下恒为 pqr。</summary>
        private string SelectedSource()
        {
            var row = dgv.SelectedItem as DataRowView;
            if (row == null) return null;
            return row.Row.Table.Columns.Contains("rec_src")
                ? Convert.ToString(row["rec_src"])
                : "pqr";
        }

        /// <summary>当前选中行的 id（台账用 rec_id；旧单表模式退回 id）。</summary>
        private int? SelectedId()
        {
            var row = dgv.SelectedItem as DataRowView;
            if (row == null) return null;
            return row.Row.Table.Columns.Contains("rec_id")
                ? Convert.ToInt32(row["rec_id"])
                : Convert.ToInt32(row["id"]);
        }

        /// <summary>当前选中行的编号（提示语用）。</summary>
        private string SelectedNo()
        {
            var row = dgv.SelectedItem as DataRowView;
            return row == null ? "" : Convert.ToString(row["pqr_no"]);
        }

        /// <summary>
        /// 新建评定：直接打开表单，不再先弹「选择评定类型」。
        ///
        /// 四类评定（第6章 对接/角接、第7章 堆焊、附录E 换热管-管板）**已经是同一张 pqr 表、
        /// 同一份 <see cref="PqrEditDialog"/>**，差别只有表单里两个控件的取值：接头类型下拉，
        /// 以及附录E 的「换热管与管板评定」勾选框（勾上会锁角接并展开专区）。
        /// 中间再插一层类型选择，等于让用户在表单里把同一件事再做一遍——
        /// 而且选完还得记着"我刚才选的是堆焊"，不如直接在表单里选。
        /// </summary>
        private void AddRecord()
        {
            AddPqr("对接");
        }

        /// <summary>
        /// 新建附录F 螺柱电弧焊评定（**不再有按钮**：本厂不做该类评定，2026-11-03 起只保留
        /// 已有记录的查看/评定合格/删除；方法留着是为了将来真有需求时不必重写）。
        /// </summary>
        /// <summary>
        /// 新建 PQR。附录E 与第6/7章同表同表单：
        /// <paramref name="tubeSheet"/> 为 true 时打开附录E 专区（接头类型固定角接）。
        /// </summary>
        private void AddPqr(string jointType, bool tubeSheet = false)
        {
            var dlg = new PqrEditDialog(_matRepo, _wmRepo, _refs, null, jointType, tubeSheet)
                { Owner = Window.GetWindow(this) };
            if (dlg.ShowDialog() == true)
            {
                _repo.Insert(dlg.Pqr);
                LoadData();
                MessageBox.Show(dlg.Pqr.IsTubeSheet ? "换热管与管板评定记录创建成功！" : "PQR创建成功！",
                    "提示", MessageBoxButton.OK, MessageBoxImage.Information);
            }
        }

        /// <summary>对应原 EditRecord()：载入 → 编辑对话框 → 写回 → 刷新 → 提示。</summary>
        private void EditRecord()
        {
            int? id = SelectedId();
            if (!id.HasValue) return;
            var pqr = _repo.GetById(id.Value);
            if (pqr == null) return;

            var dlg = new PqrEditDialog(_matRepo, _wmRepo, _refs, pqr) { Owner = Window.GetWindow(this) };
            if (dlg.ShowDialog() == true)
            {
                _repo.Update(dlg.Pqr);
                LoadData();
                MessageBox.Show("PQR修改成功！", "提示", MessageBoxButton.OK, MessageBoxImage.Information);
            }
        }

        /// <summary>
        /// 对应原 ViewRecord()：以 MessageBox 呈现单条 PQR 的详细信息，
        /// 复合板（附录D）、耐蚀堆焊（第7章）、普通对接/角接（含附录C 隔离层）三种口径分别拼装。
        /// </summary>
        private void ViewRecord()
        {
            // 附录F 走自己的详情卡；附录E 现在也是 pqr 行，详情卡按投影取数
            string src = SelectedSource();
            int? sel = SelectedId();
            if (src == "pqr" && sel.HasValue && IsSelectedTubeSheet())
            {
                QualificationDetailCard.ShowTubeToTubeSheet(Window.GetWindow(this), _repo, sel.Value);
                return;
            }
            int? id = SelectedId();
            if (!id.HasValue) return;
            var pqr = _repo.GetById(id.Value);
            if (pqr == null) return;

            string procInfo = "";
            if (pqr.Processes != null && pqr.Processes.Count > 0)
            {
                var sbp = new System.Text.StringBuilder();
                sbp.AppendLine("焊接工艺参数(焊层/焊道 - 方法 - 焊材):");
                foreach (var pr in pqr.Processes)
                    sbp.AppendLine(string.Format("  {0}/{1}  {2}  {3}", pr.WeldLayer, pr.WeldPass, pr.WeldingMethodName, pr.FillerMetalGrade));
                procInfo = sbp.ToString();
            }

            string header = string.Format("PQR编号: {0}\n关联pWPS: {1}\n焊接方法: {2}\n接头类型: {3}\n焊工: {4}\n",
                pqr.PqrNo, pqr.PwpsNo, pqr.WeldingMethodName, pqr.JointType, pqr.WelderName);

            string info;
            if (pqr.IsCladPlate)
            {
                // 附录D 不锈钢-钢复合板：覆层与基层厚度分别展示（D.2.2）；
                // 检验项目按覆层是否参与强度计算分支：参与→D.2.4，不参与→D.3（拉伸除掉覆层）
                var ccalc = new QualificationCalculator();
                bool cladParticipates = pqr.CladStrengthParticipates;
                info = header +
                       "试件形式(D.2.1): " + ccalc.GetCladPlateRouteText(cladParticipates) + "\n" +
                       string.Format("基层(母材1): {0} ({1}/{2}) {3}mm\n", pqr.BaseMetal1Grade, pqr.BaseMetal1Category, pqr.BaseMetal1Group, pqr.BaseMetal1Thickness) +
                       // 2026-11-13：覆层就是母材2（牌号/类别/厚度全在 base_metal2_*）
                       string.Format("覆层(母材2): {0} ({1}) T1={2}mm\n", pqr.BaseMetal2Grade, pqr.BaseMetal2Category, FmtN(pqr.BaseMetal2Thickness)) +
                       string.Format("焊接顺序(D.2.3): {0}\n", pqr.WeldOrder) +
                       string.Format("填充金属: {0} ({1})\n", pqr.FillerMetalGrade, pqr.FillerMetalClassification) +
                       procInfo +
                       string.Format("焊缝金属厚度: {0}mm\n", pqr.WeldMetalThickness) +
                       string.Format("弯曲试验类型: {0}\n", pqr.BendTestType) +
                       string.Format("焊接位置: {0}\n", pqr.ButtWeldPosition) +
                       string.Format("PWHT: {0}\n\n", pqr.PwhtCategory) +
                       "【附录D 检验项目（D.2.4 / D.3）】\n" +
                       ccalc.GetCladPlateInspectionText(cladParticipates) + "\n" +
                       "  拉伸合格指标: " + ccalc.GetCladPlateTensileRequirementText(cladParticipates) + "\n" +
                       string.Format("冲击(D.2.4 c)): {0} —— {1}\n", pqr.HasImpactTest ? "规定" : "不规定", ccalc.GetCladPlateImpactScope()) +
                       (ccalc.CladPlateRequiresChemicalAnalysis(pqr.WeldOrder)
                           ? "化学成分分析(D.2.3 a)): 必需 —— 按图17 及 7.3.2 b) 测定加工表面至过渡层焊缝与基层焊材施焊焊缝金属交界面的距离 b\n"
                           : "化学成分分析(D.2.3 b)): 不需进行（先焊覆层后焊基层）\n") +
                       string.Format("无损检测: VT {0} / PT {1} / RT {2}\n\n", pqr.VtResult, pqr.PtResult, pqr.RtResult) +
                       "【评定厚度范围（附录D D.2.2：覆层、基层分别计算）】\n" +
                       string.Format("基层母材: {0}\n", LRange(pqr.QualifiedBaseMetalThicknessMin, pqr.QualifiedBaseMetalThicknessMax)) +
                       string.Format("覆层母材(T1): {0}\n", LRange(pqr.QualifiedCladThicknessMin, pqr.QualifiedCladThicknessMax)) +
                       string.Format("覆层焊缝金属: {0}\n", LRange(pqr.QualifiedCladWeldMetalThicknessMin, pqr.QualifiedCladWeldMetalThicknessMax)) +
                       string.Format("覆层焊缝金属评定最小厚度b: ≥ {0} mm\n\n", FmtN(pqr.QualifiedSurfacingThicknessMin)) +
                       string.Format("评定结果: {0}", pqr.Result);
            }
            else if (pqr.JointType == "堆焊")
            {
                // 第7章 耐蚀堆焊：按“基层 / 堆焊层”口径展示试件与 7.3.1 检验项目
                info = header +
                       string.Format("基层(母材1): {0} ({1}/{2}) {3}mm\n", pqr.BaseMetal1Grade, pqr.BaseMetal1Category, pqr.BaseMetal1Group, pqr.BaseMetal1Thickness) +
                       string.Format("填充金属: {0} ({1})\n", pqr.FillerMetalGrade, pqr.FillerMetalClassification) +
                       procInfo +
                       // 2026-11-13：试件形式/层数/宽度/侧弯/缺陷值/化学成分/耐蚀 等录入项已删除，
                       // 堆焊层厚度改在「每种焊接方法的厚度覆盖范围」里按方法填。
                       string.Format("堆焊层评定最小厚度(7.3.2): {0} mm\n", FmtN(pqr.SurfacingMinThickness)) +
                       string.Format("焊接位置: {0}\n", pqr.ButtWeldPosition) +
                       string.Format("PWHT: {0}\n\n", pqr.PwhtCategory) +
                       "【检验】\n" +
                       string.Format("渗透检测(7.3.1.1): {0}（不允许有裂纹）\n\n", pqr.PtResult) +
                       "【评定厚度范围（第7章）】\n" +
                       string.Format("基层(表16): ≥ {0} mm（上限不限）\n", FmtN(pqr.QualifiedBaseMetalThicknessMin)) +
                       string.Format("堆焊层(7.3.2): ≥ {0} mm（上限不限）\n\n", FmtN(pqr.QualifiedSurfacingThicknessMin)) +
                       string.Format("评定结果: {0}", pqr.Result);
            }
            else
            {
                info = header +
                       string.Format("母材1: {0} ({1}/{2}) {3}mm\n", pqr.BaseMetal1Grade, pqr.BaseMetal1Category, pqr.BaseMetal1Group, pqr.BaseMetal1Thickness) +
                       string.Format("母材2: {0}\n", pqr.BaseMetal2Grade ?? "同母材1") +
                       string.Format("衬垫: {0}\n", pqr.HasBacking ? "有" : "无") +
                       string.Format("填充金属: {0} ({1})\n", pqr.FillerMetalGrade, pqr.FillerMetalClassification) +
                       procInfo +
                       string.Format("焊缝金属厚度: {0}mm\n", pqr.WeldMetalThickness) +
                       string.Format("焊接位置: {0}\n", pqr.ButtWeldPosition) +
                       string.Format("弯曲试验类型: {0}\n", pqr.BendTestType) +
                       string.Format("PWHT: {0}\n", pqr.PwhtCategory) +
                       string.Format("NDT结果: VT={0}, PT={1}, RT={2}\n\n", pqr.VtResult, pqr.PtResult, pqr.RtResult) +
                       "【评定厚度范围】\n" +
                       string.Format("母材: {0}\n", LRange(pqr.QualifiedBaseMetalThicknessMin, pqr.QualifiedBaseMetalThicknessMax)) +
                       (pqr.JointVariant == "带堆焊隔离层"
                          ? string.Format("带堆焊隔离层(附录C): 隔离层 δc={0}mm; 后续 {1}/{2}\n",
                              pqr.ButteringThickness,
                              pqr.SubsequentWeldMethodName, pqr.SubsequentFillerMetalGrade)
                          : "") +
                       string.Format("评定结果: {0}", pqr.Result);
            }

            MessageBox.Show(info, "PQR详细信息", MessageBoxButton.OK, MessageBoxImage.Information);
        }

        /// <summary>选中行是否为附录E（台账里 is_tube_sheet=1）；第6/7章 与附录E 现在同为 rec_src='pqr'。</summary>
        private bool IsSelectedTubeSheet()
        {
            var row = dgv.SelectedItem as DataRowView;
            if (row == null) return false;
            var t = row.Row.Table;
            if (!t.Columns.Contains("is_tube_sheet")) return false;
            var v = row.Row["is_tube_sheet"];
            return v != DBNull.Value && Convert.ToInt64(v) == 1;
        }

        /// <summary>
        /// 评定合格（附录E）：按 E.5.1.2 回填「适用换热管壁厚范围」，按 E.5.1.3 回填「孔桥宽度下限」。
        /// 与第6/7章的差别只在算法 —— 表6/表7 算的是母材厚度范围，E.5.1 算的是换热管壁厚与孔桥，
        /// 两套结果都写回同一条 pqr（附录E 的结果落在 pqr_tube_sheet）。
        /// </summary>
        private void QualifyTubeSheet(Pqr pqr)
        {
            if (MessageBox.Show(string.Format("确定将附录E 评定 {0} 标记为合格？", pqr.PqrNo), "确认评定",
                MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;

            // 换热管 = 母材1（2026-11-05 与 pWPS 同口径）：壁厚优先取 wall_thickness，
            // 未填时退回 thickness —— 管件的 thickness 本来就是壁厚。
            double wallThickness = pqr.BaseMetal1WallThickness ?? pqr.BaseMetal1Thickness;
            var calc = new QualificationCalculator();
            var range = calc.CalculateTtsTubeWallThicknessRange(wallThickness);
            double? tubeMax = QualificationRange.NormalizeMax(range.BaseMetalMax);

            // 孔桥宽度：列选出来的 pqr 未必带子表，缺了再查一次。
            // 试件孔桥没录就留空（NULL = 未记录），不要写 0 冒充「已评定」。
            // 2026-11-12：范围改为上限 = 1.1 × 试件 B（用户口径，报告写「≤ 1.1B」）。
            var ts = pqr.TubeSheet ?? _repo.GetTubeSheet(pqr.Id);
            double? bwMax = null;
            if (ts != null && ts.BridgeWidth.HasValue && ts.BridgeWidth.Value > 0)
            {
                bwMax = calc.CalculateTtsBridgeWidthMax(ts.BridgeWidth.Value);
            }

            _repo.UpdateResult(pqr.Id, "合格", "系统管理员");
            _repo.UpdateTubeSheetQualificationRange(pqr.Id, range.BaseMetalMin, tubeMax, bwMax);
            LoadData();
            MessageBox.Show("评定合格！", "评定完成", MessageBoxButton.OK, MessageBoxImage.Information);
        }

        /// <summary>可空数值显示：无值时显示 "-"。</summary>
        private static string FmtN(double? v)
        {
            return v.HasValue ? v.Value.ToString("F1") : "-";
        }

        /// <summary>可空上下限显示（原版 ViewRecord 内的局部函数 LRange）。</summary>
        private static string LRange(double? min, double? max)
        {
            string lo = min.HasValue ? min.Value.ToString("F1") : "-";
            return (!max.HasValue || max.Value <= 0) ? string.Format("≥{0} mm（上限不限）", lo) : string.Format("{0}~{1:F1} mm", lo, max.Value);
        }

        /// <summary>
        /// 对应原 QualifyRecord()：确认后将 PQR 评定为合格，并自动计算、回填评定厚度范围。
        /// 与「编辑保存」共用同一计算入口，确保两条路径结果完全一致。
        /// </summary>
        private void QualifyRecord()
        {
            int? id = SelectedId();
            if (!id.HasValue) return;
            var pqr = _repo.GetById(id.Value);
            if (pqr == null) return;

            // 附录E：按 E.5.1.2 回填"适用换热管壁厚范围"，不套表6/表7 的母材厚度规则
            if (pqr.IsTubeSheet) { QualifyTubeSheet(pqr); return; }

            if (MessageBox.Show(string.Format("确定将PQR {0} 评定为合格吗？\n系统将自动计算评定厚度范围。", pqr.PqrNo), "确认评定",
                MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes)
            {
                // 2026-11-09：与 PQR 表单、pWPS 表单共用同一入口，
                // 汇总只按母材厚度 T 算；附带范围也由同一入口给出，不再在这里抄一份算法。
                var input = WpqRangeInput.FromPqr(pqr);
                var att = WpqApplicabilityCalculator.Attachments(input);
                var range = WpqApplicabilityCalculator.Overall(input) ?? new QualificationRange();
                range.ButteringThicknessMin = att.ButteringThicknessMin;
                double? cladMin = att.CladThicknessMin, cladMax = att.CladThicknessMax,
                        cladWMin = att.CladWeldThicknessMin, cladWMax = att.CladWeldThicknessMax;

                double btMin = range.BaseMetalMin;
                double? btMax = QualificationRange.NormalizeMax(range.BaseMetalMax);
                double? butteringMin = range.ButteringThicknessMin;
                string metalLabel = (pqr.JointType == "堆焊" || pqr.IsCladPlate) ? "基层" : "母材";

                _repo.UpdateResult(id.Value, "合格", "系统管理员");
                // 手填优先（2026-11-06）：表单里把范围改成手填的（qualified_range_manual=1），
                // 「评定合格」就不再按表6/表7 覆盖 —— 否则用户改多少次都会被这一步冲掉。
                if (!pqr.QualifiedRangeManual)
                {
                    _repo.UpdateQualificationRange(id.Value, btMin, btMax, butteringMin);
                }

                // 逐方法明细也重算一遍（与表单保存同一个入口 MethodRangeCalculator.ForPqr）。
                // 没录明细行就跳过 —— 不凭空造行；录了就不能留旧值，否则"整体范围"更新了、
                // "逐方法范围"还是保存前的，报告上两处对不上。
                // 2026-11-13：手改过的行（RangeManual）跳过 —— 手填优先，与 pWPS 同一条约定。
                int manualRows = 0;
                if (pqr.MethodRanges != null && pqr.MethodRanges.Count > 0)
                {
                    foreach (var mr in pqr.MethodRanges)
                    {
                        if (mr.RangeManual) { manualRows++; continue; }
                        if (!mr.WeldMetalThickness.HasValue || mr.WeldMetalThickness.Value <= 0) continue;
                        var r = MethodRangeCalculator.ForPqr(pqr, mr.WeldMetalThickness.Value,
                            mr.WeldingMethodName, mr.CladLayerSide);
                        if (r == null) continue;
                        mr.BaseMetalThicknessMin = r.BaseMetalMin;
                        mr.BaseMetalThicknessMax = QualificationRange.NormalizeMax(r.BaseMetalMax);
                        mr.WeldMetalThicknessMin = r.WeldMetalMin;
                        mr.WeldMetalThicknessMax = QualificationRange.NormalizeMax(r.WeldMetalMax);
                    }
                    _repo.SaveMethodRanges(id.Value, pqr.MethodRanges);
                }
                if (pqr.JointType == "堆焊")
                    _repo.UpdateSurfacingMinThickness(id.Value, pqr.SurfacingMinThickness ?? 0);
                if (pqr.IsCladPlate)
                {
                    _repo.UpdateCladThicknessRange(id.Value, cladMin, cladMax, cladWMin, cladWMax,
                        preserveCladBase: pqr.QualifiedRangeManual);
                    // D.2.3 a)：覆层焊缝金属评定最小厚度 b（先焊基层再焊覆层时为必测项）
                    _repo.UpdateSurfacingMinThickness(id.Value, pqr.SurfacingMinThickness ?? pqr.BaseMetal2Thickness);
                }
                LoadData();
                string msg;
                if (pqr.QualifiedRangeManual)
                {
                    // 手填优先：范围没被重算，提示里说清楚，免得用户以为系统又算了一遍
                    var q = _repo.GetById(id.Value) ?? pqr;
                    msg = "评定合格！\n厚度适用范围：沿用表单手工填写的值（未按表6/表7 重算）\n"
                        + string.Format("对接 母材: {0} mm\n角接 母材: {1} mm",
                            RangeOrUnlimited(q.QualifiedBaseMetalThicknessMin, q.QualifiedBaseMetalThicknessMax),
                            RangeOrUnlimited(q.QualifiedFilletBaseMetalThicknessMin, q.QualifiedFilletBaseMetalThicknessMax));
                }
                else
                {
                    msg = string.Format("评定合格！\n厚度适用范围:\n{0}{1}: {2} mm\n角接: 不限（6.1.5.5）",
                        metalLabel, pqr.IsCladPlate ? "母材" : "", LimitStr(btMin, btMax));
                }
                if (butteringMin.HasValue) msg += string.Format("\n隔离层最小厚度: {0:F1} mm", butteringMin.Value);
                if (manualRows > 0)
                    msg += string.Format("\n逐方法范围: {0} 行是手工填写的，已保留（未按表6/表7 重算）", manualRows);
                if (pqr.IsCladPlate)
                    msg += string.Format("\n\n覆层（D.2.2 分别计算）:\n覆层母材: {0} mm\n覆层焊缝金属: {1} mm",
                              LimitStr(cladMin ?? 0, cladMax), LimitStr(cladWMin ?? 0, cladWMax)) +
                           "\n\n注：D.2.4 c) 冲击试验只检验基层；拉伸、弯曲试样应包括覆层与基层全厚度。";
                MessageBox.Show(msg, "评定完成", MessageBoxButton.OK, MessageBoxImage.Information);
            }
        }

        /// <summary>评定厚度范围的显示文案（上限为 null 表示“上限不限”，显示为“≥下限”）。</summary>
        private static string LimitStr(double min, double? max)
        {
            return max.HasValue ? string.Format("{0:F1}~{1:F1}", min, max.Value) : string.Format("≥{0:F1}", min);
        }

        /// <summary>可空范围 → 文案：两端都没有 = 「不限」（0 与 NULL 同义，见 Pqr 的范围字段约定）。</summary>
        private static string RangeOrUnlimited(double? min, double? max)
        {
            string lo = min.HasValue && min.Value > 0 ? min.Value.ToString("F1") : null;
            string hi = max.HasValue && max.Value > 0 ? max.Value.ToString("F1") : null;
            if (lo == null && hi == null) return "不限";
            if (hi == null) return "≥" + lo;
            if (lo == null) return "≤" + hi;
            return lo + "~" + hi;
        }

        /// <summary>
        /// 对应原 GenerateReport()：PQR 报告生成入口。
        /// 原版调用 Services/ReportGenerator.GeneratePqrReport 并打开生成的文件；
        /// 报告生成器尚未移植，此处按维护者约定提示「移植中」。
        /// </summary>
        private void GenerateReport()
        {
            int? id = SelectedId();
            if (!id.HasValue) return;

            var pqr = _repo.GetById(id.Value);
            if (pqr == null) return;

            // 附录E 与第6/7章 PQR 用同一套报告版式（附录E 报告就是表G.2 的一个特例），
            // 只是母材一节按管板/换热管分列 —— 由投影提供"管板/换热管"这套语义。
            if (pqr.IsTubeSheet)
            {
                var tts = TubeToTubeSheetPqrProjection.From(pqr);
                string ttsPath = _report.SaveAndOpen(_report.GenerateTtsReport(tts), "PQR_" + pqr.PqrNo + ".html");
                MessageBox.Show("附录E 评定报告已生成:\n" + ttsPath, "报告生成成功", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            string path = _report.SaveAndOpen(_report.GeneratePqrReport(pqr), "PQR_" + pqr.PqrNo + ".html");
            MessageBox.Show("PQR报告已生成:\n" + path, "报告生成成功", MessageBoxButton.OK, MessageBoxImage.Information);
        }
    }
}
