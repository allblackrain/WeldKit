using System;
using System.Collections.Generic;
using WeldKit.Domain.Rules;

namespace WeldKit.Domain.Models
{
    /// <summary>
    /// 焊接模块的产品表头（本地库 <c>product_info</c> 的 4 个字段，一条产品一行）。
    /// 与工艺过程卡用的 <see cref="ProductInfo"/> 是同一张表的不同投影：那边带厂家/探伤/热处理等扩展列，
    /// 焊接模块只读写这 4 列。
    /// </summary>
    public class ProductInfoModel
    {
        public string ProductNumber { get; set; }   // 产品编号
        public string ProductName { get; set; }     // 产品名称
        public string DrawingNumber { get; set; }   // 图号
        public string VesselCategory { get; set; }  // 容器类别
    }

    /// <summary>一条焊缝数据 WeldData，会关联若干条 WeldingData。</summary>
    public class WeldDataModel
    {
        public int Id { get; set; }
        public string WeldNo { get; set; }          // 焊缝编号，示例 A1，A1-A3 ...
        public string Part { get; set; }            // 部件：筒体、接管、管板、吊耳、垫板、隔板（原 Position，见 2026-11-12 改名说明）
        public double? Diameter { get; set; }       // 直径
        public double? Length { get; set; }         // 长度
        public string Material1 { get; set; }       // 材质1
        public string Material2 { get; set; }       // 材质2
        public double? PlateThickness1 { get; set; }// 板厚度1
        public double? PlateThickness2 { get; set; }// 板厚度2
        public double? PipeThickness { get; set; }  // 管壁厚
        public double? FootHeight { get; set; }     // 脚高
        public int? TubeCount { get; set; }         // 管头数量
        public string HeatTreatment { get; set; }   // 热处理：是，否
        // 无损检测（2026-11-30 改成比例 / 等级两列）：界面本来就是两组下拉，
        // 库里再压成 "100% II级" 一个串，等于多一层"拼接—解析"的往返，也查不了"哪些焊缝要求 100% RT"。
        public string RTRatio { get; set; }         // RT 比例：20% / 100%
        public string RTLevel { get; set; }         // RT 等级：II级 / III级
        public string UTRatio { get; set; }
        public string UTLevel { get; set; }
        public string MTRatio { get; set; }
        public string MTLevel { get; set; }
        public string PTRatio { get; set; }
        public string PTLevel { get; set; }

        /// <summary>导出/展示用的合并文本，如 "100% II级"；两个分量都空则为空串。</summary>
        public string RTText { get { return NonDestructiveTestText.Compose(RTRatio, RTLevel); } }
        public string UTText { get { return NonDestructiveTestText.Compose(UTRatio, UTLevel); } }
        public string MTText { get { return NonDestructiveTestText.Compose(MTRatio, MTLevel); } }
        public string PTText { get { return NonDestructiveTestText.Compose(PTRatio, PTLevel); } }
        public string IsolationLayer { get; set; }  // 堆焊隔离层：是，否
        public string CorrosionLayer { get; set; }  // 堆焊耐蚀层：是，否
        public string ImpactTest { get; set; }      // 冲击试验：是，否（2026-11-16 新增，6.1.5.2 用）


        // ===== 不锈钢-钢复合板（2026-10-29 新增；附录D）=====
        // 约定：**基层**沿用「材质1/材质2 + 板厚1/板厚2」，这里只额外记「覆层」两项。
        // 例：材质1=16MnIII、板厚1=16；覆层材质=S30408、覆层厚度=3 → 图纸写法 S30408+16MnIII、3+16。
        public bool IsCladPlate { get; set; }        // 是否复合板
        public string CladGrade { get; set; }        // 覆层牌号（如 S30408）
        public double? CladThickness { get; set; }   // 覆层厚度 mm（如 3）

        // ===== 节点图（2026-11-26）=====
        /// <summary>节点图型式码（族内码，如 IV / GR / JB）；空 = 走 v1 老命名。</summary>
        /// <remarks>列名 <c>node_picture_code</c>。**不叫 joint_type**：评定库的 joint_type 指接头形式（对接/角接/堆焊），两回事。</remarks>
        public string NodePictureCode { get; set; }

        /// <summary>人工指定的节点图（相对 JointDiagram 根目录）；非空时优先于一切自动规则。</summary>
        public string NodePicture { get; set; }

        /// <summary>表格里显示的复合板标记（非复合板留空）。</summary>
        public string CladDisplay { get { return IsCladPlate ? "复合板" : ""; } }

        /// <summary>基层牌号：材质1，空则回退材质2。</summary>
        private string GetBaseGrade()
        {
            string m1 = (Material1 ?? "").Trim();
            return m1.Length > 0 ? m1 : (Material2 ?? "").Trim();
        }

        /// <summary>基层厚度：板厚1，空则回退板厚2、管壁厚。</summary>
        private double? GetBaseThickness()
        {
            return PlateThickness1 ?? PlateThickness2 ?? PipeThickness;
        }

        /// <summary>
        /// 参与评定判定的母材牌号：复合板用**基层**（材质1/材质2），普通板也是材质1（回退材质2）。
        /// </summary>
        public string GetGoverningGrade()
        {
            return GetBaseGrade();
        }

        /// <summary>
        /// 参与评定判定的母材厚度：复合板取**基层厚度**（板厚1，回退板厚2/管壁厚，附录D.2.2）；
        /// 普通板仍是 板厚1 ?? 管壁厚。
        /// </summary>
        public double? GetGoverningThickness()
        {
            if (IsCladPlate) return GetBaseThickness();
            return PlateThickness1 ?? PipeThickness;
        }

        /// <summary>总厚度（复合板 = 基层 + 覆层），用于焊材用量估算。</summary>
        public double? GetTotalThickness()
        {
            if (!IsCladPlate) return GetGoverningThickness();
            double? baseT = GetBaseThickness();
            if (CladThickness.HasValue || baseT.HasValue)
            {
                return (CladThickness ?? 0) + (baseT ?? 0);
            }
            return GetGoverningThickness();
        }

        /// <summary>
        /// 材质显示串：复合板 = 「覆层+基层」（如 S30408+16MnIII）；普通板 = 材质1 与材质2 分两行。
        /// </summary>
        public string GetMaterialText()
        {
            if (IsCladPlate)
            {
                string clad = (CladGrade ?? "").Trim();
                string baseGrade = GetBaseGrade();
                if (clad.Length == 0 && baseGrade.Length == 0) return (Material1 ?? "") + "\n" + (Material2 ?? "");
                if (clad.Length == 0) return baseGrade;
                if (baseGrade.Length == 0) return clad;
                return clad + "+" + baseGrade;
            }
            return (Material1 ?? "") + "\n" + (Material2 ?? "");
        }

        /// <summary>关联的焊接数据集合。</summary>
        public List<WeldingDataModel> WeldingDataList { get; set; }

        public WeldDataModel()
        {
            WeldingDataList = new List<WeldingDataModel>();
        }

        /// <summary>试件类型：Ct -> 换热管-管板；D -> 板；其余 -> 板-板。</summary>
        public string GetSpecimenType()
        {
            // 注意：no 已转为大写，比较必须使用大写 "CT"，否则 StartsWith("Ct") 恒为 false
            string no = (WeldNo ?? "").Trim().ToUpper();
            if (no.StartsWith("CT")) return "换热管-管板";
            if (no.StartsWith("D")) return "板";
            return "板-板";
        }

        /// <summary>焊缝类型：Ct -> 角接；D -> 角接；ABCE -> 对接。</summary>
        public string GetWeldType()
        {
            string no = (WeldNo ?? "").Trim().ToUpper();
            if (no.StartsWith("CT")) return "角接";
            if (no.StartsWith("D")) return "角接";
            return "对接";
        }

        /// <summary>根据焊缝编号前缀分类：Ct / A / B / C / D / E / 其他。</summary>
        public string GetWeldCategory()
        {
            string no = (WeldNo ?? "").Trim().ToUpper();
            if (no.Length == 0) return "E";
            char c = no[0];
            if (c >= 'A' && c <= 'E') return c.ToString();
            return "E";
        }

        /// <summary>判断是否需要热处理（是/True/1）。</summary>
        public bool NeedHeatTreatment()
        {
            return !string.IsNullOrEmpty(HeatTreatment)
                && (HeatTreatment.Trim() == "是" || HeatTreatment.Trim().Equals("1", StringComparison.OrdinalIgnoreCase)
                    || HeatTreatment.Trim().Equals("true", StringComparison.OrdinalIgnoreCase));
        }

        /// <summary>判断是否需要堆焊耐蚀层。</summary>
        public bool NeedCorrosionLayer()
        {
            return !string.IsNullOrEmpty(CorrosionLayer)
                && (CorrosionLayer.Trim() == "是" || CorrosionLayer.Trim().Equals("1", StringComparison.OrdinalIgnoreCase));
        }

        /// <summary>判断是否需要堆焊隔离层。</summary>
        public bool NeedIsolationLayer()
        {
            return !string.IsNullOrEmpty(IsolationLayer)
                && (IsolationLayer.Trim() == "是" || IsolationLayer.Trim().Equals("1", StringComparison.OrdinalIgnoreCase));
        }

        /// <summary>
        /// 该焊缝是否**要求进行冲击试验**（用户 2026-11-16 要求，界面是一个复选框）。
        ///
        /// <para>这个标记直接喂给 6.1.5.2 的"使用侧"规则，两个方向都靠它：</para>
        /// <list type="bullet">
        /// <item><term>勾选（要求冲击）</term><description>评定也得规定进行冲击试验，且母材厚度下限
        /// 按 6.1.5.2 的收紧口径（T≥6mm 取 T 与 16mm 较小值；T&lt;6mm 取 T/2）判定；</description></item>
        /// <item><term>不勾（不要求冲击）</term><description>按 6.1.5.2 末句，**有**冲击试验的评定用在这里时
        /// 母材厚度下限仍按表6/表7，不收紧 —— 即把评定原本被收紧的下限放回来。</description></item>
        /// </list>
        ///
        /// <para>不勾一律算"不要求"（没有第三种"未填"状态）：焊缝数据描述的是产品的实际焊缝，
        /// 要不要冲击试验是客观事实，留空无法解释，界面必须能自圆其说。</para>
        /// </summary>
        public bool NeedImpactTest()
        {
            return !string.IsNullOrEmpty(ImpactTest)
                && (ImpactTest.Trim() == "是" || ImpactTest.Trim().Equals("1", StringComparison.OrdinalIgnoreCase)
                    || ImpactTest.Trim().Equals("true", StringComparison.OrdinalIgnoreCase));
        }
    }

    /// <summary>焊接数据 WeldingData（一条焊缝的多条焊道）。</summary>
    public class WeldingDataModel
    {
        public int Id { get; set; }
        public int WeldDataId { get; set; }        // 关联 WeldData.Id
        public string WeldNo { get; set; }         // 所属焊缝编号
        public string Layer { get; set; }          // 层数
        public string Pass { get; set; }           // 道数
        public string Method { get; set; }         // 焊接方法：SMAW,GTAW,SAW,FCAW...
        public string PQRNo { get; set; }          // 焊接评定（PQR编号）
        public string WelderCode { get; set; }     // 焊工资格代号
        public string FillerBrand { get; set; }    // 焊材牌号
        public string FillerSpec { get; set; }     // 焊材规格
        public string FluxBrand { get; set; }      // 焊剂牌号
        public string CurrentMin { get; set; }     // 电流下限
        public string CurrentMax { get; set; }     // 电流上限
        public string VoltageMin { get; set; }     // 电压下限
        public string VoltageMax { get; set; }     // 电压上限
        public string SpeedMin { get; set; }       // 速度下限
        public string SpeedMax { get; set; }       // 速度上限
        public string TungstenDiameter { get; set; }// 钨极直径
        public string ShieldingGas { get; set; }   // 保护气体
        public string GasFlow { get; set; }        // 气体流量
        public string PowerPolarity { get; set; }  // 电源种类和极性
        // 2026-11-17 与 pqr_process 对齐：原来的「峰值上下限」是按电流 +100 仿真出来的，
        // 库里根本没有来源。改为「电流基值上下限」，取 PQR 工艺参数的 welding_current_base_*。
        public string CurrentBaseMin { get; set; } // 电流基值下限
        public string CurrentBaseMax { get; set; } // 电流基值上限
    }

    /// <summary>字段字典取值工具（原 WeldingDbService.GetVal，纯逻辑归 Domain）。</summary>
    public static class WeldingDictHelper
    {
        /// <summary>从字段字典中按列名取值（忽略大小写/空白），不存在返回空串。</summary>
        public static string GetVal(Dictionary<string, string> d, string key)
        {
            if (d == null || string.IsNullOrEmpty(key)) return "";
            if (d.TryGetValue(key, out var v)) return v ?? "";
            foreach (var kv in d)
            {
                if (string.Equals(kv.Key, key, StringComparison.OrdinalIgnoreCase))
                    return kv.Value ?? "";
            }
            return "";
        }
    }
}
