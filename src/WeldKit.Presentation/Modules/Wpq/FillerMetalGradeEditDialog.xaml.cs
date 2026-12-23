using System;
using System.Collections.Generic;
using System.Data;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using WeldKit.Application.Abstractions.Wpq;
using WeldKit.Domain.Wpq.Models;

namespace WeldKit.Presentation.Modules.Wpq
{
    /// <summary>
    /// 填充金属牌号（商业牌号 → 分类代号）编辑对话框。
    ///
    /// <para>2026-11-06 改名：原「牌号/型号别名」→「填充金属牌号」，
    /// 与「填充金属」页里的「填充金属牌号表」标签页同名。</para>
    ///
    /// <para>「分类代号」2026-11-06 起由自由输入改为**下拉**，数据源是「填充金属类别」表
    /// （`filler_metal_categories`，标准表2~表4 的分类目录）。
    /// 为什么必须下拉：6.1.3 覆盖判定比的是分类代号**字符串全等**
    /// （`PqrApplicabilityService.FillerCovered`：`c == fm.ClassificationCode`），
    /// 手敲一个不存在的代号（少个连字符、大小写不同）判定直接判成「不覆盖」，而且不报错 ——
    /// 属于「存得下、判不出来」的静默错误。下拉从源头堵掉。</para>
    ///
    /// <para><b>2026-11-16 拆成「牌号 + 两张平级子表」</b>：一个牌号常常对应多套标准型号与多组冲击条件
    /// （J507 = GB/T 5117 E5015，也是 AWS A5.1 E7015；冲击可能是 -20℃/47J 与 -46℃/27J）。
    /// 牌号级字段（分类代号 / 药皮 / 焊剂 / 备注）在上半部分填一份，
    /// 标准级（标准 / 标准型号 / 试验温度 / 冲击功）在下方明细表里逐条增删。</para>
    /// </summary>
    public sealed partial class FillerMetalGradeEditDialog : Window
    {
        /// <summary>下拉项：一个分类代号。显示带类型（FeT-1-2（焊条）），存回库的仍是代号本身。</summary>
        private sealed class CodeItem
        {
            public string Code { get; set; }
            public string Display { get; set; }

            public override string ToString() { return Display; }
        }

        /// <summary>
        /// 明细表的一行。全部用字符串承载 —— 用户在单元格里可以中途只敲一个「-」，
        /// 绑到 <c>double?</c> 会在输入过程中报绑定错误；解析放到「确定」时统一做。
        /// </summary>
        private sealed class StandardRow
        {
            public string Standard { get; set; }
            public string StandardModel { get; set; }
        }

        /// <summary>冲击条件的一行（试验温度 / 冲击吸收能量）；同样用字符串承载输入中途的「-」。</summary>
        private sealed class ImpactRow
        {
            public string TestTemperature { get; set; }
            public string ImpactEnergy { get; set; }
        }

        private readonly List<StandardRow> _standardRows = new List<StandardRow>();
        private readonly List<ImpactRow> _impactRows = new List<ImpactRow>();

        /// <summary>编辑后的模型（确定时才写回仓储）。</summary>
        public FillerMetalGrade Grade { get; private set; }

        /// <param name="a">编辑对象；传 null = 新增。</param>
        /// <param name="repo">物料仓储 —— 用来取「填充金属类别」表里的分类代号做下拉数据源。</param>
        public FillerMetalGradeEditDialog(FillerMetalGrade a, IWpqMaterialRepository repo)
        {
            if (repo == null) throw new ArgumentNullException("repo");
            Grade = a ?? new FillerMetalGrade();
            InitializeComponent();
            Title = Grade.Id > 0 ? "编辑填充金属牌号" : "新增填充金属牌号";

            // 复刻原 InitializeUI：类型下拉项（无默认选中）、焊剂制造方法下拉项（默认“无/不适用”）
            cmbType.Items.Add("焊条");
            cmbType.Items.Add("焊丝");
            cmbType.Items.Add("填充丝");
            cmbType.Items.Add("焊丝-焊剂组合");
            cmbType.Items.Add("焊带");
            cmbType.Items.Add("焊剂");

            cmbFlux.Items.Add("（无/不适用）");
            cmbFlux.Items.Add("熔炼焊剂");
            cmbFlux.Items.Add("烧结焊剂");
            cmbFlux.SelectedIndex = 0;

            // 药皮类型（可编辑下拉）：给常用取值，避免"碱性药皮 / 碱性 / 低氢钠型"几种写法混用 ——
            // 6.1.3.3 判「碱性 → 非碱性」，写法不收敛就会漏判。冷门/自定义写法照样能敲进去。
            cmbCoating.Items.Add("碱性");
            cmbCoating.Items.Add("低氢钠型");
            cmbCoating.Items.Add("低氢钾型");
            cmbCoating.Items.Add("钛型");
            cmbCoating.Items.Add("钛钙型");
            cmbCoating.Items.Add("金红石");
            cmbCoating.Items.Add("氧化铁型");
            cmbCoating.Items.Add("纤维素型");

            LoadClassificationCodes(repo);

            // 原版：仅编辑（a != null）时回填，新增时保持空白
            if (a != null) LoadData();
            RefreshStandards();
            RefreshImpacts();
        }

        /// <summary>
        /// 分类代号下拉：取「填充金属类别」表全部启用行（按 id = 播种顺序，即标准表2~表4 的抄写顺序）。
        /// 同一代号只出现一次。
        /// </summary>
        private void LoadClassificationCodes(IWpqMaterialRepository repo)
        {
            var items = new List<CodeItem>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            DataTable dt = repo.GetAllFillerMetals();
            foreach (DataRow r in dt.Rows)
            {
                string code = Convert.ToString(r["classification_code"]).Trim();
                if (code.Length == 0 || !seen.Add(code)) continue;

                string type = Convert.ToString(r["filler_type"]).Trim();
                items.Add(new CodeItem
                {
                    Code = code,
                    Display = type.Length > 0 ? code + "（" + type + "）" : code
                });
            }

            cmbCode.ItemsSource = items;
            cmbCode.DisplayMemberPath = "Display";
        }

        /// <summary>对应原 LoadData()。</summary>
        private void LoadData()
        {
            txtGrade.Text = Grade.Grade ?? "";   // 商业牌号可空（库列是 NULL，TextBox.Text 不许 null）
            cmbType.SelectedItem = Grade.FillerType;
            SelectClassificationCode(Grade.ClassificationCode);
            cmbCoating.Text = Grade.CoatingType ?? "";   // 可编辑下拉：库里存的任意写法都能回显
            cmbFlux.SelectedItem = string.IsNullOrEmpty(Grade.FluxMethod) ? "（无/不适用）" : Grade.FluxMethod;
            if (cmbFlux.SelectedIndex < 0) cmbFlux.SelectedIndex = 0;
            txtRemarks.Text = Grade.Remarks;

            _standardRows.Clear();
            if (Grade.Standards != null)
            {
                foreach (var s in Grade.Standards)
                {
                    _standardRows.Add(new StandardRow
                    {
                        Standard = s.Standard,
                        StandardModel = s.StandardModel
                    });
                }
            }

            _impactRows.Clear();
            if (Grade.Impacts != null)
            {
                foreach (var i in Grade.Impacts)
                {
                    _impactRows.Add(new ImpactRow
                    {
                        TestTemperature = FormatNumber(i.TestTemperature),
                        ImpactEnergy = FormatNumber(i.ImpactEnergyJ)
                    });
                }
            }
        }

        /// <summary>数字 → 单元格文本：空值留空，整数不显示小数点（-20 而不是 -20.0）。</summary>
        private static string FormatNumber(double? v)
        {
            if (!v.HasValue) return "";
            double d = v.Value;
            return Math.Abs(d - Math.Round(d)) < 0.05 ? Math.Round(d).ToString("F0") : d.ToString("F1");
        }

        /// <summary>
        /// 回填分类代号：能在下拉里找到就选中；找不到（旧数据手敲过、或类别表里那一行被停用）
        /// 就临时补一条进去 —— 否则打开编辑框看到的分类代号是空的，一保存就把原值抹了。
        /// </summary>
        private void SelectClassificationCode(string code)
        {
            if (string.IsNullOrWhiteSpace(code)) return;
            code = code.Trim();

            var items = cmbCode.ItemsSource as List<CodeItem>;
            if (items != null)
            {
                foreach (var it in items)
                {
                    if (string.Equals(it.Code, code, StringComparison.OrdinalIgnoreCase))
                    {
                        cmbCode.SelectedItem = it;
                        return;
                    }
                }
            }

            items = items ?? new List<CodeItem>();
            var orphan = new CodeItem { Code = code, Display = code + "（类别表中已无此代号）" };
            items.Insert(0, orphan);
            cmbCode.ItemsSource = items;
            cmbCode.DisplayMemberPath = "Display";
            cmbCode.SelectedItem = orphan;
        }

        // ==================== 标准型号 / 冲击条件 ====================

        private void RefreshStandards()
        {
            // ItemsSource 重新指向同一个 List 不会刷新新增/删除的行 → 先清空再绑
            dgvStandards.ItemsSource = null;
            dgvStandards.ItemsSource = _standardRows;
        }

        private void BtnAddStandard_Click(object sender, RoutedEventArgs e)
        {
            var row = new StandardRow();
            _standardRows.Add(row);
            RefreshStandards();
            dgvStandards.SelectedItem = row;
            dgvStandards.ScrollIntoView(row);

            // 让新行直接进编辑状态（容器是异步生成的，等布局跑完再 BeginEdit）
            Dispatcher.BeginInvoke(new Action(() =>
            {
                if (dgvStandards.Columns.Count == 0) return;
                dgvStandards.CurrentCell = new DataGridCellInfo(row, dgvStandards.Columns[0]);
                dgvStandards.BeginEdit();
            }), DispatcherPriority.Background);
        }

        private void BtnDelStandard_Click(object sender, RoutedEventArgs e)
        {
            var row = dgvStandards.SelectedItem as StandardRow;
            if (row == null)
            {
                MessageBox.Show("请先在「标准型号」页里选中要删除的那一行。", "提示", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }
            _standardRows.Remove(row);
            RefreshStandards();
        }

        private void RefreshImpacts()
        {
            dgvImpacts.ItemsSource = null;
            dgvImpacts.ItemsSource = _impactRows;
        }

        private void BtnAddImpact_Click(object sender, RoutedEventArgs e)
        {
            var row = new ImpactRow();
            _impactRows.Add(row);
            RefreshImpacts();
            dgvImpacts.SelectedItem = row;
            dgvImpacts.ScrollIntoView(row);

            Dispatcher.BeginInvoke(new Action(() =>
            {
                if (dgvImpacts.Columns.Count == 0) return;
                dgvImpacts.CurrentCell = new DataGridCellInfo(row, dgvImpacts.Columns[0]);
                dgvImpacts.BeginEdit();
            }), DispatcherPriority.Background);
        }

        private void BtnDelImpact_Click(object sender, RoutedEventArgs e)
        {
            var row = dgvImpacts.SelectedItem as ImpactRow;
            if (row == null)
            {
                MessageBox.Show("请先在「冲击条件」页里选中要删除的那一行。", "提示", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }
            _impactRows.Remove(row);
            RefreshImpacts();
        }

        // ==================== 保存 ====================

        /// <summary>
        /// 对应原 SaveData()：先写回模型，再校验（分类代号必填；商业牌号与标准型号至少一个；
        /// 明细里的温度/冲击功数值有效）。
        /// </summary>
        private void BtnOk_Click(object sender, RoutedEventArgs e)
        {
            // 单元格还停在编辑态时值没提交，先提交
            dgvStandards.CommitEdit(DataGridEditingUnit.Cell, true);
            dgvStandards.CommitEdit(DataGridEditingUnit.Row, true);

            Grade.Grade = txtGrade.Text.Trim();
            Grade.FillerType = cmbType.SelectedItem?.ToString();

            var sel = cmbCode.SelectedItem as CodeItem;
            Grade.ClassificationCode = sel == null ? "" : sel.Code.Trim();

            Grade.CoatingType = (cmbCoating.Text ?? "").Trim();

            string flux = cmbFlux.SelectedItem?.ToString();
            Grade.FluxMethod = (flux == "（无/不适用）") ? "" : (flux ?? "");

            Grade.Remarks = txtRemarks.Text.Trim();

            // ---- 标准型号（先解析，下面的"牌号或型号至少一个"要看解析结果）----
            var standards = new List<FillerMetalGradeStandard>();
            foreach (var r in _standardRows)
            {
                string std = (r.Standard ?? "").Trim();
                string model = (r.StandardModel ?? "").Trim();
                // 整行空 → 忽略（界面允许留空行）
                if (std.Length == 0 && model.Length == 0) continue;

                standards.Add(new FillerMetalGradeStandard
                {
                    Standard = std,
                    StandardModel = model,
                    SortOrder = standards.Count
                });
            }
            Grade.Standards = standards;

            // ---- 冲击条件（试验温度 / 冲击吸收能量，与标准型号无关）----
            var impacts = new List<FillerMetalGradeImpact>();
            for (int i = 0; i < _impactRows.Count; i++)
            {
                var r = _impactRows[i];

                double? temp = null;
                string tempText = (r.TestTemperature ?? "").Trim();
                if (tempText.Length > 0)
                {
                    double v;
                    if (!double.TryParse(tempText, out v) || v < -200 || v > 200)
                    {
                        MessageBox.Show(string.Format("冲击条件第 {0} 行的试验温度「{1}」不是有效数值（应为 -200 ~ 200 ℃）。", i + 1, tempText),
                            "提示", MessageBoxButton.OK, MessageBoxImage.Warning);
                        return;
                    }
                    temp = Math.Round(v, 1);
                }

                double? impact = null;
                string impactText = (r.ImpactEnergy ?? "").Trim();
                if (impactText.Length > 0)
                {
                    double v;
                    if (!double.TryParse(impactText, out v) || v <= 0 || v > 300)
                    {
                        MessageBox.Show(string.Format("冲击条件第 {0} 行的冲击吸收能量「{1}」不是有效数值（应为 0 ~ 300 J）。", i + 1, impactText),
                            "提示", MessageBoxButton.OK, MessageBoxImage.Warning);
                        return;
                    }
                    impact = Math.Round(v, 1);
                }

                if (!temp.HasValue && !impact.HasValue) continue;   // 整行空

                impacts.Add(new FillerMetalGradeImpact
                {
                    TestTemperature = temp,
                    ImpactEnergyJ = impact,
                    SortOrder = impacts.Count
                });
            }
            Grade.Impacts = impacts;

            if (string.IsNullOrEmpty(Grade.ClassificationCode))
            {
                MessageBox.Show("请选择分类代号（必填）！\n该值直接作为填充金属分类代号用于评定覆盖判定；\n下拉里没有的，先到「填充金属类别」页新增一个。",
                    "提示", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            // 商业牌号允许为空（只有标准型号的焊材），但"牌号和型号都空"的整条记录解析不到任何输入，
            // 等于一条永远查不回来的死数据 —— 所以这里要求两者至少有一个。
            bool anyModel = standards.Exists(s => !string.IsNullOrWhiteSpace(s.StandardModel));
            if (string.IsNullOrEmpty(Grade.Grade) && !anyModel)
            {
                MessageBox.Show(
                    "商业牌号与标准型号至少要填一个。\n\n" +
                    "没有商业牌号的焊材（如只写 GB/T 5117 E5015）可以把牌号留空，\n" +
                    "但要先在「标准型号」页里填上型号 —— 否则录入 PQR/pWPS 时填什么都不可能解析到这一行。",
                    "提示", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            bool anyImpactWithoutTemp = impacts.Exists(x => x.ImpactEnergyJ.HasValue && !x.TestTemperature.HasValue);
            if (anyImpactWithoutTemp)
            {
                var answer = MessageBox.Show(
                    "有冲击条件填了冲击吸收能量但没填试验温度。\n\n" +
                    "没有温度就分不清「-20℃/47J」和「-46℃/27J」是两组不同的要求，后续核对时会看不出差别。\n\n" +
                    "仍要保存吗？",
                    "提示", MessageBoxButton.YesNo, MessageBoxImage.Question);
                if (answer != MessageBoxResult.Yes) return;
            }

            DialogResult = true;
        }

        private void BtnCancel_Click(object sender, RoutedEventArgs e)
        {
            DialogResult = false;
        }
    }
}
