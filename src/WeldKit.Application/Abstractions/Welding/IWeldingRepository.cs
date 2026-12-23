using System.Collections.Generic;
using WeldKit.Domain.Models;

namespace WeldKit.Application.Abstractions.Welding
{
    /// <summary>
    /// 焊接数据端口（本地项目库 WeldKit_Welding.db）。
    /// 实现：Infrastructure/Sqlite/Repositories/WeldingRepository（原 WeldingDbService 原样迁入）。
    /// <para>
    /// 库结构规范化（2026-10-12）：焊接三表从"与工作簿同目录的 mpp_db.db"迁入
    /// <c>WeldKit_Welding.db</c>，并加 <c>product_no</c> 分区键 —— 同一台机器上多个产品编号
    /// 的焊接数据共存，互不覆盖。读写的 <c>productNo</c> 为空时退化为不分区（旧行为）。
    /// </para>
    /// </summary>
    public interface IWeldingRepository
    {
        /// <summary>确保本地项目库 WeldKit_Welding.db 存在（目录不存在则创建）并建好各表，返回其路径。</summary>
        string EnsureLocalDb();

        /// <summary>确保 product_info / WeldData / WeldingData 三张表存在（缺 product_no 列的旧库自动补列）。</summary>
        void EnsureTables(string dbPath);

        /// <summary>加载某产品编号的产品信息（product_info 的 4 列；productNo 为空时返回全部）。</summary>
        List<ProductInfoModel> LoadProductInfos(string dbPath, string productNo = null);

        /// <summary>加载某产品编号的焊缝数据并按 WeldDataId 关联焊接明细。</summary>
        List<WeldDataModel> LoadWeldData(string dbPath, string productNo = null);

        List<WeldingDataModel> LoadWeldingData(string dbPath, string productNo = null);

        /// <summary>
        /// 按产品编号覆盖保存三张表（只删该编号的行，其他产品保留；事务）。
        /// </summary>
        void SaveAll(string dbPath, string productNo, List<ProductInfoModel> products, List<WeldDataModel> welds);
    }
}
