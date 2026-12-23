using System;
using System.Collections.Generic;
using System.Data;
using WeldKit.Application.Wpq;
using WeldKit.Application.Abstractions.Wpq;
using WeldKit.Domain.Wpq.Models;

namespace WeldKit.Infrastructure.Sqlite.Wpq
{
    public class MaterialRepository : WpqRepositoryBase, IWpqMaterialRepository
    {
        /// <summary>焊接评定数据仓储（独立库 WeldKit_Wpq.db）。</summary>
        public MaterialRepository(WpqDbFactory factory) : base(factory) { }

        #region 母材管理

        /// <summary>
        /// 母材牌号的统一投影：类别/组别从分类分组表 JOIN 出来。
        /// 别名保持 category_code / group_code —— 界面列绑定、搜索条件、判定代码都按这两个名字取。
        /// </summary>
        private const string BaseMetalSelect = @"
SELECT b.id, b.grade, b.group_id,
       g.category_code, g.group_code,
       b.standard, b.uns, b.tensile_strength_min, b.remarks, b.is_active,
       b.created_at, b.updated_at
FROM base_metal_grades b
JOIN base_metal_class_groups g ON g.id = b.group_id";

        public DataTable GetAllBaseMetals()
        {
            return ExecuteQuery(BaseMetalSelect + " WHERE b.is_active=1 ORDER BY b.id");
        }

        public DataTable SearchBaseMetals(string keyword)
        {
            return ExecuteQuery(
                BaseMetalSelect + @" WHERE b.is_active=1 AND (b.grade LIKE @kw OR g.category_code LIKE @kw
                                   OR g.group_code LIKE @kw OR b.standard LIKE @kw OR b.uns LIKE @kw) ORDER BY b.id",
                new Dictionary<string, object> { { "@kw", $"%{keyword}%" } });
        }

        /// <summary>
        /// 按用户输入的母材牌号/钢号（或 UNS）解析其类别号/组别号。
        /// 命中主数据则返回含 id/category/group 的 BaseMetal，否则返回 null（仍保留用户输入的牌号文本）。
        /// 牌号可能带质量等级/交货状态等罗马数字后缀（如 16MnIV、S30408III），原样未命中时会去掉后缀再解析一次。
        /// </summary>
        public BaseMetal ResolveBaseMetal(string input)
        {
            if (string.IsNullOrWhiteSpace(input)) return null;
            string raw = input.Trim();

            var hit = ResolveBaseMetalCore(raw);
            if (hit != null) return hit;

            // 仅在“原样”解析不到时才剥离后缀，避免误伤本身以罗马数字字符结尾的牌号（如 304L）
            string stripped = StripRomanNumeralSuffix(raw);
            if (stripped.Length > 0 && !string.Equals(stripped, raw, StringComparison.OrdinalIgnoreCase))
                return ResolveBaseMetalCore(stripped);

            return null;
        }

        private BaseMetal ResolveBaseMetalCore(string raw)
        {
            string norm = Normalize(raw);
            var exact = ExecuteQuery(BaseMetalSelect + " WHERE b.is_active=1 AND REPLACE(UPPER(b.grade),' ','')=@g",
                new Dictionary<string, object> { { "@g", norm } });
            if (exact.Rows.Count > 0) return MapBaseMetal(exact.Rows[0]);
            var byUns = ExecuteQuery(BaseMetalSelect + " WHERE b.is_active=1 AND UPPER(b.uns)=@u",
                new Dictionary<string, object> { { "@u", raw.ToUpper() } });
            if (byUns.Rows.Count > 0) return MapBaseMetal(byUns.Rows[0]);
            var like = ExecuteQuery(BaseMetalSelect + " WHERE b.is_active=1 AND (b.grade LIKE @kw OR b.uns LIKE @kw) ORDER BY b.id",
                new Dictionary<string, object> { { "@kw", "%" + raw + "%" } });
            if (like.Rows.Count > 0) return MapBaseMetal(like.Rows[0]);
            return null;
        }

        /// <summary>
        /// 去掉牌号末尾的锻件等级后缀（16MnIV → 16Mn，S30408III → S30408）。
        ///
        /// <para>规则本体只有一处：<see cref="BaseMetalGradeMatcher.StripForgingGrade"/>。
        /// 这里保留方法是为了不改 <see cref="IWpqMaterialRepository"/> 的既有调用方。</para>
        /// </summary>
        public string StripRomanNumeralSuffix(string grade)
        {
            return BaseMetalGradeMatcher.StripForgingGrade(grade);
        }

        public BaseMetal GetBaseMetalById(int id)
        {
            var dt = ExecuteQuery(BaseMetalSelect + " WHERE b.id=@id", new Dictionary<string, object> { { "@id", id } });
            if (dt.Rows.Count == 0) return null;
            return MapBaseMetal(dt.Rows[0]);
        }

        public int InsertBaseMetal(BaseMetal bm)
        {
            int groupId = EnsureGroupId(bm);
            string sql = @"INSERT INTO base_metal_grades (grade, group_id, standard, uns, tensile_strength_min, remarks)
                          VALUES (@grade, @grp, @std, @uns, @ts, @rem);
                          SELECT last_insert_rowid();";
            var result = ExecuteScalar(sql, new Dictionary<string, object>
            {
                { "@grade", bm.Grade },
                { "@grp", groupId },
                { "@std", bm.Standard },
                { "@uns", (object)bm.Uns ?? DBNull.Value },
                { "@ts", bm.TensileStrengthMin },
                { "@rem", bm.Remarks }
            });
            return System.Convert.ToInt32(result);
        }

        public void UpdateBaseMetal(BaseMetal bm)
        {
            int groupId = EnsureGroupId(bm);
            string sql = @"UPDATE base_metal_grades SET grade=@grade, group_id=@grp, standard=@std, uns=@uns,
                          tensile_strength_min=@ts,
                          remarks=@rem, updated_at=datetime('now','localtime')
                          WHERE id=@id";
            ExecuteNonQuery(sql, new Dictionary<string, object>
            {
                { "@id", bm.Id },
                { "@grade", bm.Grade },
                { "@grp", groupId },
                { "@std", bm.Standard },
                { "@uns", (object)bm.Uns ?? DBNull.Value },
                { "@ts", bm.TensileStrengthMin },
                { "@rem", bm.Remarks }
            });
        }

        /// <summary>
        /// 把模型上的「类别号 + 组别号」解析成 group_id；组不存在时顺手建一条。
        ///
        /// <para>为什么允许"顺手建"：录一个新牌号时，它所属的组别往往还没维护过
        /// （表1 有 42 组，界面上没人会先把 42 组都建一遍再录牌号）。旧实现是两列直接写在牌号行上，
        /// 自然就不会缺组；拆表后如果强制先建组，等于把原来一步的事拆成两步。
        /// 组别的规范维护仍在「分类分组」页，这里只是保证不卡住。</para>
        /// </summary>
        private int EnsureGroupId(BaseMetal bm)
        {
            if (bm.GroupId > 0) return bm.GroupId;

            string cat = (bm.CategoryCode ?? "").Trim();
            // 非铁基没有细分时规范写法是「—」，空值一并归到这里，避免出现 '' 这种半截值
            string grp = (bm.GroupCode ?? "").Trim();
            if (grp.Length == 0) grp = "—";
            if (cat.Length == 0)
                throw new InvalidOperationException("母材必须指定类别号：请选择「分类分组」，或先到「分类分组」页新增一组。");

            ExecuteNonQuery(
                "INSERT OR IGNORE INTO base_metal_class_groups (category_code, group_code) VALUES (@c, @g)",
                new Dictionary<string, object> { { "@c", cat }, { "@g", grp } });

            var row = ExecuteQuery(
                "SELECT id FROM base_metal_class_groups WHERE category_code=@c AND group_code=@g",
                new Dictionary<string, object> { { "@c", cat }, { "@g", grp } });
            int id = System.Convert.ToInt32(row.Rows[0]["id"]);
            bm.GroupId = id;
            bm.CategoryCode = cat;
            bm.GroupCode = grp;
            return id;
        }

        public void DeleteBaseMetal(int id)
        {
            ExecuteNonQuery("UPDATE base_metal_grades SET is_active=0 WHERE id=@id",
                new Dictionary<string, object> { { "@id", id } });
        }

        /// <summary>获取所有不同的类别号（分类分组表是唯一来源，不再从牌号行去重扫）。</summary>
        public DataTable GetDistinctCategories()
        {
            return ExecuteQuery(@"SELECT category_code FROM base_metal_class_groups
                                  WHERE is_active=1 GROUP BY category_code ORDER BY category_code");
        }

        /// <summary>根据类别号获取组别号。</summary>
        public DataTable GetGroupsByCategory(string category)
        {
            return ExecuteQuery(@"SELECT group_code FROM base_metal_class_groups
                                  WHERE is_active=1 AND category_code=@cat ORDER BY group_code",
                new Dictionary<string, object> { { "@cat", category } });
        }

        private BaseMetal MapBaseMetal(DataRow row)
        {
            return new BaseMetal
            {
                Id = (int)(long)row["id"],
                Grade = GetString(row["grade"]),
                GroupId = row.Table.Columns.Contains("group_id") && row["group_id"] != DBNull.Value
                    ? Convert.ToInt32(row["group_id"]) : 0,
                CategoryCode = GetString(row["category_code"]),
                GroupCode = GetString(row["group_code"]),
                Standard = GetString(row["standard"]),
                Uns = GetString(row["uns"]),
                TensileStrengthMin = GetDouble(row["tensile_strength_min"]),
                Remarks = GetString(row["remarks"]),
                IsActive = GetBool(row["is_active"])
            };
        }

        #region 母材分类分组（base_metal_class_groups，2026-11-06 从 base_metal_grades 拆出）

        /// <summary>
        /// 全部分类分组，按 id 排 = **播种顺序**（表1 的抄写顺序，Fe-1 → Fe-1-1…→ Fe-11A → Al-1…）。
        ///
        /// <para>不按 category_code / group_code 排序：那是字符串比较，`Fe-10H` 会插到 `Fe-1` 和 `Fe-3`
        /// 中间（同一批码里 Fe-3 被排到 Fe-11 后面），而这张表是照标准表1 的顺序列的，字典序等于把标准顺序打乱。
        /// 也不在这里算「牌号数」——`base_metal_class_groups` 本来就没这一列，临时算一个只用于显示的计数，
        /// 会诱使人以为它是权威数据；要知道某组下有几个牌号，去「母材牌号」页按组别号搜。</para>
        /// </summary>
        public DataTable GetAllBaseMetalGroups()
        {
            return ExecuteQuery(@"
SELECT g.id, g.category_code, g.group_code, g.remarks, g.is_active,
       g.created_at, g.updated_at
FROM base_metal_class_groups g
WHERE g.is_active = 1
ORDER BY g.id");
        }

        /// <summary>按类别号/组别号/备注模糊匹配。顺序同全量查询（id = 播种顺序），结果里看不出"筛过"。</summary>
        public DataTable SearchBaseMetalGroups(string keyword)
        {
            return ExecuteQuery(@"
SELECT g.id, g.category_code, g.group_code, g.remarks, g.is_active,
       g.created_at, g.updated_at
FROM base_metal_class_groups g
WHERE g.is_active = 1 AND (g.category_code LIKE @kw OR g.group_code LIKE @kw OR g.remarks LIKE @kw)
ORDER BY g.id",
                new Dictionary<string, object> { { "@kw", "%" + keyword + "%" } });
        }

        public BaseMetalGroup GetBaseMetalGroupById(int id)
        {
            var dt = ExecuteQuery("SELECT * FROM base_metal_class_groups WHERE id=@id",
                new Dictionary<string, object> { { "@id", id } });
            if (dt.Rows.Count == 0) return null;
            var r = dt.Rows[0];
            return new BaseMetalGroup
            {
                Id = Convert.ToInt32(r["id"]),
                CategoryCode = GetString(r["category_code"]),
                GroupCode = GetString(r["group_code"]),
                Remarks = GetString(r["remarks"]),
                IsActive = GetBool(r["is_active"])
            };
        }

        public int InsertBaseMetalGroup(BaseMetalGroup g)
        {
            var result = ExecuteScalar(
                @"INSERT INTO base_metal_class_groups (category_code, group_code, remarks)
                  VALUES (@c, @g, @rem);
                  SELECT last_insert_rowid();",
                new Dictionary<string, object>
                {
                    { "@c", (g.CategoryCode ?? "").Trim() },
                    { "@g", (g.GroupCode ?? "").Trim() },
                    { "@rem", (object)g.Remarks ?? DBNull.Value }
                });
            return Convert.ToInt32(result);
        }

        public void UpdateBaseMetalGroup(BaseMetalGroup g)
        {
            ExecuteNonQuery(
                @"UPDATE base_metal_class_groups SET category_code=@c, group_code=@g, remarks=@rem,
                  updated_at=datetime('now','localtime') WHERE id=@id",
                new Dictionary<string, object>
                {
                    { "@id", g.Id },
                    { "@c", (g.CategoryCode ?? "").Trim() },
                    { "@g", (g.GroupCode ?? "").Trim() },
                    { "@rem", (object)g.Remarks ?? DBNull.Value }
                });
        }

        /// <summary>组下还有启用中的牌号时拒绝删除（那些牌号会失去类别/组别，判定随即失效）。</summary>
        public void DeleteBaseMetalGroup(int id)
        {
            int n = CountBaseMetalsInGroup(id);
            if (n > 0)
                throw new InvalidOperationException(
                    string.Format("该分组下还有 {0} 个牌号，不能删除。请先到「母材牌号」页把这些牌号改到别的分组，或停用它们。", n));

            ExecuteNonQuery("UPDATE base_metal_class_groups SET is_active=0 WHERE id=@id",
                new Dictionary<string, object> { { "@id", id } });
        }

        public int CountBaseMetalsInGroup(int groupId)
        {
            var dt = ExecuteQuery("SELECT COUNT(*) AS n FROM base_metal_grades WHERE group_id=@id AND is_active=1",
                new Dictionary<string, object> { { "@id", groupId } });
            return dt.Rows.Count > 0 ? Convert.ToInt32(dt.Rows[0]["n"]) : 0;
        }

        #endregion

        /// <summary>
        /// 按分类代号取填充金属熔敷金属抗拉强度下限 (MPa)，用于 6.1.3.1 高强代低强判定。
        /// 找不到或字段为空时返回 0（调用方应据此回退到"分类代号须相同"的严格判定）。
        /// </summary>
        public double GetFillerTensileStrengthByClassification(string classificationCode)
        {
            if (string.IsNullOrWhiteSpace(classificationCode)) return 0;
            var dt = ExecuteQuery(
                "SELECT tensile_strength_min FROM filler_metal_categories WHERE is_active=1 AND classification_code=@c LIMIT 1",
                new Dictionary<string, object> { { "@c", classificationCode.Trim() } });
            if (dt.Rows.Count > 0 && dt.Rows[0]["tensile_strength_min"] != DBNull.Value)
                return Convert.ToDouble(dt.Rows[0]["tensile_strength_min"]);
            return 0;
        }

        #endregion

        #region 填充金属管理

        public DataTable GetAllFillerMetals()
        {
            // 按 id(播种/插入顺序)显示，不做业务字段排序
            // 表里只有具体牌号/型号（分类代号另由 classification_code 表达），无模板行概念
            return ExecuteQuery("SELECT * FROM filler_metal_categories WHERE is_active=1 ORDER BY id");
        }

        public DataTable SearchFillerMetals(string keyword)
        {
            return ExecuteQuery(
                "SELECT * FROM filler_metal_categories WHERE is_active=1 AND (classification_code LIKE @kw OR filler_type LIKE @kw OR standard LIKE @kw OR classification_basis LIKE @kw) ORDER BY id",
                new Dictionary<string, object> { { "@kw", $"%{keyword}%" } });
        }

        public FillerMetal GetFillerMetalById(int id)
        {
            var dt = ExecuteQuery("SELECT * FROM filler_metal_categories WHERE id=@id", new Dictionary<string, object> { { "@id", id } });
            if (dt.Rows.Count == 0) return null;
            return MapFillerMetal(dt.Rows[0]);
        }

        public int InsertFillerMetal(FillerMetal fm)
        {
            // 2026-11-06 删掉 grade 列：填充金属主表是纯分类目录，牌号在 filler_metal_grades 维护
            // 2026-11-06 去掉 impact_energy_j / remarks 两列（85 行全空；冲击功属牌号级，
            // 2026-11-16 起在 filler_metal_grade_impacts 冲击条件表）
            string sql = @"INSERT INTO filler_metal_categories (classification_code, filler_type, standard, tensile_strength_min, applicable_base_metal_category, classification_basis)
                          VALUES (@class, @type, @std, @ts, @app, @basis);
                          SELECT last_insert_rowid();";
            var result = ExecuteScalar(sql, new Dictionary<string, object>
            {
                { "@class", fm.ClassificationCode },
                { "@type", fm.FillerType },
                { "@std", fm.Standard },
                { "@ts", fm.TensileStrengthMin },
                { "@app", fm.ApplicableBaseMetalCategory },
                { "@basis", fm.ClassificationBasis }
            });
            return System.Convert.ToInt32(result);
        }

        public void UpdateFillerMetal(FillerMetal fm)
        {
            string sql = @"UPDATE filler_metal_categories SET classification_code=@class, filler_type=@type,
                          standard=@std, tensile_strength_min=@ts,
                          applicable_base_metal_category=@app, classification_basis=@basis, updated_at=datetime('now','localtime')
                          WHERE id=@id";
            ExecuteNonQuery(sql, new Dictionary<string, object>
            {
                { "@id", fm.Id },
                { "@class", fm.ClassificationCode },
                { "@type", fm.FillerType },
                { "@std", fm.Standard },
                { "@ts", fm.TensileStrengthMin },
                { "@app", fm.ApplicableBaseMetalCategory },
                { "@basis", fm.ClassificationBasis }
            });
        }

        public void DeleteFillerMetal(int id)
        {
            ExecuteNonQuery("UPDATE filler_metal_categories SET is_active=0 WHERE id=@id",
                new Dictionary<string, object> { { "@id", id } });
        }

        /// <summary>
        /// 根据填充金属类型获取列表
        /// </summary>
        public DataTable GetFillerMetalsByType(string fillerType)
        {
            return ExecuteQuery("SELECT * FROM filler_metal_categories WHERE is_active=1 AND filler_type=@type ORDER BY classification_code",
                new Dictionary<string, object> { { "@type", fillerType } });
        }

        /// <summary>
        /// 根据适用母材类别获取填充金属
        /// </summary>
        public DataTable GetFillerMetalsByBaseMetalCategory(string category)
        {
            return ExecuteQuery("SELECT * FROM filler_metal_categories WHERE is_active=1 AND applicable_base_metal_category=@cat ORDER BY classification_code",
                new Dictionary<string, object> { { "@cat", category } });
        }

        private FillerMetal MapFillerMetal(DataRow row)
        {
            return new FillerMetal
            {
                Id = (int)(long)row["id"],
                ClassificationCode = GetString(row["classification_code"]),
                FillerType = GetString(row["filler_type"]),
                Standard = GetString(row["standard"]),
                TensileStrengthMin = GetDouble(row["tensile_strength_min"]),
                ApplicableBaseMetalCategory = GetString(row["applicable_base_metal_category"]),
                ClassificationBasis = GetString(row["classification_basis"]),
                IsActive = GetBool(row["is_active"])
            };
        }

        /// <summary>
        /// 按用户输入的牌号/型号/商业名解析填充金属分类代号。
        /// 解析完全基于 filler_metal_grades：用户维护别名时直接填写“分类代号”，不再使用通配模板正则推导。
        /// 形如 "J507/E5015" 的复合输入按 "/" 分段逐一尝试，取首个命中。
        /// </summary>
        public FillerMetal ResolveFillerMetal(string input)
        {
            if (string.IsNullOrWhiteSpace(input)) return null;
            string raw = input.Trim();
            if (raw.Contains("/"))
            {
                foreach (var p in raw.Split('/'))
                {
                    var r = ResolveFillerInput(p.Trim());
                    if (r != null) return r;
                }
                return null;
            }
            return ResolveFillerInput(raw);
        }

        /// <summary>
        /// 录入用解析：把用户敲的**商业牌号/标准型号**（J507、E5015）翻译成分类代号，
        /// 供 PQR/pWPS 录入时确认覆盖规格。唯一的映射来源是 `filler_metal_grades`。
        /// 形如 "J507/E5015" 的复合输入按 "/" 分段逐一尝试。
        ///
        /// <para><b>为什么不认分类代号</b>（2026-11-06 删掉那条分支）：输入本身就是 FeT-1-1 时，
        /// 去 `filler_metal_categories` 查一遍再把 FeT-1-1 返回，**除了 `filler_metal_categories.id` 之外什么都没多出来**，
        /// 而全代码没有任何逻辑读那个 id —— 唯一的读处是
        /// <see cref="WeldKit.Domain.Wpq.Models.Pqr.UsesFillerMetal"/> 里的 `id > 0`，
        /// 它与"分类代号非空"完全等价。也就是说那条分支的收益是假的，
        /// 代价是让"牌号"这一个输入框同时承担两种语义。
        /// 分类代号有它自己的位置：表头的「分类代号」框（`txtFillerClass`，不经解析直接存）。</para>
        ///
        /// <para><b>为什么 id 一定是 0</b>：别名表只映射到分类代号，没有指向 `filler_metal_categories` 的列
        /// （它自己的 id 是别名主键）。所以 id=0 是"没有对应的分类行"，不是"填充金属不存在"。
        /// 有没有用填充金属请看 <see cref="WeldKit.Domain.Wpq.Models.Pqr.UsesFillerMetal"/>；
        /// 落库时 0 由 <see cref="WpqRepositoryBase.RefId"/> 统一转 NULL（否则外键会拒）。</para>
        /// </summary>
        public FillerMetal ResolveFillerInput(string input)
        {
            if (string.IsNullOrWhiteSpace(input)) return null;
            string raw = input.Trim();

            // ① **整串先按牌号精确匹配**（2026-11-16 修，原来是先拆后匹配）：
            //    牌号表里既有 ER308（焊丝，FeS-8），也有 ER308/SJ601（焊丝-焊剂组合，FeMSG-8），
            //    这是两条含义不同的记录。先按 "/" 拆开逐段匹配的话，填 "ER308/SJ601" 会先命中
            //    ER308 → 分类代号从 FeMSG-8 静默变成 FeS-8，6.1.3 覆盖判定跟着错（且不报错）。
            var whole = ResolveFillerInputSingle(raw);
            if (whole != null) return whole;

            // ② 整串查不到，再按分隔符拆开逐段试：兼容「焊丝/焊剂」「焊丝+焊剂」分开写的习惯。
            //    整串优先才不会让组合牌号被拆出来的单段抢走。
            foreach (char sep in new[] { '/', '+' })
            {
                if (raw.IndexOf(sep) < 0) continue;
                foreach (var p in raw.Split(sep))
                {
                    var r = ResolveFillerInputSingle(p.Trim());
                    if (r != null) return r;
                }
            }
            return null;
        }

        private FillerMetal ResolveFillerInputSingle(string raw)
        {
            if (string.IsNullOrWhiteSpace(raw)) return null;

            // 牌号表：按商业牌号或标准型号表里的 standard_model 精确匹配，直接采用维护好的分类代号（不做正则推导）。
            // 这里刻意**不查 filler_metal_categories**：用户填的是牌号，牌号→分类代号的唯一权威是牌号表；
            // 把分类代号也认下来只会让"牌号"字段变成两种语义，而换来的 filler_metal_categories.id 无人读。
            var aliasRows = ExecuteQuery(
                @"SELECT DISTINCT g.* FROM filler_metal_grades g
                    LEFT JOIN filler_metal_grade_standards s ON s.grade_id = g.id
                   WHERE UPPER(g.grade)=@a OR UPPER(s.standard_model)=@a
                   ORDER BY g.id",
                new Dictionary<string, object> { { "@a", raw.ToUpper() } });
            if (aliasRows.Rows.Count > 0)
            {
                var grade = MapFillerMetalGrade(aliasRows.Rows[0]);
                grade.Standards = LoadStandards(grade.Id);
                grade.Impacts = LoadImpacts(grade.Id);     // 冲击功取这里的最低值，漏了就拿不到
                return new FillerMetal
                {
                    // 0 = 没有对应的 filler_metal_categories 行（牌号表只映射到分类代号）。落库由 RefId 转 NULL。
                    Id = 0,
                    ClassificationCode = grade.ClassificationCode,
                    FillerType = grade.FillerType,
                    Standard = grade.AllStandards ?? "",
                    StandardModel = grade.AllStandardModels ?? "",
                    // 牌号级评定属性：供 6.1.3.3（药皮类型 / 冲击指标）与 6.1.3.4（焊剂制造方法）判定。
                    // 冲击功取该牌号**全部明细里的最低值** —— 同一牌号跨温度不会判成指标降低，不同牌号之间可能漏判（由 PENDING 行着色兜底）。
                    CoatingType = grade.CoatingType,
                    FluxMethod = grade.FluxMethod,
                    ImpactEnergyJ = grade.LowestImpactEnergyJ
                };
            }

            return null;
        }

        /// <summary>
        /// 归一化牌号：去空格、转大写，便于与 `base_metal_grades.grade` 之类的文本列比较。
        /// </summary>
        private static string Normalize(string s) => s.Trim().ToUpper().Replace(" ", "");

        #endregion

        #region 填充金属牌号维护（牌号 + 标准型号 / 冲击条件 两张平级子表）

        /// <summary>
        /// 列表页用的展平视图：牌号级字段 + 三列展示用的摘要。
        ///
        /// <para>2026-11-16 起牌号拆成「牌号 + 标准」两层（一个牌号可能有多套标准与多个冲击试验条件），
        /// 列表页仍是一行一个牌号，所以摘要用 GROUP_CONCAT 拼出来：
        /// <c>model_display</c> = 「GB/T 5117 E5015、AWS A5.1 E7015」，
        /// <c>impact_display</c> = 「-20℃/47J、-46℃/27J」。</para>
        ///
        /// <para><c>grade_display</c>：商业牌号允许为空（只有标准型号、没有商业牌号的焊材），
        /// 直接绑 <c>grade</c> 会让这类记录在列表里显示成一整行空白。兜底顺序：
        /// 商业牌号 → 第一个标准型号 → 分类代号。列表页那一列绑的是它，<c>grade</c> 本身仍是原值。</para>
        /// </summary>
        /// <para><b>为什么用 ExecuteQueryUnconstrained 而不是 ExecuteQuery</b>（2026-11-16）：
        /// 商业牌号允许为空以后，数据库里会出现多条 <c>grade IS NULL</c> 的牌号。Microsoft.Data.Sqlite
        /// 会把 <c>ux_filler_metal_grades_grade</c> 这个唯一索引报告成结果集元数据里的
        /// <c>IsUnique = true</c>，<c>DataTable.Load</c> 据此建唯一约束 —— 而 ADO.NET 的约束把
        /// 两个 DBNull 判成"相等"（SQL 里 NULL 互不相同），于是第二条空牌号一查列表就抛
        /// 「Failed to enable constraints」。手工建列不继承键元数据即可绕开（同 UNION 合并那处的踩坑）。</para>
        /// </summary>
        private const string GradeListSelect = @"
SELECT g.id, g.grade, g.classification_code, g.filler_type, g.coating_type, g.flux_method, g.remarks,
       CASE WHEN TRIM(IFNULL(g.grade,'')) <> '' THEN TRIM(g.grade)
            WHEN IFNULL(agg.primary_model,'') <> '' THEN agg.primary_model
            ELSE IFNULL(g.classification_code,'') END AS grade_display,
       agg.model_display,
       imp.impact_display
  FROM filler_metal_grades g
  LEFT JOIN (SELECT grade_id,
                    MIN(CASE WHEN TRIM(IFNULL(standard_model,'')) <> '' THEN TRIM(standard_model) END) AS primary_model,
                    GROUP_CONCAT(CASE WHEN TRIM(IFNULL(standard,'')) <> '' OR TRIM(IFNULL(standard_model,'')) <> ''
                                      THEN TRIM(IFNULL(standard,'') || ' ' || IFNULL(standard_model,'')) END, '、') AS model_display
               FROM filler_metal_grade_standards
              GROUP BY grade_id) agg ON agg.grade_id = g.id
  LEFT JOIN (SELECT grade_id,
                    GROUP_CONCAT(CASE WHEN impact_energy_j IS NOT NULL
                                      THEN CASE WHEN test_temperature IS NULL THEN printf('%.0fJ', impact_energy_j)
                                                ELSE printf('%.0f℃/%.0fJ', test_temperature, impact_energy_j) END END, '、') AS impact_display
               FROM filler_metal_grade_impacts
              GROUP BY grade_id) imp ON imp.grade_id = g.id ";

        public DataTable GetAllFillerMetalGrades()
        {
            return ExecuteQueryUnconstrained(GradeListSelect + "ORDER BY g.id");
        }

        public DataTable SearchFillerMetalGrades(string keyword)
        {
            return ExecuteQueryUnconstrained(
                GradeListSelect +
                @"WHERE g.grade LIKE @kw OR g.classification_code LIKE @kw OR g.filler_type LIKE @kw
                     OR EXISTS (SELECT 1 FROM filler_metal_grade_standards s
                                 WHERE s.grade_id = g.id
                                   AND (s.standard LIKE @kw OR s.standard_model LIKE @kw))
                  ORDER BY g.id",
                new Dictionary<string, object> { { "@kw", $"%{keyword}%" } });
        }

        public FillerMetalGrade GetFillerMetalGradeById(int id)
        {
            var dt = ExecuteQuery("SELECT * FROM filler_metal_grades WHERE id=@id",
                new Dictionary<string, object> { { "@id", id } });
            if (dt.Rows.Count == 0) return null;
            var grade = MapFillerMetalGrade(dt.Rows[0]);
            grade.Standards = LoadStandards(grade.Id);
            grade.Impacts = LoadImpacts(grade.Id);
            return grade;
        }

        /// <summary>
        /// 按商业牌号或**标准型号表里的型号**取牌号记录（含药皮类型、焊剂制造方法、两张子表），
        /// 用于 6.1.3.3 / 6.1.3.4 的填充金属评定；未命中返回 null。
        /// </summary>
        public FillerMetalGrade GetFillerMetalGradeByGrade(string gradeOrModel)
        {
            if (string.IsNullOrWhiteSpace(gradeOrModel)) return null;
            string key = gradeOrModel.Trim().ToUpperInvariant();
            var dt = ExecuteQuery(
                @"SELECT DISTINCT g.* FROM filler_metal_grades g
                    LEFT JOIN filler_metal_grade_standards s ON s.grade_id = g.id
                   WHERE UPPER(g.grade)=@k OR UPPER(s.standard_model)=@k
                   ORDER BY g.id",
                new Dictionary<string, object> { { "@k", key } });
            if (dt.Rows.Count == 0) return null;
            var grade = MapFillerMetalGrade(dt.Rows[0]);
            grade.Standards = LoadStandards(grade.Id);
            grade.Impacts = LoadImpacts(grade.Id);
            return grade;
        }

        /// <summary>读某个牌号的全部标准型号（按录入顺序）。</summary>
        public List<FillerMetalGradeStandard> LoadStandards(int gradeId)
        {
            var list = new List<FillerMetalGradeStandard>();
            var dt = ExecuteQuery(
                "SELECT * FROM filler_metal_grade_standards WHERE grade_id=@id ORDER BY sort_order, id",
                new Dictionary<string, object> { { "@id", gradeId } });
            foreach (DataRow r in dt.Rows)
            {
                list.Add(new FillerMetalGradeStandard
                {
                    Id = (int)(long)r["id"],
                    GradeId = (int)(long)r["grade_id"],
                    Standard = GetString(r["standard"]),
                    StandardModel = GetString(r["standard_model"]),
                    SortOrder = (int)(long)r["sort_order"]
                });
            }
            return list;
        }

        /// <summary>
        /// 整体重写某个牌号的标准型号（先删后插）。
        ///
        /// <para>不做逐行 diff：一条明细只有「标准 / 标准型号」两列，界面上是整表提交，
        /// 逐行比对反而要额外维护一条主键映射，得不偿失（与项目「删库重建、不写补丁」的口径一致）。</para>
        /// </summary>
        private void SaveStandards(int gradeId, List<FillerMetalGradeStandard> standards)
        {
            ExecuteNonQuery("DELETE FROM filler_metal_grade_standards WHERE grade_id=@id",
                new Dictionary<string, object> { { "@id", gradeId } });
            if (standards == null) return;

            int order = 0;
            foreach (var s in standards)
            {
                if (s == null) continue;
                // 整行都空的明细不落库（界面允许留空行，保存时忽略）
                if (string.IsNullOrWhiteSpace(s.Standard)
                    && string.IsNullOrWhiteSpace(s.StandardModel)) continue;

                ExecuteNonQuery(
                    @"INSERT INTO filler_metal_grade_standards
                          (grade_id, standard, standard_model, sort_order)
                      VALUES (@gid, @std, @model, @order)",
                    new Dictionary<string, object>
                    {
                        { "@gid", gradeId },
                        { "@std", s.Standard ?? "" },
                        { "@model", s.StandardModel ?? "" },
                        { "@order", order }
                    });
                order++;
            }
        }

        /// <summary>读某个牌号的全部冲击条件（按录入顺序）。</summary>
        public List<FillerMetalGradeImpact> LoadImpacts(int gradeId)
        {
            var list = new List<FillerMetalGradeImpact>();
            var dt = ExecuteQuery(
                "SELECT * FROM filler_metal_grade_impacts WHERE grade_id=@id ORDER BY sort_order, id",
                new Dictionary<string, object> { { "@id", gradeId } });
            foreach (DataRow r in dt.Rows)
            {
                list.Add(new FillerMetalGradeImpact
                {
                    Id = (int)(long)r["id"],
                    GradeId = (int)(long)r["grade_id"],
                    TestTemperature = GetDouble(r["test_temperature"]),
                    ImpactEnergyJ = GetDouble(r["impact_energy_j"]),
                    SortOrder = (int)(long)r["sort_order"]
                });
            }
            return list;
        }

        /// <summary>整体重写某个牌号的冲击条件（先删后插，口径同标准型号表）。</summary>
        private void SaveImpacts(int gradeId, List<FillerMetalGradeImpact> impacts)
        {
            ExecuteNonQuery("DELETE FROM filler_metal_grade_impacts WHERE grade_id=@id",
                new Dictionary<string, object> { { "@id", gradeId } });
            if (impacts == null) return;

            int order = 0;
            foreach (var i in impacts)
            {
                if (i == null) continue;
                // 温度与冲击功都空的行不落库（界面允许留空行）
                if (!i.TestTemperature.HasValue && !i.ImpactEnergyJ.HasValue) continue;

                ExecuteNonQuery(
                    @"INSERT INTO filler_metal_grade_impacts
                          (grade_id, test_temperature, impact_energy_j, sort_order)
                      VALUES (@gid, @temp, @iel, @order)",
                    new Dictionary<string, object>
                    {
                        { "@gid", gradeId },
                        { "@temp", (object)i.TestTemperature ?? DBNull.Value },
                        { "@iel", (object)i.ImpactEnergyJ ?? DBNull.Value },
                        { "@order", order }
                    });
                order++;
            }
        }

        private FillerMetalGrade MapFillerMetalGrade(DataRow r)
        {
            return new FillerMetalGrade
            {
                Id = (int)(long)r["id"],
                Grade = GetString(r["grade"]),
                ClassificationCode = GetString(r["classification_code"]),
                FillerType = GetString(r["filler_type"]),
                CoatingType = GetString(r["coating_type"]),
                FluxMethod = GetString(r["flux_method"]),
                Remarks = GetString(r["remarks"])
            };
        }

        /// <summary>
        /// 商业牌号可空（只有标准型号、没有商业牌号的焊材）：留空统一存 <c>NULL</c> 而不是空串。
        ///
        /// <para>两者其实都能过 <c>ux_filler_metal_grades_grade</c> 这个部分索引，但存 NULL 能让
        /// 「SQLite 里多个 NULL 互不相同」这条通用语义在以后直连 SQL 的场景下也成立 ——
        /// 空串是个普通值，谁再补一个 <c>UNIQUE</c> 约束就会立刻撞。</para>
        /// </summary>
        private static object GradeOrNull(string grade)
        {
            return string.IsNullOrWhiteSpace(grade) ? (object)DBNull.Value : grade.Trim();
        }

        public int InsertFillerMetalGrade(FillerMetalGrade a)
        {
            string sql = @"INSERT INTO filler_metal_grades (grade, classification_code, filler_type,
                              coating_type, flux_method, remarks)
                          VALUES (@grade, @code, @type, @coat, @flux, @rem);
                          SELECT last_insert_rowid();";
            var result = ExecuteScalar(sql, new Dictionary<string, object>
            {
                { "@grade", GradeOrNull(a.Grade) },
                { "@code", a.ClassificationCode ?? "" },
                { "@type", a.FillerType ?? "" },
                { "@coat", (object)a.CoatingType ?? DBNull.Value },
                { "@flux", (object)a.FluxMethod ?? DBNull.Value },
                { "@rem", a.Remarks ?? "" }
            });
            int id = System.Convert.ToInt32(result);
            SaveStandards(id, a.Standards);
            SaveImpacts(id, a.Impacts);
            return id;
        }

        public void UpdateFillerMetalGrade(FillerMetalGrade a)
        {
            string sql = @"UPDATE filler_metal_grades SET grade=@grade, classification_code=@code,
                          filler_type=@type, coating_type=@coat, flux_method=@flux,
                          remarks=@rem WHERE id=@id";
            ExecuteNonQuery(sql, new Dictionary<string, object>
            {
                { "@grade", GradeOrNull(a.Grade) },
                { "@code", a.ClassificationCode ?? "" },
                { "@type", a.FillerType ?? "" },
                { "@coat", (object)a.CoatingType ?? DBNull.Value },
                { "@flux", (object)a.FluxMethod ?? DBNull.Value },
                { "@rem", a.Remarks ?? "" },
                { "@id", a.Id }
            });
            SaveStandards(a.Id, a.Standards);
            SaveImpacts(a.Id, a.Impacts);
        }

        public void DeleteFillerMetalGrade(int id)
        {
            ExecuteNonQuery("DELETE FROM filler_metal_grade_standards WHERE grade_id=@id",
                new Dictionary<string, object> { { "@id", id } });
            ExecuteNonQuery("DELETE FROM filler_metal_grade_impacts WHERE grade_id=@id",
                new Dictionary<string, object> { { "@id", id } });
            ExecuteNonQuery("DELETE FROM filler_metal_grades WHERE id=@id",
                new Dictionary<string, object> { { "@id", id } });
        }

        #endregion
    }
}
