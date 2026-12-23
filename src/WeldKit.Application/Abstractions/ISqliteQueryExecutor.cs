using System.Collections.Generic;
using System.Data;

namespace WeldKit.Application.Abstractions
{
    /// <summary>SQLite 只读查询端口（供「从外部 WorkHub 库收集焊缝」使用）。</summary>
    public interface ISqliteQueryExecutor
    {
        IDbDataParameter CreateParameter(string name, object value);

        List<Dictionary<string, string>> QueryToListDict(string connStr, string sql, params IDbDataParameter[] parameters);

        bool TableExists(string connStr, string table);
    }
}
