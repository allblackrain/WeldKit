using System;
using System.Collections.Generic;
using Microsoft.Data.Sqlite;
using WeldKit.Infrastructure.Sqlite.Project;
using System.IO;
using WeldKit.Application.Abstractions;
using WeldKit.Application.Abstractions.Welding;
using WeldKit.Domain.Logging;
using WeldKit.Domain.Models;

namespace WeldKit.Infrastructure.Sqlite.Repositories
{
    /// <summary>
    /// 焊接数据仓储。
    /// 原 Welding/Data/WeldingDbService.cs 原样迁入，三处外壳改动：
    /// 1. 硬编码共享路径 → 注入的 SqliteDatabasePaths（设置可配）；
    /// 2. 静态方法 → 实例方法（路径来自端口）；
    /// 3. 移除对 Excel 工作簿目录（Globals.ThisAddIn）的依赖，本地库路径由设置指定。
    /// SQL 全部保持原样；表结构定义统一收归 <c>WeldLocalSchema</c>（2026-11-10）。
    /// <para>- <c>WeldKit_Welding.db</c>：本地项目库，按 <c>product_no</c> 分区存 product_info / welds / wps_process</para>
    /// <para>旧库 <c>mpp_db.db</c> 与 <c>旧版工艺库</c> **均已退役**（2026-10-12），程序不再读写；
    /// 原先从 <c>旧版工艺库</c> 取的两项参考数据改为"待接入"桩（见文件末尾 region）。</para>
    /// </summary>
    public sealed class WeldingRepository : IWeldingRepository
    {
        private readonly SqliteDatabasePaths _paths;

        public WeldingRepository(SqliteDatabasePaths paths)
        {
            if (paths == null)
            {
                throw new ArgumentNullException("paths");
            }
            _paths = paths;
        }

        /// <summary>
        /// 确保本地项目库 <c>WeldKit_Welding.db</c> 存在（目录不存在则创建）**并确保各表齐全**，返回其路径。
        ///
        /// <para>
        /// 库结构规范化（2026-10-12）：焊接数据不再跟随"工作簿所在目录"的 mpp_db.db，
        /// 统一放进个人电脑上的 WeldKit_Welding.db；多项目按 <c>product_no</c> 分区共存。
        /// 建表兜底仍必需：只要目标位置是空库 / 旧库 / 别的程序建的库，读取就会抛
        /// "no such table: welds"。
        /// </para>
        /// </summary>
        public string EnsureLocalDb()
        {
            string dbPath = _paths.WeldingDbPath;
            SqliteDatabasePaths.EnsureDbFile(dbPath);
            EnsureTables(dbPath);
            return dbPath;
        }

        /// <summary>
        /// 确保本地项目库的表齐全。
        ///
        /// <para>
        /// 2026-11-10：本类原先自带一份 <c>product_info</c> / <c>welds</c> / <c>wps_process</c>
        /// 建表脚本，其中 <c>product_info</c> 与 <c>WeldLocalSchema</c> 重复定义（两份目前一致，
        /// 但改一处漏一处就会静默不一致）。现在结构定义只留一份，这里只转调；
        /// <c>Initialize</c> 内部表齐全时是空操作，可在多个入口放心兜底调用。
        /// </para>
        /// </summary>
        public void EnsureTables(string dbPath)
        {
            using (var conn = new SqliteConnection("Data Source=" + dbPath + ";"))
            {
                conn.Open();
                WeldLocalSchema.Initialize(conn);
            }
        }

        /// <summary>
        /// 按产品编号删除表内数据（分区保存的第一步）。
        /// 编号为空时条件恒真 → 删除全表，保持"库结构规范化之前"的旧行为。
        /// </summary>
        private static void DeleteByProduct(SqliteConnection conn, SqliteTransaction tran, string table, string productNo)
        {
            using (var cmd = new SqliteCommand(
                "DELETE FROM \"" + table + "\" WHERE (@product_no = '' OR product_no = @product_no)", conn, tran))
            {
                cmd.Parameters.AddWithValue("@product_no", productNo ?? string.Empty);
                cmd.ExecuteNonQuery();
            }
        }


        /// <summary>取该产品编号在 product_info 的第一行主键；没有返回 0。</summary>
        private static long GetProductInfoId(SqliteConnection conn, SqliteTransaction tran, string productNo)
        {
            using (var cmd = new SqliteCommand(
                "SELECT id FROM \"product_info\" WHERE product_no=@p ORDER BY id LIMIT 1", conn, tran))
            {
                cmd.Parameters.AddWithValue("@p", productNo ?? "");
                object v = cmd.ExecuteScalar();
                return v == null || v == DBNull.Value ? 0 : Convert.ToInt64(v);
            }
        }

        #region 读取 product / welds / wps_process

        public List<ProductInfoModel> LoadProductInfos(string dbPath, string productNo = null)
        {
            var list = new List<ProductInfoModel>();
            string cs = "Data Source=" + dbPath + ";";
            using (var conn = new SqliteConnection(cs))
            {
                conn.Open();
                using (var cmd = new SqliteCommand(
                    "SELECT * FROM \"product_info\" WHERE (@product_no = '' OR product_no = @product_no)", conn))
                {
                    cmd.Parameters.AddWithValue("@product_no", productNo ?? string.Empty);
                    using (var r = cmd.ExecuteReader())
                    {
                        while (r.Read())
                        {
                            list.Add(new ProductInfoModel
                            {
                                ProductNumber = GetStr(r, "product_no"),
                                ProductName = GetStr(r, "product_name"),
                                DrawingNumber = GetStr(r, "drawing_no"),
                                VesselCategory = GetStr(r, "vessel_category")
                            });
                        }
                    }
                }
            }
            return list;
        }

        /// <summary>加载某产品编号的焊缝数据并按 weld_id 关联焊接明细（编号为空则返回全部）。</summary>
        public List<WeldDataModel> LoadWeldData(string dbPath, string productNo = null)
        {
            var welds = new List<WeldDataModel>();
            string cs = "Data Source=" + dbPath + ";";
            using (var conn = new SqliteConnection(cs))
            {
                conn.Open();
                using (var cmd = new SqliteCommand(
                    "SELECT * FROM \"welds\" WHERE (@product_no = '' OR product_no = @product_no) ORDER BY id", conn))
                {
                    cmd.Parameters.AddWithValue("@product_no", productNo ?? string.Empty);
                    using (var r = cmd.ExecuteReader())
                    {
                        while (r.Read())
                        {
                            var w = new WeldDataModel
                            {
                                Id = r.IsDBNull(r.GetOrdinal("id")) ? 0 : r.GetInt32(r.GetOrdinal("id")),
                                WeldNo = GetStr(r, "weld_no"),
                                Part = GetStr(r, "part"),
                                Diameter = GetNullableDouble(r, "diameter"),
                                Length = GetNullableDouble(r, "length"),
                                Material1 = GetStr(r, "material1"),
                                Material2 = GetStr(r, "material2"),
                                PlateThickness1 = GetNullableDouble(r, "plate_thickness1"),
                                PlateThickness2 = GetNullableDouble(r, "plate_thickness2"),
                                PipeThickness = GetNullableDouble(r, "pipe_thickness"),
                                FootHeight = GetNullableDouble(r, "foot_height"),
                                TubeCount = GetNullableInt(r, "tube_count"),
                                HeatTreatment = GetYesNo(r, "heat_treatment"),
                                RTRatio = GetStr(r, "rt_ratio"),
                                RTLevel = GetStr(r, "rt_level"),
                                UTRatio = GetStr(r, "ut_ratio"),
                                UTLevel = GetStr(r, "ut_level"),
                                MTRatio = GetStr(r, "mt_ratio"),
                                MTLevel = GetStr(r, "mt_level"),
                                PTRatio = GetStr(r, "pt_ratio"),
                                PTLevel = GetStr(r, "pt_level"),
                                IsolationLayer = GetYesNo(r, "isolation_layer"),
                                CorrosionLayer = GetYesNo(r, "corrosion_layer"),
                                ImpactTest = GetYesNo(r, "impact_test"),
                                IsCladPlate = GetNullableInt(r, "is_clad") == 1,
                                CladGrade = GetStr(r, "clad_grade"),
                                CladThickness = GetNullableDouble(r, "clad_thickness"),
                                // 节点图（2026-11-26）：老库首次打开会由 WeldLocalSchema 补列
                                NodePictureCode = GetStr(r, "node_picture_code"),
                                NodePicture = GetStr(r, "node_picture")
                            };
                            welds.Add(w);
                        }
                    }
                }
                // 加载关联焊接数据（按主键 weld_id == welds.id 关联，避免 weld_no 重复导致错配）
                var weldDataMap = LoadWeldingData(dbPath, productNo);
                foreach (var w in welds)
                {
                    w.WeldingDataList = weldDataMap.FindAll(x => x.WeldDataId == w.Id);
                }
            }
            return welds;
        }

        public List<WeldingDataModel> LoadWeldingData(string dbPath, string productNo = null)
        {
            var list = new List<WeldingDataModel>();
            string cs = "Data Source=" + dbPath + ";";
            using (var conn = new SqliteConnection(cs))
            {
                conn.Open();
                using (var cmd = new SqliteCommand(
                    "SELECT * FROM \"wps_process\" WHERE (@product_no = '' OR product_no = @product_no) ORDER BY id", conn))
                {
                    cmd.Parameters.AddWithValue("@product_no", productNo ?? string.Empty);
                    using (var r = cmd.ExecuteReader())
                    {
                        while (r.Read())
                        {
                            list.Add(new WeldingDataModel
                            {
                                Id = r.IsDBNull(r.GetOrdinal("id")) ? 0 : r.GetInt32(r.GetOrdinal("id")),
                                WeldDataId = GetNullableInt(r, "weld_id") ?? 0,
                                WeldNo = GetStr(r, "weld_no"),
                                Layer = GetStr(r, "weld_layer"),
                                Pass = GetStr(r, "weld_pass"),
                                Method = GetStr(r, "welding_method_name"),
                                PQRNo = GetStr(r, "pqr_no"),
                                WelderCode = GetStr(r, "welder_code"),
                                FillerBrand = GetStr(r, "filler_metal_grade"),
                                FillerSpec = GetStr(r, "filler_metal_spec"),
                                FluxBrand = GetStr(r, "flux_grade"),
                                CurrentMin = GetStr(r, "welding_current_min"),
                                CurrentMax = GetStr(r, "welding_current_max"),
                                VoltageMin = GetStr(r, "arc_voltage_min"),
                                VoltageMax = GetStr(r, "arc_voltage_max"),
                                SpeedMin = GetStr(r, "welding_speed_min"),
                                SpeedMax = GetStr(r, "welding_speed_max"),
                                TungstenDiameter = GetStr(r, "tungsten_diameter"),
                                ShieldingGas = GetStr(r, "shielding_gas_type"),
                                GasFlow = GetStr(r, "shielding_gas_flow"),
                                PowerPolarity = GetStr(r, "current_type"),
                                CurrentBaseMin = GetStr(r, "welding_current_base_min"),
                                CurrentBaseMax = GetStr(r, "welding_current_base_max")
                            });
                        }
                    }
                }
            }
            return list;
        }

        #endregion

        #region 保存（按产品编号覆盖保存：只删该编号的行后重插）

        /// <summary>
        /// 按产品编号覆盖保存 product_info / welds / wps_process（事务）：
        /// **只删该产品编号的焊接数据**，其他产品的记录保留。
        ///
        /// <para>
        /// `product_info` 是工艺过程卡与焊接模块共用的表：这里**只更新名称/图号/容器类别三列**，
        /// 绝不删行重插 —— 否则工艺侧填的厂家、背面清根、焊接试件、热处理要求会被清空。
        /// 编号为空时不动 `product_info`（避免误删全表），焊接两表仍按旧语义清空。
        /// </para>
        /// </summary>
        public void SaveAll(string dbPath, string productNo, List<ProductInfoModel> products, List<WeldDataModel> welds)
        {
            EnsureTables(dbPath);
            string cs = "Data Source=" + dbPath + ";";
            using (var conn = new SqliteConnection(cs))
            {
                conn.Open();
                using (var tran = conn.BeginTransaction())
                {
                    // product_info **不删**：它是工艺过程卡与焊接模块共用的一张表，
                    // 工艺侧还写着 7 个指定厂家、背面清根、两个焊接试件、三个热处理要求。
                    // 这里只更新本模块负责的三列（名称/图号/容器类别），没有该编号才插一行。
                    DeleteByProduct(conn, tran, "welds", productNo);
                    DeleteByProduct(conn, tran, "wps_process", productNo);

                    // 一个产品一份 WPS = product_info 里该编号的第一行；welds.wps_id 指向它
                    long wpsId = 0;
                    if (!string.IsNullOrWhiteSpace(productNo))
                    {
                        foreach (var d in products)
                        {
                            long existingId = GetProductInfoId(conn, tran, productNo);
                            if (existingId > 0)
                            {
                                using (var cmd = new SqliteCommand(
                                    "UPDATE \"product_info\" SET product_name=@n, drawing_no=@d, vessel_category=@vc WHERE id=@id",
                                    conn, tran))
                                {
                                    cmd.Parameters.AddWithValue("@n", (object)d.ProductName ?? "");
                                    cmd.Parameters.AddWithValue("@d", (object)d.DrawingNumber ?? "");
                                    cmd.Parameters.AddWithValue("@vc", (object)d.VesselCategory ?? "");
                                    cmd.Parameters.AddWithValue("@id", existingId);
                                    cmd.ExecuteNonQuery();
                                }
                                if (wpsId == 0) wpsId = existingId;
                            }
                            else
                            {
                                using (var cmd = new SqliteCommand(
                                    "INSERT INTO \"product_info\" (product_no, product_name, drawing_no, vessel_category) VALUES (@p,@n,@d,@vc)",
                                    conn, tran))
                                {
                                    cmd.Parameters.AddWithValue("@p", productNo);
                                    cmd.Parameters.AddWithValue("@n", (object)d.ProductName ?? "");
                                    cmd.Parameters.AddWithValue("@d", (object)d.DrawingNumber ?? "");
                                    cmd.Parameters.AddWithValue("@vc", (object)d.VesselCategory ?? "");
                                    cmd.ExecuteNonQuery();
                                }
                                if (wpsId == 0)
                                {
                                    using (var idCmd = new SqliteCommand("SELECT last_insert_rowid();", conn, tran))
                                    {
                                        wpsId = Convert.ToInt64(idCmd.ExecuteScalar());
                                    }
                                }
                            }
                        }
                        // 产品信息没传（products 为空）也要给焊缝挂上产品的 id
                        if (wpsId == 0) wpsId = GetProductInfoId(conn, tran, productNo);
                    }

                    foreach (var w in welds)
                    {
                        long weldId;
                        using (var cmd = new SqliteCommand(
@"INSERT INTO ""welds"" (product_no, wps_id, weld_no, part, diameter, length, material1, material2,
 plate_thickness1, plate_thickness2, pipe_thickness, foot_height, tube_count,
 heat_treatment, rt_ratio, rt_level, ut_ratio, ut_level,
 mt_ratio, mt_level, pt_ratio, pt_level, isolation_layer, corrosion_layer, impact_test,
 is_clad, clad_grade, clad_thickness, node_picture_code, node_picture)
 VALUES (@product_no,@wps_id,@weld_no,@part,@diameter,@length,@material1,@material2,
 @plate_thickness1,@plate_thickness2,@pipe_thickness,@foot_height,@tube_count,
 @heat_treatment,@rt_ratio,@rt_level,@ut_ratio,@ut_level,
 @mt_ratio,@mt_level,@pt_ratio,@pt_level,@isolation_layer,@corrosion_layer,@impact_test,
 @is_clad,@clad_grade,@clad_thickness,@node_picture_code,@node_picture)", conn, tran))
                        {
                            cmd.Parameters.AddWithValue("@product_no", productNo ?? "");
                            cmd.Parameters.AddWithValue("@wps_id", wpsId > 0 ? (object)wpsId : DBNull.Value);
                            cmd.Parameters.AddWithValue("@weld_no", (object)w.WeldNo ?? "");
                            cmd.Parameters.AddWithValue("@part", (object)w.Part ?? "");
                            cmd.Parameters.AddWithValue("@diameter", (object)w.Diameter ?? DBNull.Value);
                            cmd.Parameters.AddWithValue("@length", (object)w.Length ?? DBNull.Value);
                            cmd.Parameters.AddWithValue("@material1", (object)w.Material1 ?? "");
                            cmd.Parameters.AddWithValue("@material2", (object)w.Material2 ?? "");
                            cmd.Parameters.AddWithValue("@plate_thickness1", (object)w.PlateThickness1 ?? DBNull.Value);
                            cmd.Parameters.AddWithValue("@plate_thickness2", (object)w.PlateThickness2 ?? DBNull.Value);
                            cmd.Parameters.AddWithValue("@pipe_thickness", (object)w.PipeThickness ?? DBNull.Value);
                            cmd.Parameters.AddWithValue("@foot_height", (object)w.FootHeight ?? DBNull.Value);
                            cmd.Parameters.AddWithValue("@tube_count", (object)w.TubeCount ?? DBNull.Value);
                            cmd.Parameters.AddWithValue("@heat_treatment", YesNoParam(w.HeatTreatment));
                            cmd.Parameters.AddWithValue("@rt_ratio", (object)w.RTRatio ?? "");
                            cmd.Parameters.AddWithValue("@rt_level", (object)w.RTLevel ?? "");
                            cmd.Parameters.AddWithValue("@ut_ratio", (object)w.UTRatio ?? "");
                            cmd.Parameters.AddWithValue("@ut_level", (object)w.UTLevel ?? "");
                            cmd.Parameters.AddWithValue("@mt_ratio", (object)w.MTRatio ?? "");
                            cmd.Parameters.AddWithValue("@mt_level", (object)w.MTLevel ?? "");
                            cmd.Parameters.AddWithValue("@pt_ratio", (object)w.PTRatio ?? "");
                            cmd.Parameters.AddWithValue("@pt_level", (object)w.PTLevel ?? "");
                            cmd.Parameters.AddWithValue("@isolation_layer", YesNoParam(w.IsolationLayer));
                            cmd.Parameters.AddWithValue("@corrosion_layer", YesNoParam(w.CorrosionLayer));
                            cmd.Parameters.AddWithValue("@impact_test", YesNoParam(w.ImpactTest));
                            cmd.Parameters.AddWithValue("@is_clad", w.IsCladPlate ? 1 : 0);
                            // 非复合板不写覆层列（2026-11-30）：界面上取消勾选会清空，
                            // 但内存里可能还躺着载入时的旧值（没打开过那条焊缝就不会重建对象），
                            // 在写库这一层再拦一次，保证 is_clad=0 的行 clad_* 一定是空。
                            cmd.Parameters.AddWithValue("@clad_grade", w.IsCladPlate ? (object)(w.CladGrade ?? "") : "");
                            cmd.Parameters.AddWithValue("@clad_thickness",
                                w.IsCladPlate && w.CladThickness.HasValue ? (object)w.CladThickness.Value : DBNull.Value);
                            cmd.Parameters.AddWithValue("@node_picture_code", (object)w.NodePictureCode ?? "");
                            cmd.Parameters.AddWithValue("@node_picture", (object)w.NodePicture ?? "");
                            cmd.ExecuteNonQuery();
                            // MDS：last_insert_rowid() 需查询取得（原 SDS 是连接属性）；
                            // 连接处于事务中时命令必须显式挂事务（MDS 严格校验）
                            using (var idCmd = new SqliteCommand("SELECT last_insert_rowid();", conn, tran))
                            {
                                weldId = Convert.ToInt32(idCmd.ExecuteScalar());
                            }
                        }

                        foreach (var wd in w.WeldingDataList)
                        {
                            using (var cmd = new SqliteCommand(
@"INSERT INTO ""wps_process"" (product_no, weld_id, weld_no, weld_layer, weld_pass,
 welding_method_name, pqr_no, welder_code, filler_metal_grade, filler_metal_spec, flux_grade,
 welding_current_min, welding_current_max, welding_current_base_min, welding_current_base_max,
 arc_voltage_min, arc_voltage_max, welding_speed_min, welding_speed_max,
 current_type, tungsten_diameter, shielding_gas_type, shielding_gas_flow)
 VALUES (@product_no,@weld_id,@weld_no,@weld_layer,@weld_pass,
 @welding_method_name,@pqr_no,@welder_code,@filler_metal_grade,@filler_metal_spec,@flux_grade,
 @welding_current_min,@welding_current_max,@welding_current_base_min,@welding_current_base_max,
 @arc_voltage_min,@arc_voltage_max,@welding_speed_min,@welding_speed_max,
 @current_type,@tungsten_diameter,@shielding_gas_type,@shielding_gas_flow)", conn, tran))
                            {
                                cmd.Parameters.AddWithValue("@product_no", productNo ?? "");
                                cmd.Parameters.AddWithValue("@weld_id", weldId);
                                cmd.Parameters.AddWithValue("@weld_no", (object)wd.WeldNo ?? "");
                                cmd.Parameters.AddWithValue("@weld_layer", (object)wd.Layer ?? "");
                                cmd.Parameters.AddWithValue("@weld_pass", (object)wd.Pass ?? "");
                                cmd.Parameters.AddWithValue("@welding_method_name", (object)wd.Method ?? "");
                                cmd.Parameters.AddWithValue("@pqr_no", (object)wd.PQRNo ?? "");
                                cmd.Parameters.AddWithValue("@welder_code", (object)wd.WelderCode ?? "");
                                cmd.Parameters.AddWithValue("@filler_metal_grade", (object)wd.FillerBrand ?? "");
                                cmd.Parameters.AddWithValue("@filler_metal_spec", (object)wd.FillerSpec ?? "");
                                cmd.Parameters.AddWithValue("@flux_grade", (object)wd.FluxBrand ?? "");
                                cmd.Parameters.AddWithValue("@welding_current_min", (object)wd.CurrentMin ?? "");
                                cmd.Parameters.AddWithValue("@welding_current_max", (object)wd.CurrentMax ?? "");
                                cmd.Parameters.AddWithValue("@welding_current_base_min", (object)wd.CurrentBaseMin ?? "");
                                cmd.Parameters.AddWithValue("@welding_current_base_max", (object)wd.CurrentBaseMax ?? "");
                                cmd.Parameters.AddWithValue("@arc_voltage_min", (object)wd.VoltageMin ?? "");
                                cmd.Parameters.AddWithValue("@arc_voltage_max", (object)wd.VoltageMax ?? "");
                                cmd.Parameters.AddWithValue("@welding_speed_min", (object)wd.SpeedMin ?? "");
                                cmd.Parameters.AddWithValue("@welding_speed_max", (object)wd.SpeedMax ?? "");
                                cmd.Parameters.AddWithValue("@current_type", (object)wd.PowerPolarity ?? "");
                                cmd.Parameters.AddWithValue("@tungsten_diameter", (object)wd.TungstenDiameter ?? "");
                                cmd.Parameters.AddWithValue("@shielding_gas_type", (object)wd.ShieldingGas ?? "");
                                cmd.Parameters.AddWithValue("@shielding_gas_flow", (object)wd.GasFlow ?? "");
                                cmd.ExecuteNonQuery();
                            }
                        }
                    }

                    tran.Commit();
                }
            }
        }

        #endregion

        #region 辅助读取

        /// <summary>
        /// 读「是/否」列 → "是" / "否" / ""（2026-11-30 起库里存 1/0/NULL）。
        ///
        /// <para>兼容四种写法的原因：老库这四列是 TEXT 亲和性，存 1 会变 '1'；更老的库还留着中文；
        /// 新库是 INTEGER。模型层继续用 "是"/"否" 字符串 —— 界面是下拉、<c>Need*()</c> 也认这两个词，
        /// 改成 bool 只会把改动摊到导出和评定调用的每一处，收益不成比例。</para>
        /// </summary>
        private static string GetYesNo(System.Data.IDataRecord r, string col)
        {
            int idx;
            try { idx = r.GetOrdinal(col); }
            catch { return ""; }
            if (r.IsDBNull(idx)) return "";

            object v = r.GetValue(idx);
            if (v is long) return (long)v == 0 ? "否" : "是";
            if (v is int) return (int)v == 0 ? "否" : "是";
            if (v is double) return (double)v == 0 ? "否" : "是";
            if (v is bool) return (bool)v ? "是" : "否";

            string s = (v.ToString() ?? "").Trim();
            if (s == "是" || s == "1" || s.Equals("true", StringComparison.OrdinalIgnoreCase)) return "是";
            if (s == "否" || s == "0" || s.Equals("false", StringComparison.OrdinalIgnoreCase)) return "否";
            return "";
        }

        /// <summary>写「是/否」列 → 1 / 0 / NULL（未填不写 0：0 表示明确的"否"）。</summary>
        private static object YesNoParam(string value)
        {
            string s = (value ?? "").Trim();
            if (s == "是" || s == "1" || s.Equals("true", StringComparison.OrdinalIgnoreCase)) return 1;
            if (s == "否" || s == "0" || s.Equals("false", StringComparison.OrdinalIgnoreCase)) return 0;
            return DBNull.Value;
        }

        private static string GetStr(System.Data.IDataRecord r, string col)
        {
            int idx;
            try { idx = r.GetOrdinal(col); }
            catch { return ""; }
            return r.IsDBNull(idx) ? "" : r.GetValue(idx).ToString();
        }

        private static double? GetNullableDouble(System.Data.IDataRecord r, string col)
        {
            int idx;
            try { idx = r.GetOrdinal(col); }
            catch { return null; }
            if (r.IsDBNull(idx)) return null;
            double v;
            return double.TryParse(r.GetValue(idx).ToString(), out v) ? (double?)v : null;
        }

        private static int? GetNullableInt(System.Data.IDataRecord r, string col)
        {
            int idx;
            try { idx = r.GetOrdinal(col); }
            catch { return null; }
            if (r.IsDBNull(idx)) return null;
            int v;
            return int.TryParse(r.GetValue(idx).ToString(), out v) ? (int?)v : null;
        }

        #endregion
    }
}
