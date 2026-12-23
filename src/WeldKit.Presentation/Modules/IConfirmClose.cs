namespace WeldKit.Presentation.Modules
{
    /// <summary>
    /// 模块视图的「关闭前确认」契约。主壳在关闭模块窗口时会先问一次，返回 <c>false</c> 即取消关闭。
    ///
    /// <para>
    /// 用途：页面里还有没落库的改动（如焊接数据页刚增删的焊缝），直接关窗会静默丢掉。
    /// 实现方自己弹确认框、自己决定是否放行，主壳不关心具体原因。
    /// </para>
    /// </summary>
    public interface IConfirmClose
    {
        /// <summary>true = 可以关闭；false = 取消关闭（当前有未保存的修改且用户选择取消）。</summary>
        bool ConfirmClose();
    }
}
