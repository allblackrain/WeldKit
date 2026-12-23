using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using WeldKit.Application.Abstractions;
using WeldKit.Application.Welding;
using WeldKit.Application.Wpq;
using WeldKit.Domain.Models;
using WeldKit.Domain.Rules;
using WeldKit.Domain.Wpq.Models;
using WeldKit.Domain.Wpq.Rules;
using WeldKit.Presentation.Modules.Welding.Dialogs;
using Microsoft.Win32;

namespace WeldKit.Presentation.Modules.Welding
{
    /// <summary>
    /// 焊接数据录入页（原 MppExcelAddIn 的 WeldingDataForm 同屏表单版）：
    /// 上方两块表单（焊缝数据 WeldData / 焊接数据 WeldingData）+ 右侧节点图预览 +
    /// 下方两个只读列表（焊缝列表 / 焊接参数明细），选中列表行 → 回填表单 → 改 → 提交。
    ///
    /// 与原版差异：工艺参数来源由已退役的 旧版工艺库 改为
    /// 焊接评定库的 pWPS 工艺参数（pwps_process，本身即范围上下限），
    /// 级联链为 焊接评定(PQR) → pqr.pwps_no → pWPS → 方法 → 焊材 → 回填参数。
    /// </summary>
    public partial class WeldingView : UserControl, IConfirmClose
    {
        private readonly WeldingWorkflowService _workflow;
        private readonly WeldCollectionService _collection;
        private readonly IUserInteraction _ui;
        private readonly ISettingsStore _settings;

        private readonly List<WeldDataModel> _welds = new List<WeldDataModel>();
        private readonly ProductInfoModel _product = new ProductInfoModel();
        private string _dbPath;

        /// <summary>界面上有未落库的改动（增删焊缝/焊道、排序、复制）。保存或载入后清零。</summary>
        private bool _dirty;

        // ---- 录入上下文（与原件一致的三态）----
        private WeldDataModel _editingWeld;            // 正在修改的焊缝（选中列表行时）
        private WeldingDataModel _editingWelding;      // 正在修改的焊接参数明细
        private WeldDataModel _activeWeld;             // 当前正在追加焊道的焊缝
        /// <summary>最近一次提交的焊道 —— 「复制上一条」与连续录入的模板来源。</summary>
        private WeldingDataModel _lastCommittedWelding;
        private bool _suppressCascade;

        /// <summary>当前评定的表头（气体/流量在表头，不在 pqr_process 子表里）。</summary>
        private WeldKit.Domain.Wpq.Models.Pqr _currentPqrHeader;                 // 回填表单时暂停级联，避免被自动带出覆盖

        // ---- 级联数据 ----
        // 焊接方法属于**评定（PQR）**本身：候选方法取 pqr_process.welding_method_name，
        // pWPS 只是被验证的规程，不能在评定有工艺参数时反过来决定方法（2026-11-17 用户纠正）。
        private List<WeldParamRow> _currentPqrProcesses;   // 当前评定的全部工艺参数
        private List<WeldParamRow> _currentMethodParams;   // 当前评定+方法下的工艺参数
        /// <summary>当前评定+方法+焊材下的工艺参数行（2026-11-30）——同组合可能多行，供「参数组」下拉选。</summary>
        private List<WeldParamRow> _currentFillerParams;
        private readonly Dictionary<string, string> _pqrPwpsIndex =
            new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        /// <summary>评定编号 → 主键。从库里读回焊缝时靠它取该评定的工艺参数。</summary>
        private readonly Dictionary<string, int> _pqrIdIndex =
            new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

        /// <summary>焊接评定下拉项：显示"编号（母材1+母材2）"，携带评定主键与关联的 pWPS 编号以驱动级联。</summary>
        private sealed class PqrChoice
        {
            public string PqrNo;
            public int PqrId;
            public string PwpsNo;
            /// <summary>数据来源：pqr / tts / stud。只有 pqr 的 RecordId 才是 pqr 表主键。</summary>
            public string Source;
            public string Display;
            public override string ToString() { return Display ?? PqrNo ?? ""; }
        }

        /// <summary>
        /// 级联回填用的一条工艺参数：把 PQR 子表与 pWPS 子表抹平成同一形状。
        /// 两者的电气参数列已统一（电流/电压/速度均可空），所以映射后下游代码只有一份。
        /// </summary>
        private sealed class WeldParamRow
        {
            public string MethodName;
            /// <summary>层 / 道（`pqr_process.weld_layer/weld_pass`，自由文本：1、2-3、盖面）。
            /// 2026-11-30：只用于在「参数组」下拉里区分同方法同焊材的多行参数，不参与计算。</summary>
            public string Layer;
            public string Pass;
            public string FillerGrade;
            public string FillerSpec;
            public string FluxGrade;
            public string CurrentType;
            public double? CurrentMin, CurrentMax;
            public double? CurrentBaseMin, CurrentBaseMax;
            public double? VoltageMin, VoltageMax;
            public double? SpeedMin, SpeedMax;
            public double? TungstenDiameter;

            public static WeldParamRow From(PqrProcess p)
            {
                return new WeldParamRow
                {
                    MethodName = p.WeldingMethodName,
                    Layer = p.WeldLayer,
                    Pass = p.WeldPass,
                    FillerGrade = p.FillerMetalGrade,
                    FillerSpec = p.FillerMetalSpec,
                    FluxGrade = p.FluxGrade,
                    CurrentType = p.CurrentType,
                    CurrentMin = p.WeldingCurrentMin, CurrentMax = p.WeldingCurrentMax,
                    CurrentBaseMin = p.WeldingCurrentBaseMin, CurrentBaseMax = p.WeldingCurrentBaseMax,
                    VoltageMin = p.ArcVoltageMin, VoltageMax = p.ArcVoltageMax,
                    SpeedMin = p.WeldingSpeedMin, SpeedMax = p.WeldingSpeedMax,
                    TungstenDiameter = p.TungstenDiameter
                };
            }

            public static WeldParamRow From(PwpsProcess p)
            {
                return new WeldParamRow
                {
                    MethodName = p.WeldingMethodName,
                    Layer = p.WeldLayer,
                    Pass = p.WeldPass,
                    FillerGrade = p.FillerMetalGrade,
                    FillerSpec = p.FillerMetalSpec,
                    FluxGrade = p.FluxGrade,
                    CurrentType = p.CurrentType,
                    CurrentMin = p.WeldingCurrentMin, CurrentMax = p.WeldingCurrentMax,
                    CurrentBaseMin = p.WeldingCurrentBaseMin, CurrentBaseMax = p.WeldingCurrentBaseMax,
                    VoltageMin = p.ArcVoltageMin, VoltageMax = p.ArcVoltageMax,
                    SpeedMin = p.WeldingSpeedMin, SpeedMax = p.WeldingSpeedMax,
                    TungstenDiameter = p.TungstenDiameter
                };
            }
        }

        public WeldingView(WeldingWorkflowService workflow, WeldCollectionService collection,
            IUserInteraction ui, ISettingsStore settings)
        {
            if (workflow == null) throw new ArgumentNullException("workflow");
            if (collection == null) throw new ArgumentNullException("collection");
            if (ui == null) throw new ArgumentNullException("ui");
            if (settings == null) throw new ArgumentNullException("settings");
            _workflow = workflow;
            _collection = collection;
            _ui = ui;
            _settings = settings;
            InitializeComponent();
            EnsureInputWindows();
            Unloaded += WeldingView_Unloaded;
            // 方法下拉常备候选（2026-11-17）：新建/清空后也能直接选，不必等推荐评定带出
            ResetMethodCandidates();

            // 不记忆上次的产品编号（2026-11-17 用户要求）：每次打开都是空白界面，
            // 由用户填编号后点「载入」。原先记住上次编号并自动载入，会被误认为"上次的数据没清掉"。
            ProductNumberBox.Text = string.Empty;

            Loaded += WeldingView_Loaded;
        }

        // ============================ 两个输入弹窗的接线（2026-11-27） ============================
        // 两个表单是独立 Window（Dialogs/WeldDataDialog、WeldParamDialog），不碰业务状态，
        // 只把用户动作转发成事件；下面把原来的处理方法挂上去，逻辑与遮罩层时期完全一致。
        // 窗口只创建一次、反复 ShowDialog / Hide：关掉再开仍是上次填的内容，也避免每次重建。

        private WeldDataDialog _weldWindow;
        private WeldParamDialog _paramWindow;

        /// <summary>两个输入窗互相跳转时，下一个要打开的窗口（见 RunInputDialogs）。</summary>
        private InputDialogKind _nextInputDialog;

        private enum InputDialogKind { None, Weld, Param }

        private void EnsureInputWindows()
        {
            if (_weldWindow == null)
            {
                // 先存局部变量再挂事件：Closed 里要判断「关掉的是不是当前这个实例」，
                // 否则重建后的新窗口可能被旧实例的 Closed 回调误清空。
                var ww = new WeldDataDialog();
                _weldWindow = ww;
                ww.Closed += (s2, e2) => { if (ReferenceEquals(_weldWindow, ww)) _weldWindow = null; };
                ww.GotoParamRequested += GotoParamDialog_Click;
                ww.ClearInputRequested += ClearWeldInput_Click;
                ww.SaveWeldRequested += SaveWeldOnly_Click;
                ww.WeldNoLostFocus += WeldNoBox_LostFocus;
                ww.CladChanged += CladCheck_Changed;

                // 节点图预览搬进本窗口（2026-11-30）：控件在 dialog 里，事件只能在这里挂
                // —— XAML 上写 SelectionChanged/Click 会绑到 dialog 自己的 code-behind（没有这些方法）。
                ww.NodeTypeCombo.SelectionChanged += NodeTypeCombo_SelectionChanged;
                ww.PickNodePictureButton.Click += PickNodePicture_Click;
                ww.ClearNodePictureButton.Click += ClearNodePicture_Click;
                ww.ZoomNodePictureButton.Click += OpenNodePictureViewer_Click;
                ww.NodePictureDoubleClick += OpenNodePictureViewer_Click;

                // 节点图推荐跟着**界面当前值**走（2026-11-30）：编号、板厚、覆层厚、直径、管壁厚、
                // 脚高、部件任一处改动都可能换图。不挂这些，预览会停在打开弹窗时的旧参数上，
                // 用户改成 40mm 板厚还看到 14mm 的图。（防抖 300ms，见 ScheduleNodePreviewRefresh）
                ww.WeldNoBox.TextChanged += (s2, e2) => ScheduleNodePreviewRefresh();
                ww.PlateThickness1Box.TextChanged += (s2, e2) => ScheduleNodePreviewRefresh();
                ww.PlateThickness2Box.TextChanged += (s2, e2) => ScheduleNodePreviewRefresh();
                ww.CladThicknessBox.TextChanged += (s2, e2) => ScheduleNodePreviewRefresh();
                ww.DiameterBox.TextChanged += (s2, e2) => ScheduleNodePreviewRefresh();
                ww.PipeThicknessBox.TextChanged += (s2, e2) => ScheduleNodePreviewRefresh();
                ww.FootHeightBox.TextChanged += (s2, e2) => ScheduleNodePreviewRefresh();
                ww.PartCombo.SelectionChanged += (s2, e2) => ScheduleNodePreviewRefresh();

                // 参数窗标题右侧的「当前焊缝：xxx」跟着编号框走（原先是同一个 name scope 的 ElementName 绑定）
                ww.WeldNoBox.TextChanged += (s2, e2) =>
                {
                    if (_paramWindow != null) _paramWindow.CurrentWeldNo = ww.WeldNoBox.Text;
                };
            }

            if (_paramWindow == null)
            {
                var pw = new WeldParamDialog();
                _paramWindow = pw;
                pw.Closed += (s2, e2) => { if (ReferenceEquals(_paramWindow, pw)) _paramWindow = null; };
                pw.GotoWeldRequested += GotoWeldDialog_Click;
                pw.AddRequested += AddData_Click;
                pw.AddAndCloseRequested += AddDataAndClose_Click;
                pw.ClearInputRequested += ClearWeldingInput_Click;
                pw.RecommendRequested += RecommendPqr_Click;
                pw.GenWelderRequested += GenWelder_Click;

                // 三级级联（评定 → 方法 → 焊材 → 参数）。挂在窗口上而不是构造里，
                // 这样窗口重建（页面卸载后再次载入）也能重新接上，不会静默失效。
                pw.PqrCombo.SelectionChanged += PqrCombo_SelectionChanged;
                pw.MethodCombo.SelectionChanged += MethodCombo_SelectionChanged;
                pw.FillerBrandCombo.SelectionChanged += FillerBrandCombo_SelectionChanged;
                pw.ParamGroupCombo.SelectionChanged += ParamGroupCombo_SelectionChanged;
            }

            _paramWindow.CurrentWeldNo = _weldWindow.WeldNoBox.Text ?? string.Empty;
        }

        // -------- 弹窗控件转发（保持下方 1500 行按控件名读写的代码一行不改） --------
        // 两个窗口的 x:Name 生成 internal 字段，同程序集可直接访问；
        // 这里用同名只读属性把它们投影回本类，ReadWeldFromUI / ClearWeldInput 等方法无需改动。
        //
        // **必须经 WeldWindow / ParamWindow 这两个懒创建属性，不能直接用字段**：
        // 窗口现在是「关闭即释放、字段置 null」，关掉以后再点「清除焊缝输入」「焊接参数...」
        // 之类会先走到属性上，字段是 null 就抛 NullReferenceException —— 2026-11-27 就踩过这个坑。

        /// <summary>焊缝窗：为 null（刚被关闭）时自动重建，避免清空/回填时踩空引用。</summary>
        private WeldDataDialog WeldWindow
        {
            get
            {
                if (_weldWindow == null) EnsureInputWindows();
                return _weldWindow;
            }
        }

        /// <summary>参数窗：同上。</summary>
        private WeldParamDialog ParamWindow
        {
            get
            {
                if (_paramWindow == null) EnsureInputWindows();
                return _paramWindow;
            }
        }

        private TextBox WeldNoBox { get { return WeldWindow.WeldNoBox; } }
        private ComboBox PartCombo { get { return WeldWindow.PartCombo; } }
        private TextBox DiameterBox { get { return WeldWindow.DiameterBox; } }
        private TextBox LengthBox { get { return WeldWindow.LengthBox; } }
        private TextBox Material1Box { get { return WeldWindow.Material1Box; } }
        private TextBox Material2Box { get { return WeldWindow.Material2Box; } }
        private TextBox PlateThickness1Box { get { return WeldWindow.PlateThickness1Box; } }
        private TextBox PlateThickness2Box { get { return WeldWindow.PlateThickness2Box; } }
        private TextBox PipeThicknessBox { get { return WeldWindow.PipeThicknessBox; } }
        private TextBox FootHeightBox { get { return WeldWindow.FootHeightBox; } }
        private TextBox TubeCountBox { get { return WeldWindow.TubeCountBox; } }
        private ComboBox HeatTreatmentCombo { get { return WeldWindow.HeatTreatmentCombo; } }
        // 无损检测：比例 / 等级各一个下拉（2026-11-30 拆分），库里仍存 "100% II级" 一个串
        private ComboBox RTRatioCombo { get { return WeldWindow.RTRatioCombo; } }
        private ComboBox RTLevelCombo { get { return WeldWindow.RTLevelCombo; } }
        private ComboBox UTRatioCombo { get { return WeldWindow.UTRatioCombo; } }
        private ComboBox UTLevelCombo { get { return WeldWindow.UTLevelCombo; } }
        private ComboBox MTRatioCombo { get { return WeldWindow.MTRatioCombo; } }
        private ComboBox MTLevelCombo { get { return WeldWindow.MTLevelCombo; } }
        private ComboBox PTRatioCombo { get { return WeldWindow.PTRatioCombo; } }
        private ComboBox PTLevelCombo { get { return WeldWindow.PTLevelCombo; } }
        private CheckBox IsolationLayerCombo { get { return WeldWindow.IsolationLayerCombo; } }
        private CheckBox CorrosionLayerCombo { get { return WeldWindow.CorrosionLayerCombo; } }
        private CheckBox CladCheck { get { return WeldWindow.CladCheck; } }
        private TextBox CladGradeBox { get { return WeldWindow.CladGradeBox; } }
        private TextBox CladThicknessBox { get { return WeldWindow.CladThicknessBox; } }
        private CheckBox ImpactTestCheck { get { return WeldWindow.ImpactTestCheck; } }

        // 节点图预览（2026-11-30 从主界面搬进焊缝弹窗）—— 名字沿用，下面 ShowNodePreview /
        // RefreshNodeTypeCombo 一行不用改。
        private ComboBox NodeTypeCombo { get { return WeldWindow.NodeTypeCombo; } }
        private Image NodeImage { get { return WeldWindow.NodeImage; } }
        private TextBlock NodeInfoText { get { return WeldWindow.NodeInfoText; } }
        private Button ZoomNodePictureButton { get { return WeldWindow.ZoomNodePictureButton; } }

        private TextBox LayerBox { get { return ParamWindow.LayerBox; } }
        private TextBox PassBox { get { return ParamWindow.PassBox; } }
        private ComboBox MethodCombo { get { return ParamWindow.MethodCombo; } }
        private ComboBox FillerBrandCombo { get { return ParamWindow.FillerBrandCombo; } }
        private ComboBox ParamGroupCombo { get { return ParamWindow.ParamGroupCombo; } }
        private TextBlock ParamGroupHint { get { return ParamWindow.ParamGroupHint; } }
        private TextBox FillerSpecBox { get { return ParamWindow.FillerSpecBox; } }
        private TextBox FluxBrandBox { get { return ParamWindow.FluxBrandBox; } }
        private TextBox CurrentMinBox { get { return ParamWindow.CurrentMinBox; } }
        private TextBox CurrentMaxBox { get { return ParamWindow.CurrentMaxBox; } }
        private TextBox VoltageMinBox { get { return ParamWindow.VoltageMinBox; } }
        private TextBox VoltageMaxBox { get { return ParamWindow.VoltageMaxBox; } }
        private TextBox SpeedMinBox { get { return ParamWindow.SpeedMinBox; } }
        private TextBox SpeedMaxBox { get { return ParamWindow.SpeedMaxBox; } }
        private TextBox TungstenDiameterBox { get { return ParamWindow.TungstenDiameterBox; } }
        private TextBox ShieldingGasBox { get { return ParamWindow.ShieldingGasBox; } }
        private TextBox GasFlowBox { get { return ParamWindow.GasFlowBox; } }
        private TextBox CurrentBaseMinBox { get { return ParamWindow.CurrentBaseMinBox; } }
        private TextBox CurrentBaseMaxBox { get { return ParamWindow.CurrentBaseMaxBox; } }
        private TextBox PowerPolarityBox { get { return ParamWindow.PowerPolarityBox; } }
        private ComboBox WelderCodeCombo { get { return ParamWindow.WelderCodeCombo; } }
        private ComboBox PqrCombo { get { return ParamWindow.PqrCombo; } }

        /// <summary>界面上的产品编号（去掉首尾空白）—— 焊接数据的归属标识与库分区键。</summary>
        private string CurrentProductNo
        {
            get { return (ProductNumberBox.Text ?? string.Empty).Trim(); }
        }

        private void WeldingView_Loaded(object sender, RoutedEventArgs e)
        {
            EnsureInputWindows();
            // 库结构规范化（2026-10-12）后，焊接数据统一放在本地项目库 WeldKit_Welding.db，
            // 不再跟随"工作簿所在目录"；按界面上的产品编号载入。
            LoadWeldsCore();
        }

        // ============================ 未保存标记 ============================

        /// <summary>任何改动 _welds 的操作都要调用：点亮「● 未保存」。</summary>
        private void MarkDirty()
        {
            if (_dirty) return;
            _dirty = true;
            DirtyMark.Visibility = Visibility.Visible;
        }

        /// <summary>保存成功 / 重新载入之后调用：熄灭标记。</summary>
        private void ClearDirty()
        {
            _dirty = false;
            DirtyMark.Visibility = Visibility.Collapsed;
        }

        /// <summary>有未保存改动时先问一句；返回 true 表示可以继续（放弃这些改动）。</summary>
        private bool ConfirmDiscard(string action)
        {
            if (!_dirty) return true;
            return MessageBox.Show(
                string.Format("当前有未保存的修改。\n\n继续{0}会丢弃这些修改，确定吗？", action),
                "未保存的修改", MessageBoxButton.YesNo, MessageBoxImage.Warning,
                MessageBoxResult.No) == MessageBoxResult.Yes;
        }

        /// <summary>
        /// 关闭窗口前的确认（主壳调用，见 <see cref="IConfirmClose"/>）。
        /// 视图每次打开都是新实例，关掉就销毁，所以未保存的改动只能在这里拦一次。
        /// </summary>
        public bool ConfirmClose()
        {
            if (!_dirty) return true;
            return MessageBox.Show(
                "当前有未保存的修改，关闭窗口后这些修改会丢失。\n\n确定关闭吗？",
                "未保存的修改", MessageBoxButton.YesNo, MessageBoxImage.Warning,
                MessageBoxResult.No) == MessageBoxResult.Yes;
        }

        /// <summary>「载入」：按产品编号从本地库读取该产品的产品信息 + 焊缝 + 焊接明细。</summary>
        private void Load_Click(object sender, RoutedEventArgs e)
        {
            string productNo = CurrentProductNo;
            if (string.IsNullOrEmpty(productNo))
            {
                _ui.Warn("载入", "请先输入产品编号（焊接数据的归属标识）。");
                ProductNumberBox.Focus();
                return;
            }

            // 载入会清空当前内存数据，先确认没有未保存的改动
            if (!ConfirmDiscard("载入")) return;

            LoadWeldsCore();

            if (_welds.Count == 0)
            {
                _ui.Inform("载入", string.Format(
                    "本地库中没有产品编号「{0}」的焊接数据。\n\n这是一个新编号：直接在界面上录入并点「保存」即可。",
                    productNo));
            }
        }

        /// <summary>
        /// 从工艺卡收集焊缝行（2026-12-14）：受压卡 → A 类；接管卡 → B / C / D 类；
        /// BOM → 附件（E）与换热管-管板（Ct）。只往界面里加，落库仍走「保存」；
        /// 已有同编号的行一律跳过 —— 手工改过的焊缝不能被收集覆盖。
        /// </summary>
        private void CollectFromCards_Click(object sender, RoutedEventArgs e)
        {
            string productNo = CurrentProductNo;
            if (string.IsNullOrEmpty(productNo))
            {
                _ui.Warn("从工艺卡收集", "请先输入产品编号（工艺卡与 BOM 都按产品编号取数）。");
                ProductNumberBox.Focus();
                return;
            }

            try
            {
                WeldCollectionRules.Outcome outcome = _collection.Collect(productNo);
                var existing = new HashSet<string>(
                    _welds.Select(w => (w.WeldNo ?? "").Trim()).Where(x => x.Length > 0),
                    StringComparer.OrdinalIgnoreCase);

                int added = 0, skipped = 0;
                var counts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
                foreach (var weld in outcome.Welds)
                {
                    string no = (weld.WeldNo ?? "").Trim();
                    if (no.Length == 0 || !existing.Add(no))
                    {
                        skipped++;
                        continue;
                    }
                    weld.Id = 0;
                    if (weld.WeldingDataList == null) weld.WeldingDataList = new List<WeldingDataModel>();
                    _welds.Add(weld);
                    added++;

                    string key = no.StartsWith("Ct", StringComparison.OrdinalIgnoreCase)
                        ? "Ct" : no.Substring(0, 1).ToUpperInvariant();
                    int n;
                    counts.TryGetValue(key, out n);
                    counts[key] = n + 1;
                }

                if (added > 0)
                {
                    MarkDirty();
                    RefreshWeldGrid();
                    StatusText.Text = string.Format("产品编号 {0}：从工艺卡收集 {1} 条焊缝（未保存）。本地库：{2}",
                        productNo, added, _dbPath);
                }

                var sb = new StringBuilder();
                sb.AppendLine(string.Format("产品 {0}：新增 {1} 条焊缝，跳过 {2} 条（编号已存在或为空）。",
                    productNo, added, skipped));
                if (counts.Count > 0)
                {
                    sb.AppendLine("分类：" + string.Join("、",
                        counts.OrderBy(k => k.Key).Select(k => k.Key + " " + k.Value)));
                }
                foreach (var note in outcome.Notes) sb.AppendLine("· " + note);
                if (added > 0) sb.AppendLine("收集结果尚未落库，核对后点「保存」。");
                _ui.Inform("从工艺卡收集", sb.ToString().TrimEnd());
            }
            catch (Exception ex)
            {
                _ui.Error("从工艺卡收集", "收集失败：" + ex.Message);
            }
        }

        private void LoadWeldsCore()
        {
            try
            {
                _dbPath = _workflow.EnsureLocalDb();
                // 点「载入」顺带重读节点图型式码表：共享盘可能刚恢复，或刚由别人加了新型式码
                _workflow.ReloadNodePictureTypes();
                string productNo = CurrentProductNo;

                _welds.Clear();
                _lastCommittedWelding = null;   // 换产品后「复制上一条」不应跨单

                // 产品编号为空：**不查库**，界面保持空白（2026-11-17 用户要求：不再记忆上次编号）。
                // 若照旧把空串传给仓储，SQL 的 (@product_no='' OR product_no=@product_no) 会退化成
                // "全库"，一进界面就把本地库里其他产品的焊缝铺出来 —— 看起来像"上次的工作数据还在"。
                if (string.IsNullOrEmpty(productNo))
                {
                    RefreshWeldGrid();
                    RefreshWeldingGrid();
                    BuildPqrIndex();
                    ProductNameBox.Text = "";
                    DrawingNumberBox.Text = "";
                    VesselCategoryBox.Text = "";
                    ClearWeldInput();
                    ClearWeldingInput();
                    StatusText.Text = "请输入产品编号后点「载入」，或直接录入新产品的焊缝数据。本地库：" + _dbPath;
                    ClearDirty();
                    return;
                }

                _welds.AddRange(_workflow.LoadWelds(_dbPath, productNo));
                RefreshWeldGrid();
                RefreshWeldingGrid();
                BuildPqrIndex();
                LoadProductToUI();
                ClearDirty();   // 刚从库里读回来，内存与库一致

                StatusText.Text = string.Format(
                    "产品编号 {0}：已加载 {1} 条焊缝。本地库：{2}", productNo, _welds.Count, _dbPath);
            }
            catch (Exception ex)
            {
                _ui.Error("错误", "初始化失败：" + ex.Message);
            }
        }

        /// <summary>
        /// 把本地库中该产品编号的产品信息回填到顶部产品区。
        /// 库中无该编号时清空名称/图号/容器类别（避免残留上一个产品的值），
        /// 但**保留用户输入的产品编号本身**（它是查询依据，不能被清掉）。
        /// </summary>
        private void LoadProductToUI()
        {
            try
            {
                var products = _workflow.LoadProductInfos(_dbPath, CurrentProductNo);
                var d = (products != null && products.Count > 0) ? products[0] : null;

                string typedProductNo = ProductNumberBox.Text;
                ProductNumberBox.Text = d != null && !string.IsNullOrEmpty(d.ProductNumber)
                    ? d.ProductNumber
                    : typedProductNo;
                ProductNameBox.Text = d != null ? (d.ProductName ?? "") : "";
                DrawingNumberBox.Text = d != null ? (d.DrawingNumber ?? "") : "";
                VesselCategoryBox.Text = d != null ? (d.VesselCategory ?? "") : "";
            }
            catch
            {
                // 产品信息读取失败不影响焊缝录入
            }
        }

        /// <summary>建立「评定编号 → 主键 / pWPS 编号」索引，供从库里读回的数据也能继续级联。</summary>
        private void BuildPqrIndex()
        {
            _pqrPwpsIndex.Clear();
            _pqrIdIndex.Clear();
            try
            {
                foreach (var p in _workflow.GetAllQualifiedPqrs())
                {
                    if (p == null || string.IsNullOrWhiteSpace(p.PqrNo)) continue;
                    _pqrPwpsIndex[p.PqrNo.Trim()] = p.PwpsNo;
                    _pqrIdIndex[p.PqrNo.Trim()] = p.Id;
                }
            }
            catch
            {
                // 评定库不可用时忽略：级联退化，用户仍可手工填写
            }
        }

        // ============================ 网格刷新与选中 ============================

        private WeldDataModel SelectedWeld
        {
            get { return WeldGrid.SelectedItem as WeldDataModel; }
        }

        private WeldingDataModel SelectedWelding
        {
            get { return WeldingGrid.SelectedItem as WeldingDataModel; }
        }

        private void RefreshWeldGrid()
        {
            var sel = SelectedWeld;
            WeldGrid.ItemsSource = null;
            WeldGrid.ItemsSource = _welds;
            // 2026-11-30：原来只按对象引用恢复选中，「保存焊缝」把对象换掉之后选中就丢了
            // （下次提交会当成新建）。补一层按编号找回，删除后找不到就真的不选。
            if (sel != null)
            {
                WeldGrid.SelectedItem = _welds.FirstOrDefault(x => ReferenceEquals(x, sel))
                                        ?? _welds.FirstOrDefault(x => x.WeldNo == sel.WeldNo);
            }
        }

        private void RefreshWeldingGrid()
        {
            // 明细表只显示**选中焊缝**的参数（2026-11-28 二改）。
            // 中间试过"未选焊缝时平铺全部焊道"，实际用起来两张表的选择关系对不上，
            // 用户看过后要求回到按焊缝过滤。
            var weld = SelectedWeld;
            WeldingGrid.ItemsSource = null;
            if (weld != null) WeldingGrid.ItemsSource = weld.WeldingDataList;
        }

        /// <summary>
        /// 找某条焊接参数所属的焊缝。
        ///
        /// <para>参数行自己带 <c>WeldNo</c>，但更可靠的是**对象引用反查** —— 明细表里的行
        /// 就是所属焊缝 <c>WeldingDataList</c> 里的同一批对象。编号匹配只作兜底，
        /// 避免手工构造的对象找不到归属。</para>
        /// </summary>
        private WeldDataModel FindOwnerOf(WeldingDataModel wd)
        {
            if (wd == null) return null;
            foreach (var w in _welds)
            {
                if (w.WeldingDataList != null && w.WeldingDataList.Contains(wd)) return w;
            }
            return _welds.FirstOrDefault(x => x.WeldNo == wd.WeldNo);
        }

        private void WeldGrid_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            var sel = SelectedWeld;
            if (sel == null)
            {
                // RefreshWeldGrid 会先把 ItemsSource 置 null 再赋回，中途也会走到这里。
                // 那不是用户取消选中，别借机清掉编辑目标（否则刷新一次就丢编辑态）。
                if (WeldGrid.ItemsSource == null) return;

                // 真取消选中（含载入换产品时集合被清空）：明细表只显示选中焊缝（2026-11-28 二改），
                // 这里随之清空；编辑态一并清掉 —— 否则下次点「焊缝数据...」仍把那条已不可见的
                // 行当编辑对象，提交时按 Id 覆盖它。
                _editingWeld = null;
                _activeWeld = null;
                _lastCommittedWelding = null;
                _editingWelding = null;
                RefreshWeldingGrid();
                return;
            }
            // 选中了列表里的焊缝 = 进入"编辑已有"上下文：新建时攒下的待应用节点图值作废，
            // 否则清掉选中后又"复活"到表单上（2026-11-30）
            ClearPendingNodePicture();
            _editingWeld = sel;
            _activeWeld = sel;
            _editingWelding = null;
            WriteWeldToUI(sel);
            RefreshWeldingGrid();
            // 该焊缝已有焊接数据：回写第一条，避免输入区被置空
            if (sel.WeldingDataList != null && sel.WeldingDataList.Count > 0)
            {
                WriteWeldingToUI(sel.WeldingDataList[0]);
            }
            else
            {
                ClearWeldingInput();
            }
            RefreshNodePreviewFromForm();
        }

        private void WeldingGrid_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_suppressCascade) return;
            var wd = SelectedWelding;
            if (wd == null) return;
            _editingWelding = wd;
            WriteWeldingToUI(wd);

            // 兜底：万一活动焊缝与选中行不是同一条（例如提交后 _activeWeld 被清、
            // 又保留着旧选中），按归属补齐 —— 否则参数窗标题与节点图预览会停在错的焊缝。
            // 正常流程（先选焊缝再选参数）下条件不成立。
            if (_activeWeld == null || _activeWeld.WeldNo != wd.WeldNo)
            {
                var owner = FindOwnerOf(wd);
                if (owner != null && !ReferenceEquals(_activeWeld, owner))
                {
                    _activeWeld = owner;
                    WriteWeldToUI(owner);
                    RefreshNodePreviewFromForm();
                }
            }
        }

        // ============================ 表单读写 ============================

        private WeldDataModel ReadWeldFromUI()
        {
            // 节点图两列不在表单里编辑（在预览区选），必须从当前对象带过来，
            // 否则点一次「保存焊缝」就把已选的型式和人工指定图清空。
            // **编辑中的那条优先** —— _activeWeld 可能停在别的焊缝上（2026-11-30 与
            // NodeTypeCombo_SelectionChanged 统一口径）。
            var nodeOwner = _editingWeld ?? _activeWeld;
            // 覆层两项只在勾了复合板时才算数：取消勾选即清空，别把禁用状态下残留的
            // 上一次覆层值（S30408 / 3）跟着写进库里 —— 那条焊缝其实是普通板。
            bool isClad = CladCheck.IsChecked == true;
            var w = new WeldDataModel
            {
                WeldNo = (WeldNoBox.Text ?? "").Trim(),
                Part = ComboText(PartCombo),
                Diameter = ParseDouble(DiameterBox.Text),
                Length = ParseDouble(LengthBox.Text),
                Material1 = (Material1Box.Text ?? "").Trim(),
                Material2 = (Material2Box.Text ?? "").Trim(),
                PlateThickness1 = ParseDouble(PlateThickness1Box.Text),
                PlateThickness2 = ParseDouble(PlateThickness2Box.Text),
                PipeThickness = ParseDouble(PipeThicknessBox.Text),
                FootHeight = ParseDouble(FootHeightBox.Text),
                TubeCount = ParseInt(TubeCountBox.Text),
                HeatTreatment = ComboText(HeatTreatmentCombo),
                RTRatio = NonDestructiveTestText.NormalizePart(ComboText(RTRatioCombo)),
                RTLevel = NonDestructiveTestText.NormalizePart(ComboText(RTLevelCombo)),
                UTRatio = NonDestructiveTestText.NormalizePart(ComboText(UTRatioCombo)),
                UTLevel = NonDestructiveTestText.NormalizePart(ComboText(UTLevelCombo)),
                MTRatio = NonDestructiveTestText.NormalizePart(ComboText(MTRatioCombo)),
                MTLevel = NonDestructiveTestText.NormalizePart(ComboText(MTLevelCombo)),
                PTRatio = NonDestructiveTestText.NormalizePart(ComboText(PTRatioCombo)),
                PTLevel = NonDestructiveTestText.NormalizePart(ComboText(PTLevelCombo)),
                IsolationLayer = YesNo(IsolationLayerCombo),
                CorrosionLayer = YesNo(CorrosionLayerCombo),
                ImpactTest = YesNo(ImpactTestCheck),
                IsCladPlate = isClad,
                CladGrade = isClad ? (CladGradeBox.Text ?? "").Trim() : "",
                CladThickness = isClad ? ParseDouble(CladThicknessBox.Text) : null,
                // 节点图两列不在表单里编辑（在预览区选），必须从当前对象带过来，
                // 否则点一次「保存焊缝」就把已选的型式和人工指定图清空
                NodePictureCode = nodeOwner != null ? nodeOwner.NodePictureCode : "",
                NodePicture = nodeOwner != null ? nodeOwner.NodePicture : ""
            };
            // 新建、还没进列表时在预览区选的型式和带入的图先存在字段里，这里落到对象上
            ApplyPendingNodePicture(w);

            // 型式码必须属于当前族（改了编号或复合板勾选后，旧码可能已无对应图片）
            string family = _workflow.GetNodePictureFamily(w);
            if (family.Length == 0 || string.IsNullOrEmpty(w.NodePictureCode))
            {
                if (family.Length == 0) w.NodePictureCode = "";
            }
            else
            {
                // 带上 IsCladPlate：普通码与 -CP 码不能混用（复合板选了普通码 → 参数会少覆层厚）
                var types = _workflow.GetNodePictureTypes(family, w.IsCladPlate);
                if (!types.Any(t => string.Equals(t.Code, w.NodePictureCode, StringComparison.OrdinalIgnoreCase)))
                {
                    w.NodePictureCode = "";
                }
            }
            return w;
        }

        private void WriteWeldToUI(WeldDataModel w)
        {
            if (w == null) { ClearWeldInput(); return; }
            WeldNoBox.Text = w.WeldNo ?? "";
            SetComboText(PartCombo, w.Part);
            DiameterBox.Text = Fmt(w.Diameter);
            LengthBox.Text = Fmt(w.Length);
            Material1Box.Text = w.Material1 ?? "";
            Material2Box.Text = w.Material2 ?? "";
            PlateThickness1Box.Text = Fmt(w.PlateThickness1);
            PlateThickness2Box.Text = Fmt(w.PlateThickness2);
            PipeThicknessBox.Text = Fmt(w.PipeThickness);
            FootHeightBox.Text = Fmt(w.FootHeight);
            TubeCountBox.Text = w.TubeCount.HasValue ? w.TubeCount.Value.ToString() : "";
            SetComboText(HeatTreatmentCombo, w.HeatTreatment);
            SetNdtToUI(RTRatioCombo, RTLevelCombo, w.RTRatio, w.RTLevel);
            SetNdtToUI(UTRatioCombo, UTLevelCombo, w.UTRatio, w.UTLevel);
            SetNdtToUI(MTRatioCombo, MTLevelCombo, w.MTRatio, w.MTLevel);
            SetNdtToUI(PTRatioCombo, PTLevelCombo, w.PTRatio, w.PTLevel);
            SetYesNo(IsolationLayerCombo, w.IsolationLayer);
            SetYesNo(CorrosionLayerCombo, w.CorrosionLayer);
            SetYesNo(ImpactTestCheck, w.ImpactTest);
            CladCheck.IsChecked = w.IsCladPlate;
            // 非复合板一律空：老库里可能留着 is_clad=0 但 clad_grade 有值的陈数据，
            // 原样显示会让人以为这条是复合板（框是灰的，值却看得见）。
            CladGradeBox.Text = w.IsCladPlate ? (w.CladGrade ?? "") : "";
            CladThicknessBox.Text = w.IsCladPlate ? Fmt(w.CladThickness) : "";
            SyncCladInputState();
        }

        private WeldingDataModel ReadWeldingFromUI()
        {
            return new WeldingDataModel
            {
                WeldNo = (WeldNoBox.Text ?? "").Trim(),
                Layer = (LayerBox.Text ?? "").Trim(),
                Pass = (PassBox.Text ?? "").Trim(),
                Method = MethodCode(),
                PQRNo = GetSelectedPqrNo(),
                WelderCode = ComboText(WelderCodeCombo),
                FillerBrand = ComboText(FillerBrandCombo),
                FillerSpec = (FillerSpecBox.Text ?? "").Trim(),
                FluxBrand = (FluxBrandBox.Text ?? "").Trim(),
                CurrentMin = (CurrentMinBox.Text ?? "").Trim(),
                CurrentMax = (CurrentMaxBox.Text ?? "").Trim(),
                VoltageMin = (VoltageMinBox.Text ?? "").Trim(),
                VoltageMax = (VoltageMaxBox.Text ?? "").Trim(),
                SpeedMin = (SpeedMinBox.Text ?? "").Trim(),
                SpeedMax = (SpeedMaxBox.Text ?? "").Trim(),
                TungstenDiameter = (TungstenDiameterBox.Text ?? "").Trim(),
                ShieldingGas = (ShieldingGasBox.Text ?? "").Trim(),
                GasFlow = (GasFlowBox.Text ?? "").Trim(),
                PowerPolarity = (PowerPolarityBox.Text ?? "").Trim(),
                CurrentBaseMin = (CurrentBaseMinBox.Text ?? "").Trim(),
                CurrentBaseMax = (CurrentBaseMaxBox.Text ?? "").Trim()
            };
        }

        private void WriteWeldingToUI(WeldingDataModel wd)
        {
            _suppressCascade = true;
            try
            {
                if (wd == null) { ClearWeldingInput(); return; }
                LayerBox.Text = wd.Layer ?? "";
                PassBox.Text = wd.Pass ?? "";

                // 焊接评定：表里存的是纯编号，直接作为下拉项显示
                PqrCombo.Items.Clear();
                if (!string.IsNullOrEmpty(wd.PQRNo))
                {
                    string pwpsNo;
                    _pqrPwpsIndex.TryGetValue(wd.PQRNo.Trim(), out pwpsNo);
                    int pqrId;
                    _pqrIdIndex.TryGetValue(wd.PQRNo.Trim(), out pqrId);
                    PqrCombo.Items.Add(new PqrChoice
                    {
                        PqrNo = wd.PQRNo.Trim(), PqrId = pqrId, PwpsNo = pwpsNo,
                        Source = "pqr", Display = wd.PQRNo.Trim()
                    });
                    PqrCombo.SelectedIndex = 0;
                }
                else
                {
                    PqrCombo.Text = "";
                }

                // 焊接方法：保留表中值；没有值时仍显示预设候选，不预选
                ResetMethodCandidates(wd.Method);

                // 焊材牌号
                FillerBrandCombo.Items.Clear();
                FillerBrandCombo.Text = wd.FillerBrand ?? "";

                SetComboText(WelderCodeCombo, wd.WelderCode);
                FillerSpecBox.Text = wd.FillerSpec ?? "";
                FluxBrandBox.Text = wd.FluxBrand ?? "";
                CurrentMinBox.Text = wd.CurrentMin ?? "";
                CurrentMaxBox.Text = wd.CurrentMax ?? "";
                VoltageMinBox.Text = wd.VoltageMin ?? "";
                VoltageMaxBox.Text = wd.VoltageMax ?? "";
                SpeedMinBox.Text = wd.SpeedMin ?? "";
                SpeedMaxBox.Text = wd.SpeedMax ?? "";
                TungstenDiameterBox.Text = wd.TungstenDiameter ?? "";
                ShieldingGasBox.Text = wd.ShieldingGas ?? "";
                GasFlowBox.Text = wd.GasFlow ?? "";
                PowerPolarityBox.Text = WpqTextNormalizer.CurrentType(wd.PowerPolarity);
                CurrentBaseMinBox.Text = wd.CurrentBaseMin ?? "";
                CurrentBaseMaxBox.Text = wd.CurrentBaseMax ?? "";
                _currentPqrProcesses = null;
                _currentMethodParams = null;
                // 回填的是「已存的那条焊道」，不是从评定里挑参数 —— 参数组没有对应行，清空候选，
                // 免得下拉里残留上一条的组、用户一选就把刚回填的值覆盖掉（2026-11-30）。
                _currentFillerParams = null;
                ParamGroupCombo.Items.Clear();
                ParamGroupCombo.SelectedIndex = -1;
                if (ParamGroupHint != null) ParamGroupHint.Text = "";
            }
            finally
            {
                _suppressCascade = false;
            }
        }

        private void ClearWeldInput()
        {
            WeldNoBox.Text = "";
            SetComboText(PartCombo, "");
            DiameterBox.Text = "";
            LengthBox.Text = "";
            Material1Box.Text = "";
            Material2Box.Text = "";
            PlateThickness1Box.Text = "";
            PlateThickness2Box.Text = "";
            PipeThicknessBox.Text = "";
            FootHeightBox.Text = "";
            TubeCountBox.Text = "";
            SetComboText(HeatTreatmentCombo, "");
            SetNdtToUI(RTRatioCombo, RTLevelCombo, "", "");
            SetNdtToUI(UTRatioCombo, UTLevelCombo, "", "");
            SetNdtToUI(MTRatioCombo, MTLevelCombo, "", "");
            SetNdtToUI(PTRatioCombo, PTLevelCombo, "", "");
            SetYesNo(IsolationLayerCombo, "");
            SetYesNo(CorrosionLayerCombo, "");
            SetYesNo(ImpactTestCheck, "");
            CladCheck.IsChecked = false;
            CladGradeBox.Text = "";
            CladThicknessBox.Text = "";
            SyncCladInputState();
        }

        // ============================ 复合板（覆层/基层）============================

        /// <summary>
        /// 勾选「复合板」后启用覆层/基层 4 个输入框，并把「材质1-2 / 板厚1-2」置灰
        /// （避免同一份数据两处填、导出时不知道该取哪套，2026-10-29）。
        /// </summary>
        private void CladCheck_Changed(object sender, RoutedEventArgs e)
        {
            SyncCladInputState();
            // 复合板会换掉码集（普通码 ↔ -CP 码），按**界面当前值**重判族并重建下拉。
            // 不再写 _activeWeld.IsCladPlate：保存时 ReadWeldFromUI 以勾选框为准。
            RefreshNodePreviewFromForm();
        }

        /// <summary>编号改了就重新判族（下拉只列该族可用的型式码）。</summary>
        private void WeldNoBox_LostFocus(object sender, RoutedEventArgs e)
        {
            // 直接按界面值重算：用 _activeWeld 会在"改号后还没提交"时拿旧编号判族
            RefreshNodePreviewFromForm();
        }

        private void SyncCladInputState()
        {
            bool clad = CladCheck.IsChecked == true;
            CladGradeBox.IsEnabled = clad;
            CladThicknessBox.IsEnabled = clad;

            if (!clad)
            {
                // 取消勾选 = 这条焊缝就是普通板，覆层两项没有意义：
                // 立刻清空（2026-11-30 用户口径），别留着灰框里的旧值让人以为还算数。
                // 只在真的非空时才赋值：TextChanged 会触发节点图防抖重算，白刷一次没必要。
                if (!string.IsNullOrEmpty(CladGradeBox.Text)) CladGradeBox.Text = "";
                if (!string.IsNullOrEmpty(CladThicknessBox.Text)) CladThicknessBox.Text = "";
                return;
            }

            StatusText.Text = "复合板：基层填「材质1 / 板厚1」（如 16MnIII / 16），覆层填本行右侧"
                + "（如 S30408 / 3）；推荐评定按基层判母材范围、按覆层厚度判附录D 覆层范围。";
        }

        /// <summary>勾选框 ↔ "是/否"（库里仍按「是/否」存，兼容历史数据与 NeedXxxLayer 判定）。</summary>
        private static string YesNo(CheckBox cb)
        {
            return cb != null && cb.IsChecked == true ? "是" : "否";
        }

        private static void SetYesNo(CheckBox cb, string value)
        {
            if (cb == null) return;
            string v = (value ?? "").Trim();
            cb.IsChecked = v == "是" || v == "1" || v.Equals("true", StringComparison.OrdinalIgnoreCase);
        }

        private void ClearWeldingInput()
        {
            LayerBox.Text = "";
            PassBox.Text = "";
            ResetMethodCandidates();
            FillerBrandCombo.Items.Clear();
            FillerBrandCombo.Text = "";
            PqrCombo.Items.Clear();
            PqrCombo.Text = "";
            _currentPqrProcesses = null;
            _currentMethodParams = null;
            ClearWeldingParamInputs();
            WelderCodeCombo.Items.Clear();
            WelderCodeCombo.Text = "";
        }

        /// <summary>清空焊接参数输入区。keepFillerList=true 时保留焊材下拉项（选方法后保留候选）。</summary>
        private void ClearWeldingParamInputs(bool keepFillerList = false)
        {
            if (!keepFillerList) FillerBrandCombo.Items.Clear();
            FillerBrandCombo.Text = "";
            FillerSpecBox.Text = "";
            FluxBrandBox.Text = "";
            CurrentMinBox.Text = "";
            CurrentMaxBox.Text = "";
            VoltageMinBox.Text = "";
            VoltageMaxBox.Text = "";
            SpeedMinBox.Text = "";
            SpeedMaxBox.Text = "";
            TungstenDiameterBox.Text = "";
            ShieldingGasBox.Text = "";
            GasFlowBox.Text = "";
            PowerPolarityBox.Text = "";
            CurrentBaseMinBox.Text = "";
            CurrentBaseMaxBox.Text = "";
            _currentMethodParams = null;
            _currentFillerParams = null;     // 参数组候选随焊材一起清（2026-11-30）
            if (ParamGroupCombo != null)
            {
                ParamGroupCombo.Items.Clear();
                ParamGroupCombo.SelectedIndex = -1;
            }
            if (ParamGroupHint != null) ParamGroupHint.Text = "";
        }

        /// <summary>重置焊接方法/评定候选列表（每次提交后调用，等待重新推荐）。</summary>
        private void ResetWeldingCandidates()
        {
            ResetMethodCandidates();
            PqrCombo.Items.Clear();
            PqrCombo.Text = "";
            FillerBrandCombo.Items.Clear();
            FillerBrandCombo.Text = "";
            _currentFillerParams = null;
            ParamGroupCombo.Items.Clear();
            ParamGroupCombo.SelectedIndex = -1;
            if (ParamGroupHint != null) ParamGroupHint.Text = "";
        }

        // ============================ 列表操作按钮 ============================

        /// <summary>
        /// 添加数据：把输入区内容提交到列表（原版 btnAdd 的三态逻辑）。
        ///
        /// <summary>参数窗「添加数据」：提交后**留在窗口**，接着录下一条焊道（2026-11-29 恢复）。</summary>
        private void AddData_Click(object sender, RoutedEventArgs e)
        {
            CommitData(false);
        }

        /// <summary>参数窗「添加数据并关闭」：提交后关窗回列表。</summary>
        private void AddDataAndClose_Click(object sender, RoutedEventArgs e)
        {
            CommitData(true);
        }

        /// <summary>
        /// 关掉两个输入窗（可能从另一个窗口跳转而来，两个都收掉才回到列表）。
        ///
        /// <para>2026-11-27 二次调整：<b>真正 Close，不再 Hide</b>。原先拦 Closing 改 Hide，
        /// 结果是「点 × 窗口还在、里面的旧内容一直留着」，看起来像关闭按钮失效；
        /// 而且关掉后再 ShowDialog 会抛「窗口已关闭」，只能靠字段常驻硬撑。
        /// 现在关掉即释放，字段由 <c>Closed</c> 回调置空，下次打开在
        /// <see cref="EnsureInputWindows"/> 里重建 —— 状态干净。</para>
        /// </summary>
        private void CloseInputDialogs()
        {
            var pw = _paramWindow;
            var ww = _weldWindow;
            _paramWindow = null;
            _weldWindow = null;
            if (pw != null) pw.Close();
            if (ww != null) ww.Close();
        }

        /// <summary>
        /// 提交输入区内容（原版 btnAdd 的三态逻辑）。
        ///
        /// <para><paramref name="closeAfter"/> = true 时提交完关掉两个窗口回列表；
        /// false 时留在窗口里继续录 —— 这是 2026-11-29 补的「连续录入」：一条焊缝往往有
        /// 好几条焊道，参数大半相同，原先每提交一条就要关窗重开、重填编号，非常别扭。</para>
        ///
        /// <para>留在窗口时：焊缝区**不清空**、当前焊缝仍是上下文，只清焊道区并把刚提交的那条
        /// 回填成下一条的模板（层数保留、道数 +1、参数照抄），用户改几格就能接着提交。</para>
        /// </summary>
        private void CommitData(bool closeAfter)
        {
            if (string.IsNullOrWhiteSpace(WeldNoBox.Text))
            {
                MessageBox.Show("请输入焊缝编号。", "提示", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            // 优先：正在修改某条焊接参数明细 → 更新该条
            if (_editingWelding != null)
            {
                var owner = _welds.FirstOrDefault(x => x.WeldingDataList.Contains(_editingWelding));
                WeldingDataModel wdNew = null;
                if (owner != null)
                {
                    wdNew = ReadWeldingFromUI();
                    wdNew.WeldNo = owner.WeldNo;
                    int wi = owner.WeldingDataList.IndexOf(_editingWelding);
                    owner.WeldingDataList[wi] = wdNew;
                    MarkDirty();
                }
                _editingWelding = null;
                _lastCommittedWelding = wdNew;
                RefreshWeldingGrid();
                ClearWeldingInput();
                ResetWeldingCandidates();
                if (closeAfter)
                {
                    CloseInputDialogs();
                    return;
                }
                PrepareNextWelding(wdNew, owner);
                return;
            }

            // 其次：正在修改某条焊缝 → 整块提交并清空
            if (_editingWeld != null)
            {
                var w = ReadWeldFromUI();
                if (!string.IsNullOrEmpty(LayerBox.Text) || !string.IsNullOrEmpty(PassBox.Text)
                    || !string.IsNullOrWhiteSpace(ComboText(MethodCombo)))
                {
                    var wd = ReadWeldingFromUI();
                    wd.WeldNo = w.WeldNo;
                    _editingWeld.WeldingDataList.Add(wd);
                }
                w.Id = _editingWeld.Id;
                w.WeldingDataList = _editingWeld.WeldingDataList;
                int idx = _welds.IndexOf(_editingWeld);
                if (idx >= 0) _welds[idx] = w;
                MarkDirty();
                _editingWeld = null;
                // 2026-11-29：提交后仍把这条焊缝留在上下文里（原来清 null），
                // 否则「添加数据」留在窗口继续录时，下一次提交会找不到归属焊缝。
                _activeWeld = w;
                _lastCommittedWelding = w.WeldingDataList.Count > 0
                    ? w.WeldingDataList[w.WeldingDataList.Count - 1]
                    : null;
                ClearPendingNodePicture();     // 值已在 ReadWeldFromUI 里落到 w 上
                RefreshWeldGrid();
                RefreshWeldingGrid();
                ClearWeldingInput();
                ResetWeldingCandidates();
                if (closeAfter)
                {
                    CloseInputDialogs();
                    return;
                }
                // 留在窗口：焊缝区保留（用户是在参数窗连续录焊道）
                PrepareNextWelding(_lastCommittedWelding, w);
                return;
            }

            // 新增/追加模式：一条焊缝可连续挂多条焊接数据
            string weldNo = (WeldNoBox.Text ?? "").Trim();
            bool switchWeld = (_activeWeld == null) || (_activeWeld.WeldNo != weldNo);
            if (switchWeld)
            {
                var w = ReadWeldFromUI();
                var existing = _welds.FirstOrDefault(x => x.WeldNo == weldNo);
                if (existing != null)
                {
                    // 原来逐字段抄，漏了复合板三项和节点图两列 —— 同号重建时覆层/图会被静默丢掉
                    CopyWeldFields(w, existing);
                    _activeWeld = existing;
                    MarkDirty();
                }
                else
                {
                    _welds.Add(w);
                    _activeWeld = w;
                    MarkDirty();
                }
            }

            WeldingDataModel added = null;
            if (!string.IsNullOrEmpty(LayerBox.Text) || !string.IsNullOrEmpty(PassBox.Text)
                || !string.IsNullOrWhiteSpace(ComboText(MethodCombo)))
            {
                var wd = ReadWeldingFromUI();
                wd.WeldNo = weldNo;
                _activeWeld.WeldingDataList.Add(wd);
                added = wd;
                MarkDirty();
            }
            else if (switchWeld)
            {
                MessageBox.Show("焊缝已建立，但还没有焊接数据。可再点「焊接参数...」补充焊道。",
                    "提示", MessageBoxButton.OK, MessageBoxImage.Information);
            }

            ClearPendingNodePicture();     // 值已在 ReadWeldFromUI 里落到新对象上
            RefreshWeldGrid();
            RefreshWeldingGrid();
            // 焊缝区保留（便于连续录入下一条焊道），焊接数据区清空
            ClearWeldingInput();
            ResetWeldingCandidates();
            // 界面此时就是提交后的值，统一按表单重刷（不再传 _activeWeld 快照）
            RefreshNodePreviewFromForm();

            if (closeAfter)
            {
                CloseInputDialogs();
                return;
            }

            // 留在窗口：把刚提交的这条当模板填回去（层/材质/参数照抄，道数 +1）
            if (added != null)
            {
                _lastCommittedWelding = added;
                PrepareNextWelding(added, _activeWeld);
            }
        }

        /// <summary>
        /// 连续录入的「接着上一条填」：把刚提交的焊道复制一份填回焊道区，道数 +1。
        ///
        /// <para>现场一条焊缝的多条焊道往往只在层/道和个别参数上有差别，全清空重填很费事。
        /// 这里保留层数、焊材、电流电压速度、气体等，只把<b>道数 +1</b>（原值不是整数就留空），
        /// 光标停在道数框上，改两格就能提交下一条。要彻底清空用「清除焊接数据」。</para>
        /// </summary>
        private void PrepareNextWelding(WeldingDataModel template, WeldDataModel owner)
        {
            _editingWelding = null;
            if (owner != null)
            {
                _activeWeld = owner;
                // 窗口可能是重建出来的（控件空白），焊缝区先补齐，否则提交时校验编号会失败
                if (string.IsNullOrWhiteSpace(WeldNoBox.Text)) WriteWeldToUI(owner);
            }
            if (template == null) return;

            var next = CopyWelding(template);
            next.Pass = NextPass(template.Pass);
            WriteWeldingToUI(next);
            _editingWelding = null;   // 仍是「新增」语义，提交时走追加/更新第一条焊道

            if (PassBox != null)
            {
                PassBox.Focus();
                PassBox.SelectAll();
            }
            if (StatusText != null)
            {
                StatusText.Text = string.Format("已添加焊道（层 {0} / 道 {1}），已按上一条填好下一条模板，改完再点「添加数据」。",
                    next.Layer, template.Pass);
            }
        }

        /// <summary>删除选中：焊接参数明细优先，否则删除焊缝。</summary>
        private void DeleteSelected_Click(object sender, RoutedEventArgs e)
        {
            var wd = SelectedWelding;
            if (wd != null)
            {
                // 归属按对象反查（2026-11-28）：不再要求先选焊缝 —— 用户删的就是眼前这一行，
                // 它自己知道属于谁。表格选中与焊缝选中不同步时也不会删错。
                var selWeld = FindOwnerOf(wd);
                if (selWeld == null)
                {
                    MessageBox.Show("找不到该焊接参数所属的焊缝，请重新选择要删除的行。",
                        "提示", MessageBoxButton.OK, MessageBoxImage.Warning);
                    return;
                }
                if (MessageBox.Show("确定删除该条焊接参数明细吗？", "确认删除",
                        MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes)
                {
                    return;
                }
                selWeld.WeldingDataList.Remove(wd);
                MarkDirty();
                _currentMethodParams = null;
                RefreshWeldingGrid();
                return;
            }

            var weld = SelectedWeld;
            if (weld == null)
            {
                MessageBox.Show("请先选择要删除的焊缝。", "提示", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
            if (MessageBox.Show("确定删除该条焊缝及其全部焊接数据吗？", "确认删除",
                    MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes)
            {
                return;
            }
            _welds.Remove(weld);
            MarkDirty();
            _editingWeld = null;
            if (ReferenceEquals(_activeWeld, weld)) _activeWeld = null;
            RefreshWeldGrid();
            RefreshWeldingGrid();
        }

        private void MoveWeldUp_Click(object sender, RoutedEventArgs e) { MoveWeld(-1); }
        private void MoveWeldDown_Click(object sender, RoutedEventArgs e) { MoveWeld(1); }
        private void MoveWeldingUp_Click(object sender, RoutedEventArgs e) { MoveWelding(-1); }
        private void MoveWeldingDown_Click(object sender, RoutedEventArgs e) { MoveWelding(1); }

        private void MoveWeld(int direction)
        {
            var sel = SelectedWeld;
            if (sel == null) return;
            int idx = _welds.IndexOf(sel);
            if (idx < 0) return;
            int ni = idx + direction;
            if (ni < 0 || ni >= _welds.Count) return;
            _welds.RemoveAt(idx);
            _welds.Insert(ni, sel);
            MarkDirty();
            RefreshWeldGrid();
            WeldGrid.SelectedItem = sel;
        }

        private void MoveWelding(int direction)
        {
            var wd = SelectedWelding;
            if (wd == null) return;

            // 用「对象在所属焊缝子列表里的下标」，不用 WeldingGrid.SelectedIndex ——
            // 表格下标只在「当前显示的正好是这条焊缝」时才等于列表下标，用对象下标任何时候都对（2026-11-28）。
            var owner = FindOwnerOf(wd);
            if (owner == null) return;
            var list = owner.WeldingDataList;
            int idx = list.IndexOf(wd);
            if (idx < 0) return;
            int ni = idx + direction;
            if (ni < 0 || ni >= list.Count) return;

            list.RemoveAt(idx);
            list.Insert(ni, wd);
            MarkDirty();
            RefreshWeldingGrid();
            WeldingGrid.SelectedItem = wd;   // 按对象恢复选中（反射重建 ItemsSource 后按对象最稳）
        }

        /// <summary>
        /// 复制选中的焊接参数明细，插入到该行下方。
        ///
        /// <para>只要选中参数行就能复制（2026-11-28 用户口径）：参数行本身已经带着焊缝编号，
        /// 归属靠 <see cref="FindOwnerOf"/> 反查即可，不必再要求先在焊缝列表里点一行。
        /// 原先强制两步选，是因为只判两个选中项非空时会拿错焊缝、把复制行插到别处；
        /// 现在改成按对象反查，条件自然消失。</para>
        /// </summary>
        private void CopyWelding_Click(object sender, RoutedEventArgs e)
        {
            var wd = SelectedWelding;
            if (wd == null)
            {
                MessageBox.Show("请先选中要复制的焊接参数行。", "提示", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            var owner = FindOwnerOf(wd);
            int idx = owner == null ? -1 : owner.WeldingDataList.IndexOf(wd);
            if (idx < 0)
            {
                MessageBox.Show("找不到该焊接参数所属的焊缝，请重新选择要复制的行。",
                    "提示", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            var copy = CopyWelding(wd);
            owner.WeldingDataList.Insert(idx + 1, copy);
            MarkDirty();
            RefreshWeldingGrid();
            WeldingGrid.SelectedItem = copy;
        }

        private static WeldingDataModel CopyWelding(WeldingDataModel s)
        {
            return new WeldingDataModel
            {
                WeldNo = s.WeldNo,
                Layer = s.Layer,
                Pass = s.Pass,
                Method = s.Method,
                PQRNo = s.PQRNo,
                WelderCode = s.WelderCode,
                FillerBrand = s.FillerBrand,
                FillerSpec = s.FillerSpec,
                FluxBrand = s.FluxBrand,
                CurrentMin = s.CurrentMin,
                CurrentMax = s.CurrentMax,
                VoltageMin = s.VoltageMin,
                VoltageMax = s.VoltageMax,
                SpeedMin = s.SpeedMin,
                SpeedMax = s.SpeedMax,
                TungstenDiameter = s.TungstenDiameter,
                ShieldingGas = s.ShieldingGas,
                GasFlow = s.GasFlow,
                PowerPolarity = s.PowerPolarity,
                CurrentBaseMin = s.CurrentBaseMin,
                CurrentBaseMax = s.CurrentBaseMax
            };
        }

        /// <summary>
        /// 窗口内「清除焊缝输入」：清空表单**并放弃当前编辑目标**，等于从零开始新建一条焊缝。
        ///
        /// <para>2026-11-29 删除表格上方的「＋ 新增焊缝」后，这里就是唯一的「新建」入口，
        /// 因此必须连带清 <c>_editingWeld</c>：只清控件的话提交仍会走「整块重写」分支，
        /// 把用户选中的那条焊缝（<c>_welds[idx] = w</c>）连同 ID 一起改掉 —— 新建变成覆盖。</para>
        /// </summary>
        private void ClearWeldInput_Click(object sender, RoutedEventArgs e)
        {
            _editingWeld = null;
            _activeWeld = null;
            _editingWelding = null;
            _lastCommittedWelding = null;
            ClearPendingNodePicture();
            WeldGrid.SelectedItem = null;
            ClearWeldInput();
            ClearWeldingInput();
            RefreshNodeTypeCombo(null);
            ShowNodePreview(null);
        }

        /// <summary>
        /// 窗口内「清除焊接数据」：清焊道区并放弃当前焊道，提交时走「追加」而不是覆盖该行。
        /// 焊缝区（编号/材质）保留 —— 清焊道通常是为了给同一条焊缝接着录下一道。
        /// </summary>
        private void ClearWeldingInput_Click(object sender, RoutedEventArgs e)
        {
            _editingWelding = null;
            _lastCommittedWelding = null;
            WeldingGrid.SelectedItem = null;
            ClearWeldingInput();
            ResetWeldingCandidates();
        }

        // ============================ 两个输入窗的开关 ============================
        // 真窗口 + 模态：ShowDialog 挡住主界面，与过程卡各输入窗一致。
        //
        // 关闭语义（2026-11-27 二次调整）：
        //   「关闭」按钮 / 标题栏 ×  → 真 Close，字段由 Closed 回调置空，下次打开重建（见 CloseInputDialogs）。
        //   「转到焊接参数」/「← 焊缝数据」→ Hide（只是切过去看一眼，两边内容都要留着）。
        //
        // 互跳不在事件里嵌套 ShowDialog（两个模态循环套在一起容易出怪状态）：
        // 事件只记下目标窗口并 Hide 当前窗口，ShowDialog 返回后由 RunInputDialogs 的循环打开下一个。

        /// <summary>
        /// 顶部「焊缝数据...」：表格里有选中行就是编辑那条，没选中行就是从零新建。
        ///
        /// <para>2026-11-29 删掉表格上方的「＋ 新增焊缝」后，两个语义合并到这一个入口 ——
        /// 判据只有 <c>_editingWeld</c>（由焊缝表选中驱动，取消选中即清 null）。
        /// 未选中时不动输入区：窗口是关着才可能点到这，里面残留的只可能是上次填的一半内容，
        /// 提交时因 <c>_editingWeld == null</c> 走新增分支，不会覆盖任何已有行。</para>
        /// </summary>
        private void OpenWeldDialog_Click(object sender, RoutedEventArgs e)
        {
            // 窗口已改成「关闭即释放、下次重建」：新实例的控件是空的，
            // 这里把当前编辑对象写回去，否则出现「表里选着一条、窗口却空白」，
            // 用户以为没选中而重新填，提交时把原数据盖掉。
            if (_editingWeld != null) WriteWeldToUI(_editingWeld);

            // 预览区在弹窗里，重建后是空的 —— 打开前按当前对象刷一次型式下拉与图片，
            // 否则用户看到「填写焊缝后显示节点图」以为这条没图（2026-11-30）。
            EnsureInputWindows();
            // 预览区在弹窗里，重建后是空的 —— 打开前按**界面当前值**刷一次型式下拉与图片
            // （界面刚才是 _editingWeld 回填的，等价于那条焊缝；新建时为空）。
            RefreshNodePreviewFromForm();

            RunInputDialogs(InputDialogKind.Weld);
        }

        private void OpenParamDialog_Click(object sender, RoutedEventArgs e)
        {
            SyncWeldContextForParam();
            if (_editingWelding != null) WriteWeldingToUI(_editingWelding);
            RunInputDialogs(InputDialogKind.Param);
        }

        /// <summary>
        /// 打开参数窗前把「归属焊缝」补进焊缝区。
        ///
        /// <para>窗口是「关闭即释放、下次重建」的，重建出来的控件是空的。若不清这一点，
        /// 在参数窗点「添加数据」时第一道校验是「请输入焊缝编号」—— 用户明明选中了焊缝，
        /// 却被要求再填一次编号（2026-11-29 连续录入时最典型）。</para>
        /// </summary>
        private void SyncWeldContextForParam()
        {
            var w = _activeWeld ?? _editingWeld ?? SelectedWeld;
            if (w == null) return;
            if (_activeWeld == null) _activeWeld = w;
            if (string.IsNullOrWhiteSpace(WeldNoBox.Text)) WriteWeldToUI(w);
        }

        /// <summary>模态打开输入窗；若窗口内点了「转到另一个」，循环接着打开目标窗口。</summary>
        private void RunInputDialogs(InputDialogKind start)
        {
            var kind = start;
            while (kind != InputDialogKind.None)
            {
                // 每轮都保证窗口存在：窗口现在是「关闭即释放、字段置 null」，
                // 互跳目标可能刚被上一轮关掉，不重建就会拿到 null。
                EnsureInputWindows();
                Window win = kind == InputDialogKind.Weld ? (Window)_weldWindow : _paramWindow;
                if (win.IsVisible)
                {
                    win.Activate();
                    return;
                }

                if (win.Owner == null) win.Owner = Window.GetWindow(this);
                _nextInputDialog = InputDialogKind.None;
                win.ShowDialog();
                kind = _nextInputDialog;
            }
        }

        // 两个窗口直接互跳：内容留在各自输入框里，切换不丢数据。
        private void GotoParamDialog_Click(object sender, RoutedEventArgs e)
        {
            _nextInputDialog = InputDialogKind.Param;
            _weldWindow.Hide();
        }

        private void GotoWeldDialog_Click(object sender, RoutedEventArgs e)
        {
            _nextInputDialog = InputDialogKind.Weld;
            _paramWindow.Hide();
        }

        // ============================ 窗口内移动 / 复制（已删除，2026-11-30） ============================
        // 原来两个窗各有一组：焊缝窗 上移/下移/复制为新焊缝，参数窗 上移/下移/复制上一条。
        // 删掉的理由：窗口是模态的，移动改的是**看不见的列表顺序**，点完没有任何反馈；
        // 主界面工具条本来就有 焊缝↑↓ / 明细↑↓ / 复制明细，在那里做才看得见结果。
        // 连续录入的「照抄上一条」也不用单独一颗按钮 —— 「添加数据」提交后会自动按上一条
        // 回填模板（PrepareNextWelding，道数 +1）。

        /// <summary>
        /// 下一条焊道的道数：纯数字就 +1（"3" → "4"），否则留空让用户自己填。
        /// 不猜"3-4"这类区间写法 —— 猜错比留空更麻烦。
        /// </summary>
        private static string NextPass(string current)
        {
            int pass;
            return int.TryParse((current ?? string.Empty).Trim(), out pass)
                ? (pass + 1).ToString()
                : string.Empty;
        }


        // ============================ 双击行（2026-11-27） ============================
        // 原先这里还有 AddWeldRow_Click / AddWeldingRow_Click 两颗「＋ 新增」按钮的处理，
        // 2026-11-29 按反馈删除：它们与顶部「焊缝数据... / 焊接参数...」是同一件事的两个入口，
        // 未选中行时行为完全一致。「从零开始」的能力移到窗口内的「清除焊缝输入 / 清除焊接数据」，
        // 由这两个按钮连带清掉编辑态（见 ClearWeldInput_Click）。

        /// <summary>
        /// 点表格空白处取消选中（2026-11-29）。
        ///
        /// <para>表格是 <c>SelectionMode=Single</c>，WPF 下没有任何鼠标操作能把选中清掉
        /// （Ctrl+点击在 Single 模式同样不生效），而"没有选中行"正是主界面表达"我要新建"的
        /// 唯一方式（见 <see cref="OpenWeldDialog_Click"/>）。这里补上：落点不在数据行上就清选中。</para>
        ///
        /// <para>列头要放过 —— 那是点排序的地方，排序时顺手清掉选中会让人丢掉正在看的那行；
        /// 滚动条同理。</para>
        /// </summary>
        private void WeldGrid_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (!IsGridBackgroundHit(e.OriginalSource)) return;
            WeldGrid.SelectedItem = null;
        }

        /// <summary>按 Esc 取消选中（桌面习惯）。ReadOnly 表格没有编辑态，Esc 不会先被单元格吃掉。</summary>
        private void WeldGrid_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key != Key.Escape || WeldGrid.SelectedItem == null) return;
            WeldGrid.SelectedItem = null;
            e.Handled = true;
        }

        /// <summary>
        /// 落点是不是表格的空白底色 —— 数据行、列头、滚动条都算"有东西"，返回 false。
        /// </summary>
        private static bool IsGridBackgroundHit(object source)
        {
            var d = source as DependencyObject;
            while (d != null)
            {
                if (d is DataGridRow) return false;
                if (d is System.Windows.Controls.Primitives.DataGridColumnHeader) return false;   // 点列头 = 排序，不动选中
                if (d is System.Windows.Controls.Primitives.ScrollBar) return false;
                if (d is DataGrid) return true;
                d = (d is Visual || d is System.Windows.Media.Media3D.Visual3D)
                    ? VisualTreeHelper.GetParent(d)
                    : LogicalTreeHelper.GetParent(d);
            }
            return false;
        }

        /// <summary>双击焊缝行：进入该焊缝的编辑上下文，直接打开「焊缝数据」窗。</summary>
        private void WeldGrid_MouseDoubleClick(object sender, MouseButtonEventArgs e)
        {
            if (!IsDataRowHit(e.OriginalSource)) return;
            if (SelectedWeld == null) return;

            // 该行本来就选中时 SelectionChanged 不会再触发（例如刚关闭过窗口），
            // 于是控件可能是空的 —— 显式跑一遍选中逻辑，保证 _editingWeld 与表单一致。
            WeldGrid_SelectionChanged(WeldGrid, null);
            RunInputDialogs(InputDialogKind.Weld);
        }

        /// <summary>双击明细行：选中时已回填，直接打开「焊接参数」窗。</summary>
        private void WeldingGrid_MouseDoubleClick(object sender, MouseButtonEventArgs e)
        {
            if (!IsDataRowHit(e.OriginalSource)) return;
            var wd = SelectedWelding;
            if (wd == null) return;

            // 直接双击第二张表时，焊缝表可能从没选中过 → 按编号补上活动焊缝与焊缝输入区，
            // 否则「焊接参数」窗标题的“当前焊缝”是空的、节点图预览也不对。
            // 刻意不动 WeldGrid.SelectedItem：那会触发焊缝表 SelectionChanged，
            // 把 _editingWelding 改成该焊缝的第一条焊道，双击哪条就改了哪条。
            // 重复双击同一行时 SelectionChanged 不再触发，_editingWelding 需显式补上，
            // 否则提交会走「整条焊缝重写」分支而不是更新这条焊道。
            if (!ReferenceEquals(_editingWelding, wd))
            {
                _editingWelding = wd;
                WriteWeldingToUI(wd);
            }

            var owner = _welds.FirstOrDefault(x => x.WeldNo == wd.WeldNo);
            if (owner != null && !ReferenceEquals(_activeWeld, owner))
            {
                _activeWeld = owner;
                WriteWeldToUI(owner);
                RefreshNodePreviewFromForm();
            }
            SyncWeldContextForParam();
            RunInputDialogs(InputDialogKind.Param);
        }

        /// <summary>
        /// 双击命中的是不是数据行 —— 表头、空白区、滚动条都不算，避免在表格任意位置双击就弹窗。
        /// </summary>
        private static bool IsDataRowHit(object source)
        {
            var d = source as DependencyObject;
            while (d != null)
            {
                if (d is DataGridRow) return true;
                if (d is DataGrid) return false;      // 已到表格本体还没遇到行 = 点在表头/空白
                d = (d is Visual || d is System.Windows.Media.Media3D.Visual3D)
                    ? VisualTreeHelper.GetParent(d)
                    : LogicalTreeHelper.GetParent(d);
            }
            return false;
        }

        /// <summary>
        /// 页面被换掉时释放两个窗口（关掉即释放，字段由 Closed 回调置空）。
        /// </summary>
        private void WeldingView_Unloaded(object sender, RoutedEventArgs e)
        {
            CloseInputDialogs();
        }

        // ============================ 三级级联（评定 → 方法 → 焊材 → 参数） ============================

        /// <summary>
        /// 重建方法下拉：始终放入预设候选，再有 <paramref name="select"/> 时选中它。
        /// select 为空只显示候选、不预选（这样「用户没选」才能被推荐逻辑识别）。
        /// </summary>
        private void ResetMethodCandidates(string select = null)
        {
            MethodCombo.Items.Clear();
            // 候选与评定模块同源（welding_methods，显示「名称 (缩写)」），不再用写死的四个缩写
            foreach (var m in _workflow.GetMethodChoices())
                MethodCombo.Items.Add(m);

            if (!string.IsNullOrWhiteSpace(select))
            {
                SelectMethodByAnyName(select);
            }
            else
            {
                MethodCombo.SelectedIndex = -1;
                MethodCombo.Text = "";
            }
        }

        /// <summary>
        /// 下拉当前值的「缩写」形态，供存库、评定查询与焊工代号筛选使用
        /// （下拉显示的是「名称 (缩写)」，直接当值传下去会污染库与条件）。
        /// </summary>
        private string MethodCode()
        {
            return MethodKey(ComboText(MethodCombo));
        }

        /// <summary>方法比较键：把「名称 (缩写)」/ 缩写 / 中文名统一成缩写再比。</summary>
        private string MethodKey(string text)
        {
            return Table5SpecialFactorValidator.GetAbbreviation(_workflow.ResolveMethodName(text));
        }

        /// <summary>在现有候选里找与给定写法等价的那一项；找不到返回 null。</summary>
        private object FindMethodItem(string value)
        {
            if (string.IsNullOrWhiteSpace(value)) return null;
            string want = value.Trim();
            string wantKey = MethodKey(want);
            foreach (var item in MethodCombo.Items)
            {
                string text = item == null ? "" : item.ToString();
                if (string.Equals(text, want, StringComparison.OrdinalIgnoreCase)) return item;
                if (string.Equals(MethodKey(text), wantKey, StringComparison.OrdinalIgnoreCase)) return item;
            }
            return null;
        }

        /// <summary>
        /// 按写法选中方法：优先完全相同，其次按归一化后的缩写/中文名等价匹配；
        /// 都没有时把用户的值原样补进候选并选中（不丢用户输入）。
        /// </summary>
        private void SelectMethodByAnyName(string value)
        {
            if (string.IsNullOrWhiteSpace(value)) return;
            var hit = FindMethodItem(value);
            if (hit != null)
            {
                MethodCombo.SelectedItem = hit;
                return;
            }
            MethodCombo.Items.Add(value.Trim());
            MethodCombo.SelectedItem = value.Trim();
        }

        /// <summary>
        /// 取不到 pWPS 参数时**不要清空方法框**：推荐评定已经把方法预置进去了（如 SAW/SMAW），
        /// 一清空用户就得手打，且状态栏还写着"默认方法 X"自相矛盾（2026-10-28）。
        /// 做法：重建候选（含预设），保留当前文本并返回保留的值（空串表示本来就没选）。
        /// </summary>
        private string PreserveMethodCombo()
        {
            string keep = ComboText(MethodCombo);
            ResetMethodCandidates(keep);
            return keep;
        }

        /// <summary>
        /// 步骤1：选定焊接评定 → 取**该评定自己的**工艺参数（pqr_process）→ 填充焊接方法候选。
        /// 焊接方法是评定的条件，候选必须以评定为准；只有旧评定没有工艺参数行时，
        /// 才退回它关联的 pWPS（2026-11-17 用户纠正：原实现一律读 pWPS）。
        /// </summary>
        private void PqrCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_suppressCascade) return;
            var choice = PqrCombo.SelectedItem as PqrChoice;
            if (choice == null) return;

            _currentPqrProcesses = LoadParamRows(choice);
            _currentPqrHeader = _currentPqrProcesses.Count > 0 ? _workflow.GetPqrHeader(choice.PqrId) : null;
            if (_currentPqrProcesses.Count == 0)
            {
                string kept = PreserveMethodCombo();
                ClearWeldingParamInputs();
                StatusText.Text = string.Format(
                    "评定 {0} 没有工艺参数记录{1}；请先在「焊接评定管理 → PQR 管理」中补录工艺参数。",
                    choice.PqrNo, kept.Length > 0 ? "（方法沿用「" + kept + "」）" : "，无法自动带出方法与参数，请手工填写");
                return;
            }

            // 该评定下用到的全部焊接方法（去重）。★ 先记住当前方法文本再重建候选：
            // 重建会连 Text 一起清掉，否则"推荐带入的方法/用户已选的方法"在重建后就读不到了。
            string pre = ComboText(MethodCombo);
            ResetMethodCandidates(pre);
            foreach (var m in _currentPqrProcesses
                         .Select(p => Table5SpecialFactorValidator.GetAbbreviation((p.MethodName ?? "").Trim()))
                         .Where(m => m.Length > 0)
                         .Distinct())
            {
                // 下拉只显示缩写；与方法主数据里已有的等价项不重复加
                if (FindMethodItem(m) == null) MethodCombo.Items.Add(m);
            }

            // 已选/已预置的方法保持（即使评定里没有这个方法，也保留用户的选择）；
            // 否则清空选择，等待用户从候选里选
            if (pre.Length > 0)
            {
                SelectMethodByAnyName(pre);
                MethodCombo_SelectionChanged(MethodCombo, null);
            }
            else
            {
                // 评定选定后自动落到该评定的第一条方法 —— 不给默认值的话参数区会一直空着，
                // 用户以为"没有焊接参数"（2026-11-17 反馈）。多方法时用户再改选即可。
                string firstMethod = _currentPqrProcesses
                    .Select(p => Table5SpecialFactorValidator.GetAbbreviation((p.MethodName ?? "").Trim()))
                    .FirstOrDefault(m => m.Length > 0);
                if (!string.IsNullOrEmpty(firstMethod))
                {
                    SelectMethodByAnyName(firstMethod);
                    // 程序化改选项时 Text 未必已同步，显式再跑一次级联，确保焊材与参数一定带出
                    MethodCombo_SelectionChanged(MethodCombo, null);
                }
                else
                {
                    MethodCombo.SelectedIndex = -1;
                    MethodCombo.Text = "";
                    ClearWeldingParamInputs();
                }
            }
        }

        /// <summary>
        /// 取评定的工艺参数：优先 `pqr_process`，没有才退回关联 pWPS。
        ///
        /// <para>
        /// **`tts` 与 `pqr` 是同一张表的两条路**（2026-11-27 修正）：附录E 换热管-管板评定自
        /// 2026-11-12 起就存在 `pqr` 表（`is_tube_sheet=1`），查询结果只是沿用历史的 `Source="tts"`
        /// 标签，<c>RecordId</c> 就是 pqr 主键。原来只认 `Source="pqr"`，附录E 评定明明有
        /// `pqr_process` 行却被跳过，转而按 pWPS 编号去找 —— 而这类评定往往没有对应的 pWPS 记录，
        /// 结果就是「查到了评定，焊接参数却带不进来」。
        /// </para>
        /// <para>
        /// 附录F 螺柱焊（`stud`）不在此列：它的 <c>RecordId</c> 是螺柱焊表的主键，不是 pqr 主键。
        /// </para>
        /// </summary>
        private List<WeldParamRow> LoadParamRows(PqrChoice choice)
        {
            bool fromPqrTable = choice.PqrId > 0
                && (string.Equals(choice.Source, "pqr", StringComparison.OrdinalIgnoreCase)
                    || string.Equals(choice.Source, "tts", StringComparison.OrdinalIgnoreCase));
            if (fromPqrTable)
            {
                var own = _workflow.GetPqrProcesses(choice.PqrId)
                    .Select(WeldParamRow.From).ToList();
                if (own.Count > 0) return own;
            }

            if (string.IsNullOrWhiteSpace(choice.PwpsNo)) return new List<WeldParamRow>();
            return _workflow.GetPwpsProcesses(choice.PwpsNo)
                .Select(WeldParamRow.From).ToList();
        }

        /// <summary>步骤2：选定焊接方法 → 填充该评定+方法下的焊材候选，并自动生成焊工代号。</summary>
        private void MethodCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_suppressCascade) return;
            string method = ComboText(MethodCombo);
            if (method.Length == 0) return;
            if (_currentPqrProcesses == null || _currentPqrProcesses.Count == 0) return;

            // 下拉里是缩写（SMAW/SAW…），库里存的是中文名 → 先都归一到缩写再比
            string methodKey = Table5SpecialFactorValidator.GetAbbreviation(method);
            var methodParams = _currentPqrProcesses
                .Where(p => string.Equals(
                    Table5SpecialFactorValidator.GetAbbreviation((p.MethodName ?? "").Trim()),
                    methodKey, StringComparison.OrdinalIgnoreCase))
                .ToList();
            if (methodParams.Count == 0)
            {
                // 选了一个该评定没用过的方法：清掉上一方法的参数，免得张冠李戴
                FillerBrandCombo.Items.Clear();
                ClearWeldingParamInputs();
                StatusText.Text = "该评定的工艺参数里没有「" + method + "」，电流/电压等请手工填写。";
                return;
            }

            FillerBrandCombo.Items.Clear();
            foreach (var f in methodParams
                         .Select(p => (p.FillerGrade ?? "").Trim())
                         .Where(x => x.Length > 0)
                         .Distinct())
            {
                FillerBrandCombo.Items.Add(f);
            }

            // 清空参数（保留焊材候选），再记住当前方法对应的参数集合
            ClearWeldingParamInputs(keepFillerList: true);
            _currentMethodParams = methodParams;

            // 默认选中第一个牌号并立即回填参数，用户可改选或手工修改
            if (FillerBrandCombo.Items.Count > 0)
            {
                FillerBrandCombo.SelectedIndex = 0;
            }

            AutoGenerateWelderCode();
        }

        /// <summary>
        /// 步骤3：选定焊材牌号 → 列出该焊材下的全部工艺参数行，默认取第一行回填。
        ///
        /// <para>2026-11-30 改：原先这里是 `FirstOrDefault`，同方法同焊材有多行时（打底/填充/盖面
        /// 电流电压各不相同）只能拿到第一行，其余层的参数在焊接数据侧根本选不到。
        /// 现在多一行「参数组」下拉，把同组合的每一行都列出来。</para>
        /// </summary>
        private void FillerBrandCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_suppressCascade) return;
            if (_currentMethodParams == null || _currentMethodParams.Count == 0) return;
            string filler = ComboText(FillerBrandCombo);
            if (filler.Length == 0) return;

            _currentFillerParams = _currentMethodParams
                .Where(p => string.Equals((p.FillerGrade ?? "").Trim(), filler, StringComparison.OrdinalIgnoreCase))
                .ToList();
            BuildParamGroupCandidates();
        }

        /// <summary>步骤4：「参数组」选中某一行 → 用该行回填电流/电压/速度等。</summary>
        private void ParamGroupCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_suppressCascade) return;
            int i = ParamGroupCombo.SelectedIndex;
            if (_currentFillerParams == null || i < 0 || i >= _currentFillerParams.Count) return;
            FillWeldingParams(_currentFillerParams[i]);
        }

        /// <summary>
        /// 重建「参数组」候选并回填第一组。
        /// 候选与 <see cref="_currentFillerParams"/> 一一对应（按下标取行），所以这里不能用去重后的文本。
        /// </summary>
        private void BuildParamGroupCandidates()
        {
            if (ParamGroupCombo == null) return;

            _suppressCascade = true;
            try
            {
                ParamGroupCombo.Items.Clear();
                if (_currentFillerParams != null)
                {
                    for (int i = 0; i < _currentFillerParams.Count; i++)
                        ParamGroupCombo.Items.Add(ParamGroupText(_currentFillerParams[i], i));
                    ParamGroupCombo.SelectedIndex = _currentFillerParams.Count > 0 ? 0 : -1;
                }
                else
                {
                    ParamGroupCombo.SelectedIndex = -1;
                }
            }
            finally
            {
                _suppressCascade = false;
            }

            if (_currentFillerParams != null && _currentFillerParams.Count > 0)
            {
                FillWeldingParams(_currentFillerParams[0]);
                if (ParamGroupHint != null)
                    ParamGroupHint.Text = _currentFillerParams.Count > 1
                        ? string.Format("该焊材有 {0} 组参数，换层道请在这里选（会覆盖电流/电压/速度）", _currentFillerParams.Count)
                        : "该焊材只有 1 组参数（来自评定）";
            }
            else
            {
                // 该焊材在评定里查不到参数行：只清提示，不动参数区
                // （与改动前 `matched == null` 时什么都不做保持一致）。
                if (ParamGroupHint != null) ParamGroupHint.Text = "";
            }
        }

        /// <summary>参数组的下拉文本：层道 + 电流/电压/速度，让用户一眼看出这行是哪一层的规范。</summary>
        private static string ParamGroupText(WeldParamRow p, int index)
        {
            string layer = (p.Layer ?? "").Trim();
            string pass = (p.Pass ?? "").Trim();
            string where = (layer.Length == 0 && pass.Length == 0)
                ? "第" + (index + 1).ToString() + "组"
                : "层" + (layer.Length == 0 ? "-" : layer) + "/道" + (pass.Length == 0 ? "-" : pass);

            var bits = new List<string>();
            string cur = ParamRangeText(p.CurrentMin, p.CurrentMax, "A");
            string vol = ParamRangeText(p.VoltageMin, p.VoltageMax, "V");
            string spd = ParamRangeText(p.SpeedMin, p.SpeedMax, "mm/min");
            if (cur.Length > 0) bits.Add(cur);
            if (vol.Length > 0) bits.Add(vol);
            if (spd.Length > 0) bits.Add(spd);
            return bits.Count > 0 ? where + " · " + string.Join(" / ", bits) : where;
        }

        private static string ParamRangeText(double? min, double? max, string unit)
        {
            if (min.HasValue && max.HasValue)
                return min.Value.ToString("0.#") + "~" + max.Value.ToString("0.#") + unit;
            if (min.HasValue) return "≥" + min.Value.ToString("0.#") + unit;
            if (max.HasValue) return "≤" + max.Value.ToString("0.#") + unit;
            return "";
        }

        /// <summary>
        /// 把一条工艺参数（评定 pqr_process，旧评定退回 pWPS）回填到焊接参数输入区。
        /// 回填后各字段均为普通可编辑文本，允许用户手工修改（现场可能有微调）。
        /// 2026-11-17 与 pqr_process 对齐：基值直接取 `welding_current_base_min/max`，
        /// 不再按「电流 +100」仿真；电源极性统一按中文（直流反接），不带 DCEP/AC 后缀。
        /// 保护气体/气体流量：库里无对应列，保持用户已填内容不动（无来源可覆盖）。
        /// </summary>
        private void FillWeldingParams(WeldParamRow p)
        {
            _suppressCascade = true;
            try
            {
                FillerBrandCombo.Text = p.FillerGrade ?? "";
                FillerSpecBox.Text = p.FillerSpec ?? "";
                FluxBrandBox.Text = p.FluxGrade ?? "";
                CurrentMinBox.Text = Fmt(p.CurrentMin);
                CurrentMaxBox.Text = Fmt(p.CurrentMax);
                CurrentBaseMinBox.Text = Fmt(p.CurrentBaseMin);
                CurrentBaseMaxBox.Text = Fmt(p.CurrentBaseMax);
                VoltageMinBox.Text = Fmt(p.VoltageMin);
                VoltageMaxBox.Text = Fmt(p.VoltageMax);
                SpeedMinBox.Text = Fmt(p.SpeedMin);
                SpeedMaxBox.Text = Fmt(p.SpeedMax);
                TungstenDiameterBox.Text = Fmt(p.TungstenDiameter);
                PowerPolarityBox.Text = WpqTextNormalizer.CurrentType(p.CurrentType);

                // 保护气体 / 流量在评定表头（pqr.shielding_gas_*），不在 pqr_process 子表里。
                // 评定有值才覆盖；没有就保留用户已填的内容（旧评定这两栏常为空）。
                if (_currentPqrHeader != null)
                {
                    // 2026-11-27 用户口径：只带气体**种类**，不带配比。
                    // 评定里 Ar+8%CO2 这类写法带过来后，现场还得删一遍；配比另有出处。
                    string gas = (_currentPqrHeader.ShieldingGasType ?? "").Trim();
                    if (gas.Length > 0)
                    {
                        ShieldingGasBox.Text = gas;
                    }
                    // 流量 2026-11-27 改为文本（评定库里可能记的是「11-15」这种范围），
                    // 非空就原样带过来，不再按数值格式化。
                    string flow = (_currentPqrHeader.ShieldingGasFlow ?? "").Trim();
                    if (flow.Length > 0)
                    {
                        GasFlowBox.Text = flow;
                    }
                }
            }
            finally
            {
                _suppressCascade = false;
            }
        }

        // ============================ 评定推荐 / 焊工代号 ============================

        /// <summary>
        /// 推荐焊接评定（2026-10-29 改）：不再用焊接模块自己的简化判定，
        /// 而是把焊缝字段换算成条件、直接调「焊接评定管理 → 评定查询」那套查询
        /// （<c>WeldingWorkflowService.RecommendPqr</c> → <c>PqrApplicabilityService</c>），
        /// 命中的每一条就是可用评定，全部填进「焊接评定」下拉。
        /// </summary>
        private void RecommendPqr_Click(object sender, RoutedEventArgs e)
        {
            //焊缝数据
            var weld = ReadWeldFromUI();
            if (string.IsNullOrWhiteSpace(weld.WeldNo))
            {
                MessageBox.Show("请先输入焊缝编号。", "提示", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            try
            {
                // 用户选过方法就按用户的；没选才按焊缝推导（2026-11-17）
                // 下拉显示「名称 (缩写)」，查询条件要缩写（评定侧按名称/缩写都能归一）
                string selectedMethod = MethodCode();
                string methodForQuery = _workflow.ResolveMethodForRecommendation(selectedMethod, weld);
                var result = _workflow.RecommendPqr(weld, methodForQuery);

                if (result.Rows.Count == 0)
                {
                    string msg = "未查到覆盖该焊缝的焊接评定。\n\n" + result.ConditionSummary
                        + "\n\n扫描合格评定 " + result.ScannedCount + " 条。";
                    if (result.UnresolvedGrades.Count > 0)
                    {
                        msg += "\n\n以下牌号在母材库中查不到，请先在「焊接评定管理 → 母材」建档："
                             + string.Join("、", result.UnresolvedGrades);
                    }
                    msg += "\n\n可在「焊接评定管理 → 评定查询」用同样条件查看明细。";
                    // 复合板：别让用户以为必须新做评定 —— 基层普通对接 + 覆层第7章堆焊，两条现成的拼起来也算覆盖
                    if (weld.IsCladPlate)
                        msg += "\n\n" + WeldKit.Domain.Wpq.Rules.QualificationCalculator.CladPlateSplitRouteHint;
                    MessageBox.Show(msg, "提示", MessageBoxButton.OK, MessageBoxImage.Warning);
                    return;
                }

                // 填充「焊接评定」下拉（携带评定主键与 pWPS 编号以驱动级联：评定 → 方法 → 焊材 → 参数）
                _suppressCascade = true;
                try
                {
                    PqrCombo.Items.Clear();
                    foreach (var row in result.Rows)
                    {
                        string display = BuildPqrDisplay(row);
                        PqrCombo.Items.Add(new PqrChoice
                        {
                            PqrNo = row.RecordNo,
                            PqrId = row.RecordId,
                            PwpsNo = row.PwpsNo,
                            Source = row.Source,
                            Display = display
                        });
                    }
                }
                finally
                {
                    _suppressCascade = false;
                }

                if (PqrCombo.Items.Count == 0)
                {
                    MessageBox.Show("推荐结果缺少评定编号，无法选入。", "提示", MessageBoxButton.OK, MessageBoxImage.Warning);
                    return;
                }

                // 预置焊接方法（用户已选的优先；没选则用 DetermineMethod 推导值）——
                // **必须先写、再选中评定**：反过来的话，选中评定会立刻跑一次级联，
                // 把刚写进去的方法清掉（2026-10-28）
                string preMethod = methodForQuery;
                if (!string.IsNullOrWhiteSpace(preMethod))
                {
                    SelectMethodByAnyName(preMethod);
                }
                PqrCombo.SelectedIndex = 0;
                PqrCombo_SelectionChanged(PqrCombo, null);
                MethodCombo_SelectionChanged(MethodCombo, null);

                string shownMethod = ComboText(MethodCombo);
                StatusText.Text = shownMethod.Length > 0
                    ? "已推荐 " + result.Rows.Count + " 条可用评定（方法 " + shownMethod + "，"
                      + PqrApplicabilityService.EvalTypeName(WeldingWorkflowService.GetPqrEvalType(weld)) + "）。"
                    : "已推荐 " + result.Rows.Count + " 条可用评定；方法待 pWPS 带出，可手工填写。";

                if (result.UnresolvedGrades.Count > 0)
                {
                    MessageBox.Show("以下牌号在母材库中查不到，已按「不限」参与查询，请先在「焊接评定管理 → 母材」建档：\n"
                        + string.Join("、", result.UnresolvedGrades), "提示",
                        MessageBoxButton.OK, MessageBoxImage.Warning);
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show("推荐焊接评定出错：" + ex.Message, "错误", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        /// <summary>
        /// 「焊接评定」下拉的显示文案：`评定编号（母材1+母材2）`；附录E 换热管-管板评定加后缀区分。
        /// </summary>
        private static string BuildPqrDisplay(WeldKit.Application.Wpq.PqrApplicabilityRow row)
        {
            string m1 = row.BaseMetal1Grade ?? "";
            string m2 = row.BaseMetal2Grade ?? "";
            string metal = m1 + (string.IsNullOrEmpty(m2) ? "" : "+" + m2);
            string text = row.RecordNo;
            if (metal.Trim().Length > 0) text += "（" + metal + "）";
            if (row.Source == "tts") text += " [换热管-管板]";
            return text;
        }

        private void GenWelder_Click(object sender, RoutedEventArgs e)
        {
            var weld = ReadWeldFromUI();
            if (string.IsNullOrWhiteSpace(weld.WeldNo))
            {
                MessageBox.Show("请先输入焊缝编号。", "提示", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            try
            {
                string method = MethodCode();
                if (method.Length == 0) method = _workflow.DetermineMethod(weld);
                var diagnostics = new List<string>();
                var matched = _workflow.FilterWelderCodes(weld, method, diagnostics);

                if (matched.Count > 0)
                {
                    string code = matched[0];
                    WelderCodeCombo.Items.Clear();
                    foreach (var c in matched) WelderCodeCombo.Items.Add(c);
                    WelderCodeCombo.Text = code ?? "";
                    MessageBox.Show(string.Format("筛选到 {0} 个合格的焊工项目代号，已自动填入第一个：\n\n{1}",
                        matched.Count, string.Join("\n", matched)), "提示",
                        MessageBoxButton.OK, MessageBoxImage.Information);
                    StatusText.Text = "焊工代号 " + code + "；所需试件位置：" + WeldKit.Domain.Rules.WelderCodeMatcher.GetRequiredPosition(weld);
                }
                else
                {
                    string code = _workflow.BuildPendingWelderCode(weld, method);
                    MessageBox.Show("未筛选到合格的焊工项目代号。\n\n所需试件位置："
                        + WeldKit.Domain.Rules.WelderCodeMatcher.GetRequiredPosition(weld)
                        + "\n\n按 TSG Z6002 生成的待查代号：" + (code ?? "(无法生成)")
                        + "\n\n" + string.Join("\n", diagnostics.Take(10)),
                        "提示", MessageBoxButton.OK, MessageBoxImage.Warning);
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show("生成焊工代号出错：" + ex.Message, "错误", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        /// <summary>确定焊接方法后静默生成焊工代号（无需点按钮），用户可从下拉改选或手输。</summary>
        private void AutoGenerateWelderCode()
        {
            if (_suppressCascade) return;
            try
            {
                var weld = ReadWeldFromUI();
                if (string.IsNullOrEmpty(weld.WeldNo)) return;
                string method = MethodCode();
                if (method.Length == 0) method = _workflow.DetermineMethod(weld);

                var matched = _workflow.FilterWelderCodes(weld, method, new List<string>());

                WelderCodeCombo.Items.Clear();
                foreach (var c in matched) WelderCodeCombo.Items.Add(c);

                if (matched.Count > 0)
                {
                    WelderCodeCombo.SelectedIndex = 0;
                }
                else
                {
                    WelderCodeCombo.Text = _workflow.BuildPendingWelderCode(weld, method) ?? "";
                }
            }
            catch
            {
                // 自动生成失败则忽略，用户仍可手动点击生成
            }
        }

        // ============================ 节点图预览 ============================

        /// <summary>节点图目录（settings.ini 的 Welding.NodePictureDir，默认 %APPDATA%\WeldKit\JointDiagram）。</summary>
        private string NodePictureDir => _settings.Get(
            WeldKit.Application.Settings.AppSettingKeys.NodePictureDir,
            System.IO.Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                "WeldKit", WeldKit.Application.Settings.AppSettingKeys.NodePictureDirDefault));

        /// <summary>
        /// 新建、还没进列表时在预览区选的型式码（2026-11-30）。<c>null</c> = 用户没动过，跟推荐走；
        /// 提交/保存时由 <see cref="ApplyPendingNodePicture"/> 落到焊缝对象上。
        /// </summary>
        /// <remarks>
        /// 为什么要这个字段：预览区、型式下拉都是「先选再保存」的操作顺序，而保存前焊缝对象
        /// 还不存在（<c>_editingWeld</c> / <c>_activeWeld</c> 都是 null），原来选择直接被丢掉，
        /// 用户看到下拉弹回去。节点图本来就是焊缝数据的一部分，不能靠"先提交再回来选"。
        /// </remarks>
        private string _pendingNodeCode;

        /// <summary>新建未提交时「指定图…」选定的图（相对 JointDiagram 或绝对路径）。</summary>
        private string _pendingNodePicture;

        /// <summary>表单改动后延迟重算预览（共享盘读图慢，按键不能直接刷）。</summary>
        private DispatcherTimer _nodePreviewTimer;

        /// <summary>上一次成功加载的图片路径 —— 路径没变就不重读共享盘。</summary>
        private string _lastNodeImagePath;

        /// <summary>把待应用的节点图值写到新对象上 —— 只在这条焊缝还不在列表里时生效。</summary>
        private void ApplyPendingNodePicture(WeldDataModel w)
        {
            if (w == null || _editingWeld != null || _activeWeld != null) return;
            w.NodePictureCode = _pendingNodeCode ?? "";
            if (_pendingNodePicture != null) w.NodePicture = _pendingNodePicture;
        }

        /// <summary>
        /// 节点图的输入：**永远用界面上的当前值**，不是 <c>_editingWeld</c> / <c>_activeWeld</c> 那份快照。
        ///
        /// <para>那两个对象只是"打开弹窗时回填 / 上次提交时"的状态：用户在弹窗里把板厚从 14 改成 40、
        /// 把编号从 A1 改成 C1、勾上复合板，对象都不会跟着变。拿它们算推荐，等于用旧参数给新数据配图 ——
        /// 预览还停在 OV，等提交后才突然跳到 X，用户根本看不出为什么。</para>
        ///
        /// <para>只有两样东西从对象/字段补：<b>已选的节点图两列</b>（那是用户的选择，要保留）和
        /// <b>焊道列表</b>（钝边由焊接方法定，方法只存在于焊道里，表单上没有这个输入）。</para>
        /// </summary>
        private WeldDataModel CurrentNodeTarget()
        {
            if (string.IsNullOrWhiteSpace(WeldNoBox.Text)) return null;   // 没编号判不了族
            var w = ReadWeldFromUI();
            var owner = _editingWeld ?? _activeWeld;
            if (owner != null) w.WeldingDataList = owner.WeldingDataList;
            return w;
        }

        /// <summary>表单改动后的延迟刷新：300ms 内连续输入只算一次（图在共享盘上，读一次不便宜）。</summary>
        private void ScheduleNodePreviewRefresh()
        {
            if (_weldWindow == null) return;
            if (_nodePreviewTimer == null)
            {
                _nodePreviewTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(300) };
                _nodePreviewTimer.Tick += (s, e) =>
                {
                    _nodePreviewTimer.Stop();
                    RefreshNodePreviewFromForm();
                };
            }
            _nodePreviewTimer.Stop();
            _nodePreviewTimer.Start();
        }

        /// <summary>立即按界面当前值重刷型式下拉与预览图（打开弹窗、选中行、提交后、失焦时用）。</summary>
        private void RefreshNodePreviewFromForm()
        {
            if (_weldWindow == null) return;
            if (_nodePreviewTimer != null) _nodePreviewTimer.Stop();   // 立即刷就别再等防抖那一次
            var w = CurrentNodeTarget();
            RefreshNodeTypeCombo(w);
            ShowNodePreview(w);
        }

        private void ClearPendingNodePicture()
        {
            _pendingNodeCode = null;
            _pendingNodePicture = null;
        }

        /// <summary>
        /// 按候选顺序找实际存在的图。返回的 <paramref name="relative"/> 是候选里命中的那条
        /// （相对 JointDiagram 的路径）。
        /// </summary>
        private bool TryResolveNodePicture(WeldDataModel w, out string fullPath,
            out string relative, out List<string> candidates)
        {
            fullPath = null;
            relative = null;
            candidates = (w == null ? null : _workflow.GetNodePictureCandidates(w)) ?? new List<string>();
            foreach (var candidate in candidates)
            {
                string p = FindNodePicture(candidate);
                if (!string.IsNullOrEmpty(p))
                {
                    fullPath = p;
                    relative = candidate;
                    return true;
                }
            }
            return false;
        }

        /// <summary>绝对路径 → 库内相对路径（相对 JointDiagram）；库外的图原样存绝对路径。</summary>
        private string ToStoredPath(string fullPath)
        {
            if (string.IsNullOrEmpty(fullPath)) return "";
            string root = NodePictureDir.TrimEnd('\\');
            return fullPath.StartsWith(root, StringComparison.OrdinalIgnoreCase)
                ? fullPath.Substring(root.Length).TrimStart('\\')
                : fullPath;
        }

        private void ShowNodePreview(WeldDataModel w)
        {
            // 预览控件在焊缝弹窗里（2026-11-30 搬入）。窗口没建就先不刷 —— 主界面点选焊缝
            // 也会走到这里，穿过懒创建属性会凭空 new 一个隐藏窗口出来；打开弹窗时会补刷。
            if (_weldWindow == null) return;

            // 不再在开头无条件 Source = null：图片按路径缓存，路径没变就留着（见下面的短路）。
            // 各"没图"分支统一走 ClearNodeImage()。
            if (w == null)
            {
                ClearNodeImage();
                SetNodeButtons(hasImage: false);
                SetNodeInfo("填写焊缝后显示节点图", "节点图目录：\n" + NodePictureDir);
                return;
            }
            string weldNo = (w.WeldNo ?? "").Trim();
            if (string.IsNullOrEmpty(weldNo))
            {
                ClearNodeImage();
                SetNodeButtons(hasImage: false);
                SetNodeInfo("未填焊缝编号，无法确定节点图文件名", null);
                return;
            }

            // 候选顺序：人工指定 → 型式码精确图 → 同型式通用图 _any（Domain 只用相对路径，
            // 存在性由这里按 jpg/png/jpeg/bmp 依次试）
            string path;
            string hit;
            List<string> candidates;
            if (!TryResolveNodePicture(w, out path, out hit, out candidates))
            {
                ClearNodeImage();
                SetNodeButtons(hasImage: false);
                if (candidates.Count == 0)
                {
                    SetNodeInfo(weldNo + " · 未能生成节点图路径",
                        "焊缝编号：" + weldNo
                        + "\n\n既没有人工指定图，也生成不出文件名（编号类别或焊接方法/部件不匹配）。");
                }
                else
                {
                    SetNodeInfo(weldNo + " · 未找到 " + candidates[0],
                        "焊缝编号：" + weldNo + "\n\n依次查找过：\n  " + string.Join("\n  ", candidates.ToArray())
                        + "\n\n未在以下目录找到：\n" + NodePictureDir);
                }
                return;
            }
            string picName = hit;
            // 预览会被表单改动反复触发（防抖 300ms）：路径没变就不重读共享盘，
            // 否则改一个板厚数字都要重新拉一次网络图片。
            if (!string.Equals(path, _lastNodeImagePath, StringComparison.OrdinalIgnoreCase)
                || NodeImage.Source == null)
            {
                try
                {
                    var bmp = new BitmapImage();
                    bmp.BeginInit();
                    bmp.CacheOption = BitmapCacheOption.OnLoad;   // 避免锁定文件句柄
                    bmp.UriSource = new Uri(path);
                    bmp.EndInit();
                    bmp.Freeze();
                    NodeImage.Source = bmp;
                    _lastNodeImagePath = path;
                    _weldWindow.SyncNodeImageWidth();   // 新图按当前视口宽重新铺满（最多 2 倍）
                }
                catch (Exception ex)
                {
                    NodeImage.Source = null;
                    _lastNodeImagePath = null;
                    SetNodeInfo("图片加载失败：" + Path.GetFileName(path), path + "\n" + ex.Message);
                    return;
                }
            }
            SetNodeButtons(hasImage: true);
            SetNodeInfo(weldNo + " · " + picName,
                "焊缝编号：" + weldNo + "\n\n图片文件：" + picName + "\n路径：\n" + path
                + (string.IsNullOrWhiteSpace(w.NodePicture)
                    ? "\n\n按规则实时查找（node_picture 为空）。"
                    : "\n\n人工指定（node_picture 已写）。"));
        }

        /// <summary>「看大图」只在真的解析出图片时可用（没有图时点它只会弹一条提示）。</summary>
        private void SetNodeButtons(bool hasImage)
        {
            ZoomNodePictureButton.IsEnabled = hasImage;
        }

        /// <summary>双击预览 / 点「看大图」：按原尺寸打开查看器（缩略图看不清坡口尺寸）。</summary>
        private void OpenNodePictureViewer_Click(object sender, RoutedEventArgs e)
        {
            var src = NodeImage.Source;
            if (src == null)
            {
                MessageBox.Show("当前没有可查看的节点图。\n\n先选一条焊缝；未找到图时摘要行会写明查找过的路径。",
                    "提示", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }
            var viewer = new NodePictureViewer(ToStoredPath(_lastNodeImagePath), src) { Owner = WeldWindow };
            viewer.ShowDialog();
        }

        /// <summary>清掉预览图与缓存标记（没图 / 找不到 / 换焊缝时用）。</summary>
        private void ClearNodeImage()
        {
            NodeImage.Source = null;
            _lastNodeImagePath = null;
        }

        /// <summary>
        /// 节点图框下方只放一行摘要（框高与左侧两行齐平，容不下多行文字），
        /// 完整信息（期望文件名 / 图片路径 / 未找到的目录）挂在 ToolTip 上，鼠标悬停可见（2026-10-29）。
        /// </summary>
        private void SetNodeInfo(string summary, string detail)
        {
            NodeInfoText.Text = summary;
            NodeInfoText.ToolTip = string.IsNullOrWhiteSpace(detail) ? summary : detail;
        }

        /// <summary>相对 JointDiagram 的候选路径 → 实际存在的文件；.jpg 找不到就换 png/jpeg/bmp。</summary>
        private string FindNodePicture(string relativePath)
        {
            if (string.IsNullOrEmpty(relativePath)) return null;
            string full = Path.Combine(NodePictureDir, relativePath);
            if (File.Exists(full)) return full;

            string baseName = full;
            if (baseName.EndsWith(".jpg", StringComparison.OrdinalIgnoreCase))
            {
                baseName = baseName.Substring(0, baseName.Length - 4);
            }
            foreach (var ext in new[] { ".png", ".jpg", ".jpeg", ".bmp" })
            {
                string p = baseName + ext;
                if (File.Exists(p)) return p;
            }
            return null;
        }

        // ============================ 节点图型式选择 ============================

        private bool _fillingNodeType;

        /// <summary>按当前焊缝所属族重建型式下拉（族变了就把不合适的码清掉）。</summary>
        private void RefreshNodeTypeCombo(WeldDataModel w)
        {
            // 控件在焊缝弹窗里：窗口没建就直接返回（同 ShowNodePreview，避免懒创建凭空建窗）。
            if (_weldWindow == null) return;
            _fillingNodeType = true;
            try
            {
                NodeTypeCombo.Items.Clear();

                string family = w == null ? "" : _workflow.GetNodePictureFamily(w);
                // 「(自动)」把推荐码显示出来：不选也能看到实际会用哪个（工厂规则推的）
                string suggested = w == null ? "" : _workflow.SuggestNodePictureCode(w);
                string rootFace = w == null ? "" : _workflow.GetNodePictureRootFace(w);
                string autoText = suggested.Length == 0
                    ? "(自动)"
                    : "(自动 → " + suggested + (rootFace.Length > 0 ? "，钝边 " + rootFace : "") + ")";
                NodeTypeCombo.Items.Add(new ComboBoxItem
                {
                    Content = autoText,
                    Tag = "",
                    ToolTip = suggested.Length == 0
                        ? "该族无法从焊缝数据推断型式，请手工选"
                        : "按工厂规则推荐：" + suggested + "（可改动）"
                });

                // 复合板只列 -CP 码、普通只列不带 -CP 的码（与 Ct 的 GF / GF-CP 同口径）
                var types = string.IsNullOrEmpty(family)
                    ? new List<NodePictureType>()
                    : _workflow.GetNodePictureTypes(family, w != null && w.IsCladPlate);
                foreach (var t in types)
                {
                    NodeTypeCombo.Items.Add(new ComboBoxItem
                    {
                        Content = t.Code + " · " + t.DisplayName,
                        Tag = t.Code,
                        ToolTip = string.IsNullOrEmpty(t.Remark) ? null : t.Remark
                    });
                }

                string current = w == null ? "" : (w.NodePictureCode ?? "").Trim();
                if (current.Length == 0) current = suggested;          // 没填就预选推荐值
                ComboBoxItem target = FindNodeTypeItem(current);
                // 旧码不在本材质这一套里（勾/取消复合板切了码集）→ 改用推荐值，别直接掉回「(自动)」
                if (target == null && suggested.Length > 0 && !string.Equals(current, suggested, StringComparison.OrdinalIgnoreCase))
                {
                    current = suggested;
                    target = FindNodeTypeItem(current);
                }
                // 填的码在本族码表里找不到（改过编号/复合板勾选）→ 清掉，避免存一个无对应图的脏值
                if (target == null && (w != null && (w.NodePictureCode ?? "").Trim().Length > 0))
                {
                    w.NodePictureCode = "";
                }
                NodeTypeCombo.SelectedItem = target ?? NodeTypeCombo.Items[0];
                NodeTypeCombo.IsEnabled = w != null && !string.IsNullOrEmpty(family);

                // 新建未提交时，下拉的当前选中就是「待应用」值；族变了导致旧码失效时，
                // pending 也一起被纠正成推荐值/（自动），不会留一个存不进库的脏码。
                if (_editingWeld == null && _activeWeld == null)
                {
                    var sel = NodeTypeCombo.SelectedItem as ComboBoxItem;
                    _pendingNodeCode = sel == null ? "" : ((sel.Tag as string) ?? "");
                }
            }
            finally
            {
                _fillingNodeType = false;
            }
        }

        /// <summary>在下拉里按 Tag（型式码）找项。</summary>
        private ComboBoxItem FindNodeTypeItem(string code)
        {
            if (string.IsNullOrEmpty(code) || NodeTypeCombo == null) return null;
            foreach (var item in NodeTypeCombo.Items)
            {
                var ci = item as ComboBoxItem;
                if (ci != null && string.Equals((ci.Tag as string) ?? "", code, StringComparison.OrdinalIgnoreCase))
                {
                    return ci;
                }
            }
            return null;
        }

        private void NodeTypeCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_fillingNodeType) return;
            var item = NodeTypeCombo.SelectedItem as ComboBoxItem;
            string code = item == null ? "" : ((item.Tag as string) ?? "");
            // 编辑中的那条优先：弹窗里改型式时 _activeWeld 可能还停在别的焊缝上。
            var w = _editingWeld ?? _activeWeld;
            if (w == null) _pendingNodeCode = code;      // 新建未提交：先记着，保存/提交时落到对象上
            else w.NodePictureCode = code;
            MarkDirty();
            ShowNodePreview(CurrentNodeTarget());
        }

        private void PickNodePicture_Click(object sender, RoutedEventArgs e)
        {
            var dlg = new OpenFileDialog
            {
                Title = "选择节点图",
                Filter = "图片|*.png;*.jpg;*.jpeg;*.bmp|所有文件|*.*",
                InitialDirectory = Directory.Exists(NodePictureDir) ? NodePictureDir : null
            };
            if (dlg.ShowDialog() != true) return;

            // 存相对路径：图库整体搬家时数据不用改
            string stored = ToStoredPath(dlg.FileName);
            var w = _editingWeld ?? _activeWeld;
            if (w == null) _pendingNodePicture = stored;   // 新建未提交
            else w.NodePicture = stored;
            MarkDirty();
            ShowNodePreview(CurrentNodeTarget());
        }

        private void ClearNodePicture_Click(object sender, RoutedEventArgs e)
        {
            var w = _editingWeld ?? _activeWeld;
            if (w == null) _pendingNodePicture = "";
            else w.NodePicture = "";
            MarkDirty();
            ShowNodePreview(CurrentNodeTarget());
        }

        // ============================ 保存 / 帮助 / 工艺卡 ============================

        private void CollectDevice()
        {
            _product.ProductNumber = (ProductNumberBox.Text ?? "").Trim();
            _product.ProductName = (ProductNameBox.Text ?? "").Trim();
            _product.DrawingNumber = (DrawingNumberBox.Text ?? "").Trim();
            _product.VesselCategory = (VesselCategoryBox.Text ?? "").Trim();
        }

        private void Save_Click(object sender, RoutedEventArgs e)
        {
            string productNo = CurrentProductNo;
            if (string.IsNullOrEmpty(productNo))
            {
                _ui.Warn("保存", "请先填写产品编号 —— 焊接数据按它归属保存，不同产品互不覆盖。");
                ProductNumberBox.Focus();
                return;
            }

            try
            {
                CollectDevice();
                _workflow.SaveAll(_dbPath, productNo, new List<ProductInfoModel> { _product }, _welds);
                ClearDirty();
                MessageBox.Show(
                    string.Format("数据保存成功！\n\n产品编号：{0}\n焊缝：{1} 条\n\n（只覆盖本编号的数据，其他产品编号的记录不受影响。）",
                        productNo, _welds.Count),
                    "提示", MessageBoxButton.OK, MessageBoxImage.Information);
            }
            catch (Exception ex)
            {
                MessageBox.Show("保存失败：" + ex.Message, "错误", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        /// <summary>
        /// 弹窗里的「保存焊缝」（2026-11-30）：只提交焊缝这一条并**立即落库**，不关窗口。
        ///
        /// <para>为什么需要它：节点图两列本来就随焊缝一起入库，但入口只有一个 —— 回主界面点「保存」。
        /// 在弹窗里选完型式 / 带入图之后没有"保存"可点，用户自然会怀疑图没存进去；
        /// 顺带解决了「新建未提交时选型式会被丢掉」，变成"填数据 → 选型式 → 保存"。</para>
        ///
        /// <para>落库用整单 <c>SaveAll</c>（与主界面同一个方法）：焊接数据本来就按产品编号整单覆盖，
        /// 仓储没有单条 upsert，另起一套写库路径反而容易出现"界面存了、库里没有"。</para>
        /// </summary>
        private void SaveWeldOnly_Click(object sender, RoutedEventArgs e)
        {
            string weldNo = (WeldNoBox.Text ?? "").Trim();
            if (weldNo.Length == 0)
            {
                MessageBox.Show("请输入焊缝编号。", "提示", MessageBoxButton.OK, MessageBoxImage.Warning);
                WeldNoBox.Focus();
                return;
            }
            string productNo = CurrentProductNo;
            if (productNo.Length == 0)
            {
                MessageBox.Show("请先填写产品编号 —— 焊接数据按它归属保存，不同产品互不覆盖。",
                    "提示", MessageBoxButton.OK, MessageBoxImage.Warning);
                ProductNumberBox.Focus();
                return;
            }

            var w = ReadWeldFromUI();
            WeldDataModel target;
            if (_editingWeld != null)
            {
                // 改的是列表里那一条：保留 Id 与已录焊道，原地替换
                w.Id = _editingWeld.Id;
                w.WeldingDataList = _editingWeld.WeldingDataList;
                int idx = _welds.IndexOf(_editingWeld);
                if (idx >= 0) _welds[idx] = w;
                else _welds.Add(w);
                target = w;
            }
            else
            {
                var existing = _welds.FirstOrDefault(x => x.WeldNo == weldNo);
                if (existing != null)
                {
                    CopyWeldFields(w, existing);
                    target = existing;
                }
                else
                {
                    _welds.Add(w);
                    target = w;
                }
            }

            _activeWeld = target;
            ClearPendingNodePicture();

            // 先刷表（选中按编号找回），再清编辑态 —— SelectionChanged 会把 _editingWeld 设回选中行
            RefreshWeldGrid();
            WeldGrid.SelectedItem = target;
            RefreshWeldingGrid();
            _editingWeld = null;      // 已入库，后续「添加数据」走追加，不再整块重写
            RefreshNodePreviewFromForm();

            try
            {
                CollectDevice();
                _workflow.SaveAll(_dbPath, productNo, new List<ProductInfoModel> { _product }, _welds);
                ClearDirty();
                // 反馈必须弹在弹窗上：主界面的状态栏被模态窗挡住，写了也看不见
                MessageBox.Show(
                    string.Format("焊缝 {0} 已保存。\n\n产品编号：{1}（共 {2} 条焊缝）\n节点图型式：{3}\n人工指定图：{4}",
                        weldNo, productNo, _welds.Count,
                        string.IsNullOrEmpty(target.NodePictureCode) ? "（自动）" : target.NodePictureCode,
                        string.IsNullOrEmpty(target.NodePicture) ? "（无，按规则查找）" : target.NodePicture),
                    "已保存", MessageBoxButton.OK, MessageBoxImage.Information);
            }
            catch (Exception ex)
            {
                MessageBox.Show("保存失败：" + ex.Message, "错误", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        /// <summary>
        /// 把焊缝的业务字段从 <paramref name="src"/> 抄到 <paramref name="dst"/>。
        /// <c>Id</c> / <c>WeldNo</c> / <c>WeldingDataList</c> 不动 —— 那三样决定"是哪一条"。
        /// </summary>
        private static void CopyWeldFields(WeldDataModel src, WeldDataModel dst)
        {
            if (src == null || dst == null) return;
            dst.Part = src.Part;
            dst.Diameter = src.Diameter;
            dst.Length = src.Length;
            dst.Material1 = src.Material1;
            dst.Material2 = src.Material2;
            dst.PlateThickness1 = src.PlateThickness1;
            dst.PlateThickness2 = src.PlateThickness2;
            dst.PipeThickness = src.PipeThickness;
            dst.FootHeight = src.FootHeight;
            dst.TubeCount = src.TubeCount;
            dst.HeatTreatment = src.HeatTreatment;
            dst.RTRatio = src.RTRatio;
            dst.RTLevel = src.RTLevel;
            dst.UTRatio = src.UTRatio;
            dst.UTLevel = src.UTLevel;
            dst.MTRatio = src.MTRatio;
            dst.MTLevel = src.MTLevel;
            dst.PTRatio = src.PTRatio;
            dst.PTLevel = src.PTLevel;
            dst.IsolationLayer = src.IsolationLayer;
            dst.CorrosionLayer = src.CorrosionLayer;
            dst.ImpactTest = src.ImpactTest;
            dst.IsCladPlate = src.IsCladPlate;
            dst.CladGrade = src.CladGrade;
            dst.CladThickness = src.CladThickness;
            dst.NodePictureCode = src.NodePictureCode;
            dst.NodePicture = src.NodePicture;
        }

        private void Help_Click(object sender, RoutedEventArgs e)
        {
            const string help = @"焊接数据输入界面帮助

【产品信息】
- 产品编号/产品名称/图号：当前产品的标识信息。

【焊缝数据】
- 焊缝编号：如 A1、A1-A3、Ct、D1-D2、E1-E4。
- 部件：筒体/接管/管板/锥体，指焊缝所在的结构件（原「位置」）。附件（吊耳/筋板/垫板等）不在这里选，直接在「型式」下拉里选对应码。
- 直径/长度：用于计算 A/B 类焊缝长度及管头焊接图直径。
- 材质1/材质2：母材牌号，用于 PQR 推荐与焊工代号。
- 热处理：是/否，用于 PQR 焊后热处理匹配。

【焊接数据】
- 层数/道数：如定位焊、1、2~4 等。
- 焊接方法：SMAW/GTAW/SAW/FCAW，按焊缝类别自动判定默认值。
- 点击【推荐焊接评定】依据焊缝数据在 PQR 库中筛选可用评定。
- 选中评定后自动带出该评定 pWPS 的焊接参数（焊材、电流、电压、速度等），可手工修改。
  说明：基值取评定工艺参数里的电流基值；保护气体与气体流量 pWPS 未记录，请手工填写。
- 点击【生成焊工代号】按 TSG Z6002 生成并检索焊工项目代号。

【列表操作】
- 添加数据：将输入区数据加入下方列表（焊缝区保留，便于连续追加焊道）。
- 选中列表中某条数据后可在输入区修改，再点【添加数据】保存修改。
- 上移/下移：调整排序；复制明细：在选中行下方插入副本。
- 删除选中：优先删除选中的焊接参数明细，否则删除焊缝。

【保存】
- 数据保存到本机本地项目库 WeldKit_Welding.db（%APPDATA%\WeldKit\Database）。
- **按产品编号分区保存**：只覆盖当前产品编号的记录，其他编号的数据保留。
- 换产品做下一台设备时，改「产品编号」后点「载入」即可切换。";
            MessageBox.Show(help, "帮助", MessageBoxButton.OK, MessageBoxImage.Information);
        }

        private void GenWps_Click(object sender, RoutedEventArgs e)
        {
            if (_welds.Count == 0)
            {
                MessageBox.Show("暂无焊缝数据，请先添加焊缝及焊接数据。", "提示", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            string productNo = CurrentProductNo;
            if (string.IsNullOrEmpty(productNo))
            {
                _ui.Warn("生成工艺卡", "请先填写产品编号 —— 焊接数据按它归属保存。");
                ProductNumberBox.Focus();
                return;
            }

            try
            {
                CollectDevice();
                _workflow.SaveAll(_dbPath, productNo, new List<ProductInfoModel> { _product }, _welds);
                ClearDirty();   // 生成工艺卡前已保存，界面上不再有未落库改动

                string outputPath;
                if (UseCustomWpsTemplateCheckBox.IsChecked == true)
                {
                    // 企业受控表单：选已有工作簿，内容直接写进去（坐标见 ClosedXmlWpsExporter 常量区）
                    var pick = new OpenFileDialog
                    {
                        Filter = "Excel 工作簿 (*.xlsx)|*.xlsx",
                        Title = "选择受控 WPS 模板（内容直接写入该文件）",
                        CheckFileExists = true
                    };
                    if (pick.ShowDialog() != true) return;
                    _workflow.ExportWps(pick.FileName, pick.FileName, _product, _welds, NodePictureDir);
                    outputPath = pick.FileName;
                }
                else
                {
                    // 默认：代码内置标准模板，直接生成新工作簿，无需任何外部模板文件
                    var save = new SaveFileDialog
                    {
                        Filter = "Excel 工作簿 (*.xlsx)|*.xlsx",
                        Title = "生成 WPS 工艺卡（内置标准模板）",
                        FileName = "WPS" + productNo + ".xlsx",
                        AddExtension = true
                    };
                    if (save.ShowDialog() != true) return;
                    _workflow.ExportWps(save.FileName, _product, _welds, NodePictureDir);
                    outputPath = save.FileName;
                }
                MessageBox.Show("已生成：" + outputPath, "生成完成",
                    MessageBoxButton.OK, MessageBoxImage.Information);
            }
            catch (IOException ex)
            {
                // Excel 打开着文件时会占写锁，ClosedXML 保存必失败。给出可操作的提示，而不是原始异常。
                MessageBox.Show("写入失败：文件可能正被 Excel 打开，或所在位置不可写。\n"
                        + "请关闭该工作簿后重试。\n\n" + ex.Message,
                    "文件被占用", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
            catch (Exception ex)
            {
                MessageBox.Show("生成工艺卡失败：" + ex.Message, "错误", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        // ============================ 小工具 ============================

        private string GetSelectedPqrNo()
        {
            var c = PqrCombo.SelectedItem as PqrChoice;
            if (c != null) return c.PqrNo ?? "";
            string t = ComboText(PqrCombo);
            int i = t.IndexOf('（');
            return (i > 0 ? t.Substring(0, i) : t).Trim();
        }

        /// <summary>
        /// 无损检测回填：两个分量分别写进两格；空格显示「无」（2026-11-30 起库里也分两列，
        /// 不再从 <c>100% II级</c> 拆串 —— 只有老数据迁移时才用 <see cref="NonDestructiveTestText.Split"/>）。
        /// </summary>
        private static void SetNdtToUI(ComboBox ratioCombo, ComboBox levelCombo, string ratio, string level)
        {
            SetComboText(ratioCombo, string.IsNullOrWhiteSpace(ratio) ? "无" : ratio.Trim());
            SetComboText(levelCombo, string.IsNullOrWhiteSpace(level) ? "无" : level.Trim());
        }

        private static string ComboText(ComboBox cb)
        {
            if (cb == null) return "";
            if (cb.SelectedItem is PqrChoice choice) return choice.PqrNo ?? "";
            // 程序化设置 SelectedIndex/SelectedItem 时，Text 不一定已经同步，
            // 只看 Text 会让级联读到空串而静默不填（2026-11-17 实测）。
            string text = (cb.Text ?? "").Trim();
            if (text.Length == 0 && cb.SelectedItem != null)
                text = (cb.SelectedItem.ToString() ?? "").Trim();
            return text;
        }

        private static void SetComboText(ComboBox cb, string value)
        {
            if (cb == null) return;
            cb.Text = value ?? "";
        }

        private static string Fmt(double? v)
        {
            return v.HasValue ? v.Value.ToString("0.###") : "";
        }

        private static double? ParseDouble(string s)
        {
            double v;
            return double.TryParse((s ?? "").Trim(), out v) ? v : (double?)null;
        }

        private static int? ParseInt(string s)
        {
            int v;
            return int.TryParse((s ?? "").Trim(), out v) ? v : (int?)null;
        }
    }
}
