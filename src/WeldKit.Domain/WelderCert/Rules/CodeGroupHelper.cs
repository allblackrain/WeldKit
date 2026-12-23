using System;
using System.Collections.Generic;

namespace WeldKit.Domain.WelderCert.Rules
{
    /// <summary>
    /// 材料 / 位置 / 填充金属 / 工艺因素的分组规则 —— 复刻自原项目 <c>Forms/GroupedControls.cs</c>
    /// 的 <c>CodeGroupHelper</c>（纯字符串/查表逻辑，故归入 Domain，供各页面共用）。
    /// </summary>
    public static class CodeGroupHelper
    {
        public static string GetMethodGroup(string code, string name)
        {
            switch (code)
            {
                case "OFW": return "气焊";
                case "SW": return "螺柱焊";
                case "FRW": return "固相焊";
                default: return "电弧焊";
            }
        }

        public static string GetMaterialGroup(string code, string name)
        {
            if (code.StartsWith("Fe")) return "钢";
            if (code.StartsWith("Cu")) return "铜与铜合金";
            if (code.StartsWith("Ni")) return "镍与镍合金";
            if (code.StartsWith("Al")) return "铝与铝合金";
            if (code.StartsWith("Ti")) return "钛与钛合金";
            if (code.StartsWith("Zr")) return "锆与锆合金";
            return "其他";
        }

        public static string GetPositionGroup(string code, string name)
        {
            return PrefixOf(name);
        }

        public static string GetFillerGroup(string code, string name)
        {
            if (code.StartsWith("NM")) return "耐磨堆焊材料";
            if (code.StartsWith("Fe")) return "钢";
            if (code.StartsWith("Cu")) return "铜与铜合金";
            if (code.StartsWith("Ni")) return "镍与镍合金";
            if (code.StartsWith("Al")) return "铝与铝合金";
            if (code.StartsWith("Ti")) return "钛与钛合金";
            if (code.StartsWith("Zr")) return "锆与锆合金";
            return "其他";
        }

        public static string GetFactorGroup(string code, string name)
        {
            // 分组依据为 AutomationLevel（手工焊/机动焊/自动焊/摩擦焊），
            // 直接从表 A-5 的 AutomationLevel 列映射，避免依赖 Name 文本格式。
            string level;
            if (CodeBuilderService.WeldingProcessFactorLevels.TryGetValue(code, out level))
            {
                // 摩擦焊并入自动焊分组（保留自动焊分组标题）
                return level == "摩擦焊" ? "自动焊" : level;
            }
            return PrefixOf(name); // 兜底
        }

        private static string PrefixOf(string name)
        {
            if (string.IsNullOrEmpty(name)) return "其他";
            int i = name.IndexOf('-');
            return i > 0 ? name.Substring(0, i) : "其他";
        }

        /// <summary>试件位置代号去掉 "-板对接"/"-管角焊" 等类别后缀，只保留 1G/2F/6FG 等</summary>
        public static List<KeyValuePair<string, string>> ShortenPositionCodes(
            IEnumerable<KeyValuePair<string, string>> items)
        {
            var list = new List<KeyValuePair<string, string>>();
            foreach (var it in items)
            {
                int i = it.Key.IndexOf('-');
                list.Add(new KeyValuePair<string, string>(i > 0 ? it.Key.Substring(0, i) : it.Key, it.Value));
            }
            return list;
        }

        /// <summary>把试件位置名称拼成 "类别-名称"，供分组与显示裁剪使用</summary>
        public static List<KeyValuePair<string, string>> WithPositionCategory(
            IEnumerable<Tuple<string, string, string>> items)
        {
            var list = new List<KeyValuePair<string, string>>();
            foreach (var it in items)
            {
                string name = string.IsNullOrEmpty(it.Item3) ? it.Item2 : it.Item3 + "-" + it.Item2;
                list.Add(new KeyValuePair<string, string>(it.Item1, name));
            }
            return list;
        }

        /// <summary>去掉名称中冗余的种类前缀，如 "钢-xxx焊条" → "xxx焊条"</summary>
        public static string StripSpeciesPrefix(string name)
        {
            if (string.IsNullOrEmpty(name)) return name;
            int i = name.IndexOf('-');
            return (i > 0 && i <= 4) ? name.Substring(i + 1) : name;
        }

        /// <summary>分组标题已在左侧显示，子项文本去掉与之重复的前缀</summary>
        public static string DisplayName(string name, string group)
        {
            if (string.IsNullOrEmpty(name) || string.IsNullOrEmpty(group)) return name;
            return name.StartsWith(group + "-") ? name.Substring(group.Length + 1) : name;
        }
    }
}
