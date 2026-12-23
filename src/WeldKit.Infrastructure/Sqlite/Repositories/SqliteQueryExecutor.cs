using System;
using System.Collections.Generic;
using System.Data;
using Microsoft.Data.Sqlite;
using WeldKit.Application.Abstractions;

namespace WeldKit.Infrastructure.Sqlite.Repositories
{
    /// <summary>ISqliteQueryExecutor 的 SQLite 实现。</summary>
    public sealed class SqliteQueryExecutor : ISqliteQueryExecutor
    {
        public IDbDataParameter CreateParameter(string name, object value)
        {
            if (name == null) throw new ArgumentNullException("name");
            return new SqliteParameter(name, value ?? DBNull.Value);
        }

        public List<Dictionary<string, string>> QueryToListDict(string connStr, string sql, params IDbDataParameter[] parameters)
        {
            var result = new List<Dictionary<string, string>>();
            using (var connection = new SqliteConnection(connStr))
            {
                connection.Open();
                using (var command = new SqliteCommand(sql, connection))
                {
                    if (parameters != null) command.Parameters.AddRange(parameters);
                    using (var reader = command.ExecuteReader())
                    {
                        while (reader.Read())
                        {
                            var dict = new Dictionary<string, string>();
                            for (int i = 0; i < reader.FieldCount; i++)
                            {
                                dict[reader.GetName(i)] = reader.IsDBNull(i)
                                    ? string.Empty
                                    : reader.GetValue(i).ToString();
                            }
                            result.Add(dict);
                        }
                    }
                }
            }
            return result;
        }

        public bool TableExists(string connStr, string table)
        {
            using (var connection = new SqliteConnection(connStr))
            {
                connection.Open();
                using (var command = new SqliteCommand(
                    "SELECT COUNT(*) FROM sqlite_master WHERE type='table' AND name=@t", connection))
                {
                    command.Parameters.AddWithValue("@t", table);
                    return Convert.ToInt64(command.ExecuteScalar()) > 0;
                }
            }
        }
    }
}
