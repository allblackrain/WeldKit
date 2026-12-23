using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using WeldKit.Domain.Models;

namespace WeldKit.Domain.Rules
{
    /// <summary>
    /// 焊接节点图的路径解析（纯函数，不碰文件系统）。
    ///
    /// <para><b>路径 = 族 \ 型式码 \ 参数.jpg</b>，例如 <c>AB\IV\14-16-2.jpg</c>
    /// （板对接 · 内坡口 V 形 · 板厚 14/16 · 钝边 2）。</para>
    ///
    /// <para><b>族</b>只看焊缝编号（<see cref="GetFamily"/>），复合板**不单独成族** ——
    /// 与 Ct 的 <c>GF-CP</c> 同口径，用 <c>-CP</c> 后缀的型式码区分，
    /// 所以 AB 族同时有 <c>IV</c> / <c>IV-CP</c> / <c>IV-K</c> / <c>IV-K-CP</c>。</para>
    ///
    /// <para><b>型式码</b>由人从码表选，没选时按工厂规则自动推荐（<see cref="SuggestCode"/>）；
    /// <b>参数</b>从焊缝字段取，其中钝边 <c>r</c> 由焊接方法决定（<see cref="RootFaceOf"/>）。
    /// Ct 族的 <c>lg</c> / <c>lf</c>（图 7-19 的坡口焊脚与填角焊脚）、D 族的 <c>pad</c>（补强圈厚）
    /// **没有字段承载**，登记了它们的码不产精确图，只给 <c>_any</c>、要具体图靠人工「指定图」
    /// （见 <see cref="HasUnrecordedSize"/>）。E 族（附件）**不登记参数**：接头形式由附件本身
    /// 决定，不随板厚或孔径变，一码一张通用图。</para>
    ///
    /// <para><b>坡口推荐与钝边只对 AB 族（板对接）生效</b>，参数段里也没有 <c>{r}</c>。
    /// **型式码只有 AB 族能自动推荐**；C / Ct / D / E 一律人选 —— 管板图号、图 7-19 的焊缝形式、
    /// 正心/偏心与内外坡口都由设计图规定，焊缝表里没有承载字段。
    /// 附件（E 类）同样人选：部件下拉里不再列附件项，选型式码 `DR` 就等于说明是吊耳。</para>
    ///
    /// <para><b>为什么返回「候选列表」而不是单个路径</b>：Domain 不做 IO。谁用谁按顺序试存在性，
    /// 预览与导出共用同一套顺序（精确图 → 同型式 <c>_any</c> 通用图）。</para>
    ///
    /// <para><b>2026-11-26 起不再兼容老命名</b>（<c>ABS4-14-16.jpg</c> 那套）：老图要按新目录重新摆，
    /// 因此也没有 <c>_legacy</c> 回落。</para>
    /// </summary>
    public static class NodePictureNaming
    {
        /// <summary>族：板对接（A/B 类焊缝）。</summary>
        public const string FamilyButt = "AB";

        /// <summary>族：管板 / 接管（C 类焊缝）。</summary>
        public const string FamilyTubesheet = "C";

        /// <summary>族：换热管-管板。</summary>
        public const string FamilyTube = "Ct";

        /// <summary>族：插入式接管（D 类焊缝，正心 / 偏心）。</summary>
        public const string FamilyInsert = "D";

        /// <summary>族：附件（E 类焊缝）。</summary>
        public const string FamilyAttachment = "E";

        /// <summary>
        /// 族判定，顺序：板对接 → C → Ct → D → E。
        /// **复合板不影响族**：同族里靠 <c>-CP</c> 后缀的型式码区分（与 Ct 的 <c>GF-CP</c> 同口径）。
        /// </summary>
        public static string GetFamily(WeldDataModel w)
        {
            if (w == null) return "";
            string weldNo = (w.WeldNo ?? "").Trim();
            if (weldNo.Length == 0) return "";

            if (Regex.IsMatch(weldNo, "(A|B)\\d+")) return FamilyButt;
            if (Regex.IsMatch(weldNo, "C\\d+")) return FamilyTubesheet;
            if (weldNo.IndexOf("Ct", StringComparison.OrdinalIgnoreCase) >= 0) return FamilyTube;
            if (Regex.IsMatch(weldNo, "D\\d+")) return FamilyInsert;
            if (Regex.IsMatch(weldNo, "E\\d+")) return FamilyAttachment;
            return "";
        }

        /// <summary>
        /// 焊接方法：取**第一层**非点焊/定位焊焊道的方法（原样返回，如 <c>SMAW</c>）。
        /// 钝边由方法决定，所以方法必须取正式焊道的第一条，定位焊不能参与。
        /// </summary>
        public static string GetWeldMethod(WeldDataModel w)
        {
            if (w == null || w.WeldingDataList == null) return "";
            var wd = w.WeldingDataList
                .Where(x => x != null && !string.IsNullOrWhiteSpace(x.Method) && !IsTackWeld(x))
                .OrderBy(x => LayerNo(x))
                .FirstOrDefault();
            return wd == null ? "" : wd.Method.Trim();
        }

        /// <summary>
        /// 钝边（mm）：公司口径 SMAW=2、SAW=4、GTAW=1。
        /// 方法不在表里（或还没录焊道）→ 空串，参数段留空，靠 <c>_any</c> 通用图兜底。
        /// </summary>
        public static string RootFaceOf(string method)
        {
            switch ((method ?? "").Trim().ToUpperInvariant())
            {
                case "SMAW": return "2";
                case "SAW": return "4";
                case "GTAW": return "1";
                default: return "";
            }
        }

        /// <summary>
        /// 钝边（从焊缝的焊接方法推）。**只对 AB 族（板对接）有意义**：
        /// C / Ct / D / E 的参数段里没有钝边，直接返回空，避免界面显示一个不参与命名的值。
        /// </summary>
        public static string GetRootFace(WeldDataModel w)
        {
            if (GetFamily(w) != FamilyButt) return "";
            return RootFaceOf(GetWeldMethod(w));
        }

        /// <summary>
        /// 按工厂规则**推荐**型式码（人仍可改）：
        /// <list type="bullet">
        /// <item>板对接/复合板对接：板厚 ≥38 → <c>X</c>；&lt;38 → V 形，再看坡口开在哪侧</item>
        /// <item>坡口侧：接管 DN ≥400 → 内（<c>IV</c>），&lt;400 → 外（<c>OV</c>）；
        ///       其余（筒体等）直径 ≤1000 → 外（<c>OV</c>），&gt;1000 → 内（<c>IV</c>）</item>
        /// <item>U 形坡口基本不用，不自动推荐</item>
        /// <item>部件含「锥」→ 加 <c>-K</c>（锥体段对接）</item>
        /// <item>勾了复合板 → 再加 <c>-CP</c>（如 <c>IV-K-CP</c>）</item>
        /// <item>**只对 AB 族生效**；C / Ct / D / E 返回空（必须人选 —— 附件也一样，
        ///       选型式码 `DR` 与过去选部件「吊耳」是同一个动作，不必选两遍）</item>
        /// </list>
        /// </summary>
        public static string SuggestCode(WeldDataModel w)
        {
            string family = GetFamily(w);
            if (family != FamilyButt) return "";

            // 板厚取较厚的一侧：38 是「≥38 用 X 坡口」的分界
            double? t = MaxThickness(w);
            if (!t.HasValue) return "";

            // 后缀顺序固定：先 -K（斜锥）再 -CP（复合板），与码表里的写法一致
            string part = (w.Part ?? "").Trim();
            string suffix = part.IndexOf("锥", StringComparison.Ordinal) >= 0 ? "-K" : "";
            if (w.IsCladPlate) suffix += "-CP";

            if (t.Value >= 38) return "X" + suffix;

            double? dia = w.Diameter;
            bool inner;
            if (part == "接管")
            {
                inner = dia.HasValue && dia.Value >= 400;
            }
            else
            {
                inner = dia.HasValue && dia.Value > 1000;
            }
            return (inner ? "IV" : "OV") + suffix;
        }

        /// <summary>实际使用的型式码：填了就用填的，没填用推荐值。</summary>
        public static string ResolveCode(WeldDataModel w, IList<NodePictureType> types)
        {
            if (w == null) return "";
            string code = (w.NodePictureCode ?? "").Trim();
            if (code.Length > 0) return code;
            code = SuggestCode(w);
            if (code.Length == 0 || types == null) return code;
            // 推荐出来的码必须在码表里存在，否则等于没推荐
            bool exists = types.Any(t => t != null
                && string.Equals(t.Family, GetFamily(w), StringComparison.OrdinalIgnoreCase)
                && string.Equals(t.Code, code, StringComparison.OrdinalIgnoreCase));
            return exists ? code : "";
        }

        /// <summary>
        /// 节点图的候选相对路径（相对 <c>JointDiagram</c> 根），按优先级：
        /// <list type="number">
        /// <item>人工指定（<see cref="WeldDataModel.NodePicture"/>，有就只用它）</item>
        /// <item>精确图 <c>族\型式码\参数.jpg</c></item>
        /// <item>同型式通用图 <c>族\型式码\_any.jpg</c></item>
        /// </list>
        /// 全部以 .jpg 结尾，调用方按需换扩展名（png/jpeg/bmp）。
        ///
        /// <para>**参数段登记了焊缝表没有的尺寸时不产出精确图**（Ct 的 5 种形式的 <c>lg</c>/<c>lf</c>、
        /// D 的 4 个 <c>-R</c> 码的 <c>pad</c>）：文件名必须带这些尺寸才算对上图，
        /// 算不出来就不猜，只给 <c>_any</c>，要具体图就用人工「指定图」。</para>
        /// </summary>
        public static List<string> GetCandidates(WeldDataModel w, string nodePictureCode, IList<NodePictureType> types)
        {
            var list = new List<string>();
            if (w == null) return list;

            // 1) 人工指定：给了就信它，不再猜
            string manual = (w.NodePicture ?? "").Trim();
            if (manual.Length > 0)
            {
                list.Add(manual);
                return list;
            }

            // 2) 族 + 型式码 → 参数段
            string family = GetFamily(w);
            string code = (nodePictureCode ?? "").Trim();
            if (family.Length == 0 || code.Length == 0 || types == null) return list;

            var type = types.FirstOrDefault(t => t != null
                && string.Equals(t.Family, family, StringComparison.OrdinalIgnoreCase)
                && string.Equals(t.Code, code, StringComparison.OrdinalIgnoreCase));
            if (type == null) return list;

            string prefix = family + "\\" + type.Code + "\\";
            string paramText = RenderParams(w, type);
            if (paramText.Length > 0 && !HasUnrecordedSize(type, w))
            {
                list.Add(prefix + paramText + ".jpg");
            }
            list.Add(prefix + "_any.jpg");
            return list;
        }

        /// <summary>
        /// 焊缝表里**没有字段承载**的尺寸记号：图 7-19 的坡口焊脚 <c>lg</c>、填角焊脚 <c>lf</c>，
        /// 以及插入式接管的补强圈厚度 <c>pad</c>（用户定：不为它们新增字段）。
        /// </summary>
        private static readonly string[] UnrecordedSizeTokens = { "lg", "lf", "pad" };

        /// <summary>
        /// 参数段里登记了「无字段可承载」的尺寸（<see cref="UnrecordedSizeTokens"/>）却取不到值。
        ///
        /// <para>只要码表登记了这些记号，就永远渲染不出它们 —— 于是**不产出精确图**，
        /// 只剩同型式的 <c>_any</c> 与人工「指定图」。这是有意的：这些尺寸正是分图的依据，
        /// 用一张不带它们的图顶替，等于在同一规格、不同尺寸的接头图里悄悄选错一张，比不给图更糟。</para>
        ///
        /// <para>现影响：Ct 的 5 种形式（焊脚）、D 的 4 个 <c>-R</c> 码（补强圈厚）。
        /// AB / C 的空段清理行为不变 —— 只看上面那三个记号，板厚没填仍按老规则收空段；
        /// E 族不登记参数，本来就只有 <c>_any</c>。</para>
        /// </summary>
        private static bool HasUnrecordedSize(NodePictureType type, WeldDataModel w)
        {
            var tokens = (type.ParamOrder ?? "")
                .Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries)
                .Select(x => x.Trim().ToLowerInvariant());
            foreach (var token in tokens)
            {
                if (UnrecordedSizeTokens.Contains(token) && ParamValue(w, token).Length == 0)
                {
                    return true;
                }
            }
            return false;
        }

        /// <summary>按码表的 param_order + name_template 渲染参数段（如 <c>14-16-2</c>）。</summary>
        private static string RenderParams(WeldDataModel w, NodePictureType type)
        {
            string template = type.NameTemplate ?? "";
            if (template.Length == 0) return "";

            var tokens = (type.ParamOrder ?? "")
                .Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries)
                .Select(x => x.Trim())
                .Where(x => x.Length > 0)
                .ToList();
            if (tokens.Count == 0) return "";

            string text = template;
            foreach (var token in tokens)
            {
                text = text.Replace("{" + token + "}", ParamValue(w, token));
            }

            // 复合板不在这里补段：复合板有自己的 -CP 码，模板已写好 {clad}
            // 模板里还留着没替换的占位符（码表配错）→ 视为不可用，走 _any
            if (text.IndexOf('{') >= 0) return "";
            // 空段收拾干净：接管只填一个板厚会出现 12--1，没录焊接方法会出现 14-16-
            while (text.IndexOf("--", StringComparison.Ordinal) >= 0)
            {
                text = text.Replace("--", "-");
            }
            return text.Trim('-');
        }

        /// <summary>
        /// 参数取值：t1/t2 板厚、clad 覆层厚、od 直径、wt 管壁厚、r 钝边、fh 脚高。
        ///
        /// <para><b>lg / lf / pad 走 default 返回空串</b>：前两个是 GB/T 151-2026 图 7-19 的
        /// 坡口焊脚与填角焊脚，<c>pad</c> 是插入式接管的补强圈厚度；焊缝表都没有对应字段
        /// （用户定：不为这些尺寸新增字段），要具体图靠人工「指定图」。
        /// 空串会被 <see cref="RenderParams"/> 当空段收掉，但登记了它们的码**不会**因此退化成
        /// 少一段的文件名 —— <see cref="HasUnrecordedSize"/> 会把这种情况整条挡掉，只留 <c>_any</c>。
        /// 所以这里不需要给它们写分支；哪天真加了字段，在此加 case 并从
        /// <see cref="UnrecordedSizeTokens"/> 里删掉即可。</para>
        /// </summary>
        private static string ParamValue(WeldDataModel w, string token)
        {
            switch ((token ?? "").Trim().ToLowerInvariant())
            {
                case "t1": return Num(w.PlateThickness1);
                case "t2": return Num(w.PlateThickness2);
                case "clad": return Num(w.CladThickness);
                case "od": return Num(w.Diameter);
                case "wt": return Num(w.PipeThickness);
                case "r": return GetRootFace(w);
                case "fh": return Num(w.FootHeight);
                default: return "";
            }
        }

        private static double? MaxThickness(WeldDataModel w)
        {
            double? t = null;
            if (w.PlateThickness1.HasValue) t = w.PlateThickness1;
            if (w.PlateThickness2.HasValue && (!t.HasValue || w.PlateThickness2.Value > t.Value)) t = w.PlateThickness2;
            return t;
        }

        private static string Num(double? value)
        {
            return value.HasValue ? value.Value.ToString(CultureInfo.InvariantCulture) : "";
        }

        /// <summary>层号里的数字（用于「第一层」排序），非数字排后面。</summary>
        private static int LayerNo(WeldingDataModel wd)
        {
            int n;
            return int.TryParse((wd.Layer ?? "").Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out n)
                ? n : int.MaxValue;
        }

        /// <summary>
        /// 定位焊/点固焊：层或道里写了「定位焊」「点固」「点焊」的都算临时焊道，
        /// 不参与焊接方法与钝边判定。
        /// </summary>
        private static bool IsTackWeld(WeldingDataModel wd)
        {
            string layer = (wd.Layer ?? "").Trim();
            string pass = (wd.Pass ?? "").Trim();
            if (layer.IndexOf("定位焊", StringComparison.OrdinalIgnoreCase) >= 0) return true;
            if (pass.IndexOf("定位焊", StringComparison.OrdinalIgnoreCase) >= 0) return true;
            if (layer.IndexOf("点固", StringComparison.OrdinalIgnoreCase) >= 0) return true;
            if (pass.IndexOf("点固", StringComparison.OrdinalIgnoreCase) >= 0) return true;
            if (layer.IndexOf("点焊", StringComparison.OrdinalIgnoreCase) >= 0) return true;
            if (pass.IndexOf("点焊", StringComparison.OrdinalIgnoreCase) >= 0) return true;
            return false;
        }
    }
}
