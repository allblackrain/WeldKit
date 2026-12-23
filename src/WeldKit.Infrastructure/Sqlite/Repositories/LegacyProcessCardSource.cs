using System;
using System.Collections.Generic;
using Microsoft.Data.Sqlite;
using WeldKit.Application.Abstractions.Welding;
using WeldKit.Domain.Models;

namespace WeldKit.Infrastructure.Sqlite.Repositories
{
    /// <summary>
    /// 从外部 WorkHub 本地库只读采集过程卡行（mbom / pressure_card_row / nozzle_card_row）。
    /// 目标库没有这三张表时返回空集合，不影响 WeldKit 自身功能。
    /// </summary>
    public sealed class LegacyProcessCardSource : IProcessCardSource
    {
        private readonly Func<string> _dbPathFactory;

        public LegacyProcessCardSource(Func<string> dbPathFactory)
        {
            _dbPathFactory = dbPathFactory ?? throw new ArgumentNullException("dbPathFactory");
        }

        public List<PressureCardRow> LoadPressure(string productNo)
        {
            var list = new List<PressureCardRow>();
            if (string.IsNullOrWhiteSpace(productNo)) return list;
            try
            {
                using (var conn = new SqliteConnection("Data Source=" + _dbPathFactory()))
                {
                    conn.Open();
                    using (var cmd = conn.CreateCommand())
                    {
                        cmd.CommandText = @"SELECT * FROM pressure_card_row
                            WHERE product_no=@p ORDER BY
                            CASE kind WHEN 'Pressure' THEN 0 WHEN 'Purchased' THEN 1
                                      WHEN 'Nozzle' THEN 2 WHEN 'ReinforcingRing' THEN 3 ELSE 4 END,
                            part_order, step_no";
                        cmd.Parameters.AddWithValue("@p", productNo.Trim());
                        using (var r = cmd.ExecuteReader())
                        {
                            while (r.Read())
                            {
                                list.Add(new PressureCardRow
                                {
                                    Id = r["id"] == DBNull.Value ? 0 : Convert.ToInt32(r["id"]),
                                    ProductNo = Str(r, "product_no"),
                                    Kind = Str(r, "kind"),
                                    PartOrder = Int(r, "part_order"),
                                    PartNo = Str(r, "part_no"),
                                    Standard = Str(r, "standard"),
                                    Name = Str(r, "name"),
                                    Material = Str(r, "material"),
                                    Spec = Str(r, "spec"),
                                    WeldNo = Str(r, "weld_no"),
                                    Quantity = Dbl(r, "quantity"),
                                    WallThickness = r["wall_thickness"] == DBNull.Value
                                        ? (double?)null : Convert.ToDouble(r["wall_thickness"]),
                                    StepNo = Int(r, "step_no"),
                                    StepName = Str(r, "step_name"),
                                    StepText = Str(r, "step_text"),
                                    Operator = Str(r, "operator"),
                                    ExamResult = Str(r, "exam_result"),
                                    Inspector = Str(r, "inspector")
                                });
                            }
                        }
                    }
                }
            }
            catch (SqliteException ex) when (ex.SqliteErrorCode == 1)
            {
                // no such table：独立部署的 WeldKit 库没有过程卡表
            }
            return list;
        }

        public Dictionary<string, List<NozzleCardRow>> LoadNozzle(string productNo)
        {
            var result = new Dictionary<string, List<NozzleCardRow>>(StringComparer.Ordinal);
            foreach (var card in NozzleCardKinds.All) result[card] = new List<NozzleCardRow>();
            if (string.IsNullOrWhiteSpace(productNo)) return result;
            try
            {
                using (var conn = new SqliteConnection("Data Source=" + _dbPathFactory()))
                {
                    conn.Open();
                    using (var cmd = conn.CreateCommand())
                    {
                        cmd.CommandText = @"SELECT card,nozzle,weld_no,step_name,step_text FROM nozzle_card_row
                            WHERE product_no=@p ORDER BY row_order,id";
                        cmd.Parameters.AddWithValue("@p", productNo.Trim());
                        using (var r = cmd.ExecuteReader())
                        {
                            while (r.Read())
                            {
                                string card = Str(r, "card");
                                if (!result.TryGetValue(card, out var list)) continue;
                                list.Add(new NozzleCardRow
                                {
                                    Nozzle = Str(r, "nozzle"),
                                    WeldNo = Str(r, "weld_no"),
                                    StepName = Str(r, "step_name"),
                                    StepText = Str(r, "step_text")
                                });
                            }
                        }
                    }
                }
            }
            catch (SqliteException ex) when (ex.SqliteErrorCode == 1)
            {
                // no such table
            }
            return result;
        }

        private static string Str(SqliteDataReader r, string col)
        {
            int i = r.GetOrdinal(col);
            return r.IsDBNull(i) ? "" : r.GetValue(i).ToString();
        }

        private static int Int(SqliteDataReader r, string col)
        {
            int i = r.GetOrdinal(col);
            return r.IsDBNull(i) ? 0 : Convert.ToInt32(r.GetValue(i));
        }

        private static double Dbl(SqliteDataReader r, string col)
        {
            int i = r.GetOrdinal(col);
            return r.IsDBNull(i) ? 0 : Convert.ToDouble(r.GetValue(i));
        }
    }
}
