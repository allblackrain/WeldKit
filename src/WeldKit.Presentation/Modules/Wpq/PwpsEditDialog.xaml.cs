using System;
using System.Collections.Generic;
using System.Data;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media.Imaging;
using WeldKit.Application.Abstractions.Wpq;
using WeldKit.Domain.Wpq.Models;
using WeldKit.Domain.Wpq.Rules;
using Microsoft.Win32;

namespace WeldKit.Presentation.Modules.Wpq
{
    /// <summary>
    /// pWPS 新建/编辑对话框 —— 复刻原参考实现.Forms.PwpsEditDialog（完整的 pWPS 编制表单）。
    ///
    /// 逐项对应：基本信息 / 焊接方法 / 焊接接头 / 坡口与衬垫 / 附录C 带堆焊隔离层 /
    /// 母材 / 附录D 不锈钢-钢复合板 / 填充金属 / 第7章 耐蚀堆焊 / 预热及后热 / 焊后热处理 /
    /// 焊接位置 / 保护气体 / 技术措施 / 工艺参数子表 / 方法范围子表 / 表G.1 适用厚度范围 / 状态备注。
    /// 业务逻辑（SaveData / LoadData / 折叠联动 / 汇总建议 / 隔离层最小厚度计算）与原版逐行一致。
    ///
    /// 说明：原版用 VScrollBar + ShiftBelow 的绝对坐标折叠重排；WPF 改用 ScrollViewer + 容器 Visibility，
    /// 视觉与交互等价。
    /// </summary>
    public sealed partial class PwpsEditDialog : Window
    {
        /// <summary>编辑后的 pWPS 模型（确定时才由调用方写回仓储）。</summary>
        public Pwps Pwps { get; private set; }

        private readonly IWpqMaterialRepository _matRepo;
        private readonly IWpqWeldingMethodRepository _wmRepo;
        private readonly IWpqReferenceRepository _refs;
        private readonly bool _isEdit;

        /// <summary>简图存储服务（2026-10-23：SketchStorage 挪到 Infrastructure，界面层经端口取用）。</summary>
        private readonly ISketchStorage _sketches;

        private List<PwpsProcess> _processes = new List<PwpsProcess>();
        private List<PwpsMethodRange> _methodRanges = new List<PwpsMethodRange>();

        /// <summary>
        /// 「标准」框上次由程序按牌号自动写入的值（母材1 / 母材2 各一份）。
        /// 用来区分「自动带出的」和「用户手改的」：只有前者才允许随牌号变化被更新。
        /// 见 <see cref="BaseMetalStandardFiller"/>。
        /// </summary>
        private string _bm1AutoStandard;
        private string _bm2AutoStandard;

        // 接头简图（图片）选择状态（对应原 SketchPicker）
        private string _pickedSource;    // 本次会话新选的源文件（尚未落库）
        private string _storedRelative;  // 已落库的相对路径

        /// <summary>新建模式。</summary>
        public PwpsEditDialog(IWpqMaterialRepository mRepo, IWpqWeldingMethodRepository wRepo,
            ISketchStorage sketches, IWpqReferenceRepository refs)
            : this(mRepo, wRepo, null, sketches, refs) { }

        /// <summary>统一入口：existing 为空=新建；非空=编辑该 pWPS。</summary>
        public PwpsEditDialog(IWpqMaterialRepository mRepo, IWpqWeldingMethodRepository wRepo, Pwps existing,
            ISketchStorage sketches, IWpqReferenceRepository refs)
        {
            _refs = refs;
            if (mRepo == null) throw new ArgumentNullException("mRepo");
            if (wRepo == null) throw new ArgumentNullException("wRepo");
            _sketches = sketches ?? throw new ArgumentNullException("sketches");
            _matRepo = mRepo;
            _wmRepo = wRepo;
            _isEdit = existing != null;
            Pwps = existing ?? new Pwps { CreateDate = DateTime.Now, Status = "草稿" };
            InitializeComponent();
            LoadComboBoxData();
            // 新建时按模型默认值初始化覆层开关（LoadData 只在编辑时调用，
            // 否则复选框停在 XAML 的未勾选状态，保存后变成“不参与”）
            chkCladStrength.IsChecked = Pwps.CladStrengthParticipates;
            if (_isEdit) LoadData();
            // 新建时也要刷一次：焊接方法/填充金属那几个汇总标签靠它初始化，
            // 否则表头一片空白，看不出"这里会由子表自动带出"。
            // 结论区四格本来就是空，这次调用只是把提示文字填上。
            else { RefreshProcessGrid(); LoadQualRangeBoxes(); }
        }

        // ============================== 下拉数据（对应原 LoadComboBoxData） ==============================

        private void LoadComboBoxData()
        {
            // 焊接方法与填充金属均由下方“工艺参数（按焊层/焊道）”子表汇总，表头不再单独录入

            // 焊接方法/机动化程度均由工艺参数子表汇总（2026-11-17）

            // 接头形式只有这三种。换热管-管板不是接头形式（它的接头就是角接），
            // 而是"评定对象"，用旁边的 chkTubeSheet 标识（2026-11-04 用户定）。
            cmbJointType.ItemsSource = new[] { "对接", "角接", "堆焊" };
            cmbJointType.SelectedIndex = 0;

            cmbJointVariant.ItemsSource = new[] { "普通", "带堆焊隔离层" };
            cmbJointVariant.SelectedIndex = 0;

            cmbGrooveType.ItemsSource = ReferenceLists.GrooveCodes(_refs);
            cmbGrooveType.SelectedIndex = 0;

            cmbWeldOrder.ItemsSource = new[] { "先焊基层", "先焊覆层" };
            cmbWeldOrder.SelectedIndex = 0;

            // 试件类别 (E.2)：2026-11-27 增加，清单与 PQR 侧/判定器同源
            cmbTsCouponType.ItemsSource = new QualificationCalculator().GetAvailableCouponTypes();
            cmbTsCouponType.SelectedItem = "模拟组件";

            // 评定条件（2026-11-05 从 PQR 侧同步）：选项与顺序与 PQR 表单保持一致，
            // 表8 情形的下标就是库里的 table8_case 值（0~4），不要调换顺序。
            cmbBendType.ItemsSource = new[] { "横向弯曲", "纵向弯曲" };
            cmbBendType.SelectedIndex = 0;
            cmbTable8Case.ItemsSource = new[]
            {
                "不适用",                              // 0
                "打底焊单独评定(试件≥13mm)",             // 1
                "部分焊透对接焊缝(试件≥38mm)",           // 2
                "返修焊、补焊(试件≥38mm)",               // 3
                "不等厚对接焊件(试件≥6或38mm)"           // 4
            };
            cmbTable8Case.SelectedIndex = 0;
            // 气体种类：可编辑下拉，取值来自 shielding_gases，避免写法差异被判成“改变气体种类”
            var gasItems = ReferenceLists.GasCodes(_refs);
            txtShieldingGas.ItemsSource = gasItems;
            txtTailingGasType.ItemsSource = gasItems;
            txtBackingGasType.ItemsSource = gasItems;

            // 热处理状态：读参考数据表（0~6，含 2026-11 新增的「固溶处理」），
            // 不要再硬编码数组 —— PQR 对话框用的是这份参考数据，pWPS 曾漏了第 7 项，
            // 导致「固溶处理」在 pWPS 上选不到，编辑既有记录时 SelectedIndex=6 还会越界成空白。
            cmbPwhtCategory.ItemsSource = ReferenceLists.PwhtShortNames(_refs);
            cmbPwhtCategory.SelectedIndex = 0;

            // 位置与气体读参考数据表（库读不到时回退 Domain 目录）
            cmbButtPosition.ItemsSource = ReferenceLists.PositionCodes(_refs, fillet: false);
            cmbFilletPosition.ItemsSource = ReferenceLists.PositionCodes(_refs, fillet: true);
            cmbDirection.ItemsSource = new[] { "向上", "向下" };
            // 弯曲试验类型已从「焊接位置」移除（2026-11-04 用户要求）；字段仍保留，
            // 表6/表7 的厚度覆盖计算要用它，未改界面时按默认「横向弯曲」。
            cmbTubeConnection.ItemsSource = new[] { "焊接", "胀接", "胀焊并用" };

            cmbStatus.ItemsSource = new[] { "草稿", "待评定", "已评定", "已作废" };
            cmbStatus.SelectedIndex = 0;

            ApplyCladPlateLayout();
            ApplyJointTypeLayout();
        }

        // ============================== 母材 / 填充金属 解析（对应原同名方法） ==============================

        private BaseMetal ResolveBaseMetal(string text)
        {
            return _matRepo.ResolveBaseMetal(text);
        }

        private FillerMetal ResolveFiller(string text)
        {
            return _matRepo.ResolveFillerInput(text);
        }

        private void UpdateBaseMetalKind(TextBox txt, TextBlock lbl)
        {
            var bm = ResolveBaseMetal(txt.Text);
            if (bm != null && !string.IsNullOrEmpty(bm.CategoryCode))
                lbl.Text = string.Format("类别/组别: {0}/{1}", bm.CategoryCode, bm.GroupCode);
            else if (!string.IsNullOrWhiteSpace(txt.Text))
                lbl.Text = "⚠ 未匹配类别/组别";
            else
                lbl.Text = "";

            // 「标准」按牌号自动带出：只认可信命中，且用户手改过就不再覆盖。
            // 原逻辑「标准框空着才带」有个坑：牌号逐字符输入时先命中了模糊匹配的别的牌号，
            // 标准被写死，敲完整牌号也改不回来（2026-11-12 修，规则见 BaseMetalStandardFiller）。
            if (txt == txtBaseMetal1)
                BaseMetalStandardFiller.Apply(txtBaseMetal1, txtBM1Standard, bm, ref _bm1AutoStandard);
            else if (txt == txtBaseMetal2)
                BaseMetalStandardFiller.Apply(txtBaseMetal2, txtBM2Standard, bm, ref _bm2AutoStandard);
        }

        private void UpdateFillerKind(TextBox txt, TextBlock lbl)
        {
            var fm = ResolveFiller(txt.Text);
            if (fm != null && !string.IsNullOrEmpty(fm.ClassificationCode))
                lbl.Text = "种类: " + fm.ClassificationCode;
            else if (!string.IsNullOrWhiteSpace(txt.Text))
                lbl.Text = "⚠ 未匹配种类";
            else
                lbl.Text = "";
        }

        // ============================== 折叠联动（对应原 ApplyJointTypeLayout 等） ==============================

        private static void Show(UIElement el, bool visible)
        {
            if (el == null) return;
            el.Visibility = visible ? Visibility.Visible : Visibility.Collapsed;
        }

        /// <summary>
        /// 下拉框当前值。可编辑下拉（坡口形式/气体种类）以 Text 为准——
        /// 只看 SelectedItem 会把用户手输的写法丢掉。
        /// </summary>
        private static string CmbText(ComboBox cmb)
        {
            if (cmb == null) return null;
            if (cmb.IsEditable) return string.IsNullOrWhiteSpace(cmb.Text) ? null : cmb.Text.Trim();
            return cmb.SelectedItem as string;
        }

        /// <summary>附录D 复合板输入组联动。</summary>
        private void ApplyCladPlateLayout()
        {
            if (chkCladPlate == null) return;
            bool isSurfacing = CmbText(cmbJointType) == "堆焊";
            if (isSurfacing && chkCladPlate.IsChecked == true) chkCladPlate.IsChecked = false;
            chkCladPlate.IsEnabled = !isSurfacing;

            bool on = chkCladPlate.IsChecked == true;
            if (chkCladStrength != null) chkCladStrength.IsEnabled = on;
            // 2026-11-13：覆层牌号/厚度不再单独录 —— 勾上复合板后**母材2 就是覆层板**。
            if (txtCladWeldMin != null) txtCladWeldMin.IsEnabled = on;
            if (cmbWeldOrder != null) cmbWeldOrder.IsEnabled = on;
            bool isTsNow = chkTubeSheet != null && chkTubeSheet.IsChecked == true;
            ApplyBaseMetalCaptions(isTsNow);
            Show(lblCladHint, !isSurfacing && !isTsNow);
            RefreshQualRangeMode();
        }

        /// <summary>按接头类型与「换热管-管板（附录E）」复选框切换录入分区。</summary>
        private void ApplyJointTypeLayout()
        {
            if (pnlSurfacing == null) return;
            string jt = CmbText(cmbJointType);
            bool isSurfacing = jt == "堆焊";
            // 附录E 由复选框标识，不再靠接头类型取值（2026-11-04 用户定）
            bool isTubeSheet = chkTubeSheet != null && chkTubeSheet.IsChecked == true;

            // 换热管-管板的接头就是角接：勾上时自动改成角接，但**下拉不解锁也不变灰**
            // （2026-11-04 用户要求：接头类型任何时候都能点，灰色控件会让人以为坏了）。
            if (isTubeSheet && jt != "角接")
            {
                SelectComboByText(cmbJointType, "角接");
                isSurfacing = false;
            }

            // 坡口形式/角度、衬垫、母材两栏**一律常显**（2026-11-04 用户要求）：
            // 折叠会让人以为"这个接头类型没有这些参数"，而实际上留空就是"未记录"。
            Show(pnlBm2, !isSurfacing);
            // 位置与方向**不折叠**：附录E 不再重复这两个控件，统一用第6章 这两栏
            Show(pnlFilletPos, !isSurfacing);
            Show(pnlSurfacing, isSurfacing);
            Show(pnlClad, !isSurfacing && !isTubeSheet);
            Show(pnlTubeSheet, isTubeSheet);
            ApplyCladPlateLayout();

            ApplyBaseMetalCaptions(isTubeSheet);
            if (isTubeSheet) chkCladPlate.IsChecked = false;

            if (cmbJointVariant != null)
            {
                // “带堆焊隔离层”属附录C（第6章对接的特例），堆焊与附录E 都不适用
                cmbJointVariant.IsEnabled = !isSurfacing && !isTubeSheet;
                if (isSurfacing || isTubeSheet) SelectComboByText(cmbJointVariant, "普通");
            }

            // 附录E 的适用范围（换热管壁厚 + 孔桥宽度）已放到「适用范围」页的 pnlQualTubeSheet，
            // 勾选时切到该组、隐藏表6/表7 的三组（见 RefreshQualRangeMode）。
            RefreshQualRangeMode();
        }

        /// <summary>
        /// 母材那一节在附录E 下换叫法：**母材1 = 换热管，母材2 = 管板**（2026-11-05 与 PQR 侧统一）。
        ///
        /// 只换**标签文字**，控件与字段还是同一批（`base_metal1_*` / `base_metal2_*`）——
        /// 附录E 不再另设一套管板/换热管输入框，否则同一批数据有两个入口，
        /// 填一处漏一处就对不上（2026-11-04 用户定）。
        /// </summary>
        private void ApplyBaseMetalCaptions(bool isTubeSheet)
        {
            // 母材1/2 字段对称（牌号/标准/厚度/外径/壁厚/其他），附录E 只换叫法、不隐藏任何一栏：
            // 换热管是管，填外径×壁厚；管板是板，填厚度。用不到的留空即可。
            // 2026-11-13：复合板时母材1 = 基层钢板、母材2 = 覆层钢板
            bool isClad = chkCladPlate != null && chkCladPlate.IsChecked == true;
            if (lblBM1Header != null)
                lblBM1Header.Text = isTubeSheet ? "换热管" : (isClad ? "母材1（基层）" : "母材1");
            // 2026-11-13：复合板时第二块母材就是覆层板（覆层牌号/标准/厚度都填这一栏）
            if (lblBM2Header != null)
                lblBM2Header.Text = isTubeSheet ? "管板" : (isClad ? "母材2（覆层板）" : "母材2");
            if (lblBM1Caption != null) lblBM1Caption.Text = isTubeSheet ? "换热管牌号:" : "牌号:";
            if (lblBM2Caption != null) lblBM2Caption.Text = isTubeSheet ? "管板牌号:" : "牌号:";
            if (lblBM1ThkCaption != null) lblBM1ThkCaption.Text = "厚度(mm):";
            if (lblBM2ThkCaption != null) lblBM2ThkCaption.Text = "厚度(mm):";
        }

        /// <summary>
        /// 勾选/取消「换热管-管板（附录E）」后重排界面。
        /// 取消勾选时不清空已填的附录E 参数 —— 那是用户的输入，清空不可撤销；
        /// 保存时若未勾选则不写子表，旧行由仓储先删后插的方式自然清掉。
        /// </summary>
        private void ChkTubeSheet_Changed(object sender, RoutedEventArgs e)
        {
            ApplyJointTypeLayout();
        }

        /// <summary>接头变体切换：展开/折叠隔离层面板；隔离层时必须为对接，故锁定接头类型。</summary>
        private void OnJointVariantChanged()
        {
            bool isButtering = CmbText(cmbJointVariant) == "带堆焊隔离层";
            if (pnlButtering != null)
                pnlButtering.Visibility = isButtering ? Visibility.Visible : Visibility.Collapsed;

            if (isButtering)
            {
                SelectComboByText(cmbJointType, "对接");
            }
            // 接头类型不再因为「带堆焊隔离层」而变灰：变体本身仍然只能是对接，
            // 但不锁控件 —— 灰色控件看着像坏了，用户看不出为什么点不动。
            // 真正的约束在保存时兜底（带堆焊隔离层强制写「对接」）。
        }

        // ============================== 附录E 换热管-管板 ==============================

        /// <summary>可编辑下拉回填：列表里没有的历史写法也要原样显示。</summary>
        private static void SelectOrText(ComboBox cmb, string text)
        {
            if (cmb == null) return;
            if (string.IsNullOrWhiteSpace(text))
            {
                if (cmb.IsEditable) cmb.Text = "";
                return;
            }
            SelectComboByText(cmb, text);
            if (cmb.IsEditable && !string.Equals(cmb.Text, text)) cmb.Text = text;
        }

        /// <summary>
        /// 填写附录E 分区。只写这一块自己的控件（材料 + 坡口 + 管孔），
        /// **不回写第6章 的同名控件** —— 那些由 <see cref="LoadData"/> 从同一个 <paramref name="p"/> 赋值。
        /// </summary>
        private void LoadTubeSheet(Pwps p)
        {
            var ts = p.TubeSheet ?? new PwpsTubeSheet();

            // 母材、坡口形式/角度都在上面几节填，这里只管附录E 自己的栏目（坡口深度、孔桥、焊脚高度 l）。
            // 零件几何（管子伸出/内缩、管孔三参数）2026-11-05 已从 pWPS 移除。
            // 试件类别空值回填「模拟组件」：存量记录没有这一列，显示要与以前一致
            cmbTsCouponType.SelectedItem = string.IsNullOrWhiteSpace(ts.CouponType) ? "模拟组件" : ts.CouponType;
            NumericHelper.Set(txtTsGrooveDepth, ts.GrooveDepth);
            NumericHelper.Set(txtTsBridgeWidth, ts.BridgeWidth);
            NumericHelper.Set(txtTsWeldHeightL, ts.WeldHeightL);

            // 只读预览：已有记录存下来的评定范围（上限为空表示不限，不能写成 0）
            RefreshTubeSheetRangePreview();
        }

        /// <summary>
        /// 附录E 范围的只读预览：按母材1（换热管）壁厚实时显示，与保存时用同一个公式。
        /// 用户改壁厚后一离开输入框就能看到范围跟着变，避免"保存完才发现范围不对"。
        /// 孔桥宽度（E.5.1.3）方向与 PQR 侧相反：这里设计孔桥 Bn 已知，给出的是**试件孔桥上限**。
        /// </summary>
        private void RefreshTubeSheetRangePreview()
        {
            if (txtTsQualMin == null || txtTsQualMax == null) return;

            double wall = NumericHelper.Nz(txtBM1WT)
                          ?? (NumericHelper.Nz(txtBM1Thickness) ?? 0);
            var calc = new QualificationCalculator();

            if (wall <= 0)
            {
                txtTsQualMin.Text = "";
                txtTsQualMax.Text = "";
            }
            else
            {
                var r = calc.CalculateTtsTubeWallThicknessRange(wall);
                txtTsQualMin.Text = r.BaseMetalMin.ToString("0.###");
                var max = QualificationRange.NormalizeMax(r.BaseMetalMax);
                txtTsQualMax.Text = max.HasValue ? max.Value.ToString("0.###") : "";
            }

            if (txtTsQualBridge != null)
            {
                double productBridge = NumericHelper.Nz(txtTsBridgeWidth) ?? 0;
                double? couponMax = calc.CalculateTtsCouponBridgeWidthMax(productBridge, wall);
                txtTsQualBridge.Text = couponMax.HasValue ? couponMax.Value.ToString("0.###") : "";
            }
        }

        private void NudBaseMetal1WallThickness_LostFocus(object sender, RoutedEventArgs e)
        {
            RefreshTubeSheetRangePreview();
        }

        private void NudTubeSheetRangeInput_LostFocus(object sender, RoutedEventArgs e)
        {
            RefreshTubeSheetRangePreview();
        }

        /// <summary>
        /// 收集附录E 分区：材料/坡口等表G.1 通用栏回写到 <paramref name="p"/> 主表（不另存一份），
        /// 返回值为只含"表G.1 没有的栏目"的子表对象；空输入一律 null，绝不写 0 冒充"已记录"。
        /// </summary>
        private PwpsTubeSheet BuildTubeSheet(Pwps p)
        {
            // 母材、坡口形式/角度、管径壁厚都由通用逻辑写主表，这里只返回子表
            // （只放表G.1 没有的栏目，避免同一事实两处存）。
            return new PwpsTubeSheet
            {
                // 试件类别：没选按本厂现状的模拟组件存（E 评定的必填项，不留空）
                CouponType = CmbText(cmbTsCouponType) ?? "模拟组件",
                GrooveDepth = NumericHelper.Nz(txtTsGrooveDepth),
                BridgeWidth = NumericHelper.Nz(txtTsBridgeWidth),
                WeldHeightL = NumericHelper.Nz(txtTsWeldHeightL)
            };
        }

        private void CmbJointType_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            ApplyJointTypeLayout();
        }

        private void CmbJointVariant_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            OnJointVariantChanged();
        }

        private void ChkCladPlate_Changed(object sender, RoutedEventArgs e)
        {
            ApplyCladPlateLayout();
        }

        /// <summary>“有衬垫”未勾选时衬垫材料不可编辑（避免录了材料却没用衬垫）。</summary>
        private void ChkBacking_Changed(object sender, RoutedEventArgs e)
        {
            ApplyBackingLayout();
        }

        private void ApplyBackingLayout()
        {
            if (txtBackingMaterial == null) return;
            txtBackingMaterial.IsEnabled = chkBacking.IsChecked == true;
        }

        /// <summary>没勾「预置金属衬套」时不填形状尺寸（录了也不知道给谁用）。</summary>
        private void ChkMetalInsert_Changed(object sender, RoutedEventArgs e)
        {
            ApplyMetalInsertLayout();
        }

        private void ApplyMetalInsertLayout()
        {
            if (txtInsertShape == null) return;
            txtInsertShape.IsEnabled = chkMetalInsert.IsChecked == true;
        }

        /// <summary>数值写入：null 就留空。不用 <see cref="NumericHelper.Set"/> 是因为它把 null 写成 "0"，
        /// 在一个「0 表示未记录」的表单里，"0" 看起来像真填了个 0。</summary>
        private static void SetNumOrBlank(TextBox t, double? value)
        {
            if (t == null) return;
            t.Text = value.HasValue ? value.Value.ToString("0.###") : "";
        }

        /// <summary>两项取第一项非空的（去首尾空格）。表头手填优先、空着用子表带出。</summary>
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

        /// <summary>文本框 → 可空字符串（空白写 NULL，不写空串）。</summary>
        private static string TextOrNull(TextBox t)
        {
            if (t == null) return null;
            string v = (t.Text ?? string.Empty).Trim();
            return v.Length == 0 ? null : v;
        }

        /// <summary>可编辑下拉里的热处理状态文字 → 代码；认不出就保留原值。</summary>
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

        /// <summary>复制选中工艺参数行（整行复制后由用户改焊层）。</summary>
        private void BtnCopyProcess_Click(object sender, RoutedEventArgs e)
        {
            int idx = dgvProcess.SelectedIndex;
            if (idx < 0 || idx >= _processes.Count)
            {
                MessageBox.Show("请先在工艺参数表中选择一行。", "提示", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            var src = _processes[idx];
            var copy = new PwpsProcess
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
                HeatInput = src.HeatInput, TungstenDiameter = src.TungstenDiameter,
                NozzleDiameter = src.NozzleDiameter
            };
            _processes.Add(copy);
            RefreshProcessGrid();
            if (_processes.Count > 0) dgvProcess.SelectedIndex = _processes.Count - 1;
        }

        private void TxtBaseMetal1_TextChanged(object sender, TextChangedEventArgs e)
        {
            UpdateBaseMetalKind(txtBaseMetal1, lblBM1Kind);
        }

        private void TxtBaseMetal2_TextChanged(object sender, TextChangedEventArgs e)
        {
            UpdateBaseMetalKind(txtBaseMetal2, lblBM2Kind);
        }

        // ============================== 子表：工艺参数（按焊层/焊道） ==============================

        /// <summary>工艺参数子表显示行（对应原 RefreshProcessGrid 中拼接的字符串）。</summary>
        public sealed class ProcessRow
        {
            public string Layer { get; set; }
            public string Pass { get; set; }
            public string Method { get; set; }
            public string MechanizationLevel { get; set; }
            public string Filler { get; set; }
            public string Current { get; set; }
            public string CurrentRange { get; set; }
            /// <summary>电流基值范围（脉冲焊第二组，非脉冲为空）</summary>
            public string BaseCurrentRange { get; set; }
            public string VoltageRange { get; set; }
            public string SpeedRange { get; set; }
            public string Heat { get; set; }
        }

        private void RefreshProcessGrid()
        {
            var rows = new List<ProcessRow>();
            foreach (var pr in _processes)
            {
                string cur = (pr.WeldingCurrentMin.HasValue || pr.WeldingCurrentMax.HasValue)
                    ? string.Format("{0:F0}~{1:F0}", pr.WeldingCurrentMin ?? 0, pr.WeldingCurrentMax ?? 0) : "";
                string bcur = (pr.WeldingCurrentBaseMin.HasValue || pr.WeldingCurrentBaseMax.HasValue)
                    ? string.Format("{0:F0}~{1:F0}", pr.WeldingCurrentBaseMin ?? 0, pr.WeldingCurrentBaseMax ?? 0) : "";
                string vol = (pr.ArcVoltageMin.HasValue || pr.ArcVoltageMax.HasValue)
                    ? string.Format("{0:F0}~{1:F0}", pr.ArcVoltageMin ?? 0, pr.ArcVoltageMax ?? 0) : "";
                string spd = (pr.WeldingSpeedMin.HasValue || pr.WeldingSpeedMax.HasValue)
                    ? string.Format("{0:F0}~{1:F0}", pr.WeldingSpeedMin ?? 0, pr.WeldingSpeedMax ?? 0) : "";
                rows.Add(new ProcessRow
                {
                    Layer = pr.WeldLayer,
                    Pass = pr.WeldPass,
                    Method = pr.WeldingMethodName,
                    MechanizationLevel = pr.MechanizationLevel,
                    Filler = pr.FillerMetalGrade,
                    Current = pr.CurrentType,
                    CurrentRange = cur,
                    BaseCurrentRange = bcur,
                    VoltageRange = vol,
                    SpeedRange = spd,
                    Heat = pr.HeatInput.HasValue ? pr.HeatInput.Value.ToString("F1") : ""
                });
            }
            dgvProcess.ItemsSource = rows;
            UpdateSetSummary();
        }

        /// <summary>汇总工艺参数子表里的“方法/焊材”组合，回填到表头只读汇总标签。</summary>
        private void UpdateSetSummary()
        {
            var methods = new List<string>();
            var mechs = new List<string>();
            var fillers = new List<string>();
            var combos = new List<string>();
            // 焊材栏六项按全部工艺参数行汇总（2026-11-17）：多方法/多焊材时表头要看到全部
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

            // 表G.1 填充金属栏（2026-11-06 改为可编辑）：
            // · 分组代号是派生值，只读显示；
            // · 标准/型号/牌号/规格 落 pwps.filler_metal_*。
            // 2026-11-30：**六项一律按全部子行汇总、汇总非空就覆盖**。原先是「空才填」，
            // 程序填过一次框就非空，再加第二种方法便不再更新 —— 表头永远只有第一种焊材，
            // 堆焊/异种钢评定印出来是错的。子表通常只录牌号，其余几栏汇总为空，仍由人补。
            // 规格按原文显示，不拼 Ø/mm。
            if (txtFillerClass != null)
            {
                string cls = string.Join("、", classes);
                if (string.IsNullOrWhiteSpace(cls)) cls = Pwps.FillerMetalClassification;
                txtFillerClass.Text = !string.IsNullOrWhiteSpace(cls)
                    ? cls : "（未填，请在下方工艺参数里选焊材）";
            }
            SetFromSummary(txtFillerGrade, string.Join("、", fillers));
            SetFromSummary(txtFillerStandard, string.Join("、", standards));
            SetFromSummary(txtFillerStandardModel, string.Join("、", models));
            SetFromSummary(txtFillerType, string.Join("、", types));
            SetFromSummary(txtFillerSpec, string.Join("、", specs));
            if (lblFillerSummary != null && fillers.Count > 1)
                lblFillerSummary.Text = "子表含多种焊材：" + string.Join("、", fillers) + "（表头焊材栏已按全部行汇总）";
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
        /// 与原来的 <c>FillIfBlank</c> 只差这一点：允许覆盖，多方法时表头才跟得上。
        /// </summary>
        private static void SetFromSummary(TextBox box, string value)
        {
            if (box != null && !string.IsNullOrWhiteSpace(value)) box.Text = value;
        }

        private void BtnAddProcess_Click(object sender, RoutedEventArgs e)
        {
            var dlg = new PwpsProcessEditDialog(_matRepo, _wmRepo) { Owner = this };
            if (dlg.ShowDialog() == true)
            {
                _processes.Add(dlg.Process);
                RefreshProcessGrid();
            }
        }

        private void BtnEditProcess_Click(object sender, RoutedEventArgs e)
        {
            int idx = dgvProcess.SelectedIndex;
            if (idx < 0) return;
            var dlg = new PwpsProcessEditDialog(_matRepo, _wmRepo, _processes[idx]) { Owner = this };
            if (dlg.ShowDialog() == true)
            {
                _processes[idx] = dlg.Process;
                RefreshProcessGrid();
            }
        }

        private void BtnDelProcess_Click(object sender, RoutedEventArgs e)
        {
            int idx = dgvProcess.SelectedIndex;
            if (idx < 0) return;
            _processes.RemoveAt(idx);
            RefreshProcessGrid();
        }

        // ============================== 子表：每种焊接方法的厚度覆盖范围 ==============================

        /// <summary>方法范围子表显示行（一行 = 一种方法 + 一种填充金属类别）。</summary>
        public sealed class MethodRangeRow
        {
            public string Method { get; set; }
            public string FillerClass { get; set; }
            /// <summary>层别：基层 / 覆层 / 空（非复合板）。复合板才有值。</summary>
            public string LayerSide { get; set; }
            public string WeldThickness { get; set; }
            // 2026-11-13：上下限各占一格（原先是 "3~30" 一个字符串）
            /// <summary>焊件母材厚度下限 (mm)</summary>
            public string BaseMin { get; set; }
            /// <summary>焊件母材厚度上限 (mm)；不限</summary>
            public string BaseMax { get; set; }
            /// <summary>焊件焊缝金属厚度下限 (mm)</summary>
            public string WeldMin { get; set; }
            /// <summary>焊件焊缝金属厚度上限 (mm)；不限</summary>
            public string WeldMax { get; set; }
            /// <summary>范围来源：算 / 手改（手改的行保存时不再重算）</summary>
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

        private void BtnAddMethodRange_Click(object sender, RoutedEventArgs e)
        {
            // 先把界面上的母材厚度/评定条件读进模型，弹窗里的预览才和保存时算的一致
            CollectRangeInputsOnly();
            var dlg = new PwpsMethodRangeEditDialog(_matRepo, _wmRepo, null,
                (w, m, side) => ComputeThicknessRange(w, m, side), FillerClassCandidates(),
                showLayerSide: UiIsCladPlate) { Owner = this };
            if (dlg.ShowDialog() == true)
            {
                _methodRanges.Add(dlg.Range);
                RecomputeMethodRanges();
            }
        }

        private void BtnEditMethodRange_Click(object sender, RoutedEventArgs e)
        {
            int idx = dgvMethodRange.SelectedIndex;
            if (idx < 0) return;
            CollectRangeInputsOnly();
            var dlg = new PwpsMethodRangeEditDialog(_matRepo, _wmRepo, _methodRanges[idx],
                (w, m, side) => ComputeThicknessRange(w, m, side), FillerClassCandidates(),
                showLayerSide: UiIsCladPlate) { Owner = this };
            if (dlg.ShowDialog() == true)
            {
                _methodRanges[idx] = dlg.Range;
                RecomputeMethodRanges();
            }
        }

        /// <summary>工艺参数里出现过的填充金属类别，作为方法范围行的候选项（省得手打错）。</summary>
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

        private void BtnDelMethodRange_Click(object sender, RoutedEventArgs e)
        {
            int idx = dgvMethodRange.SelectedIndex;
            if (idx < 0) return;
            _methodRanges.RemoveAt(idx);
            RefreshMethodRangeGrid();
        }

        /// <summary>
        /// 按「工艺参数」里出现过的（焊接方法 + 填充金属类别）组合补建方法范围行。
        /// 2026-11-05 起去重键带上填充金属类别：同一种方法用了两种类别（复合板基层 Fe-1 / 覆层 FeT-8）
        /// 必须各占一行，只按方法名去重会把另一条悄悄吞掉。
        /// </summary>
        private void BtnSyncMethodRange_Click(object sender, RoutedEventArgs e)
        {
            // 复合板：类别与覆层牌号相同的那一行 → 层别=覆层，其余归基层。
            // 不自动标的话新行全按基层厚度算，覆层行的范围就用了基层的 T2（D.2.2 分别计算）。
            string cladCat = null;
            if (UiIsCladPlate)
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
                _methodRanges.Add(new PwpsMethodRange
                {
                    WeldingMethodId = pr.WeldingMethodId,
                    WeldingMethodName = name,
                    FillerMetalClassification = cls.Length > 0 ? cls : null,
                    CladLayerSide = !UiIsCladPlate ? null
                        : (cls.Length > 0 && string.Equals(cls, cladCat, StringComparison.OrdinalIgnoreCase) ? "覆层" : "基层")
                });
                added++;
            }
            RefreshMethodRangeGrid();
            if (added == 0)
                MessageBox.Show("工艺参数里出现过的（方法 + 填充金属类别）组合已全部存在于上表。",
                    "提示", MessageBoxButton.OK, MessageBoxImage.Information);
        }


        private static void SelectComboByText(ComboBox cmb, string text)
        {
            if (cmb == null || string.IsNullOrEmpty(text)) return;
            foreach (var o in cmb.Items)
                if (o != null && o.ToString() == text) { cmb.SelectedItem = o; return; }
        }

        private static void SelectComboByValue(ComboBox cmb, int id)
        {
            if (cmb == null) return;
            foreach (var o in cmb.Items)
            {
                var ci = o as ComboItem;
                if (ci != null && ci.Id == id) { cmb.SelectedItem = o; return; }
            }
        }

        // ============================== 接头简图（图片）选择器（对应原 SketchPicker） ==============================

        private void BtnPickSketch_Click(object sender, RoutedEventArgs e)
        {
            var ofd = new OpenFileDialog
            {
                Filter = "图片文件 (*.jpg;*.jpeg;*.png)|*.jpg;*.jpeg;*.png",
                Title = "选择接头简图"
            };
            if (ofd.ShowDialog(this) == true)
            {
                try
                {
                    SetSketchImage(ofd.FileName);
                    _pickedSource = ofd.FileName;
                }
                catch
                {
                    MessageBox.Show("无法加载该图片文件，请选择有效的 jpg/png 图片。", "错误",
                        MessageBoxButton.OK, MessageBoxImage.Error);
                    _pickedSource = null;
                }
            }
        }

        private void BtnClearSketch_Click(object sender, RoutedEventArgs e)
        {
            ClearSketch();
        }

        private void SetSketchImage(string fullPath)
        {
            var bmp = new BitmapImage();
            bmp.BeginInit();
            bmp.CacheOption = BitmapCacheOption.OnLoad;
            bmp.UriSource = new Uri(fullPath);
            bmp.EndInit();
            imgSketch.Source = bmp;
        }

        /// <summary>加载已有的接头简图（来自数据库存储的相对/绝对路径）。</summary>
        private void LoadSketchExisting(string storedPath)
        {
            _storedRelative = storedPath;
            _pickedSource = null;
            string full = _sketches.Resolve(storedPath);
            if (full != null)
            {
                try { SetSketchImage(full); return; }
                catch { }
            }
            imgSketch.Source = null;
        }

        /// <summary>将本次选择的图片落库（复制到 Sketches/{subFolder}/），返回相对路径。</summary>
        private string CommitSketch(string subFolder)
        {
            if (!string.IsNullOrEmpty(_pickedSource))
            {
                string rel = _sketches.Store(_pickedSource, subFolder);
                if (rel != null)
                {
                    if (!string.IsNullOrEmpty(_storedRelative) && _storedRelative != rel)
                        _sketches.Delete(_storedRelative);
                    _storedRelative = rel;
                    _pickedSource = null;
                }
            }
            return _storedRelative;
        }

        private void ClearSketch()
        {
            if (!string.IsNullOrEmpty(_storedRelative))
                _sketches.Delete(_storedRelative);
            _pickedSource = null;
            _storedRelative = null;
            imgSketch.Source = null;
        }

        // ============================== 编辑模式回填（对应原 LoadData） ==============================

        private void LoadData()
        {
            if (Pwps == null) return;
            Title = "编辑预焊接工艺规程 (pWPS)";
            if (btnOK != null) btnOK.Content = "保存修改";

            dpCreateDate.SelectedDate = Pwps.CreateDate == default(DateTime) ? DateTime.Today : Pwps.CreateDate;
            txtPwpsNo.Text = Pwps.PwpsNo ?? "";
            txtCreatedBy.Text = Pwps.CreatedBy ?? "";
            txtReviewedBy.Text = Pwps.ReviewedBy ?? "";
            txtApprovedBy.Text = Pwps.ApprovedBy ?? "";
            dpReviewDate.SelectedDate = Pwps.ReviewDate;
            dpApprovalDate.SelectedDate = Pwps.ApprovalDate;
            // 机动化程度由 UpdateSetSummary 从子表回填（2026-11-17），不再回填下拉
            // 旧数据兼容：2026-11-04 之前附录E 的接头类型写的是「换热管-管板」，
            // 现在改成 IsTubeSheet 标识 + 角接。读到旧值就地转换，不让下拉显示空白。
            bool legacyTubeSheet = Pwps.JointType == "换热管-管板";
            chkTubeSheet.IsChecked = Pwps.IsTubeSheet || legacyTubeSheet;
            SelectComboByText(cmbJointType, legacyTubeSheet ? "角接" : Pwps.JointType);
            SelectComboByText(cmbJointVariant, Pwps.JointVariant);
            OnJointVariantChanged();
            ApplyJointTypeLayout();
            SelectComboByText(cmbGrooveType, Pwps.GrooveType);
            SetNumOrBlank(txtGrooveAngle, Pwps.GrooveAngle);
            LoadSketchExisting(Pwps.JointSketchPath);
            chkBacking.IsChecked = Pwps.HasBacking;
            ApplyBackingLayout();
            txtBackingMaterial.Text = Pwps.BackingMaterial ?? "";

            // 先清空标准再填牌号：TextChanged 会按牌号自动带出标准，
            // 随后再用库里的值覆盖（存过什么显示什么）。
            txtBM1Standard.Text = "";
            txtBaseMetal1.Text = Pwps.BaseMetal1Grade ?? "";
            UpdateBaseMetalKind(txtBaseMetal1, lblBM1Kind);
            if (!string.IsNullOrWhiteSpace(Pwps.BaseMetal1Standard)) txtBM1Standard.Text = Pwps.BaseMetal1Standard;
            SetNumOrBlank(txtBM1Thickness, Pwps.BaseMetal1Thickness);
            SetNumOrBlank(txtBM1OD, Pwps.BaseMetal1OuterDiameter);
            SetNumOrBlank(txtBM1WT, Pwps.BaseMetal1WallThickness);
            txtBM1Other.Text = Pwps.BaseMetal1Other ?? "";

            txtBM2Standard.Text = "";
            txtBaseMetal2.Text = Pwps.BaseMetal2Grade ?? "";
            UpdateBaseMetalKind(txtBaseMetal2, lblBM2Kind);
            if (!string.IsNullOrWhiteSpace(Pwps.BaseMetal2Standard)) txtBM2Standard.Text = Pwps.BaseMetal2Standard;
            SetNumOrBlank(txtBM2Thickness, Pwps.BaseMetal2Thickness);
            SetNumOrBlank(txtBM2OD, Pwps.BaseMetal2OuterDiameter);
            SetNumOrBlank(txtBM2WT, Pwps.BaseMetal2WallThickness);
            txtBM2Other.Text = Pwps.BaseMetal2Other ?? "";
            // 附录D 不锈钢-钢复合板回填
            chkCladPlate.IsChecked = Pwps.IsCladPlate;
            chkCladStrength.IsChecked = Pwps.CladStrengthParticipates;
            NumericHelper.Set(txtCladWeldMin, Pwps.SurfacingMinThickness);
            if (cmbWeldOrder != null && !string.IsNullOrWhiteSpace(Pwps.WeldOrder))
                SelectComboByText(cmbWeldOrder, Pwps.WeldOrder);
            ApplyCladPlateLayout();
            LoadTubeSheet(Pwps);

            NumericHelper.Set(txtPreheat, Pwps.MinPreheatTemp);
            NumericHelper.Set(txtInterpass, Pwps.MaxInterpassTemp);
            NumericHelper.Set(txtPostheatTemp, Pwps.PostheatTemp);
            NumericHelper.Set(txtPostheatHold, Pwps.PostheatHoldTime);
            cmbPwhtCategory.SelectedIndex = (int)Pwps.PwhtCategory;
            txtPwhtTemp.Text = Pwps.PwhtTemperature ?? "";   // 原文（620±20）
            NumericHelper.Set(txtPwhtHoldTime, Pwps.PwhtHoldTime);

            SelectComboByText(cmbButtPosition, Pwps.ButtWeldPosition);
            SelectComboByText(cmbFilletPosition, Pwps.FilletWeldPosition);
            SelectComboByText(cmbDirection, Pwps.WeldingDirection);

            // 第7章 耐蚀堆焊：2026-11-13 起只剩「堆焊层评定最小厚度」需要回填
            NumericHelper.Set(txtSurfMinThickness, Pwps.SurfacingMinThickness);

            txtShieldingGas.Text = Pwps.ShieldingGasType ?? "";
            txtShieldingGasMix.Text = Pwps.ShieldingGasMixRatio ?? "";
            nudShieldingGasFlow.Text = Pwps.ShieldingGasFlow ?? "";   // 文本：可能是「11-15」
            txtTailingGasType.Text = Pwps.TailingGasType ?? "";
            txtTailingGasMix.Text = Pwps.TailingGasMixRatio ?? "";
            nudTailingGasFlow.Text = Pwps.TailingGasFlow ?? "";
            txtBackingGasType.Text = Pwps.BackingGasType ?? "";
            txtBackingGasMix.Text = Pwps.BackingGasMixRatio ?? "";
            nudBackingGasFlow.Text = Pwps.BackingGasFlow ?? "";

            chkWeaving.IsChecked = Pwps.IsWeaving;
            txtWeavingParams.Text = Pwps.WeavingParams ?? "";
            txtCleaning.Text = Pwps.CleaningMethod ?? "";
            txtBackGouging.Text = Pwps.BackGougingMethod ?? "";
            txtSinglePass.Text = WpqTextNormalizer.SinglePassText(Pwps.IsSinglePassPerSide);
            txtSingleWire.Text = Pwps.SingleWireMode ?? "";
            SetNumOrBlank(nudContactTip, Pwps.ContactTipToWorkDistance);
            chkPeening.IsChecked = Pwps.IsPeening;
            SelectOrText(cmbTubeConnection, Pwps.TubeToTubesheetConnection);
            txtTubeCleaning.Text = Pwps.TubeToTubesheetCleaning ?? "";
            chkMetalInsert.IsChecked = Pwps.HasMetalInsert;
            txtInsertShape.Text = Pwps.MetalInsertShapeSize ?? "";
            txtOtherMeasures.Text = Pwps.OtherMeasures ?? "";
            ApplyMetalInsertLayout();
            txtFillerOther.Text = Pwps.FillerMetalOther ?? "";
            // 填充金属五项（2026-11-06 可编辑）：先回填库里已存的值；随后 RefreshProcessGrid
            // 会用工艺参数子表的全量汇总覆盖（2026-11-30 起汇总非空即覆盖，多方法才显示得全）。
            txtFillerStandard.Text = Pwps.FillerMetalStandard ?? "";
            txtFillerStandardModel.Text = Pwps.FillerMetalStandardModel ?? "";
            txtFillerType.Text = Pwps.FillerMetalType ?? "";
            txtFillerGrade.Text = Pwps.FillerMetalGrade ?? "";
            txtFillerSpec.Text = Pwps.FillerMetalSpec ?? "";
            SelectComboByText(cmbStatus, Pwps.Status);
            txtRemarks.Text = Pwps.Remarks ?? "";
            txtInspection.Text = Pwps.InspectionRequirements ?? "";

            _processes = new List<PwpsProcess>(Pwps.Processes ?? new List<PwpsProcess>());
            RefreshProcessGrid();

            _methodRanges = new List<PwpsMethodRange>(Pwps.MethodRanges ?? new List<PwpsMethodRange>());
            RefreshMethodRangeGrid();
            LoadQualRangeBoxes();

            // 评定条件（2026-11-05 从前只有 PQR 有）
            SelectComboByText(cmbBendType, Pwps.BendTestType);
            chkHasImpact.IsChecked = Pwps.HasImpactTest;
            chkPassOver13mm.IsChecked = Pwps.HasPassOver13mm;
            if (Pwps.Table8Case >= 0 && Pwps.Table8Case < cmbTable8Case.Items.Count)
                cmbTable8Case.SelectedIndex = Pwps.Table8Case;

            if (Pwps.JointVariant == "带堆焊隔离层")
            {
                // 2026-11-13：隔离层方法/填充金属/热输入、后续焊缝热输入 已删控件
                NumericHelper.Set(txtButteringThickness, Pwps.ButteringThickness);
                chkButteringPwht.IsChecked = Pwps.ButteringPwhtRequired;
                txtButteringPwhtTemp.Text = Pwps.ButteringPwhtTemperature ?? "";
                NumericHelper.Set(txtButteringPwhtHold, Pwps.ButteringPwhtHoldTime);
            }
        }

        // ============================== 保存（对应原 SaveData，逐行一致） ==============================

        private void BtnOK_Click(object sender, RoutedEventArgs e)
        {
            if (SaveData()) DialogResult = true;
        }

        private void BtnCancel_Click(object sender, RoutedEventArgs e)
        {
            DialogResult = false;
        }

        private bool SaveData()
        {
            if (string.IsNullOrEmpty(txtPwpsNo.Text.Trim()))
            {
                MessageBox.Show("请输入pWPS编号！", "提示", MessageBoxButton.OK, MessageBoxImage.Warning);
                return false;
            }

            // 表头的“焊接方法/填充金属”不再手工录入：统一取工艺参数子表的首行（主方法/主焊材）。
            if (_processes == null || _processes.Count == 0)
            {
                MessageBox.Show("请至少添加一条“工艺参数（按焊层/焊道）”——焊接方法与填充金属由该子表汇总。",
                    "提示", MessageBoxButton.OK, MessageBoxImage.Warning);
                return false;
            }
            var firstProc = _processes[0];

            // 单道/多道改为文本框（2026-11-05）：填了却认不出就当场拦下，不要静默存成 null
            string singlePassRaw = (txtSinglePass.Text ?? "").Trim();
            bool? singlePass = WpqTextNormalizer.SinglePass(singlePassRaw);
            if (singlePassRaw.Length > 0 && !singlePass.HasValue)
            {
                MessageBox.Show("「单道焊或多道焊/每面」只能填「单道焊」或「多道焊」；\n"
                    + "留空表示未记录（判定转「待确认」）。",
                    "提示", MessageBoxButton.OK, MessageBoxImage.Warning);
                return false;
            }

            var bm1 = ResolveBaseMetal(txtBaseMetal1.Text);
            var bm2 = string.IsNullOrWhiteSpace(txtBaseMetal2.Text) ? null : ResolveBaseMetal(txtBaseMetal2.Text);

            Pwps.PwpsNo = txtPwpsNo.Text.Trim();
            if (dpCreateDate.SelectedDate.HasValue) Pwps.CreateDate = dpCreateDate.SelectedDate.Value.Date;
            Pwps.CreatedBy = txtCreatedBy.Text.Trim();
            Pwps.ReviewedBy = txtReviewedBy.Text.Trim();
            Pwps.ApprovedBy = txtApprovedBy.Text.Trim();
            Pwps.ReviewDate = dpReviewDate.SelectedDate;
            Pwps.ApprovalDate = dpApprovalDate.SelectedDate;
            Pwps.WeldingMethodId = firstProc.WeldingMethodId ?? 0;
            Pwps.WeldingMethodName = JoinDistinct(_processes.Select(p => p.WeldingMethodName));
            Pwps.MechanizationLevel = JoinDistinct(_processes.Select(p => p.MechanizationLevel));
            Pwps.JointType = CmbText(cmbJointType);
            // 换热管-管板 = 角接 + 这个标识；勾了就不允许再漂成别的接头类型
            Pwps.IsTubeSheet = chkTubeSheet.IsChecked == true;
            Pwps.IsCladPlate = UiIsCladPlate;
            if (Pwps.IsTubeSheet) Pwps.JointType = "角接";
            Pwps.GrooveType = CmbText(cmbGrooveType);
            Pwps.GrooveAngle = NumericHelper.Nz(txtGrooveAngle);
            // 接头简图改为直接存储图片(jpg/png)，落库并返回相对路径
            Pwps.JointSketchPath = CommitSketch("pwps");
            // 2026-11-13：根目录移到共享盘后可能写不进去（盘断开 / 无写权限）。
            // CommitSketch 失败时返回旧路径、预览却已换新图，必须提示，否则等于骗人。
            if (!string.IsNullOrEmpty(_pickedSource))
            {
                MessageBox.Show(
                    "接头简图没能保存到共享目录：\n" + _sketches.BaseDir
                    + "\n\n本次保存的其它内容已写入，简图仍是上一次的。\n"
                    + "请检查共享盘连接和该目录的写权限，再重新选图保存。",
                    "简图未保存", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
            Pwps.HasBacking = chkBacking.IsChecked == true;
            Pwps.BackingMaterial = txtBackingMaterial.Text.Trim();
            Pwps.BaseMetal1Id = bm1 != null ? bm1.Id : 0;
            Pwps.BaseMetal1Grade = txtBaseMetal1.Text.Trim();
            Pwps.BaseMetal1Category = bm1 != null ? bm1.CategoryCode : null;
            Pwps.BaseMetal1Group = bm1 != null ? bm1.GroupCode : null;
            // 标准是可手改的栏，以界面为准（留空写 NULL，不拿字典值顶替）
            Pwps.BaseMetal1Standard = TextOrNull(txtBM1Standard);
            Pwps.BaseMetal1Thickness = NumericHelper.Nz(txtBM1Thickness);
            Pwps.BaseMetal1OuterDiameter = NumericHelper.Nz(txtBM1OD);
            Pwps.BaseMetal1WallThickness = NumericHelper.Nz(txtBM1WT);
            Pwps.BaseMetal1Other = TextOrNull(txtBM1Other);
            if (!string.IsNullOrWhiteSpace(txtBaseMetal2.Text))
            {
                Pwps.BaseMetal2Id = bm2 != null ? (int?)bm2.Id : null;
                Pwps.BaseMetal2Grade = txtBaseMetal2.Text.Trim();
                Pwps.BaseMetal2Category = bm2 != null ? bm2.CategoryCode : null;
                Pwps.BaseMetal2Group = bm2 != null ? bm2.GroupCode : null;
                Pwps.BaseMetal2Standard = TextOrNull(txtBM2Standard);
                // 板填厚度、管填外径×壁厚，两栏都在界面上，填了什么写什么（用不到的留空 = NULL）
                Pwps.BaseMetal2Thickness = NumericHelper.Nz(txtBM2Thickness);
                Pwps.BaseMetal2OuterDiameter = NumericHelper.Nz(txtBM2OD);
                Pwps.BaseMetal2WallThickness = NumericHelper.Nz(txtBM2WT);
                Pwps.BaseMetal2Other = TextOrNull(txtBM2Other);
            }

            // 附录D 不锈钢-钢复合板：母材1 = 基层，覆层单独记录（覆层与基层厚度分别计算范围）
            Pwps.IsCladPlate = chkCladPlate.IsChecked == true && Pwps.JointType != "堆焊";
            Pwps.CladStrengthParticipates = chkCladStrength.IsChecked != false;
            if (Pwps.IsCladPlate)
            {
                // 覆层牌号/类别/厚度 T1 已在上面写进 base_metal2_*（母材2 = 覆层板，2026-11-13），
                // 覆层焊缝金属厚度就是 T1（2026-11-17，不再单独录），这里只处理 D.2 独有的焊接顺序。
                // 没选就留空（未记录），不再假装填过「先焊基层」——D.2.3 判定对空值按
                // 「先焊基层」保守处理（需做化学成分分析），但库里不该出现用户没选过的值。
                Pwps.WeldOrder = CmbText(cmbWeldOrder);
            }
            else
            {
                // 非复合板不涉及焊接顺序 → NULL（2026-11-13 口径；原来写死默认值，
                // 叠加仓储兜底后每条对焊接头都被填成「先焊基层」）。
                Pwps.WeldOrder = null;
            }

            // 填充金属六项（表G.1 填充金属栏）：框里是**全部子行的汇总**（见 UpdateSetSummary），原样落库。
            // 分类代号以汇总框为准（多方法时是「Fe-1-1、Fe-8」这些）——
            // 2026-11-30 修正：原来只认「牌号 → 代号」解析结果，多方法时解析失败就退回首行，
            // 落库只剩第一种方法的代号，打印出来与表头显示不一致。
            var clsText = txtFillerClass != null ? txtFillerClass.Text : null;
            if (clsText != null && clsText.StartsWith("（未填", StringComparison.Ordinal)) clsText = null;
            var fmHeader = ResolveFiller(txtFillerGrade.Text);
            Pwps.FillerMetalId = fmHeader != null ? fmHeader.Id : (firstProc.FillerMetalId ?? 0);
            Pwps.FillerMetalGrade = FirstNonEmpty(txtFillerGrade.Text, firstProc.FillerMetalGrade);
            Pwps.FillerMetalClassification = FirstNonEmpty(clsText,
                fmHeader != null ? fmHeader.ClassificationCode : firstProc.FillerMetalClassification);
            Pwps.FillerMetalStandard = FirstNonEmpty(txtFillerStandard.Text, firstProc.FillerMetalStandard);
            Pwps.FillerMetalStandardModel = FirstNonEmpty(txtFillerStandardModel.Text, firstProc.FillerMetalStandardModel);
            Pwps.FillerMetalType = FirstNonEmpty(txtFillerType.Text, firstProc.FillerMetalType);
            // 规格是文本（φ4.0 / 50×0.4），手填优先，空着由子表首行带出
            Pwps.FillerMetalSpec = FirstNonEmpty(txtFillerSpec.Text, firstProc.FillerMetalSpec);
            Pwps.FillerMetalOther = TextOrNull(txtFillerOther);
            Pwps.MinPreheatTemp = NumericHelper.Get(txtPreheat);
            Pwps.MaxInterpassTemp = NumericHelper.Get(txtInterpass);
            Pwps.PostheatTemp = NumericHelper.Get(txtPostheatTemp);
            Pwps.PostheatHoldTime = NumericHelper.Get(txtPostheatHold);
            Pwps.PwhtCategory = ResolvePwhtCategory(cmbPwhtCategory.Text, Pwps.PwhtCategory);
            Pwps.PwhtTemperature = TextOrNull(txtPwhtTemp);   // 原文（620±20），不解析成数
            Pwps.PwhtHoldTime = NumericHelper.Get(txtPwhtHoldTime);
            Pwps.ButtWeldPosition = CmbText(cmbButtPosition);
            Pwps.FilletWeldPosition = CmbText(cmbFilletPosition);
            Pwps.WeldingDirection = CmbText(cmbDirection);
            // 弯曲试验类型已从界面移除：不再回写，保留原值（新记录用模型默认「横向弯曲」）
            // 流量按文本原样存（2026-11-27）：现场写「11-15」这种范围，
            // 原来 NumericHelper.Get 解析失败返回 0 → Nz 成 null，填了也存不进去。
            Pwps.ShieldingGasType = txtShieldingGas.Text.Trim();
            Pwps.ShieldingGasMixRatio = txtShieldingGasMix.Text.Trim();
            Pwps.ShieldingGasFlow = TextOrNull(nudShieldingGasFlow);
            Pwps.TailingGasType = txtTailingGasType.Text.Trim();
            Pwps.TailingGasMixRatio = txtTailingGasMix.Text.Trim();
            Pwps.TailingGasFlow = TextOrNull(nudTailingGasFlow);
            Pwps.BackingGasType = txtBackingGasType.Text.Trim();
            Pwps.BackingGasMixRatio = txtBackingGasMix.Text.Trim();
            Pwps.BackingGasFlow = TextOrNull(nudBackingGasFlow);

            Pwps.IsWeaving = chkWeaving.IsChecked == true;
            Pwps.WeavingParams = TextOrNull(txtWeavingParams);
            Pwps.CleaningMethod = txtCleaning.Text.Trim();
            Pwps.BackGougingMethod = txtBackGouging.Text.Trim();
            Pwps.IsSinglePassPerSide = singlePass;   // 三态：空 = 未记录
            Pwps.SingleWireMode = TextOrNull(txtSingleWire);
            Pwps.ContactTipToWorkDistance = NumericHelper.Nz(nudContactTip);
            Pwps.IsPeening = chkPeening.IsChecked == true;
            Pwps.TubeToTubesheetConnection = CmbText(cmbTubeConnection);
            Pwps.TubeToTubesheetCleaning = TextOrNull(txtTubeCleaning);
            Pwps.HasMetalInsert = chkMetalInsert.IsChecked == true;
            Pwps.MetalInsertShapeSize = Pwps.HasMetalInsert ? TextOrNull(txtInsertShape) : null;
            Pwps.OtherMeasures = txtOtherMeasures.Text.Trim();
            Pwps.Status = CmbText(cmbStatus);
            Pwps.Remarks = txtRemarks.Text.Trim();
            Pwps.InspectionRequirements = TextOrNull(txtInspection);
            Pwps.Processes = _processes;
            // 层别只对复合板有意义。非复合板（或从复合板改回来）时清掉残留值 ——
            // 留着会在库里变成"一条普通 pWPS 的某行标着覆层"，下次打开让人以为还有第二层。
            if (!UiIsCladPlate)
                foreach (var mr in _methodRanges) mr.CladLayerSide = null;
            Pwps.MethodRanges = _methodRanges;

            // 第7章 耐蚀堆焊：2026-11-13 起只留「堆焊层评定最小厚度」（复合板共用该格时走 txtCladWeldMin）
            if (Pwps.JointType == "堆焊")
            {
                double surfMin = NumericHelper.Get(UiIsCladPlate ? txtCladWeldMin : txtSurfMinThickness);
                Pwps.SurfacingMinThickness = surfMin > 0 ? (double?)surfMin : null;
            }

            // 评定条件（2026-11-05 从 PQR 侧同步）：必须先于下面的范围赋值，
            // 下面的自动填充要读这几个值。
            Pwps.BendTestType = CmbText(cmbBendType) ?? "横向弯曲";
            Pwps.HasImpactTest = chkHasImpact.IsChecked == true;
            Pwps.HasPassOver13mm = chkPassOver13mm.IsChecked == true;
            Pwps.Table8Case = cmbTable8Case.SelectedIndex < 0 ? 0 : cmbTable8Case.SelectedIndex;

            // 表G.1 的 8 格已删（2026-11-05）：范围由方法子表逐行算出，没有第二个存处。

            // 接头变体 / 附录C 带堆焊隔离层的对接焊缝（堆焊不使用该变体）
            Pwps.JointVariant = Pwps.JointType == "堆焊"
                ? "普通"
                : (CmbText(cmbJointVariant) ?? "普通");
            if (Pwps.JointVariant == "带堆焊隔离层")
            {
                Pwps.JointType = "对接";
                // 2026-11-13：隔离层方法/填充金属/热输入、后续焊缝热输入 已删控件
                Pwps.ButteringThickness = NumericHelper.Get(txtButteringThickness);
                Pwps.ButteringPwhtRequired = chkButteringPwht.IsChecked == true;
                Pwps.ButteringPwhtTemperature = TextOrNull(txtButteringPwhtTemp);
                Pwps.ButteringPwhtHoldTime = NumericHelper.Get(txtButteringPwhtHold);
                Pwps.SubsequentWeldPosition = CmbText(cmbButtPosition);
            }

            // 附录C：隔离层最小厚度 δc（C.7）仍需按标准计算，它不属于表G.1 的四个范围。
            if (Pwps.JointVariant == "带堆焊隔离层" && Pwps.ButteringThickness > 0)
            {
                var brange = new QualificationCalculator().CalculateButteringQualificationRange(
                    Pwps.ButteringThickness,
                    Pwps.BaseMetal1Thickness ?? 0,
                    Pwps.BaseMetal1Thickness ?? 0,
                    // 附录C 是对接接头带隔离层，弯曲按 6.2.2 横弯/纵弯都可能，δc 随弯曲类型变。
                    // （2026-11-05 曾以"7.3.1 固定 4 个侧弯试样"为由传 false —— 那是第7章耐蚀堆焊的
                    //  规定，套到附录C 上属于张冠李戴；pWPS 补了弯曲类型字段后恢复按真值计算。）
                    isVerticalBend: Pwps.BendTestType == "纵向弯曲",
                    // 这里只取 δc（C.7），母材范围由 Overall 另算；但评定条件仍要传齐，
                    // 免得将来改取 baseRange 时又回到"默认值"口径（2026-11-30）。
                    hasImpactTest: Pwps.HasImpactTest,
                    pwhtAboveUpperTransformation: Pwps.PwhtCategory.IsAboveUpperTransformation(),
                    isDuplexSteel: Pwps.BaseMetal1Category == "Fe-10H",
                    weldingMethodName: Pwps.WeldingMethodName,
                    hasAnyPassAbove13mm: Pwps.HasPassOver13mm,
                    table8Case: Pwps.Table8Case,
                    hasLowCategoryBaseMetal: QualificationCalculator.IsLowThresholdCategoryForTable8(Pwps.BaseMetal1Category));
                Pwps.QualifiedButteringThicknessMin = brange.ButteringThicknessMin;
            }

            // 附录E 换热管-管板：放在最后写。
            // 母材/坡口在「换热管-管板」分区里录（第6章 那几栏此时是折叠的、值为空），
            // 所以要盖过上面那些赋值，否则一保存就被清成空。
            // 其他接头类型清空子表，避免切换回非附录E 后残留一条孤儿记录。
            if (Pwps.IsTubeSheet)
            {
                // 再确认一次：接头形式必须是角接，不能在别处被改回对接/堆焊
                Pwps.JointType = "角接";
                Pwps.TubeSheet = BuildTubeSheet(Pwps);
            }
            else
            {
                Pwps.TubeSheet = null;
            }

            // 附录E 的适用范围按 E.5.1 由换热管壁厚与设计孔桥算（与 PQR 侧同一入口，
            // 同一"母材1=换热管"口径）。换热管壁厚优先取 wall_thickness，未填时退回 thickness。
            if (Pwps.IsTubeSheet && Pwps.TubeSheet != null)
            {
                double tubeWall = Pwps.BaseMetal1WallThickness ?? (Pwps.BaseMetal1Thickness ?? 0);
                var calc = new QualificationCalculator();
                if (tubeWall > 0)
                {
                    var tr = calc.CalculateTtsTubeWallThicknessRange(tubeWall);
                    Pwps.TubeSheet.QualifiedTubeWallThicknessMin = tr.BaseMetalMin;
                    Pwps.TubeSheet.QualifiedTubeWallThicknessMax = QualificationRange.NormalizeMax(tr.BaseMetalMax);
                }

                // 孔桥（E.5.1.3 反向）：设计孔桥 Bn 已知 → 试件 B 必须 ≤ 1.1Bn。
                // 注意与 PQR 侧的 qualified_bridge_width_min 方向相反，同一条不等式的两端。
                double productBridge = Pwps.TubeSheet.BridgeWidth ?? 0;
                Pwps.TubeSheet.QualifiedBridgeWidthMax =
                    calc.CalculateTtsCouponBridgeWidthMax(productBridge, tubeWall);
            }

            // 场景字段归一（2026-11-13 用户要求）：不属于当前场景的字段一律清空。
            // 表单是勾选驱动的 —— 勾上填一遍再取消勾选保存，界面上没了的格子在模型里还留着旧值，
            // 会原样写回库（报告多印、查询误用）。四个场景见 ScenarioFieldNormalizer。
            ScenarioFieldNormalizer.Apply(Pwps);

            // 逐行重算「每种焊接方法的覆盖范围」：这张表是算法明细，每次保存都重算
            // （填了厚度的那几行）；结论区母材四格则**手填优先**，见 ApplyOverallQualRange。
            RecomputeMethodRanges();
            ApplyOverallQualRange();

            return true;
        }

        /// <summary>
        /// 按「某个焊缝金属厚度」算表6/表7 的适用厚度范围 —— 算法在
        /// <see cref="MethodRangeCalculator.ForPwps"/>，与 PQR 侧共用同一套参数。
        /// 先把界面现值同步进模型（弹窗预览时模型还没被保存流程刷新过）。
        /// </summary>
        private QualificationRange ComputeThicknessRange(double weldMetalThickness, string weldingMethodName,
            string cladLayerSide = null)
        {
            CollectRangeInputsOnly();
            return MethodRangeCalculator.ForPwps(Pwps, weldMetalThickness, weldingMethodName, cladLayerSide);
        }

        /// <summary>
        /// 逐行重算「每种焊接方法的厚度覆盖范围」（2026-11-05）。
        /// 保存与「按评定条件重算」按钮共用这一处，不存在第二套算法。
        /// 只重算填了焊缝金属厚度的行；没填的保持原样 —— 缺输入时不动它，比清成 0 诚实。
        /// 2026-11-12：**手改过的行（RangeManual）跳过** —— 人按产品情况调过范围，
        /// 每次保存都冲掉等于那个输入框白给。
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

        /// <summary>
        /// 「按评定条件重算」按钮：结果直接刷新到表格。范围是算出来的，界面上没有手改入口 ——
        /// 想改范围就改输入（该方法厚度 / 母材厚度 / 评定条件），这是唯一说得通的路。
        /// </summary>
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

        // ==================== 适用厚度范围（结论，2026-11-06 可编辑）====================
        // 四格 = 对接焊缝 / 角焊缝 各（母材下限、母材上限）；2026-11-08 起不再录入焊缝金属范围。
        // 约定：**留空或 0 都表示「不限」**。
        // 自动值 = 各方法行范围的并集（下限取最小、上限取最大；任一行"不限"则整体不限）；
        // 角接组按 6.1.5.5 恒为不限 —— 对接评定合格的工艺本来就能用于焊件角焊缝。
        // 手改过 → qualified_range_manual=1，保存与重算都不覆盖。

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
            bool clad = UiIsCladPlate;
            bool surf = UiIsSurfacing;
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
                lblQualHint.Text = "已手工填写适用范围 —— 保存后不再按评定条件重算；点「按评定条件重算」可恢复自动值。";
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
                SetNumOrBlank(txtQrButtMin, Pwps.QualifiedBaseMetalThicknessMin);
                SetNumOrBlank(txtQrButtMax, Pwps.QualifiedBaseMetalThicknessMax);
                SetNumOrBlank(txtQrCladBaseMin, Pwps.QualifiedBaseMetalThicknessMin);
                SetNumOrBlank(txtQrCladBaseMax, Pwps.QualifiedBaseMetalThicknessMax);
                SetNumOrBlank(txtQrSurfBaseMin, Pwps.QualifiedBaseMetalThicknessMin);
                SetNumOrBlank(txtQrSurfBaseMax, Pwps.QualifiedBaseMetalThicknessMax);
                SetNumOrBlank(txtQrFilletMin, Pwps.QualifiedFilletBaseMetalThicknessMin);
                SetNumOrBlank(txtQrFilletMax, Pwps.QualifiedFilletBaseMetalThicknessMax);
                SetNumOrBlank(txtQrCladLayerMin, Pwps.QualifiedCladThicknessMin);
                SetNumOrBlank(txtQrCladLayerMax, Pwps.QualifiedCladThicknessMax);
            }
            finally
            {
                _suppressQualRangeEvents = false;
            }
            _qualRangeManual = Pwps.QualifiedRangeManual;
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
                Pwps.QualifiedBaseMetalThicknessMin = ReadRangeNum(txtQrCladBaseMin);
                Pwps.QualifiedBaseMetalThicknessMax = ReadRangeNum(txtQrCladBaseMax);
                Pwps.QualifiedCladThicknessMin = ReadRangeNum(txtQrCladLayerMin);
                Pwps.QualifiedCladThicknessMax = ReadRangeNum(txtQrCladLayerMax);
                Pwps.QualifiedFilletBaseMetalThicknessMin = null;
                Pwps.QualifiedFilletBaseMetalThicknessMax = null;
            }
            else if (_qualRangeMode == "surf")
            {
                Pwps.QualifiedBaseMetalThicknessMin = ReadRangeNum(txtQrSurfBaseMin);
                Pwps.QualifiedBaseMetalThicknessMax = ReadRangeNum(txtQrSurfBaseMax);
                Pwps.QualifiedFilletBaseMetalThicknessMin = null;
                Pwps.QualifiedFilletBaseMetalThicknessMax = null;
            }
            else
            {
                Pwps.QualifiedBaseMetalThicknessMin = ReadRangeNum(txtQrButtMin);
                Pwps.QualifiedBaseMetalThicknessMax = ReadRangeNum(txtQrButtMax);
                Pwps.QualifiedFilletBaseMetalThicknessMin = ReadRangeNum(txtQrFilletMin);
                Pwps.QualifiedFilletBaseMetalThicknessMax = ReadRangeNum(txtQrFilletMax);
            }
            Pwps.QualifiedRangeManual = _qualRangeManual;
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
            if (chkTubeSheet != null && chkTubeSheet.IsChecked == true)
            {
                lblQualHint.Text = "换热管-管板按 E.5.1.2 / E.5.1.3 由换热管壁厚与孔桥宽度自动计算（只读），不套表6/表7。";
                return;
            }
            if (_qualRangeManual)
            {
                lblQualHint.Text = "已手工填写适用范围 —— 保存后不再按评定条件重算；点「按评定条件重算」可恢复自动值。";
                return;
            }
            if (_qualRangeMode == "clad")
            {
                lblQualHint.Text = "复合板：基层、覆层两组母材厚度范围按附录D D.2.2 分开算、分开存；"
                                   + "留空 = 不限；焊缝金属厚度范围由系统算出、不在此填写。";
                return;
            }
            if (_qualRangeMode == "surf")
            {
                lblQualHint.Text = "堆焊：母材(基层)厚度范围按第7章表16 只设下限（取 min(T,25)）、上限不限；"
                                   + "评定最小堆焊层厚度按 7.3.2 单独算，不在此填写。";
                return;
            }
            lblQualHint.Text = "留空 = 不限。自动值按母材厚度 T 与评定条件直接算（与 PQR 同一入口）；"
                               + "角焊缝按 6.1.5.5 恒为不限；焊缝金属厚度范围由系统算出、不在此填写。";
        }

        /// <summary>「按评定条件重算」：先重算各方法行，再用并集填回母材四格（并清掉手填标记）。</summary>
        private void BtnCalcQualRange_Click(object sender, RoutedEventArgs e)
        {
            CollectRangeInputsOnly();
            if (chkTubeSheet != null && chkTubeSheet.IsChecked == true)
            {
                MessageBox.Show("换热管-管板 pWPS 的适用范围按 E.5.1 由母材1（换热管）壁厚自动计算，请在「母材与填充金属」页填写换热管壁厚。",
                    "提示", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }
            RecomputeMethodRanges();
            var overall = OverallFromMethodRanges();
            if (overall == null)
            {
                MessageBox.Show("母材1 厚度还没填，或者当前接头不适用表6/表7，算不出来。",
                    "提示", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            FillQualRangeBoxes(overall.Value.BMin, overall.Value.BMax);
            _qualRangeManual = false;
            RefreshQualRangeMode();
        }

        /// <summary>
        /// 把一组母材范围写进三组的主范围格（同一组库列，全部同步）；
        /// 角接按 6.1.5.5 一律留空；复合板的覆层范围取 Attachments 的 D.2.2 结果。
        /// </summary>
        private void FillQualRangeBoxes(double? bMin, double? bMax)
        {
            _suppressQualRangeEvents = true;
            try
            {
                SetNumOrBlank(txtQrButtMin, bMin);        SetNumOrBlank(txtQrButtMax, bMax);
                SetNumOrBlank(txtQrCladBaseMin, bMin);    SetNumOrBlank(txtQrCladBaseMax, bMax);
                SetNumOrBlank(txtQrSurfBaseMin, bMin);    SetNumOrBlank(txtQrSurfBaseMax, bMax);
                SetNumOrBlank(txtQrFilletMin, null);      SetNumOrBlank(txtQrFilletMax, null);
                var att = WpqApplicabilityCalculator.Attachments(WpqRangeInput.FromPwps(Pwps));
                SetNumOrBlank(txtQrCladLayerMin, att.CladThicknessMin);
                SetNumOrBlank(txtQrCladLayerMax, att.CladThicknessMax);
            }
            finally
            {
                _suppressQualRangeEvents = false;
            }
        }

        /// <summary>
        /// 汇总母材范围 = 按母材厚度 T 与评定条件直接算一次（与 PQR 同一入口），
        /// 2026-11-09 起不再取各方法行并集。算不出来时返回 null
        /// （不要返回 0，0 会被读成"明确不限"）。
        /// </summary>
                private (double? BMin, double? BMax)? OverallFromMethodRanges()
        {
            // 2026-11-09：不再取方法行并集 —— 与 PQR 一致，直接按母材厚度 T 算一次。
            // 各方法行的母材范围本来就只由 T 决定（表6/表7 的 BaseMetal 分支不读 t）。
            var r = WpqApplicabilityCalculator.Overall(WpqRangeInput.FromPwps(Pwps));
            if (r == null) return null;
            return (r.BaseMetalMin > 0 ? (double?)r.BaseMetalMin : null,
                    QualificationRange.NormalizeMax(r.BaseMetalMax));
        }

        /// <summary>保存前写回结论区：手填优先；没手填就按母材厚度 T 自动算一次。</summary>
        private void ApplyOverallQualRange()
        {
            // 换热管-管板：适用范围按 E.5.1 由换热管壁厚与孔桥算，四格一律清空
            if (Pwps.IsTubeSheet)
            {
                Pwps.QualifiedBaseMetalThicknessMin = null;
                Pwps.QualifiedBaseMetalThicknessMax = null;
                Pwps.QualifiedFilletBaseMetalThicknessMin = null;
                Pwps.QualifiedFilletBaseMetalThicknessMax = null;
                Pwps.QualifiedRangeManual = false;
                return;
            }

            // 覆层 / 堆焊 / 隔离层附带范围：与 PQR 同一入口算出并写库，报告要打印。
            var att = WpqApplicabilityCalculator.Attachments(WpqRangeInput.FromPwps(Pwps));
            Pwps.QualifiedCladThicknessMin = att.CladThicknessMin;
            Pwps.QualifiedCladThicknessMax = att.CladThicknessMax;
            Pwps.QualifiedCladWeldMetalThicknessMin = att.CladWeldThicknessMin;
            Pwps.QualifiedCladWeldMetalThicknessMax = att.CladWeldThicknessMax;
            Pwps.QualifiedSurfacingThicknessMin = att.SurfacingThicknessMin;
            Pwps.QualifiedButteringThicknessMin = att.ButteringThicknessMin;

            if (_qualRangeManual)
            {
                ReadQualRangeBoxes();
                return;
            }

            var overall = OverallFromMethodRanges();
            if (overall == null) return;   // 没有可算的行：保留原值（新建即空）
            Pwps.QualifiedBaseMetalThicknessMin = overall.Value.BMin;
            Pwps.QualifiedBaseMetalThicknessMax = overall.Value.BMax;
            // 6.1.5.5：角焊缝的焊件厚度有效范围不限 —— 自动模式下一律 NULL
            Pwps.QualifiedFilletBaseMetalThicknessMin = null;
            Pwps.QualifiedFilletBaseMetalThicknessMax = null;
            Pwps.QualifiedRangeManual = false;
        }

        /// <summary>只把"算范围用得着"的几项从界面读进模型，不碰其余字段（按钮用，不触发保存）。</summary>
        private void CollectRangeInputsOnly()
        {
            Pwps.JointType = CmbText(cmbJointType) ?? Pwps.JointType;
            Pwps.JointVariant = CmbText(cmbJointVariant) ?? "普通";
            Pwps.IsTubeSheet = chkTubeSheet.IsChecked == true;
            Pwps.IsCladPlate = UiIsCladPlate;
            Pwps.BendTestType = CmbText(cmbBendType) ?? "横向弯曲";
            Pwps.HasImpactTest = chkHasImpact.IsChecked == true;
            Pwps.HasPassOver13mm = chkPassOver13mm.IsChecked == true;
            Pwps.Table8Case = cmbTable8Case.SelectedIndex < 0 ? 0 : cmbTable8Case.SelectedIndex;
            // 界面是唯一事实源：无条件取，不要只在"模型为空"时才取 —— 否则用户改了
            // 母材1/覆层厚度再点「重算」，算的还是改之前的旧值。
            Pwps.BaseMetal1Thickness = NumericHelper.Nz(txtBM1Thickness);
            // 覆层 = 母材2（2026-11-13）：预览与重算都要用界面现值的母材2 厚度/类别
            double? bm2T = NumericHelper.Nz(txtBM2Thickness);
            if (bm2T.HasValue) Pwps.BaseMetal2Thickness = bm2T;
            var bm2Metal = ResolveBaseMetal(txtBaseMetal2.Text);
            if (bm2Metal != null) Pwps.BaseMetal2Category = bm2Metal.CategoryCode;
            Pwps.SurfacingMinThickness = NumericHelper.Nz(UiIsCladPlate ? txtCladWeldMin : txtSurfMinThickness);
        }

        // 范围预览要在"还没保存"时就反映界面现值：弹窗打开时 Pwps 还没跑 CollectInputs，
        // 用模型上的 IsCladPlate/JointType 会慢一拍（用户刚勾复合板，预览仍按普通对接算）。
        private bool UiIsSurfacing => cmbJointType != null && cmbJointType.SelectedItem != null
                                      && cmbJointType.SelectedItem.ToString() == "堆焊";
        private bool UiIsCladPlate => chkCladPlate != null && chkCladPlate.IsChecked == true && !UiIsSurfacing;
        private bool UiIsTubeSheet => chkTubeSheet != null && chkTubeSheet.IsChecked == true;
    }
}
