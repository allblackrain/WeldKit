using System.Collections.Generic;
using WeldKit.Domain.Models;

namespace WeldKit.Application.Abstractions.Welding
{
    /// <summary>
    /// 节点图型式码表端口（共享库 <c>node_picture_type</c>）。
    ///
    /// <para>
    /// 界面用它填「节点图型式」下拉（只列当前焊缝所属族），命名解析用它把「族 + 型式码」翻成文件名参数段。
    /// 表里没有数据（数据库路径不可达 / 未播种）时返回空列表，程序自动退回 v1 老命名。
    /// </para>
    /// </summary>
    public interface INodePictureTypeRepository
    {
        /// <summary>全部型式码，按族 + 排序号排。</summary>
        List<NodePictureType> LoadAll();
    }
}
