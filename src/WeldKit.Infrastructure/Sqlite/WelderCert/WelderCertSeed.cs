using System;
using Microsoft.Data.Sqlite;
using WeldKit.Domain.Rules;

namespace WeldKit.Infrastructure.Sqlite.WelderCert
{
    public static class WelderCertSeed
    {
        /// <summary>
        /// 在给定连接上填充标准基础数据与牌号明细（连接由调用方提供，
        /// 与原版「自行 GetConnection」的差异见 WelderCertRepository 类注释）。
        /// </summary>
        public static void InsertSeedData(SqliteConnection conn)
        {
            // 焊接方法 (表A-1)
            SeedTable(conn, "WeldMethods", InsertWeldMethods);
            // 金属材料类别 (表A-2)
            SeedTable(conn, "MaterialCategories", InsertMaterialCategories);
            // 试件位置 (表A-4)
            SeedTable(conn, "TestPiecePositions", InsertTestPiecePositions);
            // 填充金属类别 (表A-3)
            SeedTable(conn, "FillerMetalCategories", InsertFillerMetalCategories);
            // 焊接工艺因素 (表A-5)
            SeedTable(conn, "WeldingProcessFactors", InsertWeldingProcessFactors);
            // 牌号明细表：与基础表一致，仅在无数据时播种（不覆盖手动维护的内容）
            SeedTable(conn, "MaterialGrades", InsertMaterialGrades);
            SeedTable(conn, "FillerMetalGrades", InsertFillerMetalGrades);
        }

        /// <summary>
        /// 若指定表为空则在该连接上开启 BEGIN IMMEDIATE 事务执行插入，保证幂等且一次提交。
        /// 用 <see cref="SqliteWriteGuard"/>（而非普通 BeginTransaction）是因为 WeldKit_WelderCert.db 现已迁到共享盘、
        /// 多人可写：普通"先 COUNT 再 INSERT"在并发首次建库时会重复播种（映射表无唯一约束兜底），
        /// BEGIN IMMEDIATE 把"查询+插入"整体串行化，彻底消除 check-then-act 竞态。
        /// </summary>
        private static void SeedTable(SqliteConnection conn, string table, Action<SqliteConnection> insert)
        {
            SqliteWriteGuard.Execute(conn, tran =>
            {
                using (var check = conn.CreateCommand())
                {
                    check.CommandText = $"SELECT COUNT(*) FROM {table}";
                    if (System.Convert.ToInt32(check.ExecuteScalar()) > 0) return;
                }
                insert(conn);
            });
        }

        private static void InsertWeldMethods(SqliteConnection conn)
        {
            var data = new[]
            {
                ("SMAW", "焊条电弧焊"),
                ("OFW", "气焊"),
                ("GTAW", "钨极气体保护焊"),
                ("GMAW", "熔化极气体保护焊(实心)"),
                ("FCAW", "熔化极气体保护焊(药芯)"),
                ("SAW", "埋弧焊"),
                ("ESW", "电渣焊"),
                ("PAW", "等离子弧焊"),
                ("EGW", "气电立焊"),
                ("FRW", "摩擦焊"),
                ("SW", "螺柱电弧焊")
            };

            foreach (var (code, name) in data)
            {
                using (var cmd = conn.CreateCommand())
                {
                    cmd.CommandText = "INSERT INTO WeldMethods (Code, Name) VALUES (@Code, @Name)";
                    cmd.Parameters.AddWithValue("@Code", code);
                    cmd.Parameters.AddWithValue("@Name", name);
                    cmd.ExecuteNonQuery();
                }
            }
        }

        private static void InsertMaterialCategories(SqliteConnection conn)
        {
            var data = new[]
            {
                ("FeⅠ", "低碳钢", "钢"),
                ("FeⅡ", "低合金钢", "钢"),
                ("FeⅢ", "Cr≥5%铬钼钢、铁素体钢、马氏体钢", "钢"),
                ("FeⅣ", "奥氏体型不锈钢、奥氏体与铁素体型不锈钢", "钢"),
                ("CuⅠ", "纯铜", "铜与铜合金"),
                ("CuⅡ", "铜锌合金/铜锌锡合金", "铜与铜合金"),
                ("CuⅢ", "铜硅合金", "铜与铜合金"),
                ("CuⅣ", "铜镍合金", "铜与铜合金"),
                ("CuⅤ", "铜铝合金", "铜与铜合金"),
                ("NiⅠ", "纯镍", "镍与镍合金"),
                ("NiⅡ", "镍铜合金", "镍与镍合金"),
                ("NiⅢ", "镍铬铁合金/镍铬钼合金", "镍与镍合金"),
                ("NiⅣ", "镍钼铁合金", "镍与镍合金"),
                ("NiⅤ", "镍铁铬合金", "镍与镍合金"),
                ("AlⅠ", "纯铝/铝锰合金", "铝与铝合金"),
                ("AlⅡ", "铝镁合金(Mg≤4%)", "铝与铝合金"),
                ("AlⅢ", "铝镁硅合金", "铝与铝合金"),
                ("AlⅣ", "铝镁合金(Mg>4%)", "铝与铝合金"),
                ("TiⅠ", "低强纯钛/钛钯合金", "钛与钛合金"),
                ("TiⅡ", "高强纯钛/钛钼镍合金", "钛与钛合金"),
                ("ZrⅠ", "纯锆", "锆与锆合金"),
                ("ZrⅡ", "锆铌合金/锆锡合金", "锆与锆合金")
            };

            foreach (var (code, name, species) in data)
            {
                using (var cmd = conn.CreateCommand())
                {
                    cmd.CommandText = "INSERT INTO MaterialCategories (Code, Name, Species) VALUES (@Code, @Name, @Species)";
                    cmd.Parameters.AddWithValue("@Code", code);
                    cmd.Parameters.AddWithValue("@Name", name);
                    cmd.Parameters.AddWithValue("@Species", species);
                    cmd.ExecuteNonQuery();
                }
            }
        }

        private static void InsertTestPiecePositions(SqliteConnection conn)
        {
            var data = new[]
            {
                ("1G", "平焊试件", "板材对接焊缝"),
                ("2G", "横焊试件", "板材对接焊缝"),
                ("3G", "立焊试件", "板材对接焊缝"),
                ("4G", "仰焊试件", "板材对接焊缝"),
                ("1F", "平焊试件", "板材角焊缝"),
                ("2F", "横焊试件", "板材角焊缝"),
                ("3F", "立焊试件", "板材角焊缝"),
                ("4F", "仰焊试件", "板材角焊缝"),
                ("1G(转动)", "水平转动试件", "管材对接焊缝"),
                ("2G", "垂直固定试件", "管材对接焊缝"),
                ("5G", "水平固定试件(向上焊)", "管材对接焊缝"),
                ("5GX", "水平固定试件(向下焊)", "管材对接焊缝"),
                ("6G", "45°固定试件(向上焊)", "管材对接焊缝"),
                ("6GX", "45°固定试件(向下焊)", "管材对接焊缝"),
                ("1F(转动)", "45°转动试件", "管材角焊缝"),
                ("2F", "垂直固定横焊试件", "管材角焊缝"),
                ("2FR(转动)", "水平转动试件", "管材角焊缝"),
                ("4F", "垂直固定仰焊试件", "管材角焊缝"),
                ("5F", "水平固定试件", "管材角焊缝"),
                ("2FRG(转动)", "水平转动试件", "管板角接头"),
                ("2FG", "垂直固定平焊试件", "管板角接头"),
                ("4FG", "垂直固定仰焊试件", "管板角接头"),
                ("5FG", "水平固定试件", "管板角接头"),
                ("6FG", "45°固定试件", "管板角接头"),
                ("1S", "平焊试件", "螺柱焊"),
                ("2S", "横焊试件", "螺柱焊"),
                ("4S", "仰焊试件", "螺柱焊")
            };

            foreach (var (code, name, category) in data)
            {
                using (var cmd = conn.CreateCommand())
                {
                    cmd.CommandText = "INSERT INTO TestPiecePositions (Code, Name, Category) VALUES (@Code, @Name, @Category)";
                    cmd.Parameters.AddWithValue("@Code", code);
                    cmd.Parameters.AddWithValue("@Name", name);
                    cmd.Parameters.AddWithValue("@Category", category);
                    cmd.ExecuteNonQuery();
                }
            }
        }

        private static void InsertFillerMetalCategories(SqliteConnection conn)
        {
            var data = new[]
            {
                ("Fef1", "非合金钢及细晶粒钢焊条(钛型)", "钢", "Fef1", "NB/T 47018,GB/T 5117,GB/T 5118,GB/T 32533"),
                ("Fef2", "非合金钢及细晶粒钢焊条(纤维素)", "钢", "Fef1,Fef2", ""),
                ("Fef3", "非合金钢及细晶粒钢焊条(金红石/钛酸型)", "钢", "Fef1,Fef3", ""),
                ("Fef3J", "非合金钢及细晶粒钢焊条(碱性)", "钢", "Fef1,Fef3,Fef3J", ""),
                ("Fef4", "奥氏体不锈钢焊条(金红石/钛酸型)", "钢", "Fef4", "NB/T 47018,GB/T 983"),
                ("Fef4J", "奥氏体不锈钢焊条(碱性)", "钢", "Fef4,Fef4J", ""),
                ("FefS", "全部钢焊丝", "钢", "FefS", "NB/T 47018"),
                ("Cuf1", "纯铜焊条", "铜与铜合金", "Cuf1", "GB/T 3670"),
                ("Cuf2", "铜硅合金焊条", "铜与铜合金", "Cuf2", "GB/T 3670"),
                ("Cuf3", "铜锡合金焊条", "铜与铜合金", "Cuf3", "GB/T 3670"),
                ("Cuf4", "铜镍合金焊条", "铜与铜合金", "Cuf4,Nif4", "GB/T 3670,GB/T 13814"),
                ("Cuf6", "铜铝合金焊条", "铜与铜合金", "Cuf6", "GB/T 3670"),
                ("Cuf7", "铜镍铝合金焊条", "铜与铜合金", "Cuf7", "GB/T 3670"),
                ("CufS1", "纯铜焊丝", "铜与铜合金", "CufS1", "GB/T 9460"),
                ("CufS2", "铜硅合金焊丝", "铜与铜合金", "CufS2", "GB/T 9460"),
                ("CufS3", "铜锡合金焊丝", "铜与铜合金", "CufS3", "GB/T 9460"),
                ("CufS4", "铜镍合金焊丝", "铜与铜合金", "CufS4", "GB/T 9460,GB/T 15620"),
                ("CufS6", "铜铝合金焊丝", "铜与铜合金", "CufS6", "GB/T 9460"),
                ("CufS7", "铜镍铝合金焊丝", "铜与铜合金", "CufS7", "GB/T 9460"),
                ("Nif1", "纯镍焊条", "镍与镍合金", "Nif1", "GB/T 13814"),
                ("Nif2", "镍铜合金焊条", "镍与镍合金", "Nif2", "GB/T 13814"),
                ("Nif3", "镍铬铁/镍铬钼合金焊条", "镍与镍合金", "Nif1,Nif2,Nif3,Nif4,Nif5,Cuf4", "GB/T 13814"),
                ("Nif4", "镍钼合金焊条", "镍与镍合金", "Nif4", "GB/T 13814"),
                ("Nif5", "铁镍基镍铬钼合金焊条", "镍与镍合金", "Nif5", "GB/T 13814"),
                ("NifS1", "纯镍焊丝", "镍与镍合金", "NifS1", ""),
                ("NifS2", "镍铜合金焊丝", "镍与镍合金", "NifS2", ""),
                ("NifS3", "镍铬铁/镍铬钼合金焊丝", "镍与镍合金", "NifS3", ""),
                ("NifS4", "镍钼合金焊丝", "镍与镍合金", "NifS4", ""),
                ("NifS5", "铁镍基镍铬钼/镍铬铁合金焊丝", "镍与镍合金", "NifS5", ""),
                ("AlfS1", "纯铝焊丝", "铝与铝合金", "AlfS1", ""),
                ("AlfS2", "铝镁合金焊丝", "铝与铝合金", "AlfS2", ""),
                ("AlfS3", "铝硅合金焊丝", "铝与铝合金", "AlfS3", ""),
                ("TifS1", "纯钛焊丝", "钛与钛合金", "TifS1", ""),
                ("TifS2", "钛钯合金焊丝", "钛与钛合金", "TifS2", ""),
                ("TifS3", "钛钼镍合金焊丝", "钛与钛合金", "TifS3", ""),
                ("ZrfS", "锆与锆合金焊丝", "锆与锆合金", "ZrfS", "NB/T 47018.8"),
                ("NMF", "耐磨堆焊焊粉", "耐磨堆焊材料", "NMF", ""),
                ("NMT", "耐磨堆焊焊条", "耐磨堆焊材料", "NMT", "GB/T 984"),
                ("NMS", "耐磨堆焊焊丝", "耐磨堆焊材料", "NMS", "")
            };

            foreach (var (code, name, species, applicableRange, standardNo) in data)
            {
                using (var cmd = conn.CreateCommand())
                {
                    cmd.CommandText = "INSERT INTO FillerMetalCategories (Code, Name, Species, ApplicableRange, StandardNo) VALUES (@Code, @Name, @Species, @ApplicableRange, @StandardNo)";
                    cmd.Parameters.AddWithValue("@Code", code);
                    cmd.Parameters.AddWithValue("@Name", name);
                    cmd.Parameters.AddWithValue("@Species", species);
                    cmd.Parameters.AddWithValue("@ApplicableRange", applicableRange);
                    cmd.Parameters.AddWithValue("@StandardNo", standardNo);
                    cmd.ExecuteNonQuery();
                }
            }
        }

        /// <summary>
        /// 母材牌号明细（表A-2 展开为每行一个牌号）。
        /// 每项: (类别代号, 种类, 牌号, 统一数字代号)
        /// 不锈钢同时给出牌号与统一数字代号，查询时两者皆可命中。
        /// </summary>
        private static void InsertMaterialGrades(SqliteConnection conn)
        {
            // 仅清理旧版本遗留的“L175~L290”合并行（现已展开为离散牌号）。
            // 不做整表清空，以免覆盖用户手动维护的数据；其余数据用 INSERT OR IGNORE 幂等补充。
            using (var cmd = conn.CreateCommand())
            {
                cmd.CommandText = "DELETE FROM MaterialGrades WHERE Grade='L175~L290'";
                cmd.ExecuteNonQuery();
            }

            var rows = new (string Code, string Grade, string Unified)[]
            {
                ("FeⅠ","Q195",""),
                ("FeⅠ","Q215A",""),
                ("FeⅠ","Q215B",""),
                ("FeⅠ","Q235AF",""),
                ("FeⅠ","Q235A",""),
                ("FeⅠ","Q235B",""),
                ("FeⅠ","Q235C",""),
                ("FeⅠ","Q235D",""),
                ("FeⅠ","Q245R",""),
                ("FeⅠ","Q275A",""),
                ("FeⅠ","Q275B",""),
                ("FeⅠ","10",""),
                ("FeⅠ","15",""),
                ("FeⅠ","20",""),
                ("FeⅠ","20G",""),
                ("FeⅠ","25",""),
                ("FeⅠ","HP235",""),
                ("FeⅠ","HP265",""),
                ("FeⅠ","L175/A25",""),
                ("FeⅠ","L175P/A25P",""),
                ("FeⅠ","L210/A",""),
                ("FeⅠ","L245/B",""),
                ("FeⅠ","L245N/BN",""),
                ("FeⅠ","L245R/BR",""),
                ("FeⅠ","L245Q/BQ",""),
                ("FeⅠ","L245M/BM",""),
                ("FeⅠ","L290",""),
                ("FeⅠ","L290N",""),
                ("FeⅠ","L290Q",""),
                ("FeⅠ","L290M",""),
                ("FeⅠ","CF370",""),
                ("FeⅠ","CF415",""),
                ("FeⅠ","CF415K",""),
                ("FeⅠ","LF415K1",""),
                ("FeⅠ","LF415K2",""),
                ("FeⅠ","F290",""),
                ("FeⅠ","WCA",""),
                ("FeⅠ","ZG 200-400",""),
                ("FeⅡ","L320",""),
                ("FeⅡ","L320N",""),
                ("FeⅡ","L320Q",""),
                ("FeⅡ","L320M",""),
                ("FeⅡ","L360",""),
                ("FeⅡ","L360N",""),
                ("FeⅡ","L360Q",""),
                ("FeⅡ","L360M",""),
                ("FeⅡ","L390",""),
                ("FeⅡ","L390N",""),
                ("FeⅡ","L390Q",""),
                ("FeⅡ","L390M",""),
                ("FeⅡ","L415",""),
                ("FeⅡ","L415M",""),
                ("FeⅡ","L415N",""),
                ("FeⅡ","L415Q",""),
                ("FeⅡ","L450",""),
                ("FeⅡ","L450M",""),
                ("FeⅡ","L450Q",""),
                ("FeⅡ","L485",""),
                ("FeⅡ","L485M",""),
                ("FeⅡ","L485Q",""),
                ("FeⅡ","L555",""),
                ("FeⅡ","L555M",""),
                ("FeⅡ","L555Q",""),
                ("FeⅡ","S240",""),
                ("FeⅡ","S290",""),
                ("FeⅡ","S315",""),
                ("FeⅡ","S360",""),
                ("FeⅡ","S385",""),
                ("FeⅡ","S415",""),
                ("FeⅡ","S450",""),
                ("FeⅡ","S480",""),
                ("FeⅡ","Q345R",""),
                ("FeⅡ","Q345A",""),
                ("FeⅡ","Q345B",""),
                ("FeⅡ","Q345C",""),
                ("FeⅡ","Q345D",""),
                ("FeⅡ","Q345E",""),
                ("FeⅡ","Q355B",""),
                ("FeⅡ","Q355C",""),
                ("FeⅡ","Q355D",""),
                ("FeⅡ","Q370R",""),
                ("FeⅡ","Q390A",""),
                ("FeⅡ","Q390B",""),
                ("FeⅡ","Q390C",""),
                ("FeⅡ","Q390D",""),
                ("FeⅡ","Q390E",""),
                ("FeⅡ","Q420R",""),
                ("FeⅡ","Q420A",""),
                ("FeⅡ","Q420B",""),
                ("FeⅡ","Q420C",""),
                ("FeⅡ","Q420D",""),
                ("FeⅡ","Q420E",""),
                ("FeⅡ","Q460C",""),
                ("FeⅡ","Q460D",""),
                ("FeⅡ","Q460E",""),
                ("FeⅡ","Q460R",""),
                ("FeⅡ","Q460DR",""),
                ("FeⅡ","GB/SA516",""),
                ("FeⅡ","Gr70",""),
                ("FeⅡ","GB/SA537 Cl1",""),
                ("FeⅡ","HP295",""),
                ("FeⅡ","HP325",""),
                ("FeⅡ","HP345",""),
                ("FeⅡ","HP365",""),
                ("FeⅡ","16Mn",""),
                ("FeⅡ","15MnV",""),
                ("FeⅡ","20MnMo",""),
                ("FeⅡ","10MoWVNb",""),
                ("FeⅡ","13MnNiMoR",""),
                ("FeⅡ","20MnMoNb",""),
                ("FeⅡ","07MnMoVR",""),
                ("FeⅡ","12MnNiVR",""),
                ("FeⅡ","20MnG",""),
                ("FeⅡ","10MnDG",""),
                ("FeⅡ","25MnG",""),
                ("FeⅡ","15MoG",""),
                ("FeⅡ","20MoG",""),
                ("FeⅡ","12CrMo",""),
                ("FeⅡ","12CrMoG",""),
                ("FeⅡ","15CrMo",""),
                ("FeⅡ","15CrMoR",""),
                ("FeⅡ","15CrMoG",""),
                ("FeⅡ","14Cr1Mo",""),
                ("FeⅡ","14Cr1MoR",""),
                ("FeⅡ","12Cr1Mo",""),
                ("FeⅡ","12Cr1MoV",""),
                ("FeⅡ","12Cr1MoVG",""),
                ("FeⅡ","12Cr1MoVR",""),
                ("FeⅡ","08Cr2AlMo",""),
                ("FeⅡ","07Cr2AlMoR",""),
                ("FeⅡ","12Cr2Mo",""),
                ("FeⅡ","12Cr2Mo1",""),
                ("FeⅡ","12Cr2Mo1R",""),
                ("FeⅡ","12Cr2MoG",""),
                ("FeⅡ","12CrMoWVTiB",""),
                ("FeⅡ","12Cr3MoVSiTiB",""),
                ("FeⅡ","15NiCuMoNb",""),
                ("FeⅡ","07Cr2MoW2VNbB",""),
                ("FeⅡ","12Cr2Mo1VR",""),
                ("FeⅡ","18MnMoNbR",""),
                ("FeⅡ","GB/SA387 Gr12 Cl2",""),
                ("FeⅡ","GB/SA516 Gr70",""),
                ("FeⅡ","GB/SA537 Cl1",""),
                ("FeⅡ","09MnD",""),
                ("FeⅡ","09MnNiD",""),
                ("FeⅡ","09MnNiDR",""),
                ("FeⅡ","09Mn2VDG",""),
                ("FeⅡ","16MnD",""),
                ("FeⅡ","16MnDR",""),
                ("FeⅡ","16MnDG",""),
                ("FeⅡ","15MnNiDR",""),
                ("FeⅡ","15MnNiNbDR",""),
                ("FeⅡ","20MnMoD",""),
                ("FeⅡ","07MnMoVR",""),
                ("FeⅡ","07MnNiVDR",""),
                ("FeⅡ","07MnNiMoDR",""),
                ("FeⅡ","12MnNiVR",""),
                ("FeⅡ","08MnNiMoVD",""),
                ("FeⅡ","08Ni3D",""),
                ("FeⅡ","06Ni9D",""),
                ("FeⅡ","10Ni3MoVD",""),
                ("FeⅡ","06Ni3MoDG",""),
                ("FeⅡ","ZG230-450",""),
                ("FeⅡ","ZG20CrMo",""),
                ("FeⅡ","ZG15Cr1Mo1V",""),
                ("FeⅡ","ZG12Cr2Mo1G",""),
                ("FeⅡ","F485",""),
                ("FeⅡ","F555",""),
                ("FeⅢ","12Cr5Mo","S45110"),
                ("FeⅢ","10Cr9Mo1VNbN","S45120"),
                ("FeⅢ","06Cr13","S41008"),
                ("FeⅢ","10Cr9MoW2VNbBN","S45121"),
                ("FeⅢ","00Cr27Mo","S44627"),
                ("FeⅢ","06Cr13Al","S40500"),
                ("FeⅢ","12Cr13","S41010"),
                ("FeⅢ","10Cr17","S43010"),
                ("FeⅢ","1Cr9Mo1","S45108"),
                ("FeⅢ","ZG16Cr5MoG",""),
                ("FeⅢ","12Cr9MoI","S45115"),
                ("FeⅢ","AF9G",""),
                ("FeⅣ","06Cr19Ni10","S30408"),
                ("FeⅣ","07Cr19Ni11Ti","S32169"),
                ("FeⅣ","022Cr19Ni10 CF3","S30403"),
                ("FeⅣ","CF8","CF8"),
                ("FeⅣ","SF304","S30400"),
                ("FeⅣ","SF321","S32100"),
                ("FeⅣ","SF347","S34700"),
                ("FeⅣ","SF316","S31600"),
                ("FeⅣ","06Cr17Ni12Mo2","S31608"),
                ("FeⅣ","06Cr17Ni12Mo2Ti","S31668"),
                ("FeⅣ","06Cr19Ni13Mo3","S31708"),
                ("FeⅣ","022Cr17Ni12Mo2","S31603"),
                ("FeⅣ","022Cr19Ni13Mo3","S31703"),
                ("FeⅣ","022Cr23Ni5Mo3N","S22053"),
                ("FeⅣ","03Cr25Ni6Mo3Cu2N","S25554"),
                ("FeⅣ","SF2205","S31803"),
                ("FeⅣ","015Cr21Ni26SiMo5Cu2","N08904"),
                ("FeⅣ","06Cr23Ni13","S30908"),
                ("FeⅣ","06Cr25Ni20","S31008"),
                ("FeⅣ","12Cr18Ni9","S30210"),
                ("FeⅣ","015Cr21Ni26","N08904"),
                ("FeⅣ","Mo5Cu2","N08904"),
                ("CuⅠ","T2",""),
                ("CuⅠ","TU1",""),
                ("CuⅠ","TU2",""),
                ("CuⅠ","TP1",""),
                ("CuⅠ","TP2",""),
                ("CuⅡ","H62",""),
                ("CuⅡ","HA177-2",""),
                ("CuⅡ","HSn70-1",""),
                ("CuⅡ","HSn62-1",""),
                ("CuⅢ","QSi3-1",""),
                ("CuⅣ","B19",""),
                ("CuⅣ","BFe10-1-1",""),
                ("CuⅣ","BFe30-1-1",""),
                ("CuⅤ","QA1 5",""),
                ("CuⅤ","QA1 9-4",""),
                ("CuⅤ","ZCuAL10Fe3",""),
                ("NiⅠ","NS5200",""),
                ("NiⅠ","NS5201",""),
                ("NiⅡ","NS6400",""),
                ("NiⅡ","NS6500",""),
                ("NiⅢ","NS3102",""),
                ("NiⅢ","NS3105",""),
                ("NiⅢ","NS3304",""),
                ("NiⅢ","NS3305",""),
                ("NiⅢ","NS3306",""),
                ("NiⅣ","NS3201",""),
                ("NiⅣ","NS3202",""),
                ("NiⅤ","NS1101",""),
                ("NiⅤ","NS1102",""),
                ("NiⅤ","NS1402",""),
                ("NiⅤ","NS1403",""),
                ("AlⅠ","1A85",""),
                ("AlⅠ","1060",""),
                ("AlⅠ","1050A",""),
                ("AlⅠ","1200",""),
                ("AlⅠ","3003",""),
                ("AlⅠ","3004",""),
                ("AlⅠ","5052",""),
                ("AlⅡ","5A03",""),
                ("AlⅡ","5454",""),
                ("AlⅢ","6061",""),
                ("AlⅣ","6063",""),
                ("AlⅣ","6A02",""),
                ("TiⅠ","TA0",""),
                ("TiⅠ","TA1",""),
                ("TiⅠ","TA9",""),
                ("TiⅠ","TA1G",""),
                ("TiⅠ","GTi1",""),
                ("TiⅡ","TA2",""),
                ("TiⅡ","TA3",""),
                ("TiⅡ","TA10",""),
                ("TiⅡ","ZTi2",""),
                ("ZrⅠ","Zr-1",""),
                ("ZrⅠ","Zr-3",""),
                ("ZrⅡ","Zr-5",""),
                ("ZrⅡ","Zr-0",""),
                ("ZrⅡ","Zr01",""),
                ("ZrⅡ","Zr-2",""),
                ("ZrⅡ","Zr-4","")                
            };

            foreach (var r in rows)
            {
                using (var cmd = conn.CreateCommand())
                {
                    cmd.CommandText = "INSERT OR IGNORE INTO MaterialGrades (CategoryCode, Grade, UnifiedNumber) VALUES (@CategoryCode, @Grade, @UnifiedNumber)";
                    cmd.Parameters.AddWithValue("@CategoryCode", r.Code);
                    cmd.Parameters.AddWithValue("@Grade", r.Grade);
                    cmd.Parameters.AddWithValue("@UnifiedNumber", r.Unified);
                    cmd.ExecuteNonQuery();
                }
            }
        }

        /// <summary>
        /// 填充金属牌号明细（表A-3 展开）。每项: (类别代号, 种类, 型号, 牌号)
        /// 现有数据多为 AWS/GB 型号模式（如 EXX03），存于 Model 列；Grade 列保留给具体牌号。
        /// </summary>
        private static void InsertFillerMetalGrades(SqliteConnection conn)
        {
            // 不做整表清空，避免覆盖用户手动维护的数据；用 INSERT OR IGNORE 幂等补充缺省行。

            var rows = new (string Code, string Model, string Grade)[]
            {
                ("Fef1","EXX03",""),
                ("Fef2","EXX10",""),
                ("Fef2","EXX11",""),
                ("Fef2","EXX10-X",""),
                ("Fef2","EXX11-X",""),
                ("Fef3","EXX12",""),
                ("Fef3","EXX13",""),
                ("Fef3","EXX12-X",""),
                ("Fef3","EXX13-X",""),
                ("Fef3","EXX24",""),
                ("Fef3J","EXX15",""),
                ("Fef3J","EXX16",""),
                ("Fef3J","EXX18",""),
                ("Fef3J","EXX15-X",""),
                ("Fef3J","EXX16-X",""),
                ("Fef3J","EXX18-X",""),
                ("Fef3J","EXX28",""),
                ("Fef3J","EXX45",""),
                ("Fef3J","EXX48",""),
                ("Fef4","EXXX-X6",""),
                ("Fef4","EXXX-X7",""),
                ("Fef4J","EXXX-X5",""),
                ("FefS","钢焊丝",""),
                ("Cuf1","ECu 1893A",""),
                ("Cuf2","ECu 6511",""),
                ("Cuf2","ECu 6560",""),
                ("Cuf3","ECu 5180A",""),
                ("Cuf3","ECu 5210A",""),
                ("Cuf4","ECu 7061",""),
                ("Cuf4","ECu 7158A",""),
                ("Cuf6","ECu 6100",""),
                ("Cuf6","ECu 6240",""),
                ("Cuf6","ECu 6327",""),
                ("Cuf7","ECu 6240A",""),
                ("Cuf7","ECu 6338",""),
                ("CufS1","SCu 1898",""),
                ("CufS2","SCu 6560",""),
                ("CufS3","SCu 5210",""),
                ("CufS4","SCu 7158",""),
                ("CufS6","SCu 6100A",""),
                ("CufS7","SCu 6325",""),
                ("Nif1","ENi 2061",""),
                ("Nif2","ENi 4060",""),
                ("Nif3","ENi 6062",""),
                ("Nif3","ENi 6133",""),
                ("Nif3","ENi 6182",""),
                ("Nif4","ENi 1001",""),
                ("Nif4","ENi 1004",""),
                ("Nif4","ENi 1066",""),
                ("Nif5","ENi 6985",""),
                ("NifS1","SNi 2061",""),
                ("NifS2","SNi 6082",""),
                ("NifS3","SNi 6002",""),
                ("NifS3","SNi 6062",""),
                ("NifS3","SNi 6625",""),
                ("NifS4","SNi 1001",""),
                ("NifS4","SNi 1003",""),
                ("NifS4","SNi 1004",""),
                ("NifS4","SNi 1066",""),
                ("NifS5","SNi 8065",""),
                ("NifS5","SNi 6975",""),
                ("NifS5","SNi 6985",""),
                ("AlfS1","SA1 1100",""),
                ("AlfS1","SA1 1188",""),
                ("AlfS2","SA1 5183",""),
                ("AlfS2","SA1 5356",""),
                ("AlfS2","SA1 5554",""),
                ("AlfS2","SA1 5556",""),
                ("AlfS2","SA1 5654",""),
                ("AlfS3","SA1 4145",""),
                ("AlfS3","SA1 4047",""),
                ("AlfS3","SA1 4043",""),
                ("TifS1","ER TA1ELI",""),
                ("TifS1","ER TA2ELI",""),
                ("TifS1","ER TA3ELI",""),
                ("TifS1","ER TA4ELI",""),
                ("TifS2","ER TA9",""),
                ("TifS3","ER TA10",""),
                ("ZrfS","ER Zr-2",""),
                ("ZrfS","ER Zr-4",""),
                ("NMF","耐磨堆焊粉",""),
                ("NMT","EDCr",""),
                ("NMT","EDCrMo",""),
                ("NMT","EDCrNi",""),
                ("NMT","EDMoCr",""),
                ("NMT","EDNiCr",""),
                ("NMS","Co105(丝111)",""),
                ("NMS","Co104(丝112)","")
            };

            foreach (var r in rows)
            {
                using (var cmd = conn.CreateCommand())
                {
                    cmd.CommandText = "INSERT OR IGNORE INTO FillerMetalGrades (CategoryCode, Model, Grade) VALUES (@CategoryCode, @Model, @Grade)";
                    cmd.Parameters.AddWithValue("@CategoryCode", r.Code);
                    cmd.Parameters.AddWithValue("@Model", r.Model);
                    cmd.Parameters.AddWithValue("@Grade", r.Grade);
                    cmd.ExecuteNonQuery();
                }
            }
        }

        private static void InsertWeldingProcessFactors(SqliteConnection conn)
        {
            var data = new[]
            {
                ("01", "气焊/GTAW/PAW用填充金属-无", "手工焊"),
                ("02", "实心(或金属粉芯)焊丝", "手工焊"),
                ("03", "药芯焊丝", "手工焊"),
                ("23", "涂药皮焊丝", "手工焊"),
                ("24", "金属粉", "手工焊"),
                ("10", "背面保护气体-有", "手工焊"),
                ("11", "背面保护气体-无", "手工焊"),
                ("12", "GTAW电流-直流正接", "手工焊"),
                ("13", "GTAW电流-直流反接", "手工焊"),
                ("14", "GTAW电流-交流", "手工焊"),
                ("04", "GTAW自动稳压系统-有", "机动焊"),
                ("05", "GTAW自动稳压系统-无", "机动焊"),
                ("06", "自动跟踪系统-有", "机动焊"),
                ("07", "自动跟踪系统-无", "机动焊"),
                ("08", "每面坡口内焊道数-单道", "机动焊"),
                ("09", "每面坡口内焊道数-多道", "机动焊"),
                ("25", "每面坡口内焊道数-单道", "自动焊"),
                ("26", "每面坡口内焊道数-多道", "自动焊"),
                ("21", "连续驱动摩擦", "摩擦焊"),
                ("22", "惯性驱动摩擦", "摩擦焊")
            };

            foreach (var (code, name, automationLevel) in data)
            {
                using (var cmd = conn.CreateCommand())
                {
                    cmd.CommandText = "INSERT INTO WeldingProcessFactors (Code, Name, AutomationLevel) VALUES (@Code, @Name, @AutomationLevel)";
                    cmd.Parameters.AddWithValue("@Code", code);
                    cmd.Parameters.AddWithValue("@Name", name);
                    cmd.Parameters.AddWithValue("@AutomationLevel", automationLevel);
                    cmd.ExecuteNonQuery();
                }
            }
        }

    }
}
