using WeldKit.Application.Abstractions.Wpq;

namespace WeldKit.Application.Wpq
{
    /// <summary>
    /// 删 PQR / pWPS 时连带删除它的接头简图。
    ///
    /// <para>
    /// 为什么单独一个服务而不是在界面里写两行：以前只有「换图 / 点清除」会删文件，
    /// 而「删除整条记录」只删库行 —— 图留在 Sketches 里，没有任何入口能删，越积越多。
    /// 两处视图各写一遍迟早漏一处（或将来新增第三个入口），集中在这里只需要记得调用它。
    /// </para>
    ///
    /// <para>
    /// 顺序是**先删库行、后删文件**：库行才是真相。文件删失败最多留个无主文件（有清理工具兜底）；
    /// 反过来先删文件，一旦删行失败就变成「有记录、没图」，打开就空白。
    /// </para>
    /// </summary>
    public sealed class WpqRecordDeletionService
    {
        private readonly IWpqPqrRepository _pqr;
        private readonly IWpqPwpsRepository _pwps;
        private readonly ISketchStorage _sketches;

        public WpqRecordDeletionService(IWpqPqrRepository pqr,
                                        IWpqPwpsRepository pwps,
                                        ISketchStorage sketches)
        {
            _pqr = pqr ?? throw new System.ArgumentNullException("pqr");
            _pwps = pwps ?? throw new System.ArgumentNullException("pwps");
            _sketches = sketches ?? throw new System.ArgumentNullException("sketches");
        }

        /// <summary>删除一条 PQR（含附录C/E）及其接头简图。</summary>
        public void DeletePqr(int id)
        {
            var record = _pqr.GetById(id);      // 删之前先取路径，删完就查不到了
            _pqr.Delete(id);
            if (record != null) _sketches.Delete(record.JointSketchPath);
        }

        /// <summary>删除一条 pWPS 及其接头简图。</summary>
        public void DeletePwps(int id)
        {
            var record = _pwps.GetById(id);
            _pwps.Delete(id);
            if (record != null) _sketches.Delete(record.JointSketchPath);
        }
    }
}
