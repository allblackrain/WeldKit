using System;
using Microsoft.Data.Sqlite;

namespace WeldKit.Infrastructure.Sqlite
{
    /// <summary>
    /// 节点图型式码表（node_picture_type）的建表与播种，幂等。
    /// 码表以程序播种为准：每次调用 DELETE 后重播标准码。
    /// </summary>
    public static class NodePictureTypeSchema
    {
        /// 参数变量：t1/t2 板厚、clad 覆层厚、od 直径、wt 管壁厚、r 钝边（由焊接方法定）、fh 脚高、
        /// lg 坡口焊脚 / lf 填角焊脚（图 7-19 的尺寸记号，**焊缝表无此字段，恒渲染为空**）。
        /// 复合板不单独成族，用 <c>-CP</c> 后缀的码区分（与 Ct 的 <c>GF-CP</c> 同口径）。
        /// </para>
        /// </summary>
        public static void EnsureNodePictureTables(string connStr)
        {
            using (var conn = new SqliteConnection(connStr))
            {
                conn.Open();
                using (var cmd = conn.CreateCommand())
                {
                    cmd.CommandText = @"
CREATE TABLE IF NOT EXISTS node_picture_type (
    id            INTEGER PRIMARY KEY AUTOINCREMENT,
    family        TEXT NOT NULL,              -- AB 板对接（含 -CP 复合板） / C 管板接管（含 -CP） / Ct / D / E
    code          TEXT NOT NULL,              -- 型式码（英文缩写，族内唯一）
    display_name  TEXT NOT NULL,              -- 界面显示（中文）
    param_order   TEXT NOT NULL DEFAULT '',   -- 参数清单：t1,t2,clad,od,wt,r,fh
    name_template TEXT NOT NULL DEFAULT '',   -- 参数段模板，如 {t1}-{t2}-{r}
    sort_no       INTEGER NOT NULL DEFAULT 100,
    remark        TEXT NOT NULL DEFAULT '',
    UNIQUE(family, code)
);

DELETE FROM node_picture_type;

INSERT INTO node_picture_type (family, code, display_name, param_order, name_template, sort_no, remark) VALUES
-- AB 板对接：普通 5 种坡口 + 复合板 5（-CP）+ 斜锥 5（-K）+ 斜锥复合板 5（-K-CP），共 20,
-- 钝边 r 由焊接方法定（SMAW=2 / SAW=4 / GTAW=1），只 AB 族用；复合板参数是「覆层厚-基层厚-钝边」,
('AB','IV','内坡口 V 形','t1,t2,r','{t1}-{t2}-{r}',10,''),
('AB','OV','外坡口 V 形','t1,t2,r','{t1}-{t2}-{r}',20,''),
('AB','X','X 形（双面）','t1,t2,r','{t1}-{t2}-{r}',30,''),
('AB','IU','内坡口 U 形','t1,t2,r','{t1}-{t2}-{r}',40,''),
('AB','OU','外坡口 U 形','t1,t2,r','{t1}-{t2}-{r}',50,''),
('AB','IV-CP','内坡口 V 形（复合板）','clad,t1,r','{clad}-{t1}-{r}',60,''),
('AB','OV-CP','外坡口 V 形（复合板）','clad,t1,r','{clad}-{t1}-{r}',70,''),
('AB','X-CP','X 形（双面）（复合板）','clad,t1,r','{clad}-{t1}-{r}',80,''),
('AB','IU-CP','内坡口 U 形（复合板）','clad,t1,r','{clad}-{t1}-{r}',90,''),
('AB','OU-CP','外坡口 U 形（复合板）','clad,t1,r','{clad}-{t1}-{r}',100,''),
('AB','IV-K','内坡口 V 形 · 斜锥','t1,t2,r','{t1}-{t2}-{r}',110,'锥体段对接'),
('AB','OV-K','外坡口 V 形 · 斜锥','t1,t2,r','{t1}-{t2}-{r}',120,'锥体段对接'),
('AB','X-K','X 形（双面） · 斜锥','t1,t2,r','{t1}-{t2}-{r}',130,'锥体段对接'),
('AB','IU-K','内坡口 U 形 · 斜锥','t1,t2,r','{t1}-{t2}-{r}',140,'锥体段对接'),
('AB','OU-K','外坡口 U 形 · 斜锥','t1,t2,r','{t1}-{t2}-{r}',150,'锥体段对接'),
('AB','IV-K-CP','内坡口 V 形 · 斜锥（复合板）','clad,t1,r','{clad}-{t1}-{r}',160,'锥体段对接'),
('AB','OV-K-CP','外坡口 V 形 · 斜锥（复合板）','clad,t1,r','{clad}-{t1}-{r}',170,'锥体段对接'),
('AB','X-K-CP','X 形（双面） · 斜锥（复合板）','clad,t1,r','{clad}-{t1}-{r}',180,'锥体段对接'),
('AB','IU-K-CP','内坡口 U 形 · 斜锥（复合板）','clad,t1,r','{clad}-{t1}-{r}',190,'锥体段对接'),
('AB','OU-K-CP','外坡口 U 形 · 斜锥（复合板）','clad,t1,r','{clad}-{t1}-{r}',200,'锥体段对接'),
-- C 管板/接管：GB/T 151-2026 附录 L，图 L-1a~L-1g / L-2a~L-2h / L-3a~L-3f，普通与复合板各一套（-CP）
-- 其中 L1a~L1c 按「板厚-脚高」分图（2026-11-26 用户定），其余图号暂时只按板厚
-- 另加拱盖 GG（与管板并列的结构分类）+ 接管-法兰角焊 JF，共 46,
-- sort_no 只是族内顺序；界面按复合板开关只显示对应那一套,
('C','L1a','管板 图 L-1A','t1,fh','{t1}-{fh}',10,'按板厚与脚高分图'),
('C','L1b','管板 图 L-1B','t1,fh','{t1}-{fh}',20,'按板厚与脚高分图'),
('C','L1c','管板 图 L-1C','t1,fh','{t1}-{fh}',30,'按板厚与脚高分图'),
('C','L1d','管板 图 L-1D','t1','{t1}',40,''),
('C','L1e','管板 图 L-1E','t1','{t1}',50,''),
('C','L1f','管板 图 L-1F','t1','{t1}',60,''),
('C','L1g','管板 图 L-1G','t1','{t1}',70,''),
('C','L1a-CP','管板 图 L-1A（复合板）','clad,t1,fh','{clad}-{t1}-{fh}',310,'按板厚与脚高分图'),
('C','L1b-CP','管板 图 L-1B（复合板）','clad,t1,fh','{clad}-{t1}-{fh}',320,'按板厚与脚高分图'),
('C','L1c-CP','管板 图 L-1C（复合板）','clad,t1,fh','{clad}-{t1}-{fh}',330,'按板厚与脚高分图'),
('C','L1d-CP','管板 图 L-1D（复合板）','clad,t1','{clad}-{t1}',340,''),
('C','L1e-CP','管板 图 L-1E（复合板）','clad,t1','{clad}-{t1}',350,''),
('C','L1f-CP','管板 图 L-1F（复合板）','clad,t1','{clad}-{t1}',360,''),
('C','L1g-CP','管板 图 L-1G（复合板）','clad,t1','{clad}-{t1}',370,''),
('C','L2a','管板 图 L-2A','t1','{t1}',110,''),
('C','L2b','管板 图 L-2B','t1','{t1}',120,''),
('C','L2c','管板 图 L-2C','t1','{t1}',130,''),
('C','L2d','管板 图 L-2D','t1','{t1}',140,''),
('C','L2e','管板 图 L-2E','t1','{t1}',150,''),
('C','L2f','管板 图 L-2F','t1','{t1}',160,''),
('C','L2g','管板 图 L-2G','t1','{t1}',170,''),
('C','L2h','管板 图 L-2H','t1','{t1}',180,''),
('C','L2a-CP','管板 图 L-2A（复合板）','clad,t1','{clad}-{t1}',410,''),
('C','L2b-CP','管板 图 L-2B（复合板）','clad,t1','{clad}-{t1}',420,''),
('C','L2c-CP','管板 图 L-2C（复合板）','clad,t1','{clad}-{t1}',430,''),
('C','L2d-CP','管板 图 L-2D（复合板）','clad,t1','{clad}-{t1}',440,''),
('C','L2e-CP','管板 图 L-2E（复合板）','clad,t1','{clad}-{t1}',450,''),
('C','L2f-CP','管板 图 L-2F（复合板）','clad,t1','{clad}-{t1}',460,''),
('C','L2g-CP','管板 图 L-2G（复合板）','clad,t1','{clad}-{t1}',470,''),
('C','L2h-CP','管板 图 L-2H（复合板）','clad,t1','{clad}-{t1}',480,''),
('C','L3a','管板 图 L-3A','t1','{t1}',210,''),
('C','L3b','管板 图 L-3B','t1','{t1}',220,''),
('C','L3c','管板 图 L-3C','t1','{t1}',230,''),
('C','L3d','管板 图 L-3D','t1','{t1}',240,''),
('C','L3e','管板 图 L-3E','t1','{t1}',250,''),
('C','L3f','管板 图 L-3F','t1','{t1}',260,''),
('C','L3a-CP','管板 图 L-3A（复合板）','clad,t1','{clad}-{t1}',510,''),
('C','L3b-CP','管板 图 L-3B（复合板）','clad,t1','{clad}-{t1}',520,''),
('C','L3c-CP','管板 图 L-3C（复合板）','clad,t1','{clad}-{t1}',530,''),
('C','L3d-CP','管板 图 L-3D（复合板）','clad,t1','{clad}-{t1}',540,''),
('C','L3e-CP','管板 图 L-3E（复合板）','clad,t1','{clad}-{t1}',550,''),
('C','L3f-CP','管板 图 L-3F（复合板）','clad,t1','{clad}-{t1}',560,''),
-- 拱盖：与管板并列的另一种结构分类（管箱侧拱形盖），参数取板厚；复合板用 -CP
('C','GG','拱盖','t1','{t1}',800,'图号/细分待业务补'),
('C','GG-CP','拱盖（复合板）','clad,t1','{clad}-{t1}',810,'图号/细分待业务补'),
('C','JF','接管与法兰角焊缝','t1,t2','{t1}-{t2}',900,''),
('C','JF-CP','接管与法兰角焊缝（复合板）','clad,t1,t2','{clad}-{t1}-{t2}',910,''),
-- Ct 换热管-管板：GB/T 151-2026 图 7-19 的五种强度焊焊缝形式，普通/复合管板各一套，共 10,
-- 参数一律「管径-壁厚」打头，不含管板厚、也不含覆层厚；组合形式再带 lg/lf 两段,
-- lg = 坡口焊脚、lf = 填角焊脚（图 7-19 注）。**焊缝表没有这两个字段**（不新增字段），
-- 所以程序渲染时恒为空、空段被清掉 → 精确图仍回落到「管径-壁厚」；
-- 要按坡口/焊脚分图时由人工「指定图」，文件名自带 lg/lf（如 19-2-6-5.jpg）,
('Ct','OF','外填角（图 7-19 a）','od,wt,lf','{od}-{wt}-{lf}',10,''),
('Ct','GW','坡口（图 7-19 b）','od,wt,lg','{od}-{wt}-{lg}',20,''),
('Ct','MG','熔化管头坡口（图 7-19 c）','od,wt,lg','{od}-{wt}-{lg}',30,''),
('Ct','GF','坡口 + 外填角组合（图 7-19 d）','od,wt,lg,lf','{od}-{wt}-{lg}-{lf}',40,''),
('Ct','MF','熔化管头平齐组合（图 7-19 e）','od,wt,lg,lf','{od}-{wt}-{lg}-{lf}',50,''),
('Ct','OF-CP','外填角（图 7-19 a）（复合板管板）','od,wt,lf','{od}-{wt}-{lf}',110,'复合板管板只换图、不加参数段'),
('Ct','GW-CP','坡口（图 7-19 b）（复合板管板）','od,wt,lg','{od}-{wt}-{lg}',120,'复合板管板只换图、不加参数段'),
('Ct','MG-CP','熔化管头坡口（图 7-19 c）（复合板管板）','od,wt,lg','{od}-{wt}-{lg}',130,'复合板管板只换图、不加参数段'),
('Ct','GF-CP','坡口 + 外填角组合（图 7-19 d）（复合板管板）','od,wt,lg,lf','{od}-{wt}-{lg}-{lf}',140,'复合板管板只换图、不加参数段'),
('Ct','MF-CP','熔化管头平齐组合（图 7-19 e）（复合板管板）','od,wt,lg,lf','{od}-{wt}-{lg}-{lf}',150,'复合板管板只换图、不加参数段'),
-- D 插入式接管：t1 = 板厚1，wt = 管壁厚，fh = 脚高，pad = 补强圈厚
-- 三段维度：正心/偏心（ZX/PX）× 内/外坡口（-I/-O）× 是否带补强圈（-R，参数加补强圈厚）。
-- 码取中文术语的拼音首字母：ZX = 正心、PX = 偏心；与 AB 族的 I/O（inner/outer）不冲突。
-- pad 没有字段承载（不为它加列），所以带 -R 的码**不产出精确图**，只给 _any、靠人工「指定图」。
('D','ZX-I','正心·内坡口','t1,wt,fh','{t1}-{wt}-{fh}',10,''),
('D','ZX-O','正心·外坡口','t1,wt,fh','{t1}-{wt}-{fh}',20,''),
('D','PX-I','偏心·内坡口','t1,wt,fh','{t1}-{wt}-{fh}',30,''),
('D','PX-O','偏心·外坡口','t1,wt,fh','{t1}-{wt}-{fh}',40,''),
('D','ZX-I-R','正心·内坡口·带补强圈','t1,wt,fh,pad','{t1}-{wt}-{fh}-{pad}',50,'补强圈厚无字段，只能人工指定图'),
('D','ZX-O-R','正心·外坡口·带补强圈','t1,wt,fh,pad','{t1}-{wt}-{fh}-{pad}',60,'补强圈厚无字段，只能人工指定图'),
('D','PX-I-R','偏心·内坡口·带补强圈','t1,wt,fh,pad','{t1}-{wt}-{fh}-{pad}',70,'补强圈厚无字段，只能人工指定图'),
('D','PX-O-R','偏心·外坡口·带补强圈','t1,wt,fh,pad','{t1}-{wt}-{fh}-{pad}',80,'补强圈厚无字段，只能人工指定图'),
-- E 附件：接头形式由附件本身决定，不随板厚或孔径变化 —— 一码一张通用图
-- （E\<码>\_any.jpg），不登记参数，避免每次先找一个必然不存在的「板厚.jpg」。
('E','GB','隔板','','',10,''),
('E','DR','吊耳','','',20,''),
('E','JB','筋板','','',30,''),
('E','MP','铭牌架','','',40,''),
('E','LG','拉杆','','',50,''),
('E','DB','垫板','','',60,'');
";
                    cmd.ExecuteNonQuery();
                }
            }
        }

        /// <summary>
        /// 材料采购指导书「话术模板」表（2026-12-19 迁入；2026-12-20 增加分组维度）。
        /// 结构：material_type（材料类型）+ material_category（材质类别）+ seq + content。
        /// 旧表（只有 seq/content）自动补两列，旧行归入「板材 / 碳钢」。
        /// 只建表/迁移；初始数据由仓储 <c>MaterialPurchaseClauseRepository</c> 在空表时播种。
        /// </summary>
        public static void EnsureMaterialPurchaseTables(string connStr)
        {
            using (var conn = new SqliteConnection(connStr))
            {
                conn.Open();
                using (var cmd = conn.CreateCommand())
                {
                    cmd.CommandText = @"
CREATE TABLE IF NOT EXISTS material_purchase_clause (
    id                INTEGER PRIMARY KEY AUTOINCREMENT,
    material_type     TEXT    NOT NULL DEFAULT '',
    material_category TEXT    NOT NULL DEFAULT '',
    seq               INTEGER NOT NULL DEFAULT 0,
    content           TEXT    NOT NULL DEFAULT ''
);";
                    cmd.ExecuteNonQuery();
                }

                bool hasType = false, hasCategory = false;
                using (var cmd = conn.CreateCommand())
                {
                    cmd.CommandText = "PRAGMA table_info(material_purchase_clause)";
                    using (var r = cmd.ExecuteReader())
                    {
                        while (r.Read())
                        {
                            string name = r.IsDBNull(1) ? string.Empty : r.GetString(1);
                            if (name == "material_type") hasType = true;
                            if (name == "material_category") hasCategory = true;
                        }
                    }
                }
                using (var cmd = conn.CreateCommand())
                {
                    if (!hasType)
                    {
                        cmd.CommandText = "ALTER TABLE material_purchase_clause ADD COLUMN material_type TEXT NOT NULL DEFAULT ''";
                        cmd.ExecuteNonQuery();
                    }
                    else cmd.CommandText = string.Empty;
                }
                using (var cmd = conn.CreateCommand())
                {
                    if (!hasCategory)
                    {
                        cmd.CommandText = "ALTER TABLE material_purchase_clause ADD COLUMN material_category TEXT NOT NULL DEFAULT ''";
                        cmd.ExecuteNonQuery();
                    }
                    else cmd.CommandText = string.Empty;
                }
                using (var cmd = conn.CreateCommand())
                {
                    // 旧版只有「板材」4 条默认话术：补列后归到 板材/碳钢，避免出现空分组
                    cmd.CommandText = @"
UPDATE material_purchase_clause
   SET material_type = '板材', material_category = '碳钢'
 WHERE material_type IS NULL OR material_type = '' OR material_category IS NULL OR material_category = '';
CREATE INDEX IF NOT EXISTS idx_material_purchase_clause_group
    ON material_purchase_clause(material_type, material_category, seq);";
                    cmd.ExecuteNonQuery();
                }
            }
        }
    }
}
