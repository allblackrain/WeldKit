using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using WeldKit.Application.Abstractions.Wpq;
using WeldKit.Domain.Wpq.Models;

namespace WeldKit.Presentation.Modules.Wpq
{
    /// <summary>
    /// 换热管与管板（附录E）、螺柱电弧焊（附录F）评定的只读详情卡片。
    /// 这两类评定的数据是「单一焊接方法 + 单一填充金属」的平表，库里没有按焊层/焊道的
    /// 方法/焊材子表，因此不做三级下钻，而是把整条记录按分组以「标签-值」形式只读展示。
    ///
    /// 原版由 <see cref="ShowTubeToTubeSheet"/> / ShowStudWeld 两个静态入口构建
    /// （附录F 的 ShowStudWeld 于 2026-11-27 删除：附录F 并入 pqr 后走普通 PQR 详情）
    /// 「分组 + 标签 + 值」列表后弹出；本版按分层约定改为由调用方传入端口（不引用 Infrastructure）。
    /// </summary>
    public sealed partial class QualificationDetailCard : Window
    {
        private const double LabelX = 15;        // 左列标签起点
        private const double RightOffset = 470;  // 右列相对左列的偏移
        private const double LabelW = 160;
        private const double ValueW = 290;
        private const double RowH = 26;

        private QualificationDetailCard(string title, List<(string Group, string Label, string Value)> items)
        {
            InitializeComponent();
            Title = title;
            Build(items);
        }

        /// <summary>按原版算法排版：分组标题独占一行，字段两列并排，值超长省略并挂 ToolTip。</summary>
        private void Build(List<(string Group, string Label, string Value)> items)
        {
            double y = 12;
            int col = 0;
            string lastGroup = null;

            foreach (var it in items)
            {
                if (it.Group != lastGroup)
                {
                    if (col == 1) { col = 0; y += RowH; }
                    AddText(it.Group, LabelX, y, 940, 13, FontWeights.Bold, Color.FromRgb(0, 90, 160));
                    y += 30;
                    lastGroup = it.Group;
                    col = 0;
                }

                double x = col == 0 ? LabelX : LabelX + RightOffset;
                AddText(it.Label, x, y, LabelW, 12, FontWeights.Normal, Color.FromRgb(90, 90, 90), TextAlignment.Right);

                string value = it.Value ?? "";
                var lblValue = AddText(value, x + LabelW + 5, y, ValueW, 12, FontWeights.Normal,
                                       Color.FromRgb(30, 30, 30));
                lblValue.ToolTip = value;

                if (col == 0) col = 1;
                else { col = 0; y += RowH; }
            }

            pnlContent.Height = y + RowH + 12;
        }

        private TextBlock AddText(string text, double left, double top, double width, double fontSize,
                                  FontWeight weight, Color color, TextAlignment align = TextAlignment.Left)
        {
            var tb = new TextBlock
            {
                Text = text,
                Width = width,
                FontSize = fontSize,
                FontWeight = weight,
                Foreground = new SolidColorBrush(color),
                TextAlignment = align,
                TextWrapping = TextWrapping.NoWrap,
                TextTrimming = TextTrimming.CharacterEllipsis
            };
            Canvas.SetLeft(tb, left);
            Canvas.SetTop(tb, top);
            pnlContent.Children.Add(tb);
            return tb;
        }

        private void BtnClose_Click(object sender, RoutedEventArgs e)
        {
            DialogResult = false;
        }

        // ---------- 换热管与管板（附录E） ----------

        /// <summary>对应原 QualificationDetailCard.ShowTubeToTubeSheet（附录E，8 个分组 / 65 个字段）。</summary>
        public static void ShowTubeToTubeSheet(Window owner, IWpqPqrRepository repo, int id)
        {
            if (repo == null) throw new ArgumentNullException("repo");
            var pqr = repo.GetById(id);
            if (pqr == null) { Warn(owner); return; }
            ShowTubeToTubeSheet(owner, TubeToTubeSheetPqrProjection.From(pqr));
        }

        /// <summary>附录E 详情（数据来源已是 pqr + pqr_tube_sheet，这里接投影对象）。</summary>
        private static void ShowTubeToTubeSheet(Window owner, TubeToTubeSheetPqr p)
        {
            var items = new List<(string Group, string Label, string Value)>();
            Action<string, string, string> add = (g, l, v) => items.Add((g, l, v));

            const string G1 = "评定与适用范围 (E.5.1)";
            add(G1, "评定编号", S(p.PqrNo));
            add(G1, "试件类别 (E.2)", S(p.CouponType));
            add(G1, "焊接方法", S(p.WeldingMethodName));
            add(G1, "机动化程度", S(p.MechanizationLevel));
            add(G1, "焊接位置", S(p.WeldPosition));
            add(G1, "焊接方向", S(p.WeldingDirection));
            add(G1, "焊接道数", p.IsSinglePass ? "单道焊" : "多道焊");
            add(G1, "模拟焊缝数量", I(p.SimulatedWeldCount));
            add(G1, "适用换热管壁厚(mm)", Range(p.QualifiedTubeWallThicknessMin, p.QualifiedTubeWallThicknessMax));
            // E.5.1.3：2026-11-12 按用户口径改为上限 = 1.1 × 试件 B
            add(G1, "适用孔桥宽度(mm)", p.QualifiedBridgeWidthMax.HasValue ? "≤" + N(p.QualifiedBridgeWidthMax) : "");

            const string G2 = "管板 (E.2)";
            add(G2, "母材牌号", S(p.TubeSheetBaseMetalGrade));
            add(G2, "类别号", S(p.TubeSheetBaseMetalCategory));
            add(G2, "管板厚度(mm)", N(p.TubeSheetThickness));
            add(G2, "管板是否堆焊", B(p.IsTubeSheetClad));
            add(G2, "堆焊层材质", S(p.CladdingMaterial));
            add(G2, "堆焊层厚度(mm)", N(p.CladdingThickness));

            const string G3 = "换热管";
            add(G3, "母材牌号", S(p.TubeBaseMetalGrade));
            add(G3, "类别号", S(p.TubeBaseMetalCategory));
            add(G3, "管外径(mm)", N(p.TubeOuterDiameter));
            add(G3, "公称壁厚 b(mm)", N(p.TubeWallThickness));
            add(G3, "管长(mm)", N(p.TubeLength));

            const string G4 = "管孔";
            add(G4, "孔径(mm)", N(p.TubeHoleDiameter));
            add(G4, "孔径允许偏差(mm)", N(p.TubeHoleDiameterTolerance));
            add(G4, "孔中心距 K(mm)", N(p.TubeHolePitch));
            add(G4, "排列方式", S(p.TubeHolePattern));
            add(G4, "坡口深度(mm)", N(p.TubeHoleGrooveDepth));
            add(G4, "坡口角度(°)", N(p.TubeHoleGrooveAngle));
            add(G4, "管端伸出(mm)", N(p.TubeProjection));
            add(G4, "管端内缩(mm)", N(p.TubeRecess));
            add(G4, "孔桥宽度 B(mm)", N(p.BridgeWidth));

            const string G5 = "填充金属与焊接参数";
            add(G5, "牌号", S(p.FillerMetalGrade));
            add(G5, "分类代号", S(p.FillerMetalClassification));
            add(G5, "规格", p.FillerMetalSpec ?? "");
            add(G5, "预置填充金属", B(p.HasPresetFillerMetal));
            add(G5, "根部自熔焊", B(p.IsRootSelfFusion));
            add(G5, "电源种类及极性", S(p.CurrentType));
            add(G5, "焊接电流(A)", N(p.WeldingCurrent));
            add(G5, "电弧电压(V)", N(p.ArcVoltage));
            add(G5, "焊接速度(mm/min)", N(p.WeldingSpeed));
            add(G5, "预热温度(℃)", N(p.PreheatTemp));
            add(G5, "道间温度(℃)", N(p.InterpassTemp));

            const string G6 = "焊后热处理";
            add(G6, "热处理类别", PwhtName(p.PwhtCategory));
            add(G6, "保温温度(℃)", S(p.PwhtTemperature));
            add(G6, "保温时间(h)", N(p.PwhtHoldTime));

            const string G7 = "检验结果 (E.5.4)";
            // 2026-11-12：焊脚实测/外观缺陷/外观尺寸/金相细项已从库与模型删除，
            // 只留外观与渗透结论 + 焊脚高度 l 的设计要求（判定用）。
            add(G7, "外观检验", S(p.VisualInspectionResult));
            add(G7, "渗透检测", S(p.PtResult));
            add(G7, "焊脚高度 l:规定(mm)", N(p.MinFilletLegSizeRequired));

            const string G8 = "评定结论";
            add(G8, "结果", S(p.Result));
            add(G8, "焊工", S(p.WelderName));
            add(G8, "焊接日期", p.WeldingDate > DateTime.MinValue ? p.WeldingDate.ToString("yyyy-MM-dd") : "");
            add(G8, "批准人", S(p.ApprovedBy));
            add(G8, "批准日期", p.ApprovalDate.HasValue ? p.ApprovalDate.Value.ToString("yyyy-MM-dd") : "");
            // 2026-11-09 下午恢复：上午按死列盘点删掉的只读展示行，随签字栏四环节一起补回，
            // 并加上原本没有的日期。螺柱焊详情卡不补 —— 那边模型与库列仍按上午决定删除。
            add(G8, "第三方检验", S(p.ThirdPartyInspector));
            add(G8, "第三方检验日期", p.ThirdPartyInspectionDate.HasValue
                ? p.ThirdPartyInspectionDate.Value.ToString("yyyy-MM-dd") : "");
            add(G8, "备注", S(p.Remarks));

            var card = new QualificationDetailCard("换热管与管板评定详情（只读） - " + p.PqrNo, items);
            if (owner != null) card.Owner = owner;
            card.ShowDialog();
        }

        // ---------- 取值与格式化辅助 ----------

        private static void Warn(Window owner)
        {
            MessageBox.Show(owner, "未找到该评定记录（可能已被删除）。", "提示",
                MessageBoxButton.OK, MessageBoxImage.Warning);
        }

        private static string S(string s)
        {
            return string.IsNullOrWhiteSpace(s) ? "" : s.Trim();
        }

        private static string B(bool b) { return b ? "是" : "否"; }

        private static string B(bool? b) { return b.HasValue ? (b.Value ? "是" : "否") : ""; }

        private static string I(int? v) { return v.HasValue ? v.Value.ToString() : ""; }

        private static string N(double? v) { return v.HasValue ? v.Value.ToString("0.##") : ""; }

        private static string N(double v) { return v > 0 ? v.ToString("0.##") : ""; }

        private static string Range(double? min, double? max)
        {
            if (!min.HasValue && !max.HasValue) return "";
            string lo = min.HasValue ? min.Value.ToString("0.##") : "—";
            if (!max.HasValue) return "≥" + lo;
            return lo + "~" + max.Value.ToString("0.##");
        }

        /// <summary>把 JSON 数组形式存的明细（如 "1.5,2.0"）转成可读文本。</summary>
        private static string Clean(string raw)
        {
            if (string.IsNullOrWhiteSpace(raw)) return "";
            return raw.Trim().Trim('[', ']').Replace("\"", "").Replace(",", "、");
        }

        private static string PwhtName(PwhtCategory c)
        {
            // 显示名统一取 PwhtLabels（2026-11-13 用户定名）
            return PwhtLabels.ShortName(c);
        }
    }
}
