namespace WeldKit.Domain.Wpq.Models
{
    /// <summary>
    /// 母材分类分组（NB/T 47014-2023 表1 的「类别号 + 组别号」这一层），对应表 <c>base_metal_class_groups</c>。
    ///
    /// <para>2026-11-06 从 <see cref="BaseMetal"/> 里拆出来：类别/组别是**分类**，牌号是**实例**。
    /// 拆之前同一组别的几十个牌号把 'Fe-1' / 'Fe-1-2' 各抄几十遍，改一处漏一片；
    /// 而 6.1.2 母材覆盖判定只认这两个码，抄错直接导致覆盖误判。</para>
    ///
    /// <para>组别号在非铁基里没有细分，规范写法是「—」（Al-1、Cu-2、Ti-1 等整个类别只有一组）。</para>
    /// </summary>
    public class BaseMetalGroup
    {
        public int Id { get; set; }
        /// <summary>类别号（Fe-1、Fe-8、Al-1、Ti-1、Cu-1、Ni-1、Zr-3…）</summary>
        public string CategoryCode { get; set; }
        /// <summary>组别号（Fe-1-1、Fe-1-2、Fe-8-1…；无细分记「—」）</summary>
        public string GroupCode { get; set; }
        /// <summary>备注</summary>
        public string Remarks { get; set; }
        /// <summary>是否启用</summary>
        public bool IsActive { get; set; } = true;

        /// <summary>界面/日志里的叫法：「Fe-1-2」或「Fe-1-2（Fe-1）」。</summary>
        public override string ToString()
        {
            if (string.IsNullOrWhiteSpace(CategoryCode)) return GroupCode;
            return GroupCode == CategoryCode ? GroupCode : $"{GroupCode}（{CategoryCode}）";
        }
    }
}
