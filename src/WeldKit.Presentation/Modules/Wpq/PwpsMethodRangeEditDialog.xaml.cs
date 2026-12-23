using System;
using System.Data;
using System.Windows;
using System.Windows.Controls;
using WeldKit.Application.Abstractions.Wpq;
using WeldKit.Domain.Wpq.Models;
using WeldKit.Domain.Wpq.Rules;

namespace WeldKit.Presentation.Modules.Wpq
{
    /// <summary>
    /// pWPS「每种焊接方法的厚度覆盖范围」编辑对话框。
    ///
    /// 2026-11-05 改版：一行 = 一种焊接方法 + 一种填充金属类别，范围**不再手填**。
    /// 给该方法的焊缝金属厚度，按表6/表7 算出来（只读预览，算法由父表单注入 ——
    /// 保证与本条 pWPS 的母材厚度、评定条件用同一套参数，不出现"弹窗算一套、保存算另一套"）。
    ///
    /// 为什么带填充金属类别：同一个方法用两种类别填充金属时覆盖范围不同
    /// （复合板基层 Fe-1、覆层 FeT-8 都用 SMAW），只按方法记一行会把两条评定揉成一条。
    /// </summary>
    public sealed partial class PwpsMethodRangeEditDialog : Window
    {
        /// <summary>编辑后的方法范围行。</summary>
        public PwpsMethodRange Range { get; private set; }

        private readonly IWpqWeldingMethodRepository _wmRepo;
        private readonly Func<double, string, string, QualificationRange> _compute;

        /// <summary>填充金属类别候选（来自已录入的工艺参数行，避免手打错）。</summary>
        private readonly System.Collections.Generic.List<string> _fillerClasses;

        /// <summary>复合板时才有「层别」可选项。</summary>
        private readonly bool _showLayerSide;

        /// <summary>范围是否已改成手工值（2026-11-12）。true 时保存不再按表6/表7 重算。</summary>
        private bool _rangeManual;

        /// <summary>程序填充四格时压制 TextChanged，否则会被当成"用户手改"。</summary>
        private bool _suppressRangeEvents;

        /// <param name="compute">按（焊缝金属厚度, 焊接方法名, 层别）算范围；null = 不预览。</param>
        /// <param name="fillerClasses">候选类别号，可为空。</param>
        /// <param name="showLayerSide">是否显示「层别」（复合板才显示）。</param>
        public PwpsMethodRangeEditDialog(IWpqMaterialRepository mRepo,
                                         IWpqWeldingMethodRepository wRepo,
                                         PwpsMethodRange existing = null,
                                         Func<double, string, string, QualificationRange> compute = null,
                                         System.Collections.Generic.IEnumerable<string> fillerClasses = null,
                                         bool showLayerSide = false)
        {
            _showLayerSide = showLayerSide;
            if (wRepo == null) throw new ArgumentNullException("wRepo");
            _wmRepo = wRepo;
            _compute = compute;
            _fillerClasses = new System.Collections.Generic.List<string>();
            if (fillerClasses != null)
                foreach (var c in fillerClasses)
                    if (!string.IsNullOrWhiteSpace(c) && !_fillerClasses.Contains(c.Trim()))
                        _fillerClasses.Add(c.Trim());

            Range = existing ?? new PwpsMethodRange();
            InitializeComponent();
            LoadComboData();
            LoadValues();
        }

        private void LoadComboData()
        {
            foreach (DataRow row in _wmRepo.GetAll().Rows)
                cmbMethod.Items.Add(new ComboItem(row["name"].ToString() + " (" + row["abbreviation"].ToString() + ")", Convert.ToInt32(row["id"])));
            if (cmbMethod.Items.Count > 0) cmbMethod.SelectedIndex = 0;

            foreach (var c in _fillerClasses) cmbFillerClass.Items.Add(c);

            // 层别：0 = 不分层（非复合板 / 复合板里也不想区分时）
            cmbLayerSide.Items.Add("（不分层）");
            cmbLayerSide.Items.Add("基层");
            cmbLayerSide.Items.Add("覆层");
            cmbLayerSide.SelectedIndex = 0;
            if (pnlLayerSide != null)
                pnlLayerSide.Visibility = _showLayerSide ? Visibility.Visible : Visibility.Collapsed;
        }

        private void LoadValues()
        {
            foreach (var o in cmbMethod.Items)
            {
                var ci = o as ComboItem;
                if (ci != null && ci.Id == (Range.WeldingMethodId ?? 0)) { cmbMethod.SelectedItem = ci; break; }
            }
            cmbFillerClass.Text = Range.FillerMetalClassification ?? "";
            cmbLayerSide.SelectedIndex = Range.CladLayerSide == "基层" ? 1
                                       : (Range.CladLayerSide == "覆层" ? 2 : 0);
            txtWeldThickness.Text = Range.WeldMetalThickness.HasValue
                ? Range.WeldMetalThickness.Value.ToString("0.###") : "";
            txtRemarks.Text = Range.Remarks ?? "";

            // 手改过的行显示库里那四个数，不要用算法重算一遍把人的值盖掉
            _rangeManual = Range.RangeManual;
            if (_rangeManual)
            {
                FillRangeBoxes(Range.BaseMetalThicknessMin, Range.BaseMetalThicknessMax,
                               Range.WeldMetalThicknessMin, Range.WeldMetalThicknessMax);
                lblHint.Text = "这条范围是手工填的，保存时不会被重算覆盖。"
                             + "改「焊缝金属厚度」或「层别」会重新变成自动值。";
            }
            else
            {
                RefreshPreview();
            }
        }

        private void CmbMethod_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            // 改方法/厚度/层别 = 换了计算输入 → 回到自动值（手改的那一组数已经没有依据）
            _rangeManual = false;
            RefreshPreview();
        }

        private void TxtWeldThickness_LostFocus(object sender, RoutedEventArgs e)
        {
            _rangeManual = false;
            RefreshPreview();
        }

        private void CmbLayerSide_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            _rangeManual = false;
            RefreshPreview();
        }

        /// <summary>用户动了范围四格 → 转为手工值；程序填空时由 <see cref="_suppressRangeEvents"/> 拦住。</summary>
        private void RangeBox_TextChanged(object sender, TextChangedEventArgs e)
        {
            if (_suppressRangeEvents) return;
            _rangeManual = true;
            lblHint.Text = "已改为手工值：保存时按这里填的范围入库，不再按表6/表7 重算。"
                         + "想回到自动值，改一下「焊缝金属厚度」。";
        }

        /// <summary>只用来看结果，不写模型 —— 真正的落库值在父表单保存时统一重算。</summary>
        private void RefreshPreview()
        {
            if (txtBaseMin == null || txtWeldMax == null) return;

            double t;
            if (!double.TryParse((txtWeldThickness.Text ?? "").Trim(), out t) || t <= 0)
            {
                FillRangeBoxes(null, null, null, null);
                lblHint.Text = "填了焊缝金属厚度就会自动算；改上面四格则转为手工值，保存不再重算。";
                return;
            }

            if (_compute == null)
            {
                lblHint.Text = "范围在保存时按表6/表7 计算。";
                return;
            }

            var r = _compute(t, CurrentMethodName(), CurrentLayerSide());
            if (r == null)
            {
                FillRangeBoxes(null, null, null, null);
                lblHint.Text = "当前接头类型不按表6/表7 计算（耐蚀堆焊走表16，附录E 走 E.5.1.2），这条范围不适用。";
                return;
            }

            FillRangeBoxes(r.BaseMetalMin, QualificationRange.NormalizeMax(r.BaseMetalMax),
                           r.WeldMetalMin, QualificationRange.NormalizeMax(r.WeldMetalMax));
            lblHint.Text = "已按表6/表7 算出；改上面四格则转为手工值，保存不再重算。";
        }

        /// <summary>把四个数填进四格（程序填充，不触发"手改"标记）。</summary>
        private void FillRangeBoxes(double? baseMin, double? baseMax, double? weldMin, double? weldMax)
        {
            _suppressRangeEvents = true;
            try
            {
                txtBaseMin.Text = LowerText(baseMin);
                txtBaseMax.Text = UpperText(baseMax);
                txtWeldMin.Text = LowerText(weldMin);
                txtWeldMax.Text = UpperText(weldMax);
            }
            finally { _suppressRangeEvents = false; }
        }

        /// <summary>下限格：0 / 空 都表示「不限」，显示空。</summary>
        private static string LowerText(double? v)
        {
            return v.HasValue && v.Value > 0 ? v.Value.ToString("0.###") : "";
        }

        /// <summary>上限格：0 / 空 表示不限，写「不限」比留空更明确（人也一眼知道是结论而非漏填）。</summary>
        private static string UpperText(double? v)
        {
            return v.HasValue && v.Value > 0 && v.Value < double.MaxValue
                ? v.Value.ToString("0.###") : "不限";
        }

        /// <summary>
        /// 解析一格：空串或「不限」= 不限（null），否则必须是 &gt;= 0 的数。
        /// 失败返回 false，由调用方提示 —— 不静默当成不限。
        /// </summary>
        private static bool TryParseBound(string text, out double? value, bool allowUnlimited)
        {
            value = null;
            string s = (text ?? "").Trim();
            if (s.Length == 0) return true;
            if (allowUnlimited && (s == "不限" || s == "-" || s == "—")) return true;

            double v;
            if (!double.TryParse(s, out v) || v < 0) return false;
            value = v > 0 ? (double?)v : null;   // 0 与空同义：不限
            return true;
        }

        /// <summary>层别：null（不分层）/ 基层 / 覆层。</summary>
        private string CurrentLayerSide()
        {
            if (!_showLayerSide || cmbLayerSide == null) return null;
            if (cmbLayerSide.SelectedIndex == 1) return "基层";
            if (cmbLayerSide.SelectedIndex == 2) return "覆层";
            return null;
        }

        private string CurrentMethodName()
        {
            var ci = cmbMethod.SelectedItem as ComboItem;
            return ci == null ? null : ci.Text.Split('(')[0].Trim();
        }

        private void BtnOK_Click(object sender, RoutedEventArgs e)
        {
            if (Save()) DialogResult = true;
        }

        private void BtnCancel_Click(object sender, RoutedEventArgs e)
        {
            DialogResult = false;
        }

        private bool Save()
        {
            if (cmbMethod.SelectedItem == null)
            {
                MessageBox.Show("请选择焊接方法！", "提示", MessageBoxButton.OK, MessageBoxImage.Warning);
                return false;
            }

            double t;
            if (!double.TryParse((txtWeldThickness.Text ?? "").Trim(), out t) || t <= 0)
            {
                MessageBox.Show("请填写该焊接方法的「焊缝金属厚度」—— 表6/表7 就是靠它算上限的，\n"
                    + "留空这一行算不出范围。", "提示", MessageBoxButton.OK, MessageBoxImage.Warning);
                return false;
            }

            var ci = (ComboItem)cmbMethod.SelectedItem;
            Range.WeldingMethodId = ci.Id;
            Range.WeldingMethodName = ci.Text.Split('(')[0].Trim();
            Range.FillerMetalClassification = string.IsNullOrWhiteSpace(cmbFillerClass.Text)
                ? null : cmbFillerClass.Text.Trim();
            Range.WeldMetalThickness = t;
            Range.CladLayerSide = CurrentLayerSide();

            // 四格范围：手改过就按填的存，没改就存自动算出的（父表单重算时结果一致）
            double? bMin, bMax, wMin, wMax;
            if (!TryParseBound(txtBaseMin.Text, out bMin, allowUnlimited: false)
                || !TryParseBound(txtBaseMax.Text, out bMax, allowUnlimited: true)
                || !TryParseBound(txtWeldMin.Text, out wMin, allowUnlimited: false)
                || !TryParseBound(txtWeldMax.Text, out wMax, allowUnlimited: true))
            {
                MessageBox.Show("「适用范围」里填的不是数字。\n下限填数字（如 3）；上限填数字（如 30），"
                    + "不限就留空或写「不限」。", "提示", MessageBoxButton.OK, MessageBoxImage.Warning);
                return false;
            }
            Range.BaseMetalThicknessMin = bMin;
            Range.BaseMetalThicknessMax = bMax;
            Range.WeldMetalThicknessMin = wMin;
            Range.WeldMetalThicknessMax = wMax;
            Range.RangeManual = _rangeManual;

            Range.Remarks = txtRemarks.Text.Trim();
            return true;
        }
    }
}
