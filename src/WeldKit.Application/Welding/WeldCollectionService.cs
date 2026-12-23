using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using WeldKit.Application.Abstractions;
using WeldKit.Application.Abstractions.Welding;
using WeldKit.Domain.Models;
using WeldKit.Domain.Rules;

namespace WeldKit.Application.Welding
{
    /// <summary>
    /// 焊缝数据收集服务（焊接数据页「从工艺卡收集」，2026-12-14）：
    /// 读本地库三处数据源，交给 <see cref="WeldCollectionRules"/> 生成焊缝行。
    ///
    /// <list type="table">
    /// <item><term>mbom</term><description>材质/规格/数量，以及按管口件号反查法兰与接管</description></item>
    /// <item><term>pressure_card_row</term><description>受压元件过程卡主要受压件（A 类），含表头填的焊缝编号</description></item>
    /// <item><term>nozzle_card_row</term><description>接管过程卡四类卡（B / C / D 类），编号是图纸编号，原样搬</description></item>
    /// </list>
    ///
    /// <para>只读不写：收集结果回界面由用户确认后再「保存」，收集本身不落库、不改工艺卡。</para>
    /// </summary>
    public sealed class WeldCollectionService
    {
        private readonly ISqliteQueryExecutor _sqlite;
        private readonly Func<string> _localDbPathFactory;
        private readonly IProcessCardSource _processCards;

        public WeldCollectionService(ISqliteQueryExecutor sqlite, Func<string> localDbPathFactory,
            IProcessCardSource processCards)
        {
            _sqlite = sqlite ?? throw new ArgumentNullException(nameof(sqlite));
            _localDbPathFactory = localDbPathFactory ?? throw new ArgumentNullException(nameof(localDbPathFactory));
            _processCards = processCards ?? throw new ArgumentNullException(nameof(processCards));
        }

        /// <summary>按产品编号收集焊缝行；缺哪张卡会在 <c>Notes</c> 里点明，不抛。</summary>
        public WeldCollectionRules.Outcome Collect(string productNo)
        {
            if (string.IsNullOrWhiteSpace(productNo)) throw new ArgumentException("产品编号不能为空", nameof(productNo));
            string no = productNo.Trim();

            List<BomItem> bom = LoadBom(no);
            List<PressureCardRow> pressure = _processCards.LoadPressure(no) ?? new List<PressureCardRow>();
            Dictionary<string, List<NozzleCardRow>> nozzle = _processCards.LoadNozzle(no)
                ?? new Dictionary<string, List<NozzleCardRow>>();

            var outcome = WeldCollectionRules.Collect(bom, pressure, nozzle);

            if (bom.Count == 0)
            {
                outcome.Note("所连数据库没有产品 " + no + " 的 mbom 数据：材质/规格/附件与换热管数量取不到。"
                    + "如需「从工艺卡收集」，请将 Sqlite.WeldingDbPath 指向含 mbom / pressure_card_row / nozzle_card_row 的库");
            }
            if (pressure.Count == 0)
            {
                outcome.Note("所连数据库没有受压元件过程卡（pressure_card_row）：A 类为空");
            }
            if (nozzle.Values.All(v => v == null || v.Count == 0))
            {
                outcome.Note("所连数据库没有接管过程卡（nozzle_card_row）：B / C / D 类为空");
            }
            return outcome;
        }

        /// <summary>读 mbom（件号/名称/材质/规格/数量/数字件号）；字段缺失按空串处理。</summary>
        private List<BomItem> LoadBom(string productNo)
        {
            var list = new List<BomItem>();
            string connStr = "Data Source=" + _localDbPathFactory();
            // 独立部署的 WeldKit 库没有 mbom 表：直接返回空，由 Collect 给出提示，不抛异常
            if (!_sqlite.TableExists(connStr, "mbom")) return list;
            var p = _sqlite.CreateParameter("@p", productNo);
            var rows = _sqlite.QueryToListDict(connStr,
                "SELECT part_no, name, material, spec, quantity, numeric_part_no FROM mbom WHERE product_no=@p ORDER BY id", p);
            if (rows == null) return list;

            foreach (var d in rows)
            {
                list.Add(new BomItem
                {
                    PartNum = Val(d, "part_no"),
                    Name = Val(d, "name"),
                    Material = Val(d, "material"),
                    Spec = Val(d, "spec"),
                    Quantity = Number(Val(d, "quantity")),
                    PartNo = Val(d, "numeric_part_no")
                });
            }
            return list;
        }

        private static string Val(Dictionary<string, string> row, string key)
        {
            string v;
            return row != null && row.TryGetValue(key, out v) && v != null ? v.Trim() : "";
        }

        private static double Number(string text)
        {
            double v;
            return double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out v) ? v : 0;
        }
    }
}
