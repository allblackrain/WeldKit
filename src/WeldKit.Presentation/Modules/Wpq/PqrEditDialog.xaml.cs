using System;
using System.Collections.Generic;
using System.Data;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using WeldKit.Application.Abstractions.Wpq;
using WeldKit.Domain.Wpq.Models;
using WeldKit.Domain.Wpq.Rules;

namespace WeldKit.Presentation.Modules.Wpq
{
    /// <summary>
    /// PQR 新建/编辑对话框 —— 复刻原参考实现 的 PqrEditDialog（900×700 固定对话框）。
    /// 覆盖表G.2 全字段分区录入（基本信息 / 焊接方法及接头 / 接头简图 / 母材 / 填充金属 /
    /// 预热及焊后热处理 / 焊接位置 / 保护气体 / 焊接工艺参数子表 / 无损检测结果 / 评定结果），
    /// 以及附录C（带堆焊隔离层对接）、附录D（不锈钢-钢复合板）、第7章（耐蚀堆焊）的专有字段。
    /// </summary>
    public sealed partial class PqrEditDialog : Window
    {
        /// <summary>编辑后的模型（确定时才写回仓储）。</summary>
        public Pqr Pqr { get; private set; }

        private readonly IWpqMaterialRepository _matRepo;
        private readonly IWpqWeldingMethodRepository _wmRepo;
        private readonly IWpqReferenceRepository _refs;

        /// <summary>工艺参数子表（按焊层/焊道，支持多方法/多焊材）—— 保存时整表写入 Pqr.Processes。</summary>
        private List<PqrProcess> _processes = new List<PqrProcess>();

        /// <summary>
        /// 每种焊接方法的厚度覆盖范围（与 pWPS 同一套结构与算法）—— 保存时整表写入 Pqr.MethodRanges。
        /// 2026-11-06 新增：一个试件用多种方法时，各方法分到的焊肉厚度不同，覆盖范围也不同。
        /// </summary>
        private List<PqrMethodRange> _methodRanges = new List<PqrMethodRange>();

        /// <summary>
        /// 「标准」框上次由程序按牌号自动写入的值（母材1 / 母材2 各一份）。
        /// 用来区分「自动带出的」和「用户手改的」：只有前者才允许随牌号变化被更新。
        /// 见 <see cref="BaseMetalStandardFiller"/>。
        /// </summary>
        private string _bm1AutoStandard;
        private string _bm2AutoStandard;

        /// <summary>本次加载中被界面输入范围截断的数值个数（见 Clamp）。</summary>
        private int _clampedFieldCount;

        /// <param name="presetJointType">
        /// 新建时预选的接头类型（对接 / 角接 / 堆焊）。由 PQR 台账「新建评定」按用户所选取值传入；
        /// 三种类型同存 pqr 表，进表单后仍可改。
        /// </param>
        /// <param name="presetTubeSheet">
        /// 新建时直接勾上「换热管与管板评定（附录E）」。附录E 也是 pqr 表里的一条记录
        /// （<see cref="Pqr.IsTubeSheet"/>），所以不需要另开表单，只是预置一个标志。
        /// </param>
        public PqrEditDialog(IWpqMaterialRepository matRepo,
                             IWpqWeldingMethodRepository wmRepo,
                             IWpqReferenceRepository refs,
                             Pqr existing = null,
                             string presetJointType = null,
                             bool presetTubeSheet = false)
        {
            if (matRepo == null) throw new ArgumentNullException("matRepo");
            if (wmRepo == null) throw new ArgumentNullException("wmRepo");
            _matRepo = matRepo;
            _wmRepo = wmRepo;
            _refs = refs;
            Pqr = existing ?? new Pqr { WeldingDate = DateTime.Now, Result = "待定" };
            InitializeComponent();
            Title = existing != null ? "编辑焊接工艺评定报告 (PQR)" : "新建焊接工艺评定报告 (PQR)";
            InitComboItems();
            if (existing == null && !string.IsNullOrEmpty(presetJointType))
                SelectComboByText(cmbJointType, presetJointType);
            if (existing == null && presetTubeSheet)
            {
                chkTubeSheet.IsChecked = true;
                SelectComboByText(cmbJointType, "角接");
            }
            // 新建时也要按模型默认值初始化覆层开关：LoadData() 只在编辑既有记录时调用，
            // 否则复选框会停在 XAML 的「未勾选」，保存时被写成“不参与”，与模型/库的默认（参与）不一致。
            chkCladStrength.IsChecked = Pqr.CladStrengthParticipates;
            // 所有控件均已创建后统一刷新一次联动状态（与原 InitializeUI 末尾的调用一致）
            ApplyJointTypeLayout();
            ApplyCladPlateLayout();
            if (existing != null) LoadData();
        }

        /// <summary>对应原 InitializeUI() 中各下拉框的 AddRange + 默认选中项。</summary>
        private void InitComboItems()
        {
            cmbJointType.Items.Add("对接");
            cmbJointType.Items.Add("角接");
            cmbJointType.Items.Add("堆焊");
            cmbJointType.SelectedIndex = 0;

            cmbJointVariant.Items.Add("普通");
            cmbJointVariant.Items.Add("带堆焊隔离层");
            cmbJointVariant.SelectedIndex = 0;

            cmbWeldOrder.Items.Add("先焊基层");
            cmbWeldOrder.Items.Add("先焊覆层");
            cmbWeldOrder.SelectedIndex = 0;

            // 试件类别 (E.2)：清单与判定器同源，不在这里另抄一份
            foreach (var ct in new QualificationCalculator().GetAvailableCouponTypes())
                cmbTsCouponType.Items.Add(ct);
            cmbTsCouponType.SelectedItem = "模拟组件";   // 本厂现状；存量数据也是它

            // 热处理状态 / 焊接位置 / 保护气体：读参考数据表（库读不到时回退 Domain 目录）
            foreach (var s in ReferenceLists.PwhtShortNames(_refs)) cmbPwhtCategory.Items.Add(s);
            cmbPwhtCategory.SelectedIndex = 0;

            // 对接与角接位置分开填（与 pWPS 表单一致）：两者可取的位置代码本就不同
            // （角接另有 PF/PC 之类），塞进同一个下拉会让人选到不适用的值。
            foreach (var p in ReferenceLists.PositionCodes(_refs, fillet: false)) cmbButtPosition.Items.Add(p);
            foreach (var p in ReferenceLists.PositionCodes(_refs, fillet: true)) cmbFilletPosition.Items.Add(p);
            foreach (var d in new[] { "向上", "向下" }) cmbDirection.Items.Add(d);

            cmbBendType.Items.Add("横向弯曲");
            cmbBendType.Items.Add("纵向弯曲");
            cmbBendType.SelectedIndex = 0;

            cmbTable8Case.Items.Add("不适用");                    // 0
            cmbTable8Case.Items.Add("打底焊单独评定(试件≥13mm)");   // 1
            cmbTable8Case.Items.Add("部分焊透对接焊缝(试件≥38mm)"); // 2
            cmbTable8Case.Items.Add("返修焊、补焊(试件≥38mm)");     // 3
            cmbTable8Case.Items.Add("不等厚对接焊件(试件≥6或38mm)"); // 4
            cmbTable8Case.SelectedIndex = 0;

            // 机动化程度已改为子表逐行录入、表头只读汇总（2026-11-17）

            // 附录E 专用下拉（此前空着 Items，选了也存不进去）
            cmbTubeConnection.Items.Add("焊接");
            cmbTubeConnection.Items.Add("胀接");
            cmbTubeConnection.Items.Add("胀焊并用");

            // 坡口形式：可编辑下拉（写法不统一时仍可自由输入，判定侧会归一后比较）
            foreach (var g in ReferenceLists.GrooveCodes(_refs)) cmbGrooveType.Items.Add(g);
            // 气体种类：可编辑下拉，取值来自 shielding_gases（Ar/CO2/Ar+CO2…），
            // 统一写法避免同一种气体两种写法被判成“改变气体种类”
            foreach (var g in ReferenceLists.GasCodes(_refs))
            {
                txtShieldingGas.Items.Add(g);
                txtTailingGasType.Items.Add(g);
                txtBackingGasType.Items.Add(g);
            }

            cmbResult.Items.Add("合格");
            cmbResult.Items.Add("不合格");
            cmbResult.Items.Add("待定");
            cmbResult.SelectedIndex = 0;

            // 新建时也给范围预览一句说明，否则右上角一片空白，看不出这里会有内容
            LoadQualRangeBoxes();
        }

        // ==================== 事件处理 ====================

        private void CmbJointType_SelectionChanged(object sender, SelectionChangedEventArgs e) { ApplyJointTypeLayout(); }
        private void CmbJointVariant_SelectionChanged(object sender, SelectionChangedEventArgs e) { OnJointVariantChanged(); }
        private void CmbWeldOrder_SelectionChanged(object sender, SelectionChangedEventArgs e) { ApplyCladPlateLayout(); }
        private void TxtBaseMetal1_TextChanged(object sender, TextChangedEventArgs e) { UpdateBaseMetalKind(txtBaseMetal1, lblBM1Kind); }
        private void TxtBaseMetal2_TextChanged(object sender, TextChangedEventArgs e) { UpdateBaseMetalKind(txtBaseMetal2, lblBM2Kind); }
        private void ChkCladPlate_Changed(object sender, RoutedEventArgs e) { ApplyCladPlateLayout(); }

        /// <summary>可编辑下拉里的热处理状态文字 → 代码；认不出就保留原值（不静默改成 0）。</summary>
        private static PwhtCategory ResolvePwhtCategory(string text, PwhtCategory fallback)
        {
            string t = (text ?? "").Trim();
            if (t.Length == 0) return fallback;

            foreach (var p in WeldKit.Domain.Wpq.Reference.WpqReferenceData.PwhtStates)
            {
                if (string.Equals(p.ShortName, t, StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(p.Name, t, StringComparison.OrdinalIgnoreCase))
                    return (PwhtCategory)p.Code;
            }

            int code;
            if (int.TryParse(t, out code) && code >= 0 && code <= (int)PwhtCategory.SolutionAnnealing)
                return (PwhtCategory)code;
            return fallback;
        }

        /// <summary>复制选中工艺参数行（整行复制后由用户改焊层），省去相近参数的重复录入。</summary>
        private void CopyProcess_Click(object sender, RoutedEventArgs e)
        {
            int idx = dgvProcess.SelectedIndex;
            if (idx < 0 || idx >= _processes.Count)
            {
                MessageBox.Show("请先在工艺参数表中选择一行。", "提示", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            var src = _processes[idx];
            // 整行复制（除主键/序号外全部字段），焊层等由用户再改
            var copy = new PqrProcess
            {
                WeldLayer = src.WeldLayer, WeldPass = src.WeldPass,
                WeldingMethodId = src.WeldingMethodId, WeldingMethodName = src.WeldingMethodName,
                MechanizationLevel = src.MechanizationLevel,
                FillerMetalId = src.FillerMetalId, FillerMetalGrade = src.FillerMetalGrade,
                FillerMetalClassification = src.FillerMetalClassification,
                FillerMetalStandard = src.FillerMetalStandard, FillerMetalStandardModel = src.FillerMetalStandardModel, FillerMetalType = src.FillerMetalType,
                FillerMetalSpec = src.FillerMetalSpec, FluxGrade = src.FluxGrade,
                CurrentType = src.CurrentType,
                WeldingCurrentMin = src.WeldingCurrentMin, WeldingCurrentMax = src.WeldingCurrentMax,
                ArcVoltageMin = src.ArcVoltageMin, ArcVoltageMax = src.ArcVoltageMax,
                WeldingSpeedMin = src.WeldingSpeedMin, WeldingSpeedMax = src.WeldingSpeedMax,
                HeatInput = src.HeatInput,
                TungstenType = src.TungstenType, TungstenDiameter = src.TungstenDiameter,
                NozzleDiameter = src.NozzleDiameter, MetalTransferMode = src.MetalTransferMode,
                ContactTipToWorkDistance = src.ContactTipToWorkDistance
            };
            _processes.Add(copy);
            RefreshProcessGrid();
            if (_processes.Count > 0) dgvProcess.SelectedIndex = _processes.Count - 1;
        }

        // ==================== 联动布局 ====================

        /// <summary>
        /// 附录D 复合板输入组的可用性联动：
        /// 仅在「以复合板制备试件」且接头类型非堆焊时启用覆层相关输入（堆焊评定不使用复合板试件）；
        /// 「先焊覆层」时无需填写覆层焊缝金属评定最小厚度 b（D.2.3 b) 不做化学成分分析）。
        /// </summary>
        private void ApplyCladPlateLayout()
        {
            // 只有勾选“复合板”时，覆层是否参与强度计算才有意义
            if (chkCladStrength != null)
                chkCladStrength.IsEnabled = chkCladPlate.IsChecked == true;
            if (chkCladPlate == null) return;

            bool isSurfacing = cmbJointType != null && cmbJointType.SelectedItem != null
                               && cmbJointType.SelectedItem.ToString() == "堆焊";
            if (isSurfacing && chkCladPlate.IsChecked == true) chkCladPlate.IsChecked = false; // 递归一次即止
            chkCladPlate.IsEnabled = !isSurfacing;

            bool on = chkCladPlate.IsChecked == true;
            // 2026-11-13：覆层牌号/厚度不再单独录 —— 勾上复合板后**母材2 就是覆层板**，
            // 这里只把母材2 的表头改叫法（牌号/标准/厚度都填在上面那一栏）。
            bool isTs = chkTubeSheet != null && chkTubeSheet.IsChecked == true;
            ApplyBaseMetalCaptions(isTs);
            // 提示语跟着 D 专区一起收：堆焊按第7章、附录E 按 E.5.1，都不存在复合板覆层
            SetVisible(lblCladHint, !isSurfacing && !isTs);
            if (cmbWeldOrder != null) cmbWeldOrder.IsEnabled = on;
            if (txtCladWeldMin != null)
                txtCladWeldMin.IsEnabled = on && !(cmbWeldOrder != null && cmbWeldOrder.SelectedItem != null
                                                    && cmbWeldOrder.SelectedItem.ToString() == "先焊覆层");
            // 焊缝金属厚度已改为按试件自动取值（ResolveWeldMetalThickness），不再有标签可切换。
            RefreshQualRangeMode();
        }

        /// <summary>
        /// 按接头类型切换录入分区（原版通过平移控件实现折叠，WPF 下改用 Visibility）：
        /// · 第7章耐蚀堆焊 → 展开堆焊专区，折叠 衬垫 / 母材2+管规格 / 弯曲类型+冲击 等第6章专属项；
        /// · 对接、角接 → 反之。
        /// </summary>
        private void ApplyJointTypeLayout()
        {
            if (pnlSurfacing == null) return;
            bool isSurfacing = cmbJointType.SelectedItem != null && cmbJointType.SelectedItem.ToString() == "堆焊";

            SetVisible(pnlBacking, !isSurfacing);
            SetVisible(pnlBm2, !isSurfacing);
            // 第6章专属的评定条件（弯曲类型/冲击/13mm/表8）现在都在「适用范围」页，
            // 堆焊按第7章表16 不适用这几项 → 置灰而不是隐藏：隐藏后页面空一块，看不出原因。
            if (chkPassOver13mm != null) chkPassOver13mm.IsEnabled = !isSurfacing;
            if (cmbTable8Case != null) cmbTable8Case.IsEnabled = !isSurfacing;
            if (chkHasImpact != null) chkHasImpact.IsEnabled = !isSurfacing;
            if (cmbBendType != null) cmbBendType.IsEnabled = !isSurfacing;
            SetVisible(pnlSurfacing, isSurfacing);
            // 附录D 复合板试件仅适用于对接/角接（堆焊按第7章，不使用复合板试件）
            if (pnlClad != null) SetVisible(pnlClad, !isSurfacing);

            if (cmbJointVariant != null)
            {
                // “带堆焊隔离层”属附录C（第6章对接的特例），堆焊不适用
                cmbJointVariant.IsEnabled = !isSurfacing;
                if (isSurfacing) SelectComboByText(cmbJointVariant, "普通");
            }
            ApplyCladPlateLayout();
            ApplyTubeSheetLayout();
        }

        private static void SetVisible(UIElement el, bool show)
        {
            if (el == null) return;
            el.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
        }

        private void ChkTubeSheet_Changed(object sender, RoutedEventArgs e) { ApplyTubeSheetLayout(); }

        /// <summary>
        /// 附录E 的显隐与互锁：勾上后接头类型锁定「角接」（附录E 的接头就是角接），
        /// 并展开"表G.2 之外"的专区与接头尺寸（坡口深度/孔桥/焊脚高度 l，
        /// 这三格就在坡口形式下方，2026-11-05 从专区上移）；取消勾选时折叠。复合板试件（附录D）与附录E 互斥。
        /// </summary>
        private void ApplyTubeSheetLayout()
        {
            if (pnlTubeSheet == null) return;
            bool on = chkTubeSheet.IsChecked == true;

            // 接头尺寸三项已并入 pnlTubeSheet（2026-11-06），不再单独控制 visibility
            SetVisible(pnlTubeSheet, on);
            SetVisible(pnlTsHeader, on);
            ApplyBaseMetalCaptions(on);

            if (on)
            {
                SelectComboByText(cmbJointType, "角接");
                if (chkCladPlate != null && chkCladPlate.IsChecked == true) chkCladPlate.IsChecked = false;
            }
            // 堆焊/隔离层分支会把接头类型下拉禁用，这里统一按"是否附录E"重算
            if (cmbJointType != null) cmbJointType.IsEnabled = !on;
            if (chkCladPlate != null) chkCladPlate.IsEnabled = !on;

            // 勾选状态变了，适用范围预览要跟着变（未勾选时清空）
            RefreshTsRangePreview();
            // 附录E 的适用范围（换热管壁厚 + 孔桥宽度）已放到「适用范围」页的 pnlQualTubeSheet，
            // 勾选时切到该组、隐藏表6/表7 的三组（见 RefreshQualRangeMode）。
            RefreshQualRangeMode();
        }

        /// <summary>
        /// 附录E 下母材两栏换叫法：**母材1 = 换热管、母材2 = 管板**（2026-11-05 用户定，
        /// 与 pWPS 侧 <c>ApplyBaseMetalCaptions</c> 同一口径）。只换标签，控件与字段不变 ——
        /// 同一批数据只留一个入口，否则填一处漏一处就对不上。
        /// </summary>
        private void ApplyBaseMetalCaptions(bool isTubeSheet)
        {
            // 2026-11-13：复合板时母材1 = 基层钢板、母材2 = 覆层钢板，
            // 表头直接写明（与附录E 的「换热管 / 管板」同一机制，只换叫法不换控件）
            bool isClad = chkCladPlate != null && chkCladPlate.IsChecked == true;
            if (lblBM1Header != null)
                lblBM1Header.Text = isTubeSheet ? "母材1（换热管）" : (isClad ? "母材1（基层）" : "母材1");
            if (lblBM2Header != null)
                lblBM2Header.Text = isTubeSheet ? "母材2（管板）" : (isClad ? "母材2（覆层板）" : "母材2");
            if (lblBM1Caption != null) lblBM1Caption.Text = isTubeSheet ? "换热管牌号:" : "牌号:";
            if (lblBM2Caption != null) lblBM2Caption.Text = isTubeSheet ? "管板牌号:" : "牌号:";
        }

        /// <summary>把附录E 专区写回模型（<see cref="Pqr.TubeSheet"/>，存 pqr_tube_sheet）。</summary>
        private void SaveTubeSheetData()
        {
            Pqr.IsTubeSheet = chkTubeSheet.IsChecked == true;
            if (!Pqr.IsTubeSheet) { Pqr.TubeSheet = null; return; }

            // 接头形式固定角接：附录E 评的是管子插进管板孔再焊，接头本质就是角接
            Pqr.JointType = "角接";

            var t = Pqr.TubeSheet ?? new PqrTubeSheet();
            // 试件类别 (E.2)：没选就按本厂现状的模拟组件存，不留空 ——
            // E 评定的试件类别是必填项，空值会让台账「变体/试件类别」列显示不出东西。
            t.CouponType = cmbTsCouponType.SelectedItem == null ? "模拟组件" : cmbTsCouponType.SelectedItem.ToString();
            t.GrooveDepth = ReadOptionalNum(txtTsGrooveDepth, 100);
            t.BridgeWidth = ReadOptionalNum(txtTsBridgeWidth, 200);
            t.MinFilletLegSizeRequired = ReadOptionalNum(txtTsWeldHeightL, 100);   // 焊脚高度 l 就是 E.5.4.5 的判定基准
            // 2026-11-12：焊脚尺寸检验 / 外观检验(缺陷) / 外观尺寸 / 金相检验四项已删除
            // （本厂入库的评定都是合格评定，这些逐项结论不入库，详情留纸质报告）。
            // 评定适用范围三格不再从界面读（2026-11-05）：留存的值一律由 E.5.1.2 / E.5.1.3
            // 在保存为「合格」时重算覆盖，界面只做只读预览。留着这三行读取等于让界面上的
            // 旧数字有机会回写进库，改一次输入就会把范围改成与试件不符的值。
            Pqr.TubeSheet = t;
        }

        /// <summary>把 <see cref="Pqr.TubeSheet"/> 回填到附录E 专区控件。</summary>
        private void LoadTubeSheetData()
        {
            chkTubeSheet.IsChecked = Pqr.IsTubeSheet;
            var t = Pqr.TubeSheet ?? new PqrTubeSheet();
            // 空值回填成「模拟组件」：存量记录都没存过这一列，显示上要与 2026-11-27 之前一致
            SelectComboByText(cmbTsCouponType, string.IsNullOrWhiteSpace(t.CouponType) ? "模拟组件" : t.CouponType);
            SetNum(txtTsGrooveDepth, Clamp(t.GrooveDepth, 0, 100));
            SetNum(txtTsBridgeWidth, Clamp(t.BridgeWidth, 0, 200));
            SetNum(txtTsWeldHeightL, Clamp(t.MinFilletLegSizeRequired, 0, 100));
            // 评定适用范围三格不在回填时读库：它们是 E.5.1 的推导结果，由下方
            // ApplyTubeSheetLayout → RefreshTsRangePreview 按当前试件参数重算，
            // 保证「界面看到的范围」永远与「保存时会写进库的范围」一致。
            ApplyTubeSheetLayout();
        }

        /// <summary>
        /// 附录E 评定适用范围的只读预览（E.5.1.2 换热管壁厚 + E.5.1.3 孔桥宽度）。
        /// 与保存时**同一入口、同一参数**：换热管 = 母材1，壁厚优先 wall_thickness、未填退回 thickness。
        /// 只预览不落库 —— 范围是评定结论，保存为「合格」时才写入，否则会出现
        /// 「试件 20mm、范围却写着 5~200」这种自己和自己打架的数据。
        /// </summary>
        private void RefreshTsRangePreview()
        {
            if (txtTsQualMin == null || txtTsQualMax == null || txtTsQualBridge == null) return;

            if (chkTubeSheet.IsChecked != true)
            {
                txtTsQualMin.Text = "";
                txtTsQualMax.Text = "";
                txtTsQualBridge.Text = "";
                return;
            }

            var calc = new QualificationCalculator();
            double wall = ReadOptionalNum(txtBM1WT, 100) ?? ReadOptionalNum(txtBM1Thickness, 1000) ?? 0;
            if (wall > 0)
            {
                var r = calc.CalculateTtsTubeWallThicknessRange(wall);
                txtTsQualMin.Text = r.BaseMetalMin.ToString("0.###");
                var max = QualificationRange.NormalizeMax(r.BaseMetalMax);
                txtTsQualMax.Text = max.HasValue ? max.Value.ToString("0.###") : "";
            }
            else
            {
                txtTsQualMin.Text = "";
                txtTsQualMax.Text = "";
            }

            // 孔桥：试件 B 已知 → 适用范围上限 = 1.1 × B（2026-11-12 用户口径）
            double couponB = ReadOptionalNum(txtTsBridgeWidth, 200) ?? 0;
            txtTsQualBridge.Text = couponB > 0
                ? (1.1 * couponB).ToString("0.###")
                : "";
        }

        private void Input_AffectsTsRange_LostFocus(object sender, RoutedEventArgs e)
        {
            RefreshTsRangePreview();
        }

        /// <summary>
        /// 附录C 接头变体切换：普通 → 折叠隔离层面板；带堆焊隔离层 → 展开并锁定接头类型为「对接」。
        /// </summary>
        private void OnJointVariantChanged()
        {
            bool isButtering = cmbJointVariant.SelectedItem != null
                               && cmbJointVariant.SelectedItem.ToString() == "带堆焊隔离层";
            if (pnlButtering != null)
                SetVisible(pnlButtering, isButtering);

            if (isButtering)
            {
                SelectComboByText(cmbJointType, "对接");
                cmbJointType.IsEnabled = false;
            }
            else
            {
                cmbJointType.IsEnabled = true;
            }
        }

        // 2026-11-13：7.3.1 取样提示随「试件形式 / 焊接位置」联动，随堆焊专区控件一并删除
        // （侧弯、化学成分、耐蚀性能等录入项已全部移除，提示没有落点）。

        // ==================== 工艺参数子表 ====================

        /// <summary>对应原 RefreshProcessGrid()：重建子表显示并刷新汇总标签。</summary>
        private void RefreshProcessGrid()
        {
            var rows = new List<PqrProcessRow>();
            foreach (var pr in _processes)
            {
                rows.Add(new PqrProcessRow
                {
                    WeldLayer = pr.WeldLayer,
                    WeldPass = pr.WeldPass,
                    WeldingMethodName = pr.WeldingMethodName,
                    MechanizationLevel = pr.MechanizationLevel,
                    FillerMetalGrade = pr.FillerMetalGrade,
                    CurrentType = pr.CurrentType,
                    Current = RangeText0(pr.WeldingCurrentMin, pr.WeldingCurrentMax),
                    BaseCurrent = RangeText0(pr.WeldingCurrentBaseMin, pr.WeldingCurrentBaseMax),
                    Voltage = RangeText0(pr.ArcVoltageMin, pr.ArcVoltageMax),
                    Speed = RangeText0(pr.WeldingSpeedMin, pr.WeldingSpeedMax),
                    HeatInput = pr.HeatInput.HasValue ? pr.HeatInput.Value.ToString("F1") : ""
                });
            }
            dgvProcess.ItemsSource = rows;
            UpdateSetSummary();
        }

        /// <summary>
        /// 焊缝金属厚度 t（表6/表7 的核心输入）2026-11-09 起不再单独录入，按试件自动取值：
        /// · 堆焊：不再自动带出（2026-11-13 删了「试件堆焊层厚度」，堆焊层厚度按方法填）；
        /// · 复合板：母材1 厚度就是基层厚度，覆层厚度 T1 另填母材2；
        /// · 其余全焊透对接/角接：母材1 有效厚度，管件按管壁厚兜底。
        /// 保存、按评定条件重算、切页只读镜像三处共用这一个口径，避免各算各的。
        /// </summary>
        private double ResolveWeldMetalThickness()
        {
            // 切页事件可能在 InitializeComponent 期间触发，此时其它页签的控件还没建好
            if (cmbJointType == null || txtBM1Thickness == null || txtBM1WT == null) return 0;

            bool isSurfacing = cmbJointType.SelectedItem != null
                && cmbJointType.SelectedItem.ToString() == "堆焊";
            // 2026-11-13：「试件堆焊层厚度」录入项已删除，主表 t 堆焊时不再自动带出；
            // 堆焊层的厚度在「每种焊接方法的厚度覆盖范围」里按方法填，覆盖率按「堆焊层评定最小厚度」。
            if (isSurfacing) return 0;

            // 2026-11-09 用户核准：母材1 厚度就是基层厚度，复合板也不减覆层 T1。
            // 覆层那条焊缝的厚度就是母材2 的覆层厚度 T1，不再另录。
            double base1 = ReadNum(txtBM1Thickness, 1000);
            if (base1 <= 0) base1 = ReadNum(txtBM1WT, 1000);   // 管件/附录E：厚度留空时按管壁厚
            return base1;
        }

        /// <summary>工艺参数范围的显示（整数）：两侧都有写 "下限~上限"，只有一侧就写那一侧。</summary>
        private static string RangeText0(double? min, double? max)
        {
            if (min.HasValue && max.HasValue) return min.Value.ToString("F0") + "~" + max.Value.ToString("F0");
            if (min.HasValue) return "≥" + min.Value.ToString("F0");
            if (max.HasValue) return "≤" + max.Value.ToString("F0");
            return "";
        }

        // ==================== 每种焊接方法的厚度覆盖范围（2026-11-06，与 pWPS 同一套逻辑） ====================
        // 结构、算法、界面行为都照 pWPS 那一份做：一行 = 方法 + 填充金属类别 + 层别，
        // 给该方法的焊缝金属厚度，按表6/表7 算范围；范围可手改（RangeManual，2026-11-13），
        // 手改行在保存、评定合格重算、「按评定条件重算」三处都跳过。
        // 两边共用 CalculateQualificationRange / CalculateCladPlateThicknessRange 两个入口，
        // 参数集必须一字不差 —— 否则同一条工艺在 pWPS 与 PQR 上会算出不同范围。

        private bool IsSurfacingNow => cmbJointType.SelectedItem != null
                                       && cmbJointType.SelectedItem.ToString() == "堆焊";
        private bool IsCladNow => chkCladPlate.IsChecked == true && !IsSurfacingNow;
        private bool IsTubeSheetNow => chkTubeSheet.IsChecked == true;

        /// <summary>方法范围表的显示行。</summary>
        public sealed class MethodRangeRow
        {
            public string Method { get; set; }
            public string FillerClass { get; set; }
            public string LayerSide { get; set; }
            public string WeldThickness { get; set; }
            // 2026-11-13：上下限各占一格（原先是 "3.0 ~ 30.0" 一个字符串）
            /// <summary>焊件母材厚度下限 (mm)</summary>
            public string BaseMin { get; set; }
            /// <summary>焊件母材厚度上限 (mm)；不限</summary>
            public string BaseMax { get; set; }
            /// <summary>焊件焊缝金属厚度下限 (mm)</summary>
            public string WeldMin { get; set; }
            /// <summary>焊件焊缝金属厚度上限 (mm)；不限</summary>
            public string WeldMax { get; set; }
            /// <summary>范围来源：算 / 手改（手改的行保存与重算都不再覆盖）</summary>
            public string Source { get; set; }
            public string Remarks { get; set; }
        }

        private void RefreshMethodRangeGrid()
        {
            if (dgvMethodRange == null) return;
            var rows = new List<MethodRangeRow>();
            foreach (var mr in _methodRanges)
            {
                rows.Add(new MethodRangeRow
                {
                    Method = mr.WeldingMethodName,
                    FillerClass = mr.FillerMetalClassification,
                    LayerSide = mr.CladLayerSide,
                    WeldThickness = mr.WeldMetalThickness.HasValue
                        ? mr.WeldMetalThickness.Value.ToString("0.#") : "",
                    BaseMin = LowerText(mr.BaseMetalThicknessMin),
                    BaseMax = UpperText(mr.BaseMetalThicknessMax),
                    WeldMin = LowerText(mr.WeldMetalThicknessMin),
                    WeldMax = UpperText(mr.WeldMetalThicknessMax),
                    Source = mr.RangeManual ? "手改" : "算",
                    Remarks = mr.Remarks
                });
            }
            dgvMethodRange.ItemsSource = rows;
        }

        /// <summary>下限格：null / 0 都表示不限，显示空。</summary>
        private static string LowerText(double? v)
        {
            return v.HasValue && v.Value > 0 ? v.Value.ToString("0.###") : "";
        }

        /// <summary>上限格：null / 0 表示不限，写「不限」而不是留空 —— 表格里空着容易被当成漏填。</summary>
        private static string UpperText(double? v)
        {
            return v.HasValue && v.Value > 0 && v.Value < double.MaxValue
                ? v.Value.ToString("0.###") : "不限";
        }

        /// <summary>
        /// 按「某个焊缝金属厚度」算适用厚度范围 —— 算法在
        /// <see cref="MethodRangeCalculator.ForPqr"/>，与台账「评定为合格」用的是同一处。
        /// 先把界面现值同步进模型（预览时模型还没被保存流程刷新过）。
        /// </summary>
        private QualificationRange ComputeThicknessRange(double weldMetalThickness, string weldingMethodName,
            string cladLayerSide = null)
        {
            CollectRangeInputsOnly();
            return MethodRangeCalculator.ForPqr(Pqr, weldMetalThickness, weldingMethodName, cladLayerSide);
        }

        /// <summary>
        /// 逐行重算方法范围（保存与「按评定条件重算」共用这一处）。
        /// 手改过的行（RangeManual）跳过 —— 手填优先，与 pWPS 同一条约定。
        /// </summary>
        private int RecomputeMethodRanges()
        {
            int n = 0;
            foreach (var mr in _methodRanges)
            {
                if (mr.RangeManual) continue;
                if (!mr.WeldMetalThickness.HasValue || mr.WeldMetalThickness.Value <= 0) continue;
                var r = ComputeThicknessRange(mr.WeldMetalThickness.Value, mr.WeldingMethodName, mr.CladLayerSide);
                if (r == null) continue;
                mr.BaseMetalThicknessMin = r.BaseMetalMin;
                mr.BaseMetalThicknessMax = QualificationRange.NormalizeMax(r.BaseMetalMax);
                mr.WeldMetalThicknessMin = r.WeldMetalMin;
                mr.WeldMetalThicknessMax = QualificationRange.NormalizeMax(r.WeldMetalMax);
                n++;
            }
            RefreshMethodRangeGrid();
            return n;
        }

        private List<string> FillerClassCandidates()
        {
            var list = new List<string>();
            foreach (var pr in _processes)
            {
                string c = (pr.FillerMetalClassification ?? "").Trim();
                if (c.Length > 0 && !list.Contains(c)) list.Add(c);
            }
            return list;
        }

        // 编辑弹窗与 pWPS 共用（结构完全相同），PwpsMethodRange ↔ PqrMethodRange 逐字段转换。
        // 2026-11-13：范围四值与 RangeManual 必须一起转 —— 原先只转方法/厚度，
        // 弹窗里手填的范围回到这里就被丢了，保存时又被重算盖掉，等于白填。
        private static PwpsMethodRange ToPwpsRow(PqrMethodRange s) => new PwpsMethodRange
        {
            WeldingMethodId = s.WeldingMethodId, WeldingMethodName = s.WeldingMethodName,
            FillerMetalClassification = s.FillerMetalClassification, CladLayerSide = s.CladLayerSide,
            WeldMetalThickness = s.WeldMetalThickness,
            BaseMetalThicknessMin = s.BaseMetalThicknessMin, BaseMetalThicknessMax = s.BaseMetalThicknessMax,
            WeldMetalThicknessMin = s.WeldMetalThicknessMin, WeldMetalThicknessMax = s.WeldMetalThicknessMax,
            RangeManual = s.RangeManual,
            Remarks = s.Remarks
        };

        private static PqrMethodRange ToPqrRow(PwpsMethodRange s) => new PqrMethodRange
        {
            WeldingMethodId = s.WeldingMethodId, WeldingMethodName = s.WeldingMethodName,
            FillerMetalClassification = s.FillerMetalClassification, CladLayerSide = s.CladLayerSide,
            WeldMetalThickness = s.WeldMetalThickness,
            BaseMetalThicknessMin = s.BaseMetalThicknessMin, BaseMetalThicknessMax = s.BaseMetalThicknessMax,
            WeldMetalThicknessMin = s.WeldMetalThicknessMin, WeldMetalThicknessMax = s.WeldMetalThicknessMax,
            RangeManual = s.RangeManual,
            Remarks = s.Remarks
        };

        private void BtnAddMethodRange_Click(object sender, RoutedEventArgs e)
        {
            var dlg = new PwpsMethodRangeEditDialog(_matRepo, _wmRepo, null,
                (w, m, side) => ComputeThicknessRange(w, m, side), FillerClassCandidates(),
                showLayerSide: IsCladNow) { Owner = this };
            if (dlg.ShowDialog() == true)
            {
                _methodRanges.Add(ToPqrRow(dlg.Range));
                RecomputeMethodRanges();
            }
        }

        private void BtnEditMethodRange_Click(object sender, RoutedEventArgs e)
        {
            int idx = dgvMethodRange.SelectedIndex;
            if (idx < 0 || idx >= _methodRanges.Count) return;
            var dlg = new PwpsMethodRangeEditDialog(_matRepo, _wmRepo, ToPwpsRow(_methodRanges[idx]),
                (w, m, side) => ComputeThicknessRange(w, m, side), FillerClassCandidates(),
                showLayerSide: IsCladNow) { Owner = this };
            if (dlg.ShowDialog() == true)
            {
                _methodRanges[idx] = ToPqrRow(dlg.Range);
                RecomputeMethodRanges();
            }
        }

        private void BtnDelMethodRange_Click(object sender, RoutedEventArgs e)
        {
            int idx = dgvMethodRange.SelectedIndex;
            if (idx < 0 || idx >= _methodRanges.Count) return;
            _methodRanges.RemoveAt(idx);
            RefreshMethodRangeGrid();
        }

        /// <summary>按「工艺参数」里出现过的（方法 + 类别）组合补建行；复合板自动标层别。</summary>
        private void BtnSyncMethodRange_Click(object sender, RoutedEventArgs e)
        {
            string cladCat = null;
            if (IsCladNow)
            {
                var cladBm = ResolveBaseMetal(txtBaseMetal2.Text);
                cladCat = cladBm == null ? null : (cladBm.CategoryCode ?? "").Trim();
            }

            int added = 0;
            foreach (var pr in _processes)
            {
                string name = (pr.WeldingMethodName ?? "").Trim();
                if (name.Length == 0) continue;
                string cls = (pr.FillerMetalClassification ?? "").Trim();
                bool exists = false;
                foreach (var mr in _methodRanges)
                    if (string.Equals((mr.WeldingMethodName ?? "").Trim(), name, StringComparison.OrdinalIgnoreCase)
                        && string.Equals((mr.FillerMetalClassification ?? "").Trim(), cls, StringComparison.OrdinalIgnoreCase))
                    { exists = true; break; }
                if (exists) continue;
                _methodRanges.Add(new PqrMethodRange
                {
                    WeldingMethodId = pr.WeldingMethodId,
                    WeldingMethodName = name,
                    FillerMetalClassification = cls.Length > 0 ? cls : null,
                    CladLayerSide = !IsCladNow ? null
                        : (cls.Length > 0 && string.Equals(cls, cladCat, StringComparison.OrdinalIgnoreCase) ? "覆层" : "基层")
                });
                added++;
            }
            RefreshMethodRangeGrid();
            if (added == 0)
                MessageBox.Show("工艺参数里出现过的（方法 + 填充金属类别）组合已全部存在于上表。",
                    "提示", MessageBoxButton.OK, MessageBoxImage.Information);
        }

        private void BtnCalcThicknessRange_Click(object sender, RoutedEventArgs e)
        {
            CollectRangeInputsOnly();
            if (_methodRanges.Count == 0)
            {
                MessageBox.Show("请先添加「每种焊接方法的厚度覆盖范围」，并填该方法的焊缝金属厚度。",
                    "提示", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }
            int n = RecomputeMethodRanges();
            int manualCount = 0;
            foreach (var mr in _methodRanges) if (mr.RangeManual) manualCount++;
            string skipped = manualCount > 0
                ? string.Format("（{0} 行手改过范围，已跳过）", manualCount) : "";
            MessageBox.Show(n > 0
                    ? string.Format("已重算 {0} 行{1}；其余行缺焊缝金属厚度或母材厚度，未动。", n, skipped)
                    : "没有可算的行 —— 请先填各方法的「焊缝金属厚度」，并确认母材1 厚度已填。",
                "重算完成", MessageBoxButton.OK, MessageBoxImage.Information);
        }

        /// <summary>
        /// 只把「评定条件」这几个控件的最新值收进模型，不碰其他栏。
        /// 预览与重算都要用它 —— 用户改了弯曲类型/冲击/13mm/表8 后直接点重算，不能还按旧值算。
        /// </summary>
        private void CollectRangeInputsOnly()
        {
            Pqr.JointType = cmbJointType.SelectedItem == null ? Pqr.JointType : cmbJointType.SelectedItem.ToString();
            Pqr.JointVariant = cmbJointVariant.SelectedItem == null ? "普通" : cmbJointVariant.SelectedItem.ToString();
            Pqr.IsTubeSheet = chkTubeSheet.IsChecked == true;
            Pqr.IsCladPlate = IsCladNow;
            Pqr.BendTestType = cmbBendType.SelectedItem == null ? null : cmbBendType.SelectedItem.ToString();
            Pqr.HasImpactTest = chkHasImpact.IsChecked == true || !string.IsNullOrWhiteSpace(txtImpact.Text);
            Pqr.HasPassOver13mm = chkPassOver13mm.IsChecked == true;
            Pqr.Table8Case = Math.Max(0, cmbTable8Case.SelectedIndex);
            double? bm1 = NumericHelper.Get(txtBM1Thickness);
            if (bm1.HasValue) Pqr.BaseMetal1Thickness = bm1.Value;
            // 2026-11-13：覆层 = 母材2，预览/重算读的就是这两项，不在这里收就会拿旧值算。
            double? bm2 = NumericHelper.Get(txtBM2Thickness);
            if (bm2.HasValue) Pqr.BaseMetal2Thickness = bm2.Value;
            var bm2Metal = ResolveBaseMetal(txtBaseMetal2.Text);
            if (bm2Metal != null) Pqr.BaseMetal2Category = bm2Metal.CategoryCode;
            // 焊缝金属厚度按试件自动取值；重算与逐方法预览都用它，不收集就等于拿旧值算。
            double wmt = ResolveWeldMetalThickness();
            if (wmt > 0) Pqr.WeldMetalThickness = wmt;
            // 表头方法与机动化程度都由子表汇总（2026-11-17）——
            // 手工 GTAW 打底 + 手工 SMAW 填充 + 机动 SAW 盖面 → 手工+机动 / GTAW+SMAW+SAW
            Pqr.WeldingMethodName = JoinDistinct(_processes.Select(p => p.WeldingMethodName));
            Pqr.PwhtCategory = ResolvePwhtCategory(cmbPwhtCategory.Text, Pqr.PwhtCategory);
        }

        /// <summary>
        /// 汇总工艺参数子表里的“方法/焊材”组合，回填到表头只读汇总标签。
        /// 表头不再单独录入方法与焊材，避免与子表口径矛盾。
        /// </summary>
        private void UpdateSetSummary()
        {
            var methods = new List<string>();
            var mechs = new List<string>();
            var fillers = new List<string>();
            var combos = new List<string>();
            // 焊材栏六项都按全部工艺参数行汇总（2026-11-17 用户要求）：
            // 多种焊接方法/多种填充金属时，表头要能看到全部焊材，不能只取首行。
            var classes = new List<string>();
            var standards = new List<string>();
            var models = new List<string>();
            var types = new List<string>();
            var specs = new List<string>();
            foreach (var pr in _processes)
            {
                string m = (pr.WeldingMethodName ?? "").Trim();
                string lvl = (pr.MechanizationLevel ?? "").Trim();
                string f = (pr.FillerMetalGrade ?? "").Trim();
                if (m.Length > 0 && !methods.Contains(m)) methods.Add(m);
                if (lvl.Length > 0 && !mechs.Contains(lvl)) mechs.Add(lvl);
                if (f.Length > 0 && !fillers.Contains(f)) fillers.Add(f);
                string s = (m + (f.Length > 0 ? "/" + f : "")).Trim('/');
                if (s.Length > 0 && !combos.Contains(s)) combos.Add(s);
                AddDistinctTokens(classes, pr.FillerMetalClassification);
                AddDistinctTokens(standards, pr.FillerMetalStandard);
                AddDistinctTokens(models, pr.FillerMetalStandardModel);
                AddDistinctTokens(types, pr.FillerMetalType);
                AddDistinctTokens(specs, pr.FillerMetalSpec);
            }
            if (lblMethodSummary != null)
                lblMethodSummary.Text = methods.Count > 0
                    ? string.Join("+", methods)
                    : "（请在下方“工艺参数（按焊层/焊道）”中添加）";
            if (lblMechSummary != null)
                lblMechSummary.Text = mechs.Count > 0
                    ? string.Join("+", mechs)
                    : "（由下方工艺参数子表汇总）";
            if (lblFillerSummary != null)
                lblFillerSummary.Text = fillers.Count > 0
                    ? string.Join("、", fillers)
                    : "（由下方工艺参数子表汇总）";
            if (lblSetSummary != null)
                lblSetSummary.Text = combos.Count > 0 ? "子表(按焊层/焊道)含： " + string.Join("；", combos) : "";

            // 表G.2 填充金属栏：**表头六项一律按全部子行汇总**（2026-11-30）。
            // 原先是 FillIfBlank「空才填」，本意是保护手改值，但这套判断没有状态 ——
            // 程序自己填过一次框就非空了，之后再添加第二种焊接方法永远不会更新，
            // 表头定格在第一种焊材上；堆焊、异种钢评定按这张卡印出来只看得见一种焊材。
            // 现在只要子表汇总出值就覆盖。子表里通常只录牌号，标准/型号/类型/规格汇总为空，
            // 那几项仍然由人在这里补（覆盖只发生在汇总非空时，不会冲掉手填）。
            SetFromSummary(txtFillerGrade, string.Join("、", fillers));
            SetFromSummary(txtFillerClass, string.Join("、", classes));
            SetFromSummary(txtFillerStandard, string.Join("、", standards));
            SetFromSummary(txtFillerStandardModel, string.Join("、", models));
            SetFromSummary(txtFillerType, string.Join("、", types));
            SetFromSummary(txtFillerSpec, string.Join("、", specs));
        }

        /// <summary>拆开已有的「、」分隔值再去重追加，避免多条标准/型号拼出重复项。</summary>
        private static void AddDistinctTokens(List<string> target, string raw)
        {
            if (string.IsNullOrWhiteSpace(raw)) return;
            foreach (var part in raw.Split('、'))
            {
                string v = part.Trim();
                if (v.Length > 0 && !target.Contains(v)) target.Add(v);
            }
        }

        /// <summary>
        /// 用子表汇总值刷新表头焊材栏 —— **汇总非空就覆盖**，空则保留原值（可能是手填）。
        /// 与 <c>FillIfBlank</c> 的区别就是允许覆盖：手改值只在子表该栏为空时才生效。
        /// </summary>
        private static void SetFromSummary(TextBox box, string value)
        {
            if (box != null && !string.IsNullOrWhiteSpace(value)) box.Text = value;
        }

        private void AddProcess_Click(object sender, RoutedEventArgs e)
        {
            var dlg = new PqrProcessEditDialog(_matRepo, _wmRepo) { Owner = this };
            if (dlg.ShowDialog() == true)
            {
                _processes.Add(dlg.Process);
                RefreshProcessGrid();
            }
        }

        private void EditProcess_Click(object sender, RoutedEventArgs e)
        {
            int idx = dgvProcess.SelectedIndex;
            if (idx < 0 || idx >= _processes.Count) return;
            var dlg = new PqrProcessEditDialog(_matRepo, _wmRepo, _processes[idx]) { Owner = this };
            if (dlg.ShowDialog() == true)
            {
                _processes[idx] = dlg.Process;
                RefreshProcessGrid();
            }
        }

        private void DelProcess_Click(object sender, RoutedEventArgs e)
        {
            int idx = dgvProcess.SelectedIndex;
            if (idx < 0 || idx >= _processes.Count) return;
            _processes.RemoveAt(idx);
            RefreshProcessGrid();
        }

        // ==================== 牌号/型号解析 ====================

        private FillerMetal ResolveFiller(string text)
        {
            return _matRepo.ResolveFillerInput(text);
        }

        private BaseMetal ResolveBaseMetal(string text)
        {
            return _matRepo.ResolveBaseMetal(text);
        }

        /// <summary>对应原 UpdateFillerKind()：显示填充金属种类（分类代号）。</summary>
        private void UpdateFillerKind(TextBox txt, TextBlock lbl)
        {
            if (lbl == null) return;
            var fm = ResolveFiller(txt.Text);
            if (fm != null && !string.IsNullOrEmpty(fm.ClassificationCode))
                lbl.Text = "种类: " + fm.ClassificationCode;
            else if (!string.IsNullOrWhiteSpace(txt.Text))
                lbl.Text = "⚠ 未匹配种类";
            else
                lbl.Text = "";
        }

        /// <summary>对应原 UpdateBaseMetalKind()：显示母材类别/组别，并按牌号自动带出「标准」。</summary>
        private void UpdateBaseMetalKind(TextBox txt, TextBlock lbl)
        {
            var bm = ResolveBaseMetal(txt.Text);

            if (lbl != null)
            {
                if (bm != null && !string.IsNullOrEmpty(bm.CategoryCode))
                    lbl.Text = string.Format("类别/组别: {0}/{1}", bm.CategoryCode, bm.GroupCode);
                else if (!string.IsNullOrWhiteSpace(txt.Text))
                    lbl.Text = "⚠ 未匹配类别/组别";
                else
                    lbl.Text = "";
            }

            // 「标准」按牌号自动带出（2026-11-12 新增，与 pWPS 同一套规则）：
            // 只认可信命中，且用户手改过就不再覆盖。详见 BaseMetalStandardFiller。
            if (txt == txtBaseMetal1)
                BaseMetalStandardFiller.Apply(txtBaseMetal1, txtBM1Standard, bm, ref _bm1AutoStandard);
            else if (txt == txtBaseMetal2)
                BaseMetalStandardFiller.Apply(txtBaseMetal2, txtBM2Standard, bm, ref _bm2AutoStandard);
        }

        private void SelectComboByValue(ComboBox cmb, int id)
        {
            foreach (var o in cmb.Items)
            {
                var it = o as ComboItem;
                if (it != null && it.Id == id) { cmb.SelectedItem = it; return; }
            }
        }

        private void SelectComboByText(ComboBox cmb, string text)
        {
            if (string.IsNullOrEmpty(text)) return;
            foreach (var o in cmb.Items)
                if (o.ToString() == text) { cmb.SelectedItem = o; return; }
        }

        // ==================== 数值输入辅助 ====================

        /// <summary>
        /// 把库中数值夹到控件的上下限内并计数。
        /// 旧实现是静默截断：库中值超出控件范围时，用户不改动直接保存就会把数据写成边界值。
        /// 现改为累计计数，由 LoadData 末尾统一提示用户核对。
        /// </summary>
        private double Clamp(double? v, double min, double max)
        {
            double val = v ?? 0;
            if (val < min) { val = min; _clampedFieldCount++; }
            else if (val > max) { val = max; _clampedFieldCount++; }
            return val;
        }

        /// <summary>把数值写入文本框（原版 NumericUpDown 的 DecimalPlaces = 1）。</summary>
        /// <summary>下拉框当前文本（未选中时返回 null，供“留空=未记录”语义使用）。</summary>
        /// <summary>
        /// 下拉框当前值。可编辑下拉（坡口形式/气体种类）以 Text 为准——
        /// 只看 SelectedItem 会把用户手输的写法丢掉。
        /// </summary>
        private static string CmbText(ComboBox cmb)
        {
            if (cmb == null) return null;
            if (cmb.IsEditable) return string.IsNullOrWhiteSpace(cmb.Text) ? null : cmb.Text.Trim();
            return cmb.SelectedItem == null ? null : cmb.SelectedItem.ToString();
        }

        /// <summary>空白转 null：表里「未记录」是 NULL，「空字符串」会让判定误以为已填。</summary>
        private static string TextOrNull(string text)
        {
            return string.IsNullOrWhiteSpace(text) ? null : text.Trim();
        }

        /// <summary>优先用用户手填的值，空时退回基础材料库带出的值（标准栏允许手改）。</summary>
        private static string FirstNonEmpty(string preferred, string fallback)
        {
            return string.IsNullOrWhiteSpace(preferred) ? fallback : preferred.Trim();
        }

        /// <summary>按子表行序去重并用 + 连接（手工+机动 / GTAW+SMAW+SAW）。</summary>
        public static string JoinDistinct(IEnumerable<string> values)
        {
            var result = new List<string>();
            if (values == null) return "";
            foreach (var raw in values)
            {
                string v = (raw ?? "").Trim();
                if (v.Length == 0 || result.Contains(v)) continue;
                result.Add(v);
            }
            return string.Join("+", result);
        }

        private static void SetNum(TextBox txt, double v)
        {
            txt.Text = v.ToString("0.0", CultureInfo.InvariantCulture);
        }

        /// <summary>读取数值（空/非法按 0；超出控件上下限时夹到边界，与原 NumericUpDown 行为一致）。</summary>
        private static double ReadNum(TextBox txt, double max)
        {
            double val;
            if (!double.TryParse((txt.Text ?? "").Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out val))
                val = 0;
            if (val < 0) val = 0;
            else if (val > max) val = max;
            return val;
        }

        /// <summary>读取可空数值：0 表示未填（与原版 `Value > 0 ? Value : null` 一致）。</summary>
        private static double? ReadOptionalNum(TextBox txt, double max)
        {
            double val = ReadNum(txt, max);
            return val > 0 ? (double?)val : null;
        }

        /// <summary>
        /// 把可空数值写入文本框：null / 0 都留空 —— 「未记录」不能显示成 0，
        /// 否则用户看到 0 会以为填过（三态约定见 <see cref="Pqr.IsSinglePassPerSide"/>）。
        /// </summary>
        private static void SetNumOrBlank(TextBox txt, double? v)
        {
            txt.Text = v.HasValue && v.Value > 0
                ? v.Value.ToString("0.0", CultureInfo.InvariantCulture)
                : "";
        }

        // ==================== 保存 ====================

        private void BtnOk_Click(object sender, RoutedEventArgs e)
        {
            if (!SaveData()) return;
            DialogResult = true;
        }

        private void BtnCancel_Click(object sender, RoutedEventArgs e)
        {
            DialogResult = false;
        }

        /// <summary>
        /// 对应原 SaveData()：校验 → 回写模型 → 按评定结果计算厚度范围。
        /// 校验不通过时返回 false（原版把 DialogResult 置 None 以阻止关闭）。
        /// </summary>
        private bool SaveData()
        {
            if (string.IsNullOrEmpty(txtPqrNo.Text.Trim()))
            {
                MessageBox.Show("请输入PQR编号！", "提示", MessageBoxButton.OK, MessageBoxImage.Warning);
                return false;
            }

            // 表头的“焊接方法/填充金属”不再手工录入：统一取工艺参数子表的首行（主方法/主焊材），
            // 子表其余行的方法与焊材由查询、表5比对按“集合”处理，不会遗漏。
            if (_processes == null || _processes.Count == 0)
            {
                MessageBox.Show("请至少添加一条“工艺参数（按焊层/焊道）”——焊接方法与填充金属由该子表汇总。",
                    "提示", MessageBoxButton.OK, MessageBoxImage.Warning);
                return false;
            }
            // 单道/多道改为文本框（2026-11-05）：填了却认不出就当场拦下 —— 静默按 null 存
            // 等于把用户写的话吞掉，而表5 T08 正拿这个值判「是否改变道次」。
            string singlePassRaw = (txtSinglePass.Text ?? "").Trim();
            bool? singlePass = WpqTextNormalizer.SinglePass(singlePassRaw);
            if (singlePassRaw.Length > 0 && !singlePass.HasValue)
            {
                MessageBox.Show("「单道焊或多道焊/每面」只能填「单道焊」或「多道焊」；\n"
                    + "留空表示未记录（判定转「待确认」）。",
                    "提示", MessageBoxButton.OK, MessageBoxImage.Warning);
                return false;
            }

            // 母材六格（牌号/标准/厚度/外径/壁厚/其他）：管件的评定厚度就是壁厚，
            // 厚度框留空时用壁厚兜底 —— 录 φ 规格的人常常只填外径+壁厚，不该被"厚度必填"卡住。
            double bm1Thickness = ReadNum(txtBM1Thickness, 1000);
            double? bm1OuterDiameter = ReadOptionalNum(txtBM1OD, 10000);
            double? bm1WallThickness = ReadOptionalNum(txtBM1WT, 1000);
            if (bm1Thickness <= 0 && bm1WallThickness.HasValue) bm1Thickness = bm1WallThickness.Value;
            if (bm1Thickness <= 0)
            {
                MessageBox.Show("请填写母材1 的「厚度」或「管壁厚」——该值参与评定厚度范围计算。",
                    "提示", MessageBoxButton.OK, MessageBoxImage.Warning);
                return false;
            }
            double bm2Thickness = 0;
            double? bm2OuterDiameter = null;
            double? bm2WallThickness = null;
            bool hasBaseMetal2 = !string.IsNullOrWhiteSpace(txtBaseMetal2.Text);
            if (hasBaseMetal2)
            {
                bm2Thickness = ReadNum(txtBM2Thickness, 1000);
                bm2OuterDiameter = ReadOptionalNum(txtBM2OD, 10000);
                bm2WallThickness = ReadOptionalNum(txtBM2WT, 1000);
                if (bm2Thickness <= 0 && bm2WallThickness.HasValue) bm2Thickness = bm2WallThickness.Value;
            }
            if (ResolveWeldMetalThickness() <= 0)
            {
                MessageBox.Show("请填写母材1 的「厚度」/「管壁厚」（堆焊时填试件堆焊层厚度）——焊缝金属厚度按它自动带出，参与评定厚度范围计算。",
                    "提示", MessageBoxButton.OK, MessageBoxImage.Warning);
                return false;
            }

            var firstProc = _processes[0];
            var bm1 = ResolveBaseMetal(txtBaseMetal1.Text);
            var bm2 = string.IsNullOrWhiteSpace(txtBaseMetal2.Text) ? null : ResolveBaseMetal(txtBaseMetal2.Text);

            Pqr.PqrNo = txtPqrNo.Text.Trim();
            Pqr.PwpsNo = txtPwpsNo.Text.Trim();
            Pqr.WelderName = txtWelderName.Text.Trim();
            Pqr.WelderIdNo = txtWelderIdNo.Text.Trim();
            Pqr.WeldingMethodId = firstProc.WeldingMethodId ?? 0;
            Pqr.WeldingMethodName = JoinDistinct(_processes.Select(p => p.WeldingMethodName));
            Pqr.JointType = cmbJointType.SelectedItem == null ? null : cmbJointType.SelectedItem.ToString();
            Pqr.HasBacking = chkBacking.IsChecked == true;
            Pqr.JointSketchPath = sketchPicker.Commit("pqr");
            // 2026-11-13：简图根目录移到共享盘后，"存不进去"变成可能（盘断开 / 目录无写权限）。
            // Store 失败时 Commit 会把旧路径原样返回、界面预览却已是新图 —— 不提示就等于骗人。
            if (sketchPicker.HasPendingPick)
            {
                MessageBox.Show(
                    "接头简图没能保存到共享目录：\n" + sketchPicker.StorageDir
                    + "\n\n本次保存的其它内容已写入，简图仍是上一次的。\n"
                    + "请检查共享盘连接和该目录的写权限，再重新选图保存。",
                    "简图未保存", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
            Pqr.BaseMetal1Id = bm1 == null ? 0 : bm1.Id;
            Pqr.BaseMetal1Grade = txtBaseMetal1.Text.Trim();
            Pqr.BaseMetal1Category = bm1 == null ? null : bm1.CategoryCode;
            Pqr.BaseMetal1Group = bm1 == null ? null : bm1.GroupCode;
            Pqr.BaseMetal1Standard = FirstNonEmpty(txtBM1Standard.Text, bm1 == null ? null : bm1.Standard);
            Pqr.BaseMetal1Thickness = bm1Thickness;
            Pqr.BaseMetal1OuterDiameter = bm1OuterDiameter;
            Pqr.BaseMetal1WallThickness = bm1WallThickness;
            Pqr.BaseMetal1Other = TextOrNull(txtBM1Other.Text);
            if (hasBaseMetal2)
            {
                Pqr.BaseMetal2Id = bm2 == null ? (int?)null : bm2.Id;
                Pqr.BaseMetal2Grade = txtBaseMetal2.Text.Trim();
                Pqr.BaseMetal2Category = bm2 == null ? null : bm2.CategoryCode;
                Pqr.BaseMetal2Group = bm2 == null ? null : bm2.GroupCode;
                Pqr.BaseMetal2Standard = FirstNonEmpty(txtBM2Standard.Text, bm2 == null ? null : bm2.Standard);
                Pqr.BaseMetal2Thickness = bm2Thickness > 0 ? (double?)bm2Thickness : null;
                Pqr.BaseMetal2OuterDiameter = bm2OuterDiameter;
                Pqr.BaseMetal2WallThickness = bm2WallThickness;
                Pqr.BaseMetal2Other = TextOrNull(txtBM2Other.Text);
            }

            // 附录D 不锈钢-钢复合板：**母材1 = 基层、母材2 = 覆层板**（2026-11-13）
            // 覆层的牌号/标准/类别/组别/厚度 T1 全部落在上面的 base_metal2_*，
            // 这里只处理 D.2 独有的两项（评定最小厚度 b、焊接顺序）；
            // 覆层焊缝金属厚度 = 覆层厚度 T1，已随母材2 录入。
            Pqr.IsCladPlate = chkCladPlate.IsChecked == true && Pqr.JointType != "堆焊";
            Pqr.CladStrengthParticipates = chkCladStrength.IsChecked != false;
            if (Pqr.IsCladPlate)
            {
                // 没选就留空（未记录），不再假装填过「先焊基层」
                Pqr.WeldOrder = cmbWeldOrder.SelectedItem == null ? null : cmbWeldOrder.SelectedItem.ToString();
                // D.2.3 a) 的 b 值（覆层焊缝金属评定最小厚度）；先焊覆层时不做化学成分分析，可为空
                Pqr.SurfacingMinThickness = ReadOptionalNum(txtCladWeldMin, 100);
            }
            else
            {
                // 非复合板不涉及焊接顺序 → 存 NULL（2026-11-13 定的口径）。
                // 原来这里写死「先焊基层」，加上仓储参数 `?? "先焊基层"` 的兜底，
                // 结果每条对焊接头都记着一个用户从没选过的值（用户报「weld_order 都填成先焊基层」）。
                Pqr.WeldOrder = null;
            }

            // 填充金属六项（表G.2 填充金属栏）：框里已是**全部子行的汇总**（见 UpdateSetSummary），
            // 原样落库；框为空才退回子表首行。
            // FillerMetalId 只能挂一个牌号 —— 多方法时汇总串解析不出牌号，退回首行那条（报告只用于查牌号表）。
            var fm = ResolveFiller(txtFillerGrade.Text);
            Pqr.FillerMetalId = fm != null ? fm.Id : (firstProc.FillerMetalId ?? 0);
            Pqr.FillerMetalGrade = FirstNonEmpty(txtFillerGrade.Text, firstProc.FillerMetalGrade);
            Pqr.FillerMetalClassification = FirstNonEmpty(txtFillerClass.Text,
                fm != null ? fm.ClassificationCode : firstProc.FillerMetalClassification);
            Pqr.FillerMetalStandard = FirstNonEmpty(txtFillerStandard.Text, firstProc.FillerMetalStandard);
            Pqr.FillerMetalStandardModel = FirstNonEmpty(txtFillerStandardModel.Text, firstProc.FillerMetalStandardModel);
            Pqr.FillerMetalType = FirstNonEmpty(txtFillerType.Text, firstProc.FillerMetalType);
            // 规格是文本（φ4.0 / 50×0.4），手填优先，空着由子表首行带出
            Pqr.FillerMetalSpec = FirstNonEmpty(txtFillerSpec.Text, firstProc.FillerMetalSpec);
            Pqr.FillerMetalOther = TextOrNull(txtFillerOther.Text);
            Pqr.WeldMetalThickness = ResolveWeldMetalThickness();
            Pqr.ActualPreheatTemp = ReadOptionalNum(txtPreheat, 1000);
            Pqr.ActualMaxInterpassTemp = ReadOptionalNum(txtInterpass, 1000);
            Pqr.ActualPostheatTemp = ReadOptionalNum(txtPostheatTemp, 1000);
            Pqr.ActualPostheatHoldTime = ReadOptionalNum(txtPostheatHold, 100);
            Pqr.PwhtCategory = ResolvePwhtCategory(cmbPwhtCategory.Text, Pqr.PwhtCategory);
            Pqr.ActualPwhtTemperature = TextOrNull(txtPwhtTemp.Text);   // 原文（620±20），不解析成数
            Pqr.ActualPwhtHoldTime = ReadOptionalNum(txtPwhtHoldTime, 100);
            // 位置/方向为可编辑下拉：以 Text 为准（手输写法不能被丢掉）
            Pqr.ButtWeldPosition = CmbText(cmbButtPosition);
            Pqr.FilletWeldPosition = CmbText(cmbFilletPosition);
            Pqr.WeldingDirection = CmbText(cmbDirection);
            Pqr.BackingMaterial = TextOrNull(txtBackingMaterial.Text);

            // 技术措施（2026-11-04 补：pqr 表一直有这些列、判定一直在读，表单此前从未写入）
            Pqr.IsWeaving = chkWeaving.IsChecked == true;
            Pqr.WeavingParams = txtWeavingParams.Text.Trim();
            Pqr.CleaningMethod = txtCleaning.Text.Trim();
            Pqr.BackGougingMethod = txtBackGouging.Text.Trim();
            Pqr.IsSinglePassPerSide = singlePass;   // 三态：空 = 未记录
            Pqr.SingleWireMode = TextOrNull(txtSingleWire.Text);
            Pqr.ContactTipToWorkDistance = ReadOptionalNum(txtContactTip, 100);
            Pqr.IsPeening = chkPeening.IsChecked == true;
            Pqr.TubeToTubesheetConnection = CmbText(cmbTubeConnection);
            Pqr.TubeToTubesheetCleaning = TextOrNull(txtTubeCleaning.Text);
            Pqr.HasMetalInsert = chkMetalInsert.IsChecked == true;
            Pqr.MetalInsertShapeSize = Pqr.HasMetalInsert ? TextOrNull(txtInsertShape.Text) : null;
            Pqr.OtherMeasures = txtOtherMeasures.Text.Trim();

            // 试验结果（表G.2 试验结果栏）
            Pqr.BendTestType = cmbBendType.SelectedItem == null ? null : cmbBendType.SelectedItem.ToString();
            Pqr.TensileTestReportNo = TextOrNull(txtTensile.Text);
            Pqr.BendTestReportNo = TextOrNull(txtBendResult.Text);
            Pqr.ImpactTestReportNo = TextOrNull(txtImpact.Text);
            Pqr.MacroTestReportNo = TextOrNull(txtMacroTest.Text);
            Pqr.MicroTestReportNo = TextOrNull(txtMicroTest.Text);
            // 「规定进行冲击试验」2026-11-06 改为显式勾选（在「适用范围」页）。
            // 仍保留"填了冲击结果也算规定"的旧口径：老记录不至于因为没这个勾就悄悄丢掉下限收紧。
            Pqr.HasImpactTest = chkHasImpact.IsChecked == true || !string.IsNullOrWhiteSpace(Pqr.ImpactTestReportNo);

            // 评定条件（影响母材厚度上下限）
            Pqr.HasPassOver13mm = chkPassOver13mm.IsChecked == true;
            Pqr.Table8Case = Math.Max(0, cmbTable8Case.SelectedIndex);
            Pqr.MechanizationLevel = JoinDistinct(_processes.Select(p => p.MechanizationLevel));

            // 流量按文本原样存（2026-11-27）：现场写「11-15」这种范围，原来走 ReadOptionalNum
            // 解析失败会被静默丢成 null，等于填了也存不进去。空串存 null（未记录）。
            Pqr.ShieldingGasType = txtShieldingGas.Text.Trim();
            Pqr.ShieldingGasMixRatio = txtShieldingGasMix.Text.Trim();
            Pqr.ShieldingGasFlow = TextOrNull(txtShieldingGasFlow.Text);
            Pqr.TailingGasType = txtTailingGasType.Text.Trim();
            Pqr.TailingGasMixRatio = txtTailingGasMix.Text.Trim();
            Pqr.TailingGasFlow = TextOrNull(txtTailingGasFlow.Text);
            Pqr.BackingGasType = txtBackingGasType.Text.Trim();
            Pqr.BackingGasMixRatio = txtBackingGasMix.Text.Trim();
            Pqr.BackingGasFlow = TextOrNull(txtBackingGasFlow.Text);
            Pqr.VtResult = txtVt.Text.Trim();
            Pqr.PtResult = txtPt.Text.Trim();
            Pqr.MtResult = txtMt.Text.Trim();
            Pqr.UtResult = txtUt.Text.Trim();
            Pqr.RtResult = txtRt.Text.Trim();
            Pqr.Result = cmbResult.SelectedItem == null ? null : cmbResult.SelectedItem.ToString();
            Pqr.Remarks = txtRemarks.Text.Trim();
            Pqr.PreparedBy = txtPreparedBy.Text.Trim();
            Pqr.PreparedDate = dpPreparedDate.SelectedDate;
            Pqr.ReviewedBy = txtReviewedBy.Text.Trim();
            Pqr.ReviewDate = dpReviewDate.SelectedDate;
            Pqr.ApprovedBy = txtApprovedBy.Text.Trim();
            Pqr.ApprovalDate = dpApprovalDate.SelectedDate;
            Pqr.ThirdPartyInspector = txtThirdPartyInspector.Text.Trim();
            Pqr.ThirdPartyInspectionDate = dpThirdPartyInspectionDate.SelectedDate;
            Pqr.Processes = _processes;
            // 方法范围明细：保存时按当前评定条件重算（与「按评定条件重算」按钮同一处代码）。
            // 手改过的行（RangeManual）跳过 —— 手填优先，与 pWPS 一致。
            // 主表那一组 qualified_* 仍只在"评定合格"时写，两者分工不变。
            RecomputeMethodRanges();
            Pqr.MethodRanges = _methodRanges;

            // 第7章 耐蚀堆焊：2026-11-13 用户要求只保留「堆焊层评定最小厚度」，
            // 其余录入项（试件形式 / 层数 / 宽度 / 试件堆焊层厚度 / 附加填充金属 / 侧弯与缺陷值 /
            // 化学成分报告 / 耐蚀性能 / 送粉与等离子参数）连同控件与库列一并删除。
            // 堆焊层的厚度改在「每种焊接方法的厚度覆盖范围」里按方法填（pqr_method_range）。
            if (Pqr.JointType == "堆焊")
            {
                Pqr.SurfacingMinThickness = ReadOptionalNum(txtSurfMinThickness, 100);
            }

            // 坡口形式/角度：表5 J-01「改变坡口形式」的判定依据，所有接头类型都要存。
            // 2026-11-13 修：原先把这两行写在堆焊分支里 → 对接/角接填了坡口形式根本不落库。
            Pqr.GrooveType = string.IsNullOrWhiteSpace(cmbGrooveType.Text) ? null : cmbGrooveType.Text.Trim();
            Pqr.GrooveAngle = ReadOptionalNum(txtGrooveAngle, 180);

            // 接头变体 / 附录C 带堆焊隔离层的对接焊缝
            Pqr.JointVariant = Pqr.JointType == "堆焊"
                ? "普通"
                : (cmbJointVariant.SelectedItem == null ? "普通" : cmbJointVariant.SelectedItem.ToString());
            if (Pqr.JointVariant == "带堆焊隔离层")
            {
                Pqr.JointType = "对接";
                // 2026-11-13：隔离层焊接方法 / 填充金属 / 热输入 三个录入项已删除，
                // 隔离层只留厚度与焊后热处理；后续焊缝沿用主表方法与填充金属。
                Pqr.ButteringThickness = ReadNum(txtButteringThickness, 50);
                Pqr.ButteringPwhtRequired = chkButteringPwht.IsChecked == true;
                Pqr.ButteringPwhtTemperature = TextOrNull(txtButteringPwhtTemp.Text);   // 原文（620±20）
                Pqr.ButteringPwhtHoldTime = ReadNum(txtButteringPwhtHold, 100);
                // 后续焊缝（对接本体）与上方主焊接方法/填充金属/焊缝金属厚度一致
                Pqr.SubsequentWeldMethodId = firstProc.WeldingMethodId ?? 0;
                Pqr.SubsequentWeldMethodName = firstProc.WeldingMethodName;
                Pqr.SubsequentFillerMetalId = firstProc.FillerMetalId ?? 0;
                Pqr.SubsequentFillerMetalGrade = firstProc.FillerMetalGrade;
                Pqr.SubsequentFillerMetalClassification = firstProc.FillerMetalClassification;
                Pqr.SubsequentWeldMetalThickness = Pqr.WeldMetalThickness;
                Pqr.SubsequentWeldPosition = cmbButtPosition.SelectedItem == null ? null : cmbButtPosition.SelectedItem.ToString();
            }

            // 附录E：写回专属栏目（pqr_tube_sheet），并把接头类型钉在「角接」
            SaveTubeSheetData();

            // 场景字段归一（2026-11-13 用户要求）：不属于当前场景的字段一律清空。
            // 表单是勾选驱动的 —— 勾上填一遍再取消勾选保存，界面上没了的格子在模型里还留着旧值，
            // 会原样写回库（报告多印、查询误用）。四个场景见 ScenarioFieldNormalizer。
            ScenarioFieldNormalizer.Apply(Pqr);

            // 厚度适用范围（2026-11-06 起可手填，2026-11-08 只留母材四格）：
            // · 附录E 不走表6/表7（那套算的是母材厚度范围），范围按 E.5.1.2 由换热管壁厚得出；
            // · 其余按「手填优先」：手改过母材四格就用手改的值，没改过才按表6/表7 算 ——
            //   以前一律自动算，用户改多少都会被下一次保存/评定冲掉。
            if (Pqr.Result == "合格" && Pqr.IsTubeSheet)
            {
                var calc = new QualificationCalculator();
                double tubeWallThickness = Pqr.BaseMetal1WallThickness ?? Pqr.BaseMetal1Thickness;
                var ttsRange = calc.CalculateTtsTubeWallThicknessRange(tubeWallThickness);
                Pqr.TubeSheet = Pqr.TubeSheet ?? new PqrTubeSheet();
                Pqr.TubeSheet.QualifiedTubeWallThicknessMin = ttsRange.BaseMetalMin;
                Pqr.TubeSheet.QualifiedTubeWallThicknessMax = QualificationRange.NormalizeMax(ttsRange.BaseMetalMax);

                // 孔桥宽度（E.5.1.3）：试件 B 已知 → 适用范围上限 = 1.1 × B（2026-11-12 用户口径）。
                // 试件没录 B 就写 NULL（未记录），不要用 0 冒充「已评定、不限」。
                double couponB = Pqr.TubeSheet.BridgeWidth ?? 0;
                Pqr.TubeSheet.QualifiedBridgeWidthMax = couponB > 0
                    ? calc.CalculateTtsBridgeWidthMax(couponB)
                    : null;

                Pqr.QualifiedBaseMetalThicknessMin = null;
                Pqr.QualifiedBaseMetalThicknessMax = null;
                Pqr.QualifiedFilletBaseMetalThicknessMin = null;
                Pqr.QualifiedFilletBaseMetalThicknessMax = null;
                Pqr.QualifiedRangeManual = false;
            }
            else if (Pqr.Result == "合格")
            {
                var range = ComputeOverallQualRange();
                // 2026-11-09：焊缝金属厚度范围列已全部删除，这里只写母材那一组。
                if (_qualRangeManual)
                {
                    // 手填优先：母材四格写什么存什么（空 = 不限）
                    ReadQualRangeBoxes();
                }
                else
                {
                    Pqr.QualifiedBaseMetalThicknessMin = range.BaseMetalMin;
                    Pqr.QualifiedBaseMetalThicknessMax = QualificationRange.NormalizeMax(range.BaseMetalMax);
                    // 6.1.5.5：角焊缝的焊件厚度有效范围不限 —— 自动模式下一律记 NULL
                    Pqr.QualifiedFilletBaseMetalThicknessMin = null;
                    Pqr.QualifiedFilletBaseMetalThicknessMax = null;
                    Pqr.QualifiedRangeManual = false;
                }
                // 隔离层最小厚度已由 ComputeOverallQualRange 内的 Attachments 写进模型；
                // Overall() 返回的 range 不带这个字段，别在这里把它覆盖回空。
            }
            else
            {
                Pqr.QualifiedButteringThicknessMin = null;
                Pqr.QualifiedSurfacingThicknessMin = null;
                Pqr.QualifiedCladThicknessMin = null;
                Pqr.QualifiedCladThicknessMax = null;
                Pqr.QualifiedCladWeldMetalThicknessMin = null;
                Pqr.QualifiedCladWeldMetalThicknessMax = null;
                // 非合格：手填过的范围留着（草稿里写的"打算怎么用"删掉等于白填），
                // 没手填就清空 —— 不合格本来就不产生适用范围，台账/覆盖查询也只取"合格"记录。
                if (_qualRangeManual)
                    ReadQualRangeBoxes();
                else
                {
                    Pqr.QualifiedBaseMetalThicknessMin = null;
                    Pqr.QualifiedBaseMetalThicknessMax = null;
                    Pqr.QualifiedFilletBaseMetalThicknessMin = null;
                    Pqr.QualifiedFilletBaseMetalThicknessMax = null;
                    Pqr.QualifiedRangeManual = false;
                }
            }

            return true;
        }

        // ==================== 载入 ====================

        /// <summary>对应原 LoadData()：把库中记录回填到全部输入控件。</summary>
        private void LoadData()
        {
            _clampedFieldCount = 0;
            txtPqrNo.Text = Pqr.PqrNo ?? "";
            txtPwpsNo.Text = Pqr.PwpsNo ?? "";
            txtWelderName.Text = Pqr.WelderName ?? "";
            txtWelderIdNo.Text = Pqr.WelderIdNo ?? "";
            SelectComboByText(cmbJointType, Pqr.JointType);
            SelectComboByText(cmbJointVariant, Pqr.JointVariant);
            chkTubeSheet.IsChecked = Pqr.IsTubeSheet;
            OnJointVariantChanged();
            ApplyJointTypeLayout();
            chkBacking.IsChecked = Pqr.HasBacking;
            txtBackingMaterial.Text = Pqr.BackingMaterial ?? "";
            txtBaseMetal1.Text = Pqr.BaseMetal1Grade ?? "";
            UpdateBaseMetalKind(txtBaseMetal1, lblBM1Kind);
            // 已有标准才回填：留空时不要覆盖上面按牌号自动带出的值（旧记录常常没存标准）
            if (!string.IsNullOrWhiteSpace(Pqr.BaseMetal1Standard)) txtBM1Standard.Text = Pqr.BaseMetal1Standard;
            // 母材六格逐格回填（管件的 thickness 与 wall_thickness 同值，两个框都显示出来）
            SetNumOrBlank(txtBM1Thickness, Pqr.BaseMetal1Thickness > 0 ? (double?)Pqr.BaseMetal1Thickness : null);
            SetNumOrBlank(txtBM1OD, Pqr.BaseMetal1OuterDiameter);
            SetNumOrBlank(txtBM1WT, Pqr.BaseMetal1WallThickness);
            txtBM1Other.Text = Pqr.BaseMetal1Other ?? "";
            if (!string.IsNullOrEmpty(Pqr.BaseMetal2Grade))
            {
                txtBaseMetal2.Text = Pqr.BaseMetal2Grade;
                UpdateBaseMetalKind(txtBaseMetal2, lblBM2Kind);
                if (!string.IsNullOrWhiteSpace(Pqr.BaseMetal2Standard)) txtBM2Standard.Text = Pqr.BaseMetal2Standard;
                SetNumOrBlank(txtBM2Thickness, Pqr.BaseMetal2Thickness);
                SetNumOrBlank(txtBM2OD, Pqr.BaseMetal2OuterDiameter);
                SetNumOrBlank(txtBM2WT, Pqr.BaseMetal2WallThickness);
                txtBM2Other.Text = Pqr.BaseMetal2Other ?? "";
            }
            // 焊缝金属厚度不再回显：保存时按试件自动取值（ResolveWeldMetalThickness）。
            // 附录D 不锈钢-钢复合板回填
            chkCladPlate.IsChecked = Pqr.IsCladPlate;
            chkCladStrength.IsChecked = Pqr.CladStrengthParticipates;
            ApplyCladPlateLayout();
            SetNum(txtCladWeldMin, Clamp(Pqr.SurfacingMinThickness, 0, 100));
            SelectComboByText(cmbWeldOrder, Pqr.WeldOrder);
            ApplyCladPlateLayout();
            // 预热/后热/PWHT 一律可空：NULL = 未记录，回填时留空而不是写 0
            SetNumOrBlank(txtPreheat, Pqr.ActualPreheatTemp);
            SetNumOrBlank(txtInterpass, Pqr.ActualMaxInterpassTemp);
            cmbPwhtCategory.SelectedIndex = (int)Pqr.PwhtCategory;
            SetNumOrBlank(txtPostheatTemp, Pqr.ActualPostheatTemp);
            SetNumOrBlank(txtPostheatHold, Pqr.ActualPostheatHoldTime);
            txtPwhtTemp.Text = Pqr.ActualPwhtTemperature ?? "";
            SetNumOrBlank(txtPwhtHoldTime, Pqr.ActualPwhtHoldTime);

            // 填充金属六项：先回填库里已存的值；随后 RefreshProcessGrid 用子表全量汇总覆盖
            // （2026-11-30 起汇总非空即覆盖）—— 老数据里存的单值焊材打开后就会变成全部。
            txtFillerClass.Text = Pqr.FillerMetalClassification ?? "";
            txtFillerStandard.Text = Pqr.FillerMetalStandard ?? "";
            txtFillerStandardModel.Text = Pqr.FillerMetalStandardModel ?? "";
            txtFillerType.Text = Pqr.FillerMetalType ?? "";
            txtFillerGrade.Text = Pqr.FillerMetalGrade ?? "";
            txtFillerSpec.Text = Pqr.FillerMetalSpec ?? "";
            txtFillerOther.Text = Pqr.FillerMetalOther ?? "";
            SelectComboByText(cmbButtPosition, Pqr.ButtWeldPosition);
            SelectComboByText(cmbFilletPosition, Pqr.FilletWeldPosition);
            LoadTubeSheetData();
            SelectComboByText(cmbDirection, Pqr.WeldingDirection);

            // 技术措施回填（三态复选框直接赋 bool?：null 显示为不确定态）
            chkWeaving.IsChecked = Pqr.IsWeaving;
            txtWeavingParams.Text = Pqr.WeavingParams ?? "";
            txtCleaning.Text = Pqr.CleaningMethod ?? "";
            txtBackGouging.Text = Pqr.BackGougingMethod ?? "";
            txtSinglePass.Text = WpqTextNormalizer.SinglePassText(Pqr.IsSinglePassPerSide);
            txtSingleWire.Text = Pqr.SingleWireMode ?? "";
            SetNum(txtContactTip, Clamp(Pqr.ContactTipToWorkDistance, 0, 100));
            chkPeening.IsChecked = Pqr.IsPeening;
            // 表G.2 技术措施栏后四项
            SelectComboByText(cmbTubeConnection, Pqr.TubeToTubesheetConnection);
            txtTubeCleaning.Text = Pqr.TubeToTubesheetCleaning ?? "";
            chkMetalInsert.IsChecked = Pqr.HasMetalInsert;
            txtInsertShape.Text = Pqr.MetalInsertShapeSize ?? "";
            txtOtherMeasures.Text = Pqr.OtherMeasures ?? "";

            // 试验结果 + 评定条件
            SelectComboByText(cmbBendType, Pqr.BendTestType);
            txtTensile.Text = Pqr.TensileTestReportNo ?? "";
            txtBendResult.Text = Pqr.BendTestReportNo ?? "";
            txtImpact.Text = Pqr.ImpactTestReportNo ?? "";
            // 冲击是显式勾选项（2026-11-06 起在「适用范围」页）；旧记录只填了结果也算规定
            chkHasImpact.IsChecked = Pqr.HasImpactTest;
            txtMacroTest.Text = Pqr.MacroTestReportNo ?? "";
            txtMicroTest.Text = Pqr.MicroTestReportNo ?? "";

            chkPassOver13mm.IsChecked = Pqr.HasPassOver13mm;
            if (Pqr.Table8Case >= 0 && Pqr.Table8Case < cmbTable8Case.Items.Count)
                cmbTable8Case.SelectedIndex = Pqr.Table8Case;
            // 机动化程度由 UpdateSetSummary 从子表回填（2026-11-17），不再回填下拉

            // 坡口形式/角度（表5 J-01 的判定依据，所有接头类型都会用到）
            SelectComboByText(cmbGrooveType, Pqr.GrooveType);
            SetNum(txtGrooveAngle, Pqr.GrooveAngle ?? 0);
            // 第7章 耐蚀堆焊：2026-11-13 起只剩「堆焊层评定最小厚度」需要回填
            SetNum(txtSurfMinThickness, Clamp(Pqr.SurfacingMinThickness, 0, 100));
            txtShieldingGas.Text = Pqr.ShieldingGasType ?? "";
            txtShieldingGasMix.Text = Pqr.ShieldingGasMixRatio ?? "";
            txtShieldingGasFlow.Text = Pqr.ShieldingGasFlow ?? "";   // 文本：可能是「11-15」
            txtTailingGasType.Text = Pqr.TailingGasType ?? "";
            txtTailingGasMix.Text = Pqr.TailingGasMixRatio ?? "";
            txtTailingGasFlow.Text = Pqr.TailingGasFlow ?? "";
            txtBackingGasType.Text = Pqr.BackingGasType ?? "";
            txtBackingGasMix.Text = Pqr.BackingGasMixRatio ?? "";
            txtBackingGasFlow.Text = Pqr.BackingGasFlow ?? "";
            _processes = new List<PqrProcess>(Pqr.Processes ?? new List<PqrProcess>());
            RefreshProcessGrid();
            _methodRanges = new List<PqrMethodRange>(Pqr.MethodRanges ?? new List<PqrMethodRange>());
            RefreshMethodRangeGrid();
            txtVt.Text = Pqr.VtResult ?? "";
            txtPt.Text = Pqr.PtResult ?? "";
            txtMt.Text = Pqr.MtResult ?? "";
            txtUt.Text = Pqr.UtResult ?? "";
            txtRt.Text = Pqr.RtResult ?? "";
            SelectComboByText(cmbResult, Pqr.Result);
            txtRemarks.Text = Pqr.Remarks ?? "";
            txtPreparedBy.Text = Pqr.PreparedBy ?? "";
            dpPreparedDate.SelectedDate = Pqr.PreparedDate;
            txtReviewedBy.Text = Pqr.ReviewedBy ?? "";
            dpReviewDate.SelectedDate = Pqr.ReviewDate;
            txtApprovedBy.Text = Pqr.ApprovedBy ?? "";
            dpApprovalDate.SelectedDate = Pqr.ApprovalDate;
            txtThirdPartyInspector.Text = Pqr.ThirdPartyInspector ?? "";
            dpThirdPartyInspectionDate.SelectedDate = Pqr.ThirdPartyInspectionDate;
            if (Pqr.JointVariant == "带堆焊隔离层")
            {
                // 2026-11-13：隔离层方法/填充金属/热输入、后续焊缝热输入 已删控件
                SetNum(txtButteringThickness, Clamp(Pqr.ButteringThickness, 0, 50));
                chkButteringPwht.IsChecked = Pqr.ButteringPwhtRequired;
                txtButteringPwhtTemp.Text = Pqr.ButteringPwhtTemperature ?? "";
                SetNum(txtButteringPwhtHold, Clamp(Pqr.ButteringPwhtHoldTime, 0, 100));
            }

            if (_clampedFieldCount > 0)
            {
                MessageBox.Show(
                    string.Format("有 {0} 个数值超出了界面允许的输入范围，已按上下限显示。\n" +
                                  "请核对这些数值后再保存，否则保存会把它们写成边界值。", _clampedFieldCount),
                    "提示", MessageBoxButton.OK, MessageBoxImage.Warning);
            }

            LoadQualRangeBoxes();
        }

        // ==================== 厚度适用范围（母材四格可手填，2026-11-06 / 2026-11-08）====================
        // 四格 = 对接焊缝 / 角焊缝 各（母材下限、母材上限）；2026-11-08 起不再录入焊缝金属范围。
        // 约定：**留空或 0 都表示「不限」**（表6/表7 的"不限"、6.1.5.5 角焊缝的不限都这么记）。
        // 角接那组依据 6.1.5.5「对接焊缝试件评定合格的焊接工艺用于焊件角焊缝时，焊件厚度不限」，
        // 所以自动值就是全空；用户要写限制时才填。
        // 手改过 → qualified_range_manual=1，台账点「评定合格」时不再按表6/表7 覆盖。

        private bool _suppressQualRangeEvents;
        private bool _qualRangeManual;
        private string _qualRangeMode = "normal";   // normal / clad / surf

        /// <summary>
        /// 汇总区按接头情形整组替换（2026-11-09 用户定：复合板/堆焊时隐藏对接角接）。
        /// 三组的「主范围」共用 qualified_base_metal_* 这一组列，所以切换前先把
        /// 当前可见组的值同步到三组，来回切换不会一边有值一边空。
        /// 第二行（角接 / 覆层）语义不同，各自保留各自的值，不互相搬运。
        /// </summary>
        private void RefreshQualRangeMode()
        {
            if (pnlQualNormal == null) return;
            // 附录E 换热管-管板：不套表6/表7，只显示 E.5.1 的换热管壁厚 + 孔桥宽度。
            if (chkTubeSheet != null && chkTubeSheet.IsChecked == true)
            {
                pnlQualNormal.Visibility = Visibility.Collapsed;
                pnlQualClad.Visibility = Visibility.Collapsed;
                pnlQualSurf.Visibility = Visibility.Collapsed;
                if (pnlQualTubeSheet != null) pnlQualTubeSheet.Visibility = Visibility.Visible;
                UpdateQualRangeHint();
                return;
            }
            if (pnlQualTubeSheet != null) pnlQualTubeSheet.Visibility = Visibility.Collapsed;
            bool clad = IsCladNow;
            bool surf = IsSurfacingNow;
            string mode = surf ? "surf" : (clad ? "clad" : "normal");

            double? min = null, max = null;
            if (_qualRangeMode == "normal")
            {
                min = ReadRangeNum(txtQrButtMin); max = ReadRangeNum(txtQrButtMax);
            }
            else if (_qualRangeMode == "clad")
            {
                min = ReadRangeNum(txtQrCladBaseMin); max = ReadRangeNum(txtQrCladBaseMax);
            }
            else
            {
                min = ReadRangeNum(txtQrSurfBaseMin); max = ReadRangeNum(txtQrSurfBaseMax);
            }

            if (mode != _qualRangeMode)
            {
                _suppressQualRangeEvents = true;
                try
                {
                    SetNumOrBlank(txtQrButtMin, min);        SetNumOrBlank(txtQrButtMax, max);
                    SetNumOrBlank(txtQrCladBaseMin, min);    SetNumOrBlank(txtQrCladBaseMax, max);
                    SetNumOrBlank(txtQrSurfBaseMin, min);    SetNumOrBlank(txtQrSurfBaseMax, max);
                }
                finally { _suppressQualRangeEvents = false; }
            }

            pnlQualNormal.Visibility = mode == "normal" ? Visibility.Visible : Visibility.Collapsed;
            pnlQualClad.Visibility = mode == "clad" ? Visibility.Visible : Visibility.Collapsed;
            pnlQualSurf.Visibility = mode == "surf" ? Visibility.Visible : Visibility.Collapsed;
            _qualRangeMode = mode;
            UpdateQualRangeHint();
        }

        private void QualRange_TextChanged(object sender, TextChangedEventArgs e)
        {
            if (_suppressQualRangeEvents) return;
            _qualRangeManual = true;
            if (lblQualHint != null)
                lblQualHint.Text = "已手工填写母材范围 —— 保存后「评定合格」不再按表6/表7 覆盖；"
                                   + "点「按评定条件重算」可恢复自动值。";
        }

        /// <summary>
        /// 库里已存的范围回填到三组格子（null / 0 显示为空 = 不限）。
        /// 三组的主范围共用 qualified_base_metal_*，全部回填；角接那一组读
        /// qualified_fillet_base_metal_*，复合板的覆层那一组读 qualified_clad_thickness_*。
        /// </summary>
        private void LoadQualRangeBoxes()
        {
            _suppressQualRangeEvents = true;
            try
            {
                SetNumOrBlank(txtQrButtMin, Pqr.QualifiedBaseMetalThicknessMin);
                SetNumOrBlank(txtQrButtMax, Pqr.QualifiedBaseMetalThicknessMax);
                SetNumOrBlank(txtQrCladBaseMin, Pqr.QualifiedBaseMetalThicknessMin);
                SetNumOrBlank(txtQrCladBaseMax, Pqr.QualifiedBaseMetalThicknessMax);
                SetNumOrBlank(txtQrSurfBaseMin, Pqr.QualifiedBaseMetalThicknessMin);
                SetNumOrBlank(txtQrSurfBaseMax, Pqr.QualifiedBaseMetalThicknessMax);
                SetNumOrBlank(txtQrFilletMin, Pqr.QualifiedFilletBaseMetalThicknessMin);
                SetNumOrBlank(txtQrFilletMax, Pqr.QualifiedFilletBaseMetalThicknessMax);
                SetNumOrBlank(txtQrCladLayerMin, Pqr.QualifiedCladThicknessMin);
                SetNumOrBlank(txtQrCladLayerMax, Pqr.QualifiedCladThicknessMax);
            }
            finally
            {
                _suppressQualRangeEvents = false;
            }
            _qualRangeManual = Pqr.QualifiedRangeManual;
            RefreshQualRangeMode();
        }

        /// <summary>
        /// 把当前可见那一组的值写回模型。空/非法/0 一律记 null = 不限。
        /// 复合板：基层 → qualified_base_metal_*，覆层 → qualified_clad_thickness_*；
        /// 堆焊：母材(基层) → qualified_base_metal_*。这两种情形角接那两格不适用，记 null。
        /// 覆层/堆焊的焊缝金属范围不在界面填，仍由 Attachments 自动算。
        /// </summary>
        private void ReadQualRangeBoxes()
        {
            if (_qualRangeMode == "clad")
            {
                Pqr.QualifiedBaseMetalThicknessMin = ReadRangeNum(txtQrCladBaseMin);
                Pqr.QualifiedBaseMetalThicknessMax = ReadRangeNum(txtQrCladBaseMax);
                Pqr.QualifiedCladThicknessMin = ReadRangeNum(txtQrCladLayerMin);
                Pqr.QualifiedCladThicknessMax = ReadRangeNum(txtQrCladLayerMax);
                Pqr.QualifiedFilletBaseMetalThicknessMin = null;
                Pqr.QualifiedFilletBaseMetalThicknessMax = null;
            }
            else if (_qualRangeMode == "surf")
            {
                Pqr.QualifiedBaseMetalThicknessMin = ReadRangeNum(txtQrSurfBaseMin);
                Pqr.QualifiedBaseMetalThicknessMax = ReadRangeNum(txtQrSurfBaseMax);
                Pqr.QualifiedFilletBaseMetalThicknessMin = null;
                Pqr.QualifiedFilletBaseMetalThicknessMax = null;
            }
            else
            {
                Pqr.QualifiedBaseMetalThicknessMin = ReadRangeNum(txtQrButtMin);
                Pqr.QualifiedBaseMetalThicknessMax = ReadRangeNum(txtQrButtMax);
                Pqr.QualifiedFilletBaseMetalThicknessMin = ReadRangeNum(txtQrFilletMin);
                Pqr.QualifiedFilletBaseMetalThicknessMax = ReadRangeNum(txtQrFilletMax);
            }
            Pqr.QualifiedRangeManual = _qualRangeManual;
        }

        private static double? ReadRangeNum(TextBox txt)
        {
            double v;
            if (!double.TryParse((txt.Text ?? "").Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out v))
                return null;
            return v > 0 ? (double?)v : null;
        }

        private void UpdateQualRangeHint()
        {
            if (lblQualHint == null) return;
            // 看勾选框而不是模型：模型要等保存才刷新，这里要跟界面同步
            if (chkTubeSheet != null && chkTubeSheet.IsChecked == true)
            {
                lblQualHint.Text = "换热管-管板按 E.5.1.2 / E.5.1.3 由换热管壁厚与孔桥宽度自动计算（只读），不套表6/表7。";
                return;
            }
            if (_qualRangeManual)
            {
                lblQualHint.Text = "已手工填写母材范围 —— 保存后「评定合格」不再按表6/表7 覆盖；"
                                   + "点「按评定条件重算」可恢复自动值。";
                return;
            }
            if (_qualRangeMode == "clad")
                lblQualHint.Text = "复合板：基层、覆层两组母材厚度范围按附录D D.2.2 分开算、分开存。" + BuildRangeBasis()
                                   + "留空 = 不限；焊缝金属厚度范围由系统算出、不在此填写。";
            else if (_qualRangeMode == "surf")
                lblQualHint.Text = "堆焊：母材(基层)厚度范围按第7章表16 只设下限（取 min(T,25)）、上限不限。"
                                   + "评定最小堆焊层厚度按 7.3.2 单独算，不在此填写。";
            else
                lblQualHint.Text = "留空 = 不限。母材范围自动值依据：" + BuildRangeBasis()
                                   + "角焊缝按 6.1.5.5 恒为不限；焊缝金属厚度范围由系统算出、不在此填写。";
        }

        /// <summary>按当前评定条件重算母材四个格子：对接走表6/表7，角接按 6.1.5.5 记「不限」。</summary>
        private void BtnCalcQualRange_Click(object sender, RoutedEventArgs e)
        {
            if (chkTubeSheet != null && chkTubeSheet.IsChecked == true)
            {
                MessageBox.Show("换热管-管板评定的适用范围按 E.5.1.2 由母材1（换热管）壁厚自动计算，请在「母材与填充金属」页填写换热管壁厚。",
                    "提示", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }
            CollectRangeInputsOnly();
            if (Pqr.BaseMetal1Thickness <= 0 || Pqr.WeldMetalThickness <= 0)
            {
                MessageBox.Show("母材1 厚度或焊缝金属厚度还没填，算不出来。",
                    "提示", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
            var range = ComputeOverallQualRange();

            _suppressQualRangeEvents = true;
            try
            {
                double? bmin = range.BaseMetalMin > 0 ? range.BaseMetalMin : (double?)null;
                double? bmax = QualificationRange.NormalizeMax(range.BaseMetalMax);
                // 三组主范围同步（切换情形时不会一边有值一边空）
                SetNumOrBlank(txtQrButtMin, bmin);        SetNumOrBlank(txtQrButtMax, bmax);
                SetNumOrBlank(txtQrCladBaseMin, bmin);    SetNumOrBlank(txtQrCladBaseMax, bmax);
                SetNumOrBlank(txtQrSurfBaseMin, bmin);    SetNumOrBlank(txtQrSurfBaseMax, bmax);
                // 6.1.5.5：角焊缝的焊件厚度有效范围不限 —— 自动值就是空
                SetNumOrBlank(txtQrFilletMin, null);      SetNumOrBlank(txtQrFilletMax, null);
                // 覆层范围由 ComputeOverallQualRange 内的 Attachments 算好写进模型
                SetNumOrBlank(txtQrCladLayerMin, Pqr.QualifiedCladThicknessMin);
                SetNumOrBlank(txtQrCladLayerMax, Pqr.QualifiedCladThicknessMax);
            }
            finally
            {
                _suppressQualRangeEvents = false;
            }
            _qualRangeManual = false;
            RefreshQualRangeMode();
        }

        /// <summary>
        /// 按当前评定条件算「主表那一组」评定厚度范围 —— 保存与「按评定条件重算」共用这一处。
        /// 复合板/堆焊的附带范围（覆层两组、堆焊层最小厚度）作为副作用写进模型，
        /// 因为它们没有对应的输入格子，只能算。
        /// </summary>
                private QualificationRange ComputeOverallQualRange()
        {
            // 2026-11-09：汇总只按母材厚度 T 算（与 pWPS、台账共用同一入口），
            // 主表总厚/某一行的 t 都不再参与；附带范围也由同一入口给出。
            var input = WpqRangeInput.FromPqr(Pqr);
            var att = WpqApplicabilityCalculator.Attachments(input);
            Pqr.QualifiedCladThicknessMin = att.CladThicknessMin;
            Pqr.QualifiedCladThicknessMax = att.CladThicknessMax;
            Pqr.QualifiedCladWeldMetalThicknessMin = att.CladWeldThicknessMin;
            Pqr.QualifiedCladWeldMetalThicknessMax = att.CladWeldThicknessMax;
            Pqr.QualifiedSurfacingThicknessMin = att.SurfacingThicknessMin;
            Pqr.QualifiedButteringThicknessMin = att.ButteringThicknessMin;
            return WpqApplicabilityCalculator.Overall(input) ?? new QualificationRange();
        }

        /// <summary>
        /// 用一句话说清「这个范围是按什么算的」。用户看到 5~200 这种数字时，
        /// 若不知道它是表6 还是表7、有没有被 13mm 收紧，就无法判断对不对。
        /// </summary>
        private string BuildRangeBasis()
        {
            var parts = new List<string>();
            if (Pqr.JointType == "堆焊")
                parts.Add("第7章 表16（基层只设下限）");
            else if (Pqr.IsCladPlate)
                parts.Add("附录D D.2.2（覆层/基层分别算）");
            else
                parts.Add(Pqr.BendTestType == "纵向弯曲" ? "表7（纵向弯曲）" : "表6（横向弯曲）");

            if (Pqr.HasImpactTest) parts.Add("规定冲击，下限按 6.1.5.2 收紧");
            if (Pqr.HasPassOver13mm) parts.Add("有>13mm 焊道，上限取 1.1T");
            if (Pqr.Table8Case > 0) parts.Add("表8 情形 " + Pqr.Table8Case);
            return string.Join("；", parts) + "。";
        }
    }

    /// <summary>
    /// 工艺参数子表（按焊层/焊道）的显示行 —— 原版用 DataGridView.Rows.Add(object[])，
    /// WPF 改绑强类型行类（否则绑定不生效）。
    /// </summary>
    public sealed class PqrProcessRow
    {
        public string WeldLayer { get; set; }
        public string WeldPass { get; set; }
        public string WeldingMethodName { get; set; }
        public string MechanizationLevel { get; set; }
        public string FillerMetalGrade { get; set; }
        public string CurrentType { get; set; }
        public string Current { get; set; }
        /// <summary>电流基值范围（脉冲焊第二组，非脉冲为空）</summary>
        public string BaseCurrent { get; set; }
        public string Voltage { get; set; }
        public string Speed { get; set; }
        public string HeatInput { get; set; }
    }
}
