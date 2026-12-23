using System;
using System.Collections.Generic;
using System.Data;
using WeldKit.Application.Abstractions.Wpq;
using WeldKit.Domain.Wpq.Reference;

namespace WeldKit.Presentation.Modules.Wpq
{
    /// <summary>
    /// 参考数据下拉的取值（热处理状态 / 焊接位置 / 保护气体）。
    ///
    /// 优先读库（可在库里停用、增补），库读不到时回退到 Domain 的
    /// <see cref="WpqReferenceData"/> —— 两者内容同源，不会出现"界面有一项、库里没这一项"。
    /// </summary>
    internal static class ReferenceLists
    {
        /// <summary>焊后热处理状态的短名，**顺序即 code**（0~5），下拉直接按索引取代码。</summary>
        public static List<string> PwhtShortNames(IWpqReferenceRepository refs)
        {
            var list = new List<string>();
            DataTable dt = Safe(refs == null ? null : (Func<DataTable>)(() => refs.GetPwhtStates()));
            if (dt != null && dt.Rows.Count > 0)
            {
                foreach (DataRow r in dt.Rows)
                    list.Add(Convert.ToString(r["short_name"]));
                return list;
            }
            foreach (var p in WpqReferenceData.PwhtStates) list.Add(p.ShortName);
            return list;
        }

        /// <summary>焊接位置代号；<paramref name="fillet"/> 为 true 取角接位置，否则取对接+管板位置。</summary>
        public static List<string> PositionCodes(IWpqReferenceRepository refs, bool fillet)
        {
            var list = new List<string>();
            DataTable dt = Safe(refs == null ? null : (Func<DataTable>)(() => refs.GetWeldPositions()));
            if (dt != null && dt.Rows.Count > 0)
            {
                foreach (DataRow r in dt.Rows)
                {
                    bool isFillet = string.Equals(Convert.ToString(r["group_name"]), "角接", StringComparison.Ordinal);
                    if (isFillet == fillet) list.Add(Convert.ToString(r["code"]));
                }
                if (list.Count > 0) return list;
            }
            foreach (var w in WpqReferenceData.WeldPositions)
            {
                bool isFillet = string.Equals(w.Group, "角接", StringComparison.Ordinal);
                if (isFillet == fillet) list.Add(w.Code);
            }
            return list;
        }

        /// <summary>保护气体代号（Ar / CO2 / Ar+CO2 …）。</summary>
        public static List<string> GasCodes(IWpqReferenceRepository refs)
        {
            var list = new List<string>();
            DataTable dt = Safe(refs == null ? null : (Func<DataTable>)(() => refs.GetShieldingGases()));
            if (dt != null && dt.Rows.Count > 0)
            {
                foreach (DataRow r in dt.Rows) list.Add(Convert.ToString(r["code"]));
                return list;
            }
            foreach (var g in WpqReferenceData.ShieldingGases) list.Add(g.Code);
            return list;
        }

        /// <summary>坡口形式代号（V形 / 单边V形 / X形…）。</summary>
        public static List<string> GrooveCodes(IWpqReferenceRepository refs)
        {
            var list = new List<string>();
            DataTable dt = Safe(refs == null ? null : (Func<DataTable>)(() => refs.GetGrooveTypes()));
            if (dt != null && dt.Rows.Count > 0)
            {
                foreach (DataRow r in dt.Rows)
                {
                    string code = Convert.ToString(r["code"]);
                    if (!string.IsNullOrWhiteSpace(code)) list.Add(code);
                }
                if (list.Count > 0) return list;
            }
            foreach (var g in WpqReferenceData.GrooveTypes) list.Add(g.Code);
            return list;
        }

        /// <summary>库读不到（表不存在/共享盘断开）时返回 null，由调用方回退到 Domain 目录。</summary>
        private static DataTable Safe(Func<DataTable> load)
        {
            if (load == null) return null;
            try { return load(); }
            catch { return null; }
        }
    }
}
