using System;
using System.Collections.Generic;
using WeldKit.Application.Abstractions.Welding;
using WeldKit.Domain.Models;
using Microsoft.Data.Sqlite;

namespace WeldKit.Infrastructure.Sqlite.Repositories
{
    /// <summary>
    /// 节点图型式码表仓储（共享库 <c>node_picture_type</c>）。
    ///
    /// <para>
    /// 表由 <see cref="NodePictureTypeSchema.EnsureNodePictureTables"/> 建表 + 播种，重复调用是空操作（<c>INSERT OR IGNORE</c>）。
    /// <b>构造时绝不碰库</b>：数据库路径不可达时若在构造函数里抛异常，会把整个焊接模块（DI 解析）一起拖死。
    /// 改为每次 <see cref="LoadAll"/> 时懒建表，失败返回空表并记警告 —— 调用方看到空表就走 v1 老命名。
    /// </para>
    /// </summary>
    public sealed class NodePictureTypeRepository : INodePictureTypeRepository
    {
        private readonly string _connString;

        public NodePictureTypeRepository(SqliteDatabasePaths dbPaths)
        {
            if (dbPaths == null) throw new ArgumentNullException("dbPaths");
            _connString = SqliteDatabasePaths.SharedConnectionString(dbPaths.WeldingDbPath);
        }

        public List<NodePictureType> LoadAll()
        {
            var list = new List<NodePictureType>();
            if (string.IsNullOrEmpty(_connString)) return list;
            try
            {
                NodePictureTypeSchema.EnsureNodePictureTables(_connString);
                using (var conn = new SqliteConnection(_connString))
                {
                    conn.Open();
                    using (var cmd = conn.CreateCommand())
                    {
                        cmd.CommandText = @"
SELECT family, code, display_name, param_order, name_template, sort_no, remark
  FROM node_picture_type
 ORDER BY family, sort_no, code";
                        using (var r = cmd.ExecuteReader())
                        {
                            while (r.Read())
                            {
                                list.Add(new NodePictureType
                                {
                                    Family = GetStr(r, "family"),
                                    Code = GetStr(r, "code"),
                                    DisplayName = GetStr(r, "display_name"),
                                    ParamOrder = GetStr(r, "param_order"),
                                    NameTemplate = GetStr(r, "name_template"),
                                    SortNo = r.IsDBNull(r.GetOrdinal("sort_no")) ? 0 : r.GetInt32(r.GetOrdinal("sort_no")),
                                    Remark = GetStr(r, "remark")
                                });
                            }
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                // 数据库路径不可达 / 库被独占：不挡业务，退回 v1 命名
                WeldKit.Domain.Logging.FileLog.Warn("节点图型式码表读取失败（WeldKit_Welding.db）：" + ex.Message);
                return new List<NodePictureType>();
            }
            return list;
        }

        private static string GetStr(System.Data.IDataRecord r, string col)
        {
            int i = r.GetOrdinal(col);
            return r.IsDBNull(i) ? "" : (r.GetString(i) ?? "");
        }
    }
}
