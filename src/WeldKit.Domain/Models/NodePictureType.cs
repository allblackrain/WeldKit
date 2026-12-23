namespace WeldKit.Domain.Models
{
    /// <summary>
    /// 节点图型式码（共享库 <c>node_picture_type</c> 的一行）。
    ///
    /// <para>
    /// 族（<see cref="Family"/>）由焊缝编号自动判定，人只在族内选 <see cref="Code"/>；
    /// 文件名参数段按 <see cref="NameTemplate"/> 套 <see cref="ParamOrder"/> 里的变量。
    /// 加一种新接头形式 = 表里插一行，不改程序。
    /// </para>
    /// </summary>
    public class NodePictureType
    {
        /// <summary>族：AB 板对接 / ABC 复合板对接 / C 管板接管 / Ct 换热管-管板 / D / E 附件。</summary>
        public string Family { get; set; }

        /// <summary>型式码（英文缩写，如 IV / GR / JB）。</summary>
        public string Code { get; set; }

        /// <summary>界面显示名（如「内坡口 V 形」）。</summary>
        public string DisplayName { get; set; }

        /// <summary>参数清单（逗号分隔），可用 t1 / t2 / clad / od / wt / len。</summary>
        public string ParamOrder { get; set; }

        /// <summary>参数段模板，如 <c>{t1}-{t2}</c>。</summary>
        public string NameTemplate { get; set; }

        /// <summary>下拉排序。</summary>
        public int SortNo { get; set; }

        /// <summary>备注（如「参数 t1 = 管板厚」）。</summary>
        public string Remark { get; set; }
    }
}
