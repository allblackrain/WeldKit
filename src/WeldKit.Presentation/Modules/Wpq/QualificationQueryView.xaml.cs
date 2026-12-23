using System;
using System.Collections.Generic;
using System.Data;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using WeldKit.Application.Abstractions.Wpq;
using WeldKit.Application.Wpq;
using WeldKit.Domain.Wpq.Models;
using WeldKit.Domain.Wpq.Rules;

namespace WeldKit.Presentation.Modules.Wpq
{
    /// <summary>
    /// 评定适用范围查询页 —— 逐行复刻原参考实现 的 <c>QualificationQueryForm</c>（1168 行）。
    /// 依据 NB/T 47014-2023 的覆盖原则，按【评定类型、母材牌号(据牌号推断类别号/组别号)、焊件厚度、
    /// 焊接方法、焊材牌号/分类、热处理状态、焊件冲击要求、附录D 复合板…】等条件单独或任意组合，
    /// 跨全部评定类型（第6章 对接/角接、附录C 堆焊隔离层、第7章 耐蚀堆焊、附录E 换热管与管板、
    /// 附录F 螺柱焊）查询适用的评定记录，并给出 12 列结果与逐行结论着色。
    ///
    /// 覆盖判定逻辑（母材 6.1.2、填充金属 6.1.3/6.1.3.3/6.1.3.4、接头 6.3.2/6.3.3、使用侧放宽 6.1.5.2、
    /// 耐蚀堆焊 7.3.2/表15、附录C/D/E/F、第二(三)种方法匹配）逐条对应原版，规则全部委托
    /// <see cref="QualificationCalculator"/> 与表5/表15 校验器执行（原 Service 逐行移植）。
    /// </summary>
    public sealed partial class QualificationQueryView : UserControl, IRefreshable
    {
        private readonly IWpqMaterialRepository _matRepo;
        private readonly IWpqPqrRepository _pqrRepo;
        private readonly IWpqWeldingMethodRepository _wmRepo;

        /// <summary>评定适用范围查询（判定逻辑的唯一实现；焊接数据的"推荐焊接评定"调的是同一个）。</summary>
        private readonly PqrApplicabilityService _query;

        private readonly QualificationCalculator _calc = new QualificationCalculator();

        /// <summary>母材库缓存（用于按牌号解析类别号/组别号）</summary>
        private DataTable _baseMetals;

        /// <summary>填充金属：当直接输入牌号时解析出的结果</summary>
        private FillerMetal _resolvedFiller;

        // 热处理状态显示名统一取 PwhtLabels（2026-11-13）。原先这里手写了一个 0~5 的字典：
        // 既与别处重复，又漏了「固溶热处理」(6) —— 选过固溶处理的评定在查询条件里根本选不出来。

        public QualificationQueryView(IWpqMaterialRepository matRepo,
                                      IWpqPqrRepository pqrRepo,
                                      IWpqWeldingMethodRepository wmRepo,
                                      PqrApplicabilityService query)
        {
            if (matRepo == null) throw new ArgumentNullException("matRepo");
            if (pqrRepo == null) throw new ArgumentNullException("pqrRepo");
            if (wmRepo == null) throw new ArgumentNullException("wmRepo");
            if (query == null) throw new ArgumentNullException("query");
            _matRepo = matRepo;
            _pqrRepo = pqrRepo;
            _wmRepo = wmRepo;
            _query = query;

            InitializeComponent();
            LoadComboBoxData();
        }

        /// <summary>
        /// 对应原版窗体 Activated 事件：在其它界面新增母材/焊材/pWPS 后，刷新本页“数据源”型下拉，
        /// 保留用户当前选择。
        /// </summary>
        public void RefreshData()
        {
            RefreshLookups();
        }

        // ==================== 下拉框装载 ====================

        private void LoadComboBoxData()
        {
            // 评定类型（决定检索哪一类评定记录，各类型对应不同数据来源）
            var joints = new List<ComboItem>
            {
                new ComboItem("（不限）", 0),
                new ComboItem("对接", 1),
                new ComboItem("角接", 3),
                new ComboItem("耐蚀堆焊", 4),
                new ComboItem("换热管与管板焊接", 5),
                new ComboItem("螺柱电弧焊", 6),
                new ComboItem("带堆焊隔离层(对接)", 7)
            };
            cmbJointType.ItemsSource = joints;
            cmbJointType.SelectedIndex = 0;

            // 母材牌号（可直接输入牌号或 UNS 统一数字代号；输入后自动解析并显示类别号/组别号）
            _baseMetals = _matRepo.GetAllBaseMetals();
            var grades = BuildGradeCandidates();
            cmbBaseMetal1.ItemsSource = new List<string>(grades);
            cmbBaseMetal2.ItemsSource = new List<string>(grades);
            cmbBaseMetal1.Text = "";
            cmbBaseMetal2.Text = "";
            lblBM1Group.Text = "";
            lblBM2Group.Text = "";

            // 附录D：复合板覆层牌号（与母材同源列表）
            cmbCladGrade.ItemsSource = new List<string>(grades);
            cmbCladGrade.Text = "";
            lblCladKind.Text = "";
            // 互锁：未勾选「不锈钢-钢复合板(D.2)」时，覆层牌号 / 覆层厚度两个输入禁用；
            CladPlate_CheckedChanged(null, null);

            // 焊接方法（可选）
            var wmItems = new List<ComboItem> { new ComboItem("-- 不限 --", 0) };
            foreach (DataRow row in _wmRepo.GetAll().Rows)
                wmItems.Add(new ComboItem(string.Format("{0} ({1})", row["name"], row["abbreviation"]), Convert.ToInt32(row["id"])));
            cmbWeldMethod.ItemsSource = wmItems;
            cmbWeldMethod.SelectedIndex = 0;

            // 焊材牌号/分类（可选；允许直接输入牌号/型号）
            // filler_metal_categories 是纯分类目录（牌号列 2026-11-06 已删），下拉只列分类代号；
            // 具体牌号仍可直接手输（走别名表解析）
            var fmItems = new List<ComboItem> { new ComboItem("-- 不限 --", 0) };
            foreach (DataRow row in _matRepo.GetAllFillerMetals().Rows)
            {
                string c = row["classification_code"].ToString();
                fmItems.Add(new ComboItem(c, Convert.ToInt32(row["id"])));
            }
            cmbFillerMetal.ItemsSource = fmItems;
            cmbFillerMetal.SelectedIndex = 0;
            _resolvedFiller = null;
            lblFillerClass.Text = "";

            // 热处理状态（可选）：0~6 全部列出（含固溶热处理）
            var htItems = new List<ComboItem> { new ComboItem("不限", -1) };
            for (int k = 0; k <= (int)PwhtCategory.SolutionAnnealing; k++)
                htItems.Add(new ComboItem(PwhtLabels.ShortName(k), k));
            cmbHeatTreat.ItemsSource = htItems;
            cmbHeatTreat.SelectedIndex = 0;

            // 焊件冲击要求（可选）：6.1.5.2 的“使用侧”规则 ——
            // 规定冲击试验的评定用于“不要求冲击”的焊件时，母材厚度下限可按表6/表7 放宽。
            cmbImpactReq.ItemsSource = new List<ComboItem>
            {
                new ComboItem("不限", -1),
                new ComboItem("要求进行冲击试验", 1),
                new ComboItem("不要求冲击试验", 0)
            };
            cmbImpactReq.SelectedIndex = 0;
        }

        /// <summary>
        /// 激活时刷新所有“数据源”型下拉（母材牌号、焊接方法、填充金属、目标pWPS），保留用户当前选择。
        /// 解决在其它界面新增母材/焊材/pWPS 后本页下拉不更新的问题。
        /// </summary>
        private void RefreshLookups()
        {
            // 母材牌号（自由输入，保留已输入文本）
            string bm1 = cmbBaseMetal1.Text, bm2 = cmbBaseMetal2.Text;
            string clad = cmbCladGrade.Text;
            _baseMetals = _matRepo.GetAllBaseMetals();
            var grades = BuildGradeCandidates();
            cmbBaseMetal1.ItemsSource = new List<string>(grades);
            cmbBaseMetal2.ItemsSource = new List<string>(grades);
            cmbCladGrade.ItemsSource = new List<string>(grades);
            cmbBaseMetal1.Text = bm1;
            cmbBaseMetal2.Text = bm2;
            cmbCladGrade.Text = clad;

            // 焊接方法
            int wmSel = (cmbWeldMethod.SelectedItem as ComboItem)?.Id ?? 0;
            var wmItems = new List<ComboItem> { new ComboItem("-- 不限 --", 0) };
            foreach (DataRow row in _wmRepo.GetAll().Rows)
                wmItems.Add(new ComboItem(string.Format("{0} ({1})", row["name"], row["abbreviation"]), Convert.ToInt32(row["id"])));
            cmbWeldMethod.ItemsSource = wmItems;
            RestoreComboById(cmbWeldMethod, wmSel);

            // 填充金属（允许自由输入，保留文本或列表选择）
            string fmText = cmbFillerMetal.Text;
            int fmSel = (cmbFillerMetal.SelectedItem as ComboItem)?.Id ?? -1;
            // filler_metal_categories 是纯分类目录（牌号列 2026-11-06 已删），下拉只列分类代号；
            // 具体牌号仍可直接手输（走别名表解析）
            var fmItems = new List<ComboItem> { new ComboItem("-- 不限 --", 0) };
            foreach (DataRow row in _matRepo.GetAllFillerMetals().Rows)
            {
                string c = row["classification_code"].ToString();
                fmItems.Add(new ComboItem(c, Convert.ToInt32(row["id"])));
            }
            cmbFillerMetal.ItemsSource = fmItems;
            bool fmRestored = fmSel > 0 && RestoreComboById(cmbFillerMetal, fmSel);
            if (!fmRestored)
            {
                ComboItem fmMatch = null;
                foreach (ComboItem ci in cmbFillerMetal.Items)
                    if (ci.Text == fmText) { fmMatch = ci; break; }
                if (fmMatch != null) cmbFillerMetal.SelectedItem = fmMatch;
                else cmbFillerMetal.Text = fmText;
            }
        }

        private static bool RestoreComboById(ComboBox cmb, int id)
        {
            foreach (ComboItem ci in cmb.Items)
            {
                if (ci.Id == id) { cmb.SelectedItem = ci; return true; }
            }
            if (cmb.Items.Count > 0) cmb.SelectedIndex = 0;
            return false;
        }

        // ==================== 主查询 ====================

        private void BtnQuery_Click(object sender, RoutedEventArgs e)
        {
            // 母材按“输入牌号 → 解析类别号/组别号”的方式取值
            bool nf1, nf2;
            ResolveBaseMetal(cmbBaseMetal1, lblBM1Group, out nf1);
            ResolveBaseMetal(cmbBaseMetal2, lblBM2Group, out nf2);
            if (nf1 || nf2)
            {
                MessageBox.Show("输入的母材牌号在母材库中不存在，请检查（可从下拉列表中选择）。", "提示",
                    MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            // 附录D：覆层牌号同样先校验
            bool targetClad = chkCladPlate.IsChecked == true;
            bool nfClad = false;
            if (targetClad) ResolveBaseMetal(cmbCladGrade, lblCladKind, out nfClad);
            if (targetClad && nfClad)
            {
                MessageBox.Show("输入的覆层牌号在母材库中不存在，请检查（可从下拉列表中选择）。", "提示",
                    MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            // 条件 → 共用契约：判定全部在 PqrApplicabilityService（焊接数据的「推荐焊接评定」调同一份）
            var criteria = new PqrApplicabilityCriteria
            {
                WeldingMethod = GetWeldMethodName(),
                EvalType = GetEvalType(),
                BaseMetal1Grade = (cmbBaseMetal1.Text ?? "").Trim(),
                BaseMetal2Grade = (cmbBaseMetal2.Text ?? "").Trim(),
                Thickness = NumericHelper.Get(txtThickness),
                TubeOuterDiameter = NumericHelper.Get(txtPipeOD),
                TubeWallThickness = NumericHelper.Get(txtTubeWall),
                BridgeWidth = NumericHelper.Get(txtBridge),
                StudDiameter = NumericHelper.Get(txtStudDia),
                SurfacingThickness = NumericHelper.Get(txtSurfThickness),
                FillerMetal = GetFillerMetal(),
                FillerMetalGrade = GetFillerMetalGradeInput(),
                HeatTreatmentCategory = GetPwhtCategory(),
                ImpactRequired = GetImpactRequired(),
                IsCladPlate = targetClad,
                CladGrade = (cmbCladGrade.Text ?? "").Trim(),
                CladThickness = NumericHelper.Get(txtCladThick)
            };

            var outcome = _query.Query(criteria);

            var result = new DataTable();
            result.Columns.Add("评定类型", typeof(string));
            result.Columns.Add("评定编号", typeof(string));
            result.Columns.Add("焊接方法", typeof(string));
            result.Columns.Add("方法数", typeof(string));
            result.Columns.Add("焊材数", typeof(string));
            result.Columns.Add("母材信息", typeof(string));
            result.Columns.Add("焊材", typeof(string));
            result.Columns.Add("热处理状态", typeof(string));
            // 注：内部列名不含括号（“(mm)”仅作为 XAML 列头文字），避免绑定路径中的括号歧义
            result.Columns.Add("母材厚度评定范围", typeof(string));
            result.Columns.Add("其他评定范围", typeof(string));
            result.Columns.Add("覆盖依据", typeof(string));
            // 下钻用内部列（界面上隐藏）：数据来源类型 + 记录主键
            result.Columns.Add("rec_src", typeof(string));
            result.Columns.Add("rec_id", typeof(int));
            // 行着色类别（隐藏）：REQUAL/IMPACT/OK/PENDING/NONE，供 RowStyle 触发器上色
            result.Columns.Add("verdict", typeof(string));

            // 复合板：本次查询有没有命中「覆盖成立」的评定行 —— 用于决定要不要提示 D.3 拆分路径
            // 2026-11-16 修：原判据是 verdict == "OK"，而 OK 当时永远不产生（verdict 靠关键词嗅探，
            // 只有 IMPACT 会出现）→ 恒为 false → 只要勾了复合板就弹提示，命中了复合板评定也照样弹，
            // 文案与事实不符。
            // 现在的口径由服务层统一给出（HasCoveredRow）：OK=完全适用、IMPACT=覆盖成立但需补加冲击，
            // 两者都算「覆盖成立」；PENDING（结论待人工确认）不算成立。
            // 与「焊接数据 → 推荐焊接评定」那侧同一口径（那边也用 HasCoveredRow）。
            foreach (var row in outcome.Rows)
            {
                var nr = result.Rows.Add(row.TypeLabel, row.RecordNo, row.Methods, row.MethodCount, row.FillerCount,
                    row.MetalInfo, row.Filler, row.PwhtName, row.BaseRange, row.OtherRange, row.CoverText,
                    row.Source, row.RecordId);
                nr["verdict"] = row.Verdict;
            }

            dgvResults.ItemsSource = result.DefaultView;

            int matched = outcome.Rows.Count;
            lblResult.Foreground = matched > 0
                ? new SolidColorBrush(Color.FromRgb(0, 128, 0))
                : new SolidColorBrush(Color.FromRgb(200, 0, 0));
            lblResult.Text = string.Format("查询完成：扫描 {0} 条合格评定，按条件与覆盖原则匹配 {1} 条。",
                                           outcome.ScannedCount, matched) +
                             outcome.ConditionSummary +
                             (matched > 0 ? "　▸ 双击结果行可逐级查看：焊接方法 → 填充金属 → 焊接参数" : "");

            // 勾了复合板却没查到覆盖成立的评定：把 D.3 的两条现成评定路径说出来，
            // 免得用户以为「必须新做一条复合板评定」（基层普通对接 + 覆层第7章堆焊，两条拼起来也算覆盖）
            if (targetClad && !outcome.HasCoveredRow)
            {
                lblResult.Text += Environment.NewLine + QualificationCalculator.CladPlateSplitRouteHint;
            }
        }

        #region 条件读取与覆盖判定

        /// <summary>
        /// 母材牌号下拉候选 = 库里的 <c>grade</c> + <c>uns</c>（去重、保持库序）。
        ///
        /// <para><c>base_metal_grades</c> 一行是「牌号 + 标准 + UNS」，不锈钢两种写法车间都在用
        /// （<c>06Cr19Ni10</c> / <c>S30408</c>）。只列 <c>grade</c> 的话，习惯写统一数字代号的人
        /// 在下拉里找不到、只能手输；手输又被匹配器拦下报「未找到该牌号」（2026-12-04 用户报）。
        /// 候选项放纯字符串而不是「06Cr19Ni10 (S30408)」，是因为选中后 <c>ComboBox.Text</c>
        /// 会原样当作牌号往下传，带括号就解析不到了。</para>
        /// </summary>
        private List<string> BuildGradeCandidates()
        {
            var list = new List<string>();
            if (_baseMetals == null) return list;

            bool hasUns = _baseMetals.Columns.Contains("uns");
            foreach (DataRow row in _baseMetals.Rows)
            {
                AddCandidate(list, row["grade"]);
                if (hasUns) AddCandidate(list, row["uns"]);
            }
            return list;
        }

        private static void AddCandidate(List<string> list, object value)
        {
            if (value == null || value == DBNull.Value) return;
            string s = value.ToString().Trim();
            if (s.Length == 0 || list.Contains(s)) return;
            list.Add(s);
        }

        private void BmGrade_Changed(object sender, RoutedEventArgs e)
        {
            bool nf;
            ResolveBaseMetal(cmbBaseMetal1, lblBM1Group, out nf);
            ResolveBaseMetal(cmbBaseMetal2, lblBM2Group, out nf);
        }

        /// <summary>附录D：勾选「不锈钢-钢复合板」后才启用覆层牌号 / 覆层厚度（覆层焊缝金属厚度就是它）。构造期与清空时也会主动调用来同步状态。</summary>
        private void CladPlate_CheckedChanged(object sender, RoutedEventArgs e)
        {
            bool on = chkCladPlate.IsChecked == true;
            cmbCladGrade.IsEnabled = on;
            txtCladThick.IsEnabled = on;
            if (lblCladHint != null)
                lblCladHint.Visibility = on ? Visibility.Visible : Visibility.Collapsed;
            if (!on)
            {
                // 未勾选时不显示已解析的覆层类别/组别，避免误导
                lblCladKind.Text = "";
            }
        }

        /// <summary>附录D：按输入的覆层牌号解析并显示类别号/组别号</summary>
        private void CladGrade_Changed(object sender, RoutedEventArgs e)
        {
            bool nf;
            ResolveBaseMetal(cmbCladGrade, lblCladKind, out nf);
        }

        private void Fm_SelectionChanged(object sender, SelectionChangedEventArgs e) { UpdateFillerClassLabel(); }
        private void Fm_LostKeyboardFocus(object sender, KeyboardFocusChangedEventArgs e) { UpdateFillerClassLabel(); }

        /// <summary>对应原版 Fm_TextChanged：解析并显示填充金属分类代号（联动 lblFillerClass）。</summary>
        private void UpdateFillerClassLabel()
        {
            var ci = cmbFillerMetal.SelectedItem as ComboItem;
            if (ci != null)
            {
                if (ci.Id > 0)
                {
                    lblFillerClass.Text = ExtractParen(cmbFillerMetal.Text);
                    lblFillerClass.Foreground = new SolidColorBrush(Color.FromRgb(0, 128, 0));
                    _resolvedFiller = null;
                }
                else { lblFillerClass.Text = ""; _resolvedFiller = null; }
                return;
            }
            string g = (cmbFillerMetal.Text ?? "").Trim();
            if (g.Length == 0) { lblFillerClass.Text = ""; _resolvedFiller = null; return; }
            var fm = _matRepo.ResolveFillerMetal(g);
            if (fm != null)
            {
                lblFillerClass.Text = fm.ClassificationCode;
                lblFillerClass.Foreground = new SolidColorBrush(Color.FromRgb(0, 128, 0));
                _resolvedFiller = fm;
            }
            else
            {
                lblFillerClass.Text = "未找到该牌号";
                lblFillerClass.Foreground = new SolidColorBrush(Color.FromRgb(200, 0, 0));
                _resolvedFiller = null;
            }
        }

        private static string ExtractParen(string text)
        {
            if (text == null) return "";
            int s = text.IndexOf('('), e = text.IndexOf(')');
            return (s >= 0 && e > s) ? text.Substring(s + 1, e - s - 1) : text;
        }

        /// <summary>
        /// 按输入的母材牌号解析母材：命中则显示“类别号/组别号”并返回母材对象；未命中置 notFound。
        /// 牌号为空表示不限（返回 null，不参与过滤）。
        /// </summary>
        private BaseMetal ResolveBaseMetal(ComboBox cmb, TextBlock info, out bool notFound)
        {
            notFound = false;
            string grade = (cmb.Text ?? "").Trim();
            if (grade.Length == 0)
            {
                info.Text = "";
                return null;
            }

            DataRow row = BaseMetalGradeMatcher.Find(_baseMetals, grade);
            if (row == null)
            {
                notFound = true;
                info.Text = "未找到该牌号";
                info.Foreground = new SolidColorBrush(Color.FromRgb(200, 0, 0));
                return null;
            }

            info.Text = string.Format("{0}/{1}", row["category_code"], row["group_code"]);
            info.Foreground = new SolidColorBrush(Color.FromRgb(0, 128, 0));
            return _matRepo.GetBaseMetalById(Convert.ToInt32(row["id"]));
        }

        private string GetWeldMethodName()
        {
            var item = cmbWeldMethod.SelectedItem as ComboItem;
            return (item != null && item.Id > 0) ? _wmRepo.GetById(item.Id)?.Name : null;
        }

        private FillerMetal GetFillerMetal()
        {
            var ci = cmbFillerMetal.SelectedItem as ComboItem;
            FillerMetal fm = (ci != null && ci.Id > 0) ? _matRepo.GetFillerMetalById(ci.Id) : _resolvedFiller;
            return MergeGradeAttributes(fm);
        }

        /// <summary>
        /// 焊件填充金属的**牌号原文**（查询条件用）。
        ///
        /// <para>下拉第一项是占位项「-- 不限 --」，它的 <c>Text</c> 也是这串字符。
        /// 直接把 <c>Text</c> 当牌号传下去，服务层会以为"用户填了个库里查不到的焊材牌号"
        /// → 覆盖结论降级成「待人工确认」（蓝），把本来完全适用的评定染成待确认。
        /// 所以选中占位项时传空串。</para>
        /// </summary>
        private string GetFillerMetalGradeInput()
        {
            var ci = cmbFillerMetal.SelectedItem as ComboItem;
            if (ci != null && ci.Id <= 0) return "";      // 「-- 不限 --」
            return (cmbFillerMetal.Text ?? "").Trim();
        }

        /// <summary>
        /// 补齐填充金属的**牌号级**属性：焊剂制造方法 / 药皮类型 / 冲击功。
        ///
        /// <para><b>为什么必须补</b>（2026-11-11）：下拉选项来自 `filler_metal_categories`，
        /// 而 <see cref="IWpqMaterialRepository.GetFillerMetalById"/> 读的就是那张表 ——
        /// 它是纯分类目录，2026-11-06 起已没有 `coating_type` / `flux_method` / `impact_energy_j`
        /// 三列，映射出来全是空。结果是 6.1.3.3（低冲击替代、碱性→非碱性药皮）与
        /// 6.1.3.4（焊剂制造方法变更）在"从下拉选分类代号"时**静默不触发**，一律判覆盖。</para>
        ///
        /// <para>牌号级属性的唯一权威是 `filler_metal_grades`，所以按输入框文本再查一次牌号表，
        /// 查到就覆盖。文本是分类代号（如 FeMSG-8）时查不到牌号，原样返回，不受影响。</para>
        /// </summary>
        private FillerMetal MergeGradeAttributes(FillerMetal fm)
        {
            string text = (cmbFillerMetal.Text ?? "").Trim();
            if (text.Length == 0) return fm;

            var grade = _matRepo.GetFillerMetalGradeByGrade(text);
            if (grade == null) return fm;

            if (fm == null)
            {
                // 下拉没选中（手输牌号但 _resolvedFiller 因刷新被清空）时，用牌号行补齐整个对象
                return new FillerMetal
                {
                    Id = 0,   // 0 = 无对应分类行，落库由 RefId 转 NULL
                    ClassificationCode = grade.ClassificationCode,
                    FillerType = grade.FillerType,
                    Standard = grade.PrimaryStandard,
                    CoatingType = grade.CoatingType,
                    FluxMethod = grade.FluxMethod,
                    // 一个牌号多组温度-冲击功时取最低值（6.1.3.3 按最差指标比，结论只偏保守）
                    ImpactEnergyJ = grade.LowestImpactEnergyJ ?? 0
                };
            }

            fm.CoatingType = grade.CoatingType;
            fm.FluxMethod = grade.FluxMethod;
            fm.ImpactEnergyJ = grade.LowestImpactEnergyJ ?? 0;
            if (string.IsNullOrWhiteSpace(fm.ClassificationCode))
                fm.ClassificationCode = grade.ClassificationCode;
            return fm;
        }

        private int? GetPwhtCategory()
        {
            var item = cmbHeatTreat.SelectedItem as ComboItem;
            return (item != null && item.Id >= 0) ? (int?)item.Id : null;
        }

        /// <summary>焊件冲击试验要求：null=不限；true=要求进行冲击试验；false=不要求冲击试验</summary>
        private bool? GetImpactRequired()
        {
            var item = cmbImpactReq.SelectedItem as ComboItem;
            if (item == null || item.Id < 0) return null;
            return item.Id == 1;
        }
        /// <summary>评定类型：0=不限 1=对接 3=角接 4=耐蚀堆焊 5=换热管与管板焊接 6=螺柱电弧焊 7=仅带堆焊隔离层(对接)</summary>
        private int GetEvalType()
        {
            var item = cmbJointType.SelectedItem as ComboItem;
            return item != null ? item.Id : 0;
        }

        private string GetEvalTypeName()
        {
            var item = cmbJointType.SelectedItem as ComboItem;
            return item != null ? item.Text : "（不限）";
        }
        #endregion

        #region 结果格式化与取值辅助
        /// <summary>
        /// 双击结果行下钻（只读）：
        /// · 第6/7章评定 → 三级工艺参数（焊接方法 → 填充金属 → 焊接参数）；
        /// · 附录E 换热管与管板 / 附录F 螺柱焊 → 只读详情卡片。
        /// </summary>
        private void DgvResults_MouseDoubleClick(object sender, MouseButtonEventArgs e)
        {
            var row = dgvResults.SelectedItem as DataRowView;
            if (row == null) return;

            string src = row["rec_src"] == DBNull.Value ? null : row["rec_src"].ToString();
            int id = row["rec_id"] == DBNull.Value ? -1 : Convert.ToInt32(row["rec_id"]);
            if (id <= 0)
            {
                MessageBox.Show("该行缺少记录标识，无法展开详情。", "提示",
                    MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            string typeLabel = row["评定类型"] == DBNull.Value ? "" : row["评定类型"].ToString();
            if (src == "pqr")
            {
                var dlg = new PqrProcessDetailDialog(_pqrRepo, id, typeLabel) { Owner = Window.GetWindow(this) };
                dlg.ShowDialog();
            }
            else if (src == "tts")
                QualificationDetailCard.ShowTubeToTubeSheet(Window.GetWindow(this), _pqrRepo, id);
        }

        #endregion

        // ==================== 辅助计算按钮 ====================

        private void BtnCalcRange_Click(object sender, RoutedEventArgs e)
        {
            double thickness = NumericHelper.Get(txtThickness);
            if (thickness <= 0)
            {
                MessageBox.Show("请先填写焊件厚度(试件母材厚度)！", "提示", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
            bool bmNotFound;
            var bm1 = ResolveBaseMetal(cmbBaseMetal1, lblBM1Group, out bmNotFound);
            bool isDuplexSteel = bm1 != null && bm1.CategoryCode == "Fe-10H";
            int evalType = GetEvalType();

            // 第7章 耐蚀堆焊：基层厚度按表16（仅下限、无上限）
            if (evalType == 4)
            {
                var sr = _calc.CalculateSurfacingThicknessRange(thickness);
                MessageBox.Show(string.Format(
                    "评定类型: 耐蚀堆焊（第7章）\n试件基层厚度 T = {0} mm\n\n" +
                    "【基层厚度评定范围 (表16)】\n" +
                    "基层: ≥{1:F1} mm（无上限）\n\n" +
                    "【堆焊层厚度 (表15)】\n" +
                    "已评定最小堆焊层厚度 = 试件堆焊层厚度；焊件堆焊层厚度低于该值需重新评定",
                    thickness, sr.BaseMetalMin),
                    "厚度评定范围计算结果", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            string jt = evalType == 3 ? "角接" : "对接";

            // 6.1.5.4 表9：气焊时焊件母材厚度最大值收紧为 T（按界面已选的焊接方法判定）
            string wmName = GetWeldMethodName();
            var rangeNormal = _calc.CalculateThicknessRange(thickness, jt, isDuplexSteel: isDuplexSteel, weldMetalThickness: thickness, weldingMethodName: wmName);
            var rangeWithImpact = _calc.CalculateThicknessRange(thickness, jt, hasImpactTest: true, isDuplexSteel: isDuplexSteel, weldMetalThickness: thickness, weldingMethodName: wmName);
            var sampleCount = _calc.GetTestSampleCount(thickness, true);

            string info = string.Format(
                "评定类型: {0}（接头形式: {1}）\n试件母材厚度 T = {2} mm\n\n" +
                "【评定厚度范围 - 无冲击试验要求】\n" +
                "母材: {3:F1} ~ {4:F1} mm\n" +
                "焊缝金属: {5:F1} ~ {6:F1} mm\n\n" +
                "【评定厚度范围 - 有冲击试验要求】\n" +
                "母材: {7:F1} ~ {8:F1} mm\n" +
                "焊缝金属: {9:F1} ~ {10:F1} mm\n\n" +
                "【取样数量要求】\n" +
                "拉伸试样: {11} 个\n" +
                "面弯试样: {12} 个\n" +
                "背弯试样: {13} 个\n" +
                "侧弯试样: {14} 个\n" +
                "焊缝区冲击: {15} 个\n" +
                "热影响区冲击: {16} 个\n\n" +
                "【表9 修正 (6.1.5.4)】\n" +
                "· 试件任一焊道厚度>13mm → 焊件母材厚度最大值收紧为 1.1T；\n" +
                "· 气焊 → 焊件母材厚度最大值仅为 T。\n" +
                "{17}",
                GetEvalTypeName(), jt, thickness,
                rangeNormal.BaseMetalMin, rangeNormal.BaseMetalMax, rangeNormal.WeldMetalMin, rangeNormal.WeldMetalMax,
                rangeWithImpact.BaseMetalMin, rangeWithImpact.BaseMetalMax, rangeWithImpact.WeldMetalMin, rangeWithImpact.WeldMetalMax,
                sampleCount.Tensile, sampleCount.FaceBend, sampleCount.BackBend, sampleCount.SideBend,
                sampleCount.ImpactWeld, sampleCount.ImpactHAZ,
                string.IsNullOrEmpty(wmName) ? "（当前未指定焊接方法，故未按气焊修正）" : string.Format("（当前按焊接方法「{0}」判定）", wmName));

            MessageBox.Show(info, "厚度评定范围计算结果", MessageBoxButton.OK, MessageBoxImage.Information);
        }

        private void BtnImpactCalc_Click(object sender, RoutedEventArgs e)
        {
            bool bmNotFound;
            var bm1 = ResolveBaseMetal(cmbBaseMetal1, lblBM1Group, out bmNotFound);

            if (bm1 == null || !bm1.TensileStrengthMin.HasValue)
            {
                MessageBox.Show("请选择母材并确保母材有抗拉强度数据！", "提示", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            double ts = bm1.TensileStrengthMin.Value;
            double requiredKV = _calc.GetRequiredImpactValue(ts);
            var bendParams = _calc.CalculateBendTestParams(bm1.CategoryCode, bm1.CategoryCode, 10);

            string info = string.Format(
                "母材: {0} ({1}/{2})\n" +
                "抗拉强度下限: {3} MPa\n\n" +
                "【冲击试验合格指标 (表13)】\n" +
                "试验温度: 不高于钢材标准规定或设计图样要求\n" +
                "3个标准试样冲击吸收能量平均值: KV₂ ≥ {4} J\n" +
                "允许1个试样低于规定值，但不低于 {5:F0} J (70%)\n\n" +
                "【弯曲试验参数 (表12)】\n" +
                "试样厚度S: {6} mm\n" +
                "弯心直径D: {7} mm\n" +
                "支承辊间距: {8} mm\n" +
                "弯曲角度: {9}°",
                bm1.Grade, bm1.CategoryCode, bm1.GroupCode, ts, requiredKV, requiredKV * 0.7,
                bendParams.SampleThickness, bendParams.MandrelDiameter, bendParams.SupportRollerDistance, bendParams.BendAngle);

            MessageBox.Show(info, "冲击及弯曲试验参数", MessageBoxButton.OK, MessageBoxImage.Information);
        }

        /// <summary>一键清空已输入的全部查询条件（含复合板分组与上一次的查询结果）</summary>
        private void BtnClear_Click(object sender, RoutedEventArgs e)
        {
            // 母材
            cmbBaseMetal1.Text = "";
            cmbBaseMetal2.Text = "";
            lblBM1Group.Text = "";
            lblBM2Group.Text = "";
            NumericHelper.Set(txtThickness, 0);

            // 焊接方法 / 填充金属 / 评定类型 / 热处理 / 冲击要求（均回到首项“不限”）
            if (cmbWeldMethod.Items.Count > 0) cmbWeldMethod.SelectedIndex = 0;
            if (cmbFillerMetal.Items.Count > 0) cmbFillerMetal.SelectedIndex = 0;
            if (cmbJointType.Items.Count > 0) cmbJointType.SelectedIndex = 0;
            if (cmbHeatTreat.Items.Count > 0) cmbHeatTreat.SelectedIndex = 0;
            if (cmbImpactReq.Items.Count > 0) cmbImpactReq.SelectedIndex = 0;
            lblFillerClass.Text = "";
            _resolvedFiller = null;

            // 数值条件
            NumericHelper.Set(txtTubeWall, 0);
            NumericHelper.Set(txtPipeOD, 0);
            NumericHelper.Set(txtBridge, 0);
            NumericHelper.Set(txtStudDia, 0);
            NumericHelper.Set(txtSurfThickness, 0);

            // 附录D 复合板
            chkCladPlate.IsChecked = false;
            cmbCladGrade.Text = "";
            lblCladKind.Text = "";
            NumericHelper.Set(txtCladThick, 0);
            CladPlate_CheckedChanged(null, null);

            // 清除上一次的查询结果
            dgvResults.ItemsSource = null;
            lblResult.Foreground = new SolidColorBrush(Color.FromRgb(80, 80, 80));
            lblResult.Text = "已清空全部查询条件，请重新设置后点击查询。";
        }
    }
}
