using System;
using System.Collections.Generic;
using System.Data;
using System.Linq;
using WeldKit.Application.Abstractions;
using WeldKit.Application.Abstractions.Welding;
using WeldKit.Application.Abstractions.Wpq;
using WeldKit.Application.Wpq;
using WeldKit.Domain.Models;
using WeldKit.Domain.Rules;
using WeldKit.Domain.WelderCert.Models;
using WeldKit.Domain.WelderCert.Rules;
using WeldKit.Domain.Wpq.Models;

namespace WeldKit.Application.Welding
{
    /// <summary>
    /// 焊接模块编排服务（阶段 3）：组合仓储数据加载与 Domain 纯规则，
    /// 替代原 WeldingDataForm 窗体内直接调用静态类 + WeldingDbService 的散落调用。
    /// </summary>
    public sealed class WeldingWorkflowService
    {
        private readonly IWeldingRepository _welding;
        private readonly IWpsExportService _wpsExporter;
        private readonly WelderQualificationService _qual;
        private readonly IWpqPqrRepository _pqrRepo;
        private readonly IWpqPwpsRepository _pwps;
        private readonly PqrApplicabilityService _applicable;
        private readonly IWpqWeldingMethodRepository _methods;
        private readonly INodePictureTypeRepository _nodeTypes;

        /// <summary>节点图型式码表的进程内缓存（表很小、几乎不变；点一次刷新重置）。</summary>
        private List<NodePictureType> _nodeTypeCache;

        public WeldingWorkflowService(IWeldingRepository welding, IWpsExportService wpsExporter,
            WelderQualificationService qual, IWpqPqrRepository pqrRepo,
            IWpqPwpsRepository pwps, PqrApplicabilityService applicable,
            IWpqWeldingMethodRepository methods, INodePictureTypeRepository nodeTypes)
        {
            if (welding == null) throw new ArgumentNullException("welding");
            if (wpsExporter == null) throw new ArgumentNullException("wpsExporter");
            if (qual == null) throw new ArgumentNullException("qual");
            if (pqrRepo == null) throw new ArgumentNullException("pqrRepo");
            _welding = welding;
            _wpsExporter = wpsExporter;
            _qual = qual;
            _pqrRepo = pqrRepo;
            _pwps = pwps ?? throw new ArgumentNullException("pwps");
            _applicable = applicable ?? throw new ArgumentNullException("applicable");
            _methods = methods ?? throw new ArgumentNullException("methods");
            _nodeTypes = nodeTypes ?? throw new ArgumentNullException("nodeTypes");
        }

        /// <summary>
        /// 取某 PQR **自己**的工艺参数（`pqr_process`）。
        /// 焊接方法是评定本身的条件，焊接数据页的方法候选、焊材与参数回填都应以评定为准；
        /// pWPS 只是被验证的规程，仅在旧评定没有工艺参数行时由调用方兜底（2026-11-17）。
        /// </summary>
        public List<PqrProcess> GetPqrProcesses(int pqrId)
        {
            if (pqrId <= 0)
            {
                return new List<PqrProcess>();
            }

            try
            {
                var pqr = _pqrRepo.GetById(pqrId);
                return pqr != null && pqr.Processes != null
                    ? pqr.Processes
                    : new List<PqrProcess>();
            }
            catch
            {
                // 评定库不可用时不阻塞界面：方法/参数退化为手工填写
                return new List<PqrProcess>();
            }
        }

        /// <summary>
        /// 取评定表头（气体/流量等在表头，不在 `pqr_process` 子表里）。
        /// 焊接数据侧用它回填「保护气体 / 气体流量」；评定库不可用或没有该记录时返回 null。
        /// </summary>
        public WeldKit.Domain.Wpq.Models.Pqr GetPqrHeader(int pqrId)
        {
            if (pqrId <= 0) return null;
            try
            {
                return _pqrRepo.GetById(pqrId);
            }
            catch
            {
                return null;
            }
        }

        /// <summary>
        /// 取某 pWPS 的工艺参数（**范围上下限**），**仅作评定工艺参数缺失时的兜底**
        /// （2026-11-17 起焊接数据优先读 `pqr_process`，见 <see cref="GetPqrProcesses"/>）。
        /// 旧评定没有工艺参数行、或来源不是 pqr（换热管-管板 TTS）时才走这里。
        /// 取不到时返回空表（界面留空，允许手工填写）。
        /// </summary>
        public List<PwpsProcess> GetPwpsProcesses(string pwpsNo)
        {
            var list = new List<PwpsProcess>();
            if (string.IsNullOrWhiteSpace(pwpsNo))
            {
                return list;
            }

            Pwps pwps;
            try
            {
                pwps = _pwps.GetByNo(pwpsNo.Trim());
            }
            catch
            {
                return list;
            }
            if (pwps == null)
            {
                return list;
            }

            DataTable dt = _pwps.GetProcesses(pwps.Id);
            if (dt == null)
            {
                return list;
            }

            foreach (DataRow r in dt.Rows)
            {
                list.Add(new PwpsProcess
                {
                    Id = ToInt(r, "id"),
                    PwpsId = ToInt(r, "pwps_id"),
                    Seq = ToInt(r, "seq"),
                    WeldLayer = ToStr(r, "weld_layer"),
                    WeldPass = ToStr(r, "weld_pass"),
                    WeldingMethodName = ToStr(r, "welding_method_name"),
                    FillerMetalGrade = ToStr(r, "filler_metal_grade"),
                    FillerMetalSpec = ToStr(r, "filler_metal_spec"),
                    FluxGrade = ToStr(r, "flux_grade"),
                    CurrentType = ToStr(r, "current_type"),
                    WeldingCurrentMin = ToDbl(r, "welding_current_min"),
                    WeldingCurrentMax = ToDbl(r, "welding_current_max"),
                    ArcVoltageMin = ToDbl(r, "arc_voltage_min"),
                    ArcVoltageMax = ToDbl(r, "arc_voltage_max"),
                    WeldingSpeedMin = ToDbl(r, "welding_speed_min"),
                    WeldingSpeedMax = ToDbl(r, "welding_speed_max"),
                    TungstenDiameter = ToDbl(r, "tungsten_diameter")
                });
            }
            return list;
        }

        private static string ToStr(DataRow r, string col)
        {
            if (!r.Table.Columns.Contains(col) || r[col] == DBNull.Value) return null;
            return Convert.ToString(r[col]);
        }

        private static double? ToDbl(DataRow r, string col)
        {
            if (!r.Table.Columns.Contains(col) || r[col] == DBNull.Value) return null;
            double v;
            return double.TryParse(Convert.ToString(r[col]), out v) ? v : (double?)null;
        }

        private static int ToInt(DataRow r, string col)
        {
            if (!r.Table.Columns.Contains(col) || r[col] == DBNull.Value) return 0;
            int v;
            return int.TryParse(Convert.ToString(r[col]), out v) ? v : 0;
        }

        /// <summary>
        /// 确保本地项目库 <c>WeldKit_Welding.db</c> 存在并建好各表，返回路径。
        /// 库结构规范化（2026-10-12）：焊接数据不再跟随"工作簿所在目录"，统一放在个人电脑上。
        /// </summary>
        public string EnsureLocalDb()
        {
            return _welding.EnsureLocalDb();
        }

        /// <summary>加载某产品编号的全部焊缝（含焊接数据明细）；编号为空则加载全部。</summary>
        public List<WeldDataModel> LoadWelds(string dbPath, string productNo = null)
        {
            return _welding.LoadWeldData(dbPath, productNo);
        }

        /// <summary>加载某产品编号的产品信息（进入界面时回填顶部产品区）。</summary>
        public List<ProductInfoModel> LoadProductInfos(string dbPath, string productNo = null)
        {
            return _welding.LoadProductInfos(dbPath, productNo);
        }

        /// <summary>按产品编号覆盖保存焊缝与焊接数据（只删该编号的行后重插，事务）。</summary>
        public void SaveAll(string dbPath, string productNo, List<ProductInfoModel> products, List<WeldDataModel> welds)
        {
            _welding.SaveAll(dbPath, productNo, products, welds);
        }

        /// <summary>根据焊缝位置、类别、直径判定默认焊接方法。</summary>
        public string DetermineMethod(WeldDataModel weld)
        {
            return WeldingLogicService.DetermineMethod(weld);
        }

        /// <summary>
        /// 焊接界面方法下拉的候选值，**与评定模块同源**：`welding_methods`（is_active=1）里的
        /// 全部方法，但**只显示缩写**（SMAW/GTAW…）——用户 2026-11-17 要求：焊接数据页不带中文名。
        /// 库不可用时退回 <see cref="WeldingLogicService.PresetMethods"/>，保证下拉不空。
        /// </summary>
        public IReadOnlyList<string> GetMethodChoices()
        {
            var list = new List<string>();
            try
            {
                DataTable dt = _methods.GetAll();
                if (dt != null)
                {
                    foreach (DataRow r in dt.Rows)
                    {
                        string name = (r["name"] == null ? "" : r["name"].ToString()).Trim();
                        string abbr = (r["abbreviation"] == null ? "" : r["abbreviation"].ToString()).Trim();
                        if (abbr.Length > 0) list.Add(abbr);
                        else if (name.Length > 0) list.Add(name);
                    }
                }
            }
            catch
            {
                // 方法库不可用：走下面的兜底
            }

            if (list.Count == 0)
            {
                list.AddRange(WeldingLogicService.PresetMethods);
            }
            return list;
        }

        /// <summary>
        /// 把一个方法写法（缩写 / 中文名 / 带括号的显示串）折算成评定查询能识别的名称：
        /// 有对照表就用库里的标准名，查不到就保留原文。
        /// </summary>
        public string ResolveMethodName(string method)
        {
            return StripAbbreviation(method);
        }

        /// <summary>去掉「名称 (缩写)」里的括号后缀，只留名称。</summary>
        private static string StripAbbreviation(string text)
        {
            if (string.IsNullOrWhiteSpace(text)) return "";
            string v = text.Trim();
            int i = v.LastIndexOf('(');
            if (i > 0 && v.EndsWith(")", StringComparison.Ordinal))
            {
                return v.Substring(0, i).Trim();
            }
            return v;
        }

        /// <summary>
        /// 推荐评定时的方法取值：用户在下拉里选过就用用户的，没选才按焊缝推导。
        /// </summary>
        public string ResolveMethodForRecommendation(string selectedMethod, WeldDataModel weld)
        {
            return WeldingLogicService.ResolveMethodForRecommendation(selectedMethod, weld);
        }

        /// <summary>
        /// 无焊工覆盖时按 TSG Z6002 生成"待查代号"（不查库）。
        /// 界面已经筛过一轮时直接调它，避免重复查 WeldKit_WelderCert.db。
        /// </summary>
        public string BuildPendingWelderCode(WeldDataModel weld, string method)
        {
            return WeldingLogicService.GenerateWelderCode(
                weld, method, weld.Material1, weld.Material2,
                new Dictionary<string, List<string>>(), new Dictionary<string, List<string>>());
        }

        /// <summary>
        /// 焊工代号筛选：按焊缝施焊需求构建八维覆盖要求，从 WeldKit_WelderCert.db 查询覆盖的资格代号。
        /// </summary>
        public List<string> FilterWelderCodes(
            WeldDataModel weld, string method,
            List<string> diagnostics = null)
        {
            var req = BuildCoverageRequirement(weld, method);
            string op = DeriveOperatorType(method, weld);
            var covered = _qual.FindCoveredQualifications(req, op);
            return covered.ConvertAll(q => q.ProjectCode);
        }

        // ===== TSG Z6002 参考实现 八维覆盖：焊缝 → 覆盖要求 映射 =====

        /// <summary>由焊缝与焊接方法推导 TSG Z6002 覆盖要求（材料类别经牌号反查得到）。</summary>
        private CoverageRequirement BuildCoverageRequirement(WeldDataModel weld, string method)
        {
            var req = new CoverageRequirement
            {
                Method = method,
                Position = WelderCodeMatcher.GetRequiredPosition(weld),
                Diameter = weld.Diameter.HasValue ? weld.Diameter.Value.ToString() : null,
                // 复合板按基层厚度/基层牌号（覆层是堆焊层，不单独构成焊工资格的母材维度）
                Thickness = weld.GetGoverningThickness().HasValue
                    ? weld.GetGoverningThickness().Value.ToString() : null,
                StackType = weld.NeedCorrosionLayer() ? "NS" : null
            };
            string governingGrade = weld.GetGoverningGrade();
            if (!string.IsNullOrEmpty(governingGrade))
            {
                var cat = _qual.LookupMaterialCategory(governingGrade);
                req.Material = cat != null ? cat.Code : null;
            }
            return req;
        }

        /// <summary>由焊接方法推导操作类型（机动/自动焊 vs 手工焊），与 WelderCodeMatcher 判定一致。</summary>
        private static string DeriveOperatorType(string method, WeldDataModel weld)
        {
            bool isCt = weld.GetSpecimenType() == "换热管-管板";
            return ((method == "SAW" && !isCt) || (method == "GTAW" && isCt)) ? "焊机操作工" : "手工焊";
        }

        // ===== 界面支撑 API =====

        /// <summary>焊缝所属族（AB / C / Ct / D / E），空表示编号不认。复合板不单独成族，用 -CP 码区分。</summary>
        public string GetNodePictureFamily(WeldDataModel weld)
        {
            return NodePictureNaming.GetFamily(weld);
        }

        /// <summary>
        /// 节点图候选相对路径（按优先级）：人工指定 → v2 精确图 → v2 通用图 _any → v1 老图 → _legacy 老图。
        /// 每次按需读码表（带缓存），数据库路径不可达时码表为空、自动只剩 v1 两条。
        /// </summary>
        public List<string> GetNodePictureCandidates(WeldDataModel weld)
        {
            if (weld == null) return new List<string>();
            var types = GetNodePictureTypes();
            return NodePictureNaming.GetCandidates(weld, NodePictureNaming.ResolveCode(weld, types), types);
        }

        /// <summary>
        /// 某族可选的型式码（界面下拉用），按码表排序。
        ///
        /// <para>
        /// <paramref name="isCladPlate"/> 给了值就**按材质只留一套**：复合板只留 <c>-CP</c> 结尾的码、
        /// 非复合板只留不带 <c>-CP</c> 的码（与 Ct 的 <c>GF</c> / <c>GF-CP</c> 同口径）。
        /// 该族一个 <c>-CP</c> 码都没有（如 E 类）时不过滤。
        /// </para>
        /// </summary>
        public List<NodePictureType> GetNodePictureTypes(string family, bool? isCladPlate = null)
        {
            var all = GetNodePictureTypes();
            if (string.IsNullOrWhiteSpace(family)) return all;

            var list = all.FindAll(t => string.Equals(t.Family, family, StringComparison.OrdinalIgnoreCase));
            if (!isCladPlate.HasValue || !list.Exists(IsCladCode)) return list;

            return list.FindAll(t => IsCladCode(t) == isCladPlate.Value);
        }

        /// <summary>码是否复合板专用（<c>-CP</c> 结尾；<c>-K-CP</c> 也算）。</summary>
        private static bool IsCladCode(NodePictureType t)
        {
            return t != null && (t.Code ?? "").EndsWith("-CP", StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>按工厂规则推荐的型式码（人可改）；推不出来返回空。</summary>
        public string SuggestNodePictureCode(WeldDataModel weld)
        {
            return NodePictureNaming.SuggestCode(weld);
        }

        /// <summary>实际生效的型式码：填了用填的，没填用推荐值。</summary>
        public string ResolveNodePictureCode(WeldDataModel weld)
        {
            return NodePictureNaming.ResolveCode(weld, GetNodePictureTypes());
        }

        /// <summary>钝边（SMAW=2 / SAW=4 / GTAW=1），取第一层非点焊焊道。</summary>
        public string GetNodePictureRootFace(WeldDataModel weld)
        {
            return NodePictureNaming.GetRootFace(weld);
        }

        /// <summary>全部型式码（带缓存；码表改动后调 <see cref="ReloadNodePictureTypes"/>）。</summary>
        public List<NodePictureType> GetNodePictureTypes()
        {
            if (_nodeTypeCache == null)
            {
                _nodeTypeCache = _nodeTypes.LoadAll() ?? new List<NodePictureType>();
            }
            return _nodeTypeCache;
        }

        /// <summary>丢掉码表缓存（共享库改过后重新读一次）。</summary>
        public void ReloadNodePictureTypes()
        {
            _nodeTypeCache = null;
        }

        /// <summary>生成焊接工艺规程(WPS)：写模板副本另存（templatePath 为空则用内置标准模板）。</summary>
        public void ExportWps(string templatePath, string outputPath,
            ProductInfoModel product, List<WeldDataModel> welds, string pictureDir)
        {
            _wpsExporter.Export(templatePath, outputPath, product, welds, pictureDir, GetNodePictureTypes());
        }

        /// <summary>生成焊接工艺规程(WPS)：使用内置标准模板直接写到指定输出路径，无需外部模板。</summary>
        public void ExportWps(string outputPath, ProductInfoModel product,
            List<WeldDataModel> welds, string pictureDir)
        {
            _wpsExporter.Export(null, outputPath, product, welds, pictureDir, GetNodePictureTypes());
        }

        // ===== 参考实现 PQR 覆盖查询（取代原 旧版工艺库 的 7 步过滤推荐）=====

        /// <summary>全部合格 PQR（供界面建立「评定编号 → 关联 pWPS 编号」索引，用于三级级联回填）。</summary>
        public List<Pqr> GetAllQualifiedPqrs()
        {
            return _pqrRepo.GetQualifiedPqrModels() ?? new List<Pqr>();
        }

        /// <summary>
        /// 按焊缝数据推荐可用的焊接评定（NB/T 47014-2023）。
        /// <para>
        /// **用的就是「焊接评定管理 → 评定查询」那套查询与覆盖判定**（<see cref="PqrApplicabilityService"/>，
        /// 母材 6.1.2 / 填充金属 6.1.3 / 接头 6.3.2 / 厚度表6~表9 / 附录 C、D、E、F 全都在里面），
        /// 本方法只负责把焊缝字段换算成查询条件（见 <see cref="BuildPqrCriteria"/>）。
        /// </para>
        /// <para>
        /// 返回结果里的每一行就是一条可用评定：<c>Source=pqr</c> 为第6/7章评定，<c>Source=tts</c> 为
        /// 附录E 换热管与管板评定。行上带 <c>RecordNo</c>（评定编号）与 <c>PwpsNo</c>（关联 pWPS），
        /// 界面据此填「焊接评定」下拉并触发 pWPS 参数级联。
        /// </para>
        /// </summary>
        public PqrApplicabilityResult RecommendPqr(WeldDataModel weld, string methodOverride = null)
        {
            if (weld == null) throw new ArgumentNullException("weld");
            return _applicable.Query(BuildPqrCriteria(weld, methodOverride));
        }

        /// <summary>
        /// 焊缝字段 → 评定查询条件（**两个界面的字段对齐约定**，2026-10-29 与用户确认）：
        ///
        /// <list type="table">
        /// <item><term>焊接方法</term><description>DetermineMethod(weld)（编号首字母 + 位置 + 直径推导）</description></item>
        /// <item><term>评定类型</term><description>
        ///   勾「堆焊隔离层」→ 7 带堆焊隔离层(对接)；勾「堆焊耐蚀层」→ 4 耐蚀堆焊；
        ///   编号 Ct 开头 → 5 换热管与管板焊接；A/B 开头 → 1 对接；
        ///   C（非 Ct）/D/E 开头 → 3 角接；其余 → 0 不限。
        /// </description></item>
        /// <item><term>填充金属</term><description>不约定 → null（评定查询里的"不限"）</description></item>
        /// <item><term>母材1 / 母材2 牌号</term><description>材质1 / 材质2（复合板时材质1 就是基层）</description></item>
        /// <item><term>焊件厚度</term><description>板厚度1（用户约定：取厚度1，板厚2 不参与）</description></item>
        /// <item><term>换热管直径 / 壁厚</term><description>直径 / 管壁厚</description></item>
        /// <item><term>堆焊层厚度</term><description>不存在 → 0（不限）</description></item>
        /// <item><term>热处理状态</term><description>
        ///   热处理=否 → 0（不进行焊后热处理）；热处理=是 → null（不限，因为焊缝数据只记"是否"，
        ///   分不出 1~5 哪种热处理状态，宁可放宽不漏评）。
        /// </description></item>
        /// <item><term>不锈钢-钢复合板</term><description>IsCladPlate / 覆层牌号 / 覆层厚度（覆层焊缝金属厚度即覆层厚度，不再单列）</description></item>
        /// <item><term>冲击要求</term><description>
        ///   勾「冲击试验」→ true；不勾 → false（**不给 null**）。这是 6.1.5.2 使用侧规则的开关：
        ///   勾了按收紧口径判母材厚度下限，不勾则把"有冲击评定的收紧下限"放回表6/表7。
        /// </description></item>
        /// <item><term>目标 pWPS</term><description>0（不做表5/表15 工艺因素比对）</description></item>
        /// </list>
        /// </summary>
        public static PqrApplicabilityCriteria BuildPqrCriteria(WeldDataModel weld, string methodOverride = null)
        {
            if (weld == null) throw new ArgumentNullException("weld");
            int evalType = GetPqrEvalType(weld);
            // 「直径 / 管壁厚」只有换热管与管板评定（附录E）才参与判定；
            // 对接/角接焊缝的直径传进去只会让条件摘要出现无意义的"换热管直径"，故置 0。
            bool tubeSheet = evalType == 5;
            return new PqrApplicabilityCriteria
            {
                // 用户在下拉里选了方法就用它；没选才按焊缝推导（2026-11-17）
                WeldingMethod = string.IsNullOrWhiteSpace(methodOverride)
                    ? WeldingLogicService.DetermineMethod(weld)
                    : methodOverride.Trim(),
                EvalType = evalType,
                BaseMetal1Grade = (weld.Material1 ?? "").Trim(),
                BaseMetal2Grade = (weld.Material2 ?? "").Trim(),
                // 用户约定：「焊件厚度」只取板厚1（板厚2 不参与）
                Thickness = weld.PlateThickness1 ?? 0,
                TubeOuterDiameter = tubeSheet ? (weld.Diameter ?? 0) : 0,
                TubeWallThickness = tubeSheet ? (weld.PipeThickness ?? 0) : 0,
                SurfacingThickness = 0,          // 焊缝数据没有堆焊层厚度 → 不限
                FillerMetal = null,              // 不约定填充金属 → 不限
                HeatTreatmentCategory = weld.NeedHeatTreatment() ? (int?)null : (int)PwhtCategory.None,
                // 焊缝数据上的「冲击试验」勾选框（2026-11-16 新增）。
                // 这里**必须传明确的 true/false，不能传 null**：
                //   · 勾选 → true  ：焊件要求冲击，评定也得规定进行冲击，母材厚度下限按 6.1.5.2 收紧；
                //   · 不勾 → false：6.1.5.2 末句 —— 有冲击试验的评定用于无冲击要求的焊件时，
                //                   母材厚度下限仍按表6/表7（把评定原本被收紧的下限放回来）。
                // 以前这里恒为 null（"不限"），等于这条路根本走不到，6.1.5.2 的使用侧规则
                // 在焊接数据入口形同虚设。
                ImpactRequired = weld.NeedImpactTest(),
                IsCladPlate = weld.IsCladPlate,
                CladGrade = (weld.CladGrade ?? "").Trim(),
                CladThickness = weld.CladThickness ?? 0
            };
        }

        /// <summary>
        /// 焊缝 → 评定类型（约定表，2026-10-29）：
        /// 堆焊隔离层 → 7（带堆焊隔离层对接）；堆焊耐蚀层 → 4（耐蚀堆焊）；
        /// Ct → 5（换热管与管板）；A/B → 1（对接）；C/D/E → 3（角接）；其余 → 0（不限）。
        /// </summary>
        public static int GetPqrEvalType(WeldDataModel weld)
        {
            if (weld == null) return 0;
            if (weld.NeedIsolationLayer()) return 7;
            if (weld.NeedCorrosionLayer()) return 4;

            string no = (weld.WeldNo ?? "").Trim().ToUpperInvariant();
            if (no.StartsWith("CT")) return 5;
            if (no.StartsWith("A") || no.StartsWith("B")) return 1;
            if (no.StartsWith("C") || no.StartsWith("D") || no.StartsWith("E")) return 3;
            return 0;
        }

    }
}
