using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using WeldKit.Application.Abstractions.Wpq;
using WeldKit.Domain.Wpq.Models;

namespace WeldKit.Presentation.Modules.Wpq
{
    /// <summary>
    /// 评定工艺参数三级下钻（只读）—— 复刻原参考实现 的 PqrProcessDetailDialog：
    ///   ① 焊接方法 → ② 该方法的填充金属 → ③ 该「方法 + 填充金属」组合下的焊接参数（焊层/焊道）。
    /// 数据源为 pqr_process 子表（对应表G.2「按焊层/焊道的焊接工艺参数」），
    /// 一次 GetById 取回后在客户端分组过滤，不再访问数据库。
    /// </summary>
    public sealed partial class PqrProcessDetailDialog : Window
    {
        private readonly IWpqPqrRepository _repo;
        private readonly int _pqrId;
        private readonly string _typeLabel;

        private List<PqrProcess> _all = new List<PqrProcess>();

        /// <summary>刷新期间置位，避免 DataGrid 重填引发的 SelectionChanged 递归触发下级刷新。</summary>
        private bool _updating;

        public PqrProcessDetailDialog(IWpqPqrRepository repo, int pqrId, string typeLabel)
        {
            if (repo == null) throw new ArgumentNullException("repo");
            _repo = repo;
            _pqrId = pqrId;
            _typeLabel = typeLabel ?? "";
            InitializeComponent();
            LoadData();
        }

        // 三个网格的级联：① 焊接方法 → ② 填充金属 → ③ 焊接参数
        private void DgvMethods_SelectionChanged(object sender, System.Windows.Controls.SelectionChangedEventArgs e) { RefreshFillers(); }
        private void DgvFillers_SelectionChanged(object sender, System.Windows.Controls.SelectionChangedEventArgs e) { RefreshParams(); }

        private void BtnClose_Click(object sender, RoutedEventArgs e)
        {
            DialogResult = false;
        }

        // ---------- 数据装载 ----------

        private void LoadData()
        {
            var pqr = _repo.GetById(_pqrId);
            if (pqr == null)
            {
                lblInfo.Text = "未找到该评定记录（可能已被删除）。";
                lblEmpty.Text = "无法展开工艺参数。";
                lblEmpty.Visibility = Visibility.Visible;
                return;
            }

            Title = string.Format("评定工艺参数（只读） - {0}", pqr.PqrNo);
            lblInfo.Text = BuildInfo(pqr);
            _all = pqr.Processes ?? new List<PqrProcess>();

            if (_all.Count == 0)
            {
                lblEmpty.Text = "该评定未录入「焊接工艺参数（按焊层/焊道）」子表，无焊接方法/填充金属层级可展开。";
                lblEmpty.Visibility = Visibility.Visible;
                lblSec2.Text = "② 填充金属（无）";
                lblSec3.Text = "③ 焊接参数（无）";
                return;
            }

            lblEmpty.Visibility = Visibility.Collapsed;
            BuildMethods();
        }

        private string BuildInfo(Pqr pqr)
        {
            string m1 = string.Format("{0}({1}/{2})", pqr.BaseMetal1Grade, pqr.BaseMetal1Category, pqr.BaseMetal1Group);
            string m2 = string.IsNullOrWhiteSpace(pqr.BaseMetal2Grade)
                ? ""
                : string.Format(" + {0}({1}/{2})", pqr.BaseMetal2Grade, pqr.BaseMetal2Category, pqr.BaseMetal2Group);

            string range;
            // 上限为 null = 不限（合格记录的下限必有值），堆焊与附录D 基层都走这一条
            range = pqr.QualifiedBaseMetalThicknessMax.HasValue
                ? string.Format("{0}~{1}mm",
                    Num(pqr.QualifiedBaseMetalThicknessMin, "F1"),
                    Num(pqr.QualifiedBaseMetalThicknessMax, "F1"))
                : string.Format("≥{0}mm", Num(pqr.QualifiedBaseMetalThicknessMin, "F1"));

            string variant = pqr.JointVariant == "带堆焊隔离层" ? "（带堆焊隔离层）" : "";
            return string.Format("{0} · {1}{2} · 结果: {3}\r\n母材 {4}{5} ｜ 评定厚度 {6} ｜ 热处理 {7} ｜ 冲击试验 {8}",
                pqr.PqrNo, _typeLabel, variant, pqr.Result, m1, m2, range,
                PwhtName(pqr.PwhtCategory), pqr.HasImpactTest ? "规定" : "不规定");
        }

        private void BuildMethods()
        {
            _updating = true;
            var rows = new List<PqrProcessMethodRow>();
            foreach (var g in _all.GroupBy(MethodKey).OrderBy(g => g.Key, StringComparer.Ordinal))
            {
                rows.Add(new PqrProcessMethodRow
                {
                    Key = g.Key,
                    PassCount = g.Count(),
                    FillerCount = g.Select(FillerKey).Distinct().Count()
                });
            }
            dgvMethods.ItemsSource = rows;
            _updating = false;

            if (rows.Count > 0) dgvMethods.SelectedIndex = 0;   // 触发 SelectionChanged → RefreshFillers
            // 兜底：选中项未发生变化时 SelectionChanged 不会触发，这里显式刷新一次（幂等）
            RefreshFillers();
        }

        private void RefreshFillers()
        {
            if (_updating) return;

            string method = SelectedKey(dgvMethods);
            _updating = true;
            var rows = new List<PqrProcessFillerRow>();
            if (method != null)
            {
                foreach (var g in _all.Where(p => MethodKey(p) == method)
                                      .GroupBy(FillerKey)
                                      .OrderBy(g => g.Key, StringComparer.Ordinal))
                {
                    string cls = g.Select(p => p.FillerMetalClassification)
                                  .FirstOrDefault(x => !string.IsNullOrWhiteSpace(x)) ?? "";
                    var dias = g.Select(p => (p.FillerMetalSpec ?? "").Trim())
                                .Where(d => d.Length > 0)
                                .Distinct().ToList();
                    rows.Add(new PqrProcessFillerRow
                    {
                        Key = g.Key,
                        Classification = cls,
                        Diameters = string.Join(" / ", dias),
                        PassCount = g.Count()
                    });
                }
            }
            dgvFillers.ItemsSource = rows;
            _updating = false;

            lblSec2.Text = string.Format("② 填充金属（{0} 下 {1} 种）", method ?? "-", rows.Count);

            if (rows.Count > 0) dgvFillers.SelectedIndex = 0;   // 触发 SelectionChanged → RefreshParams
            // 兜底：同上，保证 ②→③ 一定刷新
            RefreshParams();
        }

        private void RefreshParams()
        {
            if (_updating) return;

            string method = SelectedKey(dgvMethods);
            string filler = SelectedKey(dgvFillers);
            _updating = true;
            var rows = new List<PqrProcessParamRow>();
            if (method != null && filler != null)
            {
                foreach (var p in _all.Where(p => MethodKey(p) == method && FillerKey(p) == filler)
                                      .OrderBy(p => p.Seq))
                {
                    rows.Add(new PqrProcessParamRow
                    {
                        WeldLayer = Str(p.WeldLayer),
                        WeldPass = Str(p.WeldPass),
                        CurrentType = Str(p.CurrentType),
                        Current = Range(p.WeldingCurrentMin, p.WeldingCurrentMax, "F0"),
                        Voltage = Range(p.ArcVoltageMin, p.ArcVoltageMax, "F0"),
                        Speed = Range(p.WeldingSpeedMin, p.WeldingSpeedMax, "F0"),
                        HeatInput = Num(p.HeatInput, "F2"),
                        FillerDiameter = Str(p.FillerMetalSpec),
                        TungstenType = Str(p.TungstenType),
                        TungstenDiameter = Num(p.TungstenDiameter, "F1"),
                        NozzleDiameter = Num(p.NozzleDiameter, "F1"),
                        MetalTransferMode = Str(p.MetalTransferMode),
                        ContactTipToWorkDistance = Num(p.ContactTipToWorkDistance, "F1")
                    });
                }
            }
            dgvParams.ItemsSource = rows;
            _updating = false;

            lblSec3.Text = string.Format("③ 焊接参数（{0} + {1}，共 {2} 条焊层/焊道记录）",
                method ?? "-", filler ?? "-", rows.Count);
        }

        // ---------- 分组键与取值辅助 ----------

        /// <summary>焊接方法分组键（同名方法归为一组，空值单独一组）。</summary>
        private static string MethodKey(PqrProcess p)
        {
            return string.IsNullOrWhiteSpace(p.WeldingMethodName) ? "(未填)" : p.WeldingMethodName.Trim();
        }

        /// <summary>填充金属分组键：优先牌号，无牌号则用分类代号（同一牌号的不同规格归为一种）。</summary>
        private static string FillerKey(PqrProcess p)
        {
            if (!string.IsNullOrWhiteSpace(p.FillerMetalGrade)) return p.FillerMetalGrade.Trim();
            if (!string.IsNullOrWhiteSpace(p.FillerMetalClassification)) return p.FillerMetalClassification.Trim();
            return "(未填)";
        }

        /// <summary>
        /// 取当前行的分组键。原版按隐藏列 "_key" 取值 —— ①②两张表的列数不同（② 多一列“分类代号”），
        /// 用固定列索引会导致取到“焊道数”而非分组键，进而使 ②→③ 下钻失效。
        /// WPF 版把该隐藏列绑定到强类型行类的 <c>Key</c> 属性，等价于读隐藏列且不受列顺序影响。
        /// </summary>
        private static string SelectedKey(System.Windows.Controls.DataGrid dgv)
        {
            var method = dgv.SelectedItem as PqrProcessMethodRow;
            if (method != null) return method.Key;
            var filler = dgv.SelectedItem as PqrProcessFillerRow;
            if (filler != null) return filler.Key;
            return null;
        }

        private static string Str(string s)
        {
            return string.IsNullOrWhiteSpace(s) ? "" : s;
        }

        /// <summary>数值格式化：0 与 null 视为「未实测」，显示空。</summary>
        /// <summary>范围显示：两侧都有写 "a~b"，只有一侧写 "≥a" / "≤b"。</summary>
        private static string Range(double? min, double? max, string fmt)
        {
            if (min.HasValue && max.HasValue) return min.Value.ToString(fmt) + "~" + max.Value.ToString(fmt);
            if (min.HasValue) return "≥" + min.Value.ToString(fmt);
            if (max.HasValue) return "≤" + max.Value.ToString(fmt);
            return "";
        }

        private static string Num(double? v, string fmt)
        {
            return v.HasValue && Math.Abs(v.Value) > 0.0001 ? v.Value.ToString(fmt) : "";
        }

        private static string PwhtName(PwhtCategory c)
        {
            // 显示名统一取 PwhtLabels（2026-11-13 用户定名）
            return PwhtLabels.ShortName(c);
        }
    }

    /// <summary>① 焊接方法行（对应原 dgvMethods：焊接方法 / 焊道数 / 填充金属数 + 隐藏 _key）。</summary>
    public sealed class PqrProcessMethodRow
    {
        public string Key { get; set; }
        public int PassCount { get; set; }
        public int FillerCount { get; set; }
    }

    /// <summary>② 填充金属行（对应原 dgvFillers：牌号 / 分类代号 / 规格(mm) / 焊道数 + 隐藏 _key）。</summary>
    public sealed class PqrProcessFillerRow
    {
        public string Key { get; set; }
        public string Classification { get; set; }
        public string Diameters { get; set; }
        public int PassCount { get; set; }
    }

    /// <summary>③ 焊接参数行（对应原 dgvParams 的 13 列）。</summary>
    public sealed class PqrProcessParamRow
    {
        public string WeldLayer { get; set; }
        public string WeldPass { get; set; }
        public string CurrentType { get; set; }
        public string Current { get; set; }
        public string Voltage { get; set; }
        public string Speed { get; set; }
        public string HeatInput { get; set; }
        public string FillerDiameter { get; set; }
        public string TungstenType { get; set; }
        public string TungstenDiameter { get; set; }
        public string NozzleDiameter { get; set; }
        public string MetalTransferMode { get; set; }
        public string ContactTipToWorkDistance { get; set; }
    }
}
