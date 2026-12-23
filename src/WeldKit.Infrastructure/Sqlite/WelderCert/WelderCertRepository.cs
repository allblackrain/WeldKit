using System;
using System.Collections.Generic;
using System.Data;
using Microsoft.Data.Sqlite;
using WeldKit.Application.Abstractions.WelderCert;
using WeldKit.Infrastructure.Sqlite;
using WeldKit.Domain.WelderCert.Models;
using WeldKit.Domain.WelderCert.Rules;

namespace WeldKit.Infrastructure.Sqlite.WelderCert
{
    /// <summary>
    /// 焊工资格（TSG Z6002—2026）数据仓储 —— 复刻自 TSG Z6002 参考实现 的 <c>DatabaseService</c>。
    ///
    /// 与原项目的差异（部署适配，非业务逻辑变更）：
    /// · 原版是静态类，自管「连接串 + WelderCertConfig.ini 配置文件 + exe 同目录默认库」；
    ///   WeldKit 统一由 FileSettingsStore（设置键 Sqlite.WelderCertDbPath）管理路径，
    ///   故改为实例类、由组合根注入库路径。
    /// · 原版用 System.Data.SQLite（连接串需手工转义 UNC 路径），改用 Microsoft.Data.Sqlite
    ///   （SqliteConnectionStringBuilder 自行处理路径转义），Busy Timeout=5000ms 对应 DefaultTimeout=5。
    /// · 建表脚本拆到 <see cref="WelderCertSchema"/>、基础数据种子拆到
    ///   <see cref="WelderCertSeed"/>（表结构/种子逻辑一字未改）。
    /// 其余全部 SQL、参数绑定、映射逻辑逐行保留。
    ///
    /// 同时作为 Application 的 <see cref="IWelderCertRepository"/> 与 Domain 的
    /// <see cref="IWelderCertReferenceData"/>（代号生成/牌号反查的参考数据源）。
    /// </summary>
    public class WelderCertRepository : IWelderCertRepository, IWelderCertReferenceData
    {
        private string _dbPath;

        /// <summary>库文件路径。</summary>
        public string DbPath { get { return _dbPath; } }

        public WelderCertRepository(string dbPath)
        {
            if (string.IsNullOrEmpty(dbPath)) throw new ArgumentNullException("dbPath");
            _dbPath = dbPath;
        }

        /// <summary>
        /// 切换数据库文件位置（对应原版 DatabaseService.SetDbPath）：更新路径并确保表结构存在。
        /// </summary>
        public void SetDbPath(string path)
        {
            if (string.IsNullOrEmpty(path)) throw new ArgumentNullException("path");
            _dbPath = path;
            EnsureCreatedWithSeed();
        }

        /// <summary>建表 + 基础数据种子（幂等，可每次启动调用）。</summary>
        public void EnsureCreatedWithSeed()
        {
            try
            {
                WelderCertSchema.Initialize(_dbPath);
            }
            catch (Exception ex)
            {
                // 数据库路径不可达 / 目录不可写等：只记警告，不抛——否则程序进不了主界面。
                // 配置体检会另行提示；界面打开后相关查询会优雅失败。
                Domain.Logging.FileLog.Error("焊工资格库就绪失败（WeldKit_WelderCert.db）：" + ex.Message, ex);
            }
        }

        /// <summary>连接串（WeldKit_WelderCert.db 已随 WeldKit_Wpq.db 一同迁到共享盘，2026-10-12；
        /// 故加超时、禁连接池，缓解 SMB 建连慢与文件锁不可靠；DefaultTimeout=30 对应原版 Busy Timeout 5000ms 的提升）。</summary>
        private string ConnectionString
        {
            get
            {
                return new SqliteConnectionStringBuilder
                {
                    DataSource = _dbPath,
                    DefaultTimeout = 30,
                    Pooling = false
                }.ToString();
            }
        }

        public SqliteConnection GetConnection()
        {
            var conn = new SqliteConnection(ConnectionString);
            conn.Open();
            return conn;
        }

        /// <summary>
        /// 在 BEGIN IMMEDIATE 事务中执行写操作（WeldKit_WelderCert.db 现已迁到共享盘、多人可写；
        /// 用 <see cref="SqliteWriteGuard"/> 串行化写、遇 SQLITE_BUSY 自动重试，避免 SMB 上抢锁失败）。
        /// 调用方在 <paramref name="work"/> 内创建命令时务必把 <c>cmd.Transaction = tran</c>，
        /// 否则语句会落到事务之外。
        /// </summary>
        private T GuardWrite<T>(Func<SqliteConnection, SqliteTransaction, T> work)
        {
            using (var conn = GetConnection())
            {
                return SqliteWriteGuard.Execute(conn, tran => work(conn, tran));
            }
        }

        private void GuardWrite(Action<SqliteConnection, SqliteTransaction> work)
        {
            GuardWrite<object>((conn, tran) => { work(conn, tran); return null; });
        }

        #region Welder CRUD
        public List<Welder> GetAllWelders()
        {
            var list = new List<Welder>();
            using (var conn = GetConnection())
            using (var cmd = conn.CreateCommand())
            {
                cmd.CommandText = "SELECT * FROM Welders ORDER BY Id";
                using (var reader = cmd.ExecuteReader())
                {
                    while (reader.Read())
                    {
                        list.Add(ReadWelder(reader));
                    }
                }
            }
            return list;
        }

        public Welder GetWelderById(int id)
        {
            using (var conn = GetConnection())
            using (var cmd = conn.CreateCommand())
            {
                cmd.CommandText = "SELECT * FROM Welders WHERE Id=@Id";
                cmd.Parameters.AddWithValue("@Id", id);
                using (var reader = cmd.ExecuteReader())
                {
                    if (reader.Read()) return ReadWelder(reader);
                }
            }
            return null;
        }

        public List<Welder> SearchWelders(string keyword)
        {
            var list = new List<Welder>();
            using (var conn = GetConnection())
            using (var cmd = conn.CreateCommand())
            {
                cmd.CommandText = "SELECT * FROM Welders WHERE Name LIKE @Kw OR EmployeeNo LIKE @Kw OR Company LIKE @Kw OR Department LIKE @Kw OR CertificateNo LIKE @Kw OR IdCard LIKE @Kw ORDER BY Id";
                cmd.Parameters.AddWithValue("@Kw", "%" + keyword + "%");
                using (var reader = cmd.ExecuteReader())
                {
                    while (reader.Read())
                    {
                        list.Add(ReadWelder(reader));
                    }
                }
            }
            return list;
        }

        /// <summary>按母材/填充金属类别筛选焊工（基于其持证项目），可选叠加关键字。</summary>
        public List<Welder> SearchWeldersByCategory(string keyword, string materialCode, string fillerCode)
        {
            var list = new List<Welder>();
            using (var conn = GetConnection())
            using (var cmd = conn.CreateCommand())
            {
                var sql = new System.Text.StringBuilder();
                sql.Append("SELECT DISTINCT w.* FROM Welders w INNER JOIN WeldingQualifications q ON q.WelderId = w.Id WHERE 1=1");
                if (!string.IsNullOrEmpty(keyword))
                {
                    sql.Append(" AND (w.Name LIKE @Kw OR w.EmployeeNo LIKE @Kw OR w.Company LIKE @Kw OR w.Department LIKE @Kw OR w.CertificateNo LIKE @Kw OR w.IdCard LIKE @Kw)");
                    cmd.Parameters.AddWithValue("@Kw", "%" + keyword + "%");
                }
                if (!string.IsNullOrEmpty(materialCode))
                {
                    sql.Append(" AND (q.MaterialCategory = @Mat OR q.MaterialCategory LIKE @MatLike)");
                    cmd.Parameters.AddWithValue("@Mat", materialCode);
                    cmd.Parameters.AddWithValue("@MatLike", "%" + materialCode + "%");
                }
                if (!string.IsNullOrEmpty(fillerCode))
                {
                    sql.Append(" AND q.FillerMetalCategory = @Fill");
                    cmd.Parameters.AddWithValue("@Fill", fillerCode);
                }
                sql.Append(" ORDER BY w.Id");
                cmd.CommandText = sql.ToString();
                using (var reader = cmd.ExecuteReader())
                {
                    while (reader.Read())
                    {
                        list.Add(ReadWelder(reader));
                    }
                }
            }
            return list;
        }

        public int AddWelder(Welder w)
        {
            return GuardWrite((conn, tran) =>
            {
                using (var cmd = conn.CreateCommand())
                {
                    cmd.Transaction = tran;
                    cmd.CommandText = @"INSERT INTO Welders (EmployeeNo,Name,Gender,IdCard,Phone,Company,Department,BirthDate,HireDate,CertificateNo,CertIssueDate,CertExpireDate,Status,Remark) 
VALUES (@EmployeeNo,@Name,@Gender,@IdCard,@Phone,@Company,@Department,@BirthDate,@HireDate,@CertificateNo,@CertIssueDate,@CertExpireDate,@Status,@Remark);
SELECT last_insert_rowid();";
                    AddWelderParams(cmd, w);
                    return Convert.ToInt32(cmd.ExecuteScalar());
                }
            });
        }

        public void UpdateWelder(Welder w)
        {
            GuardWrite((conn, tran) =>
            {
                using (var cmd = conn.CreateCommand())
                {
                    cmd.Transaction = tran;
                    cmd.CommandText = @"UPDATE Welders SET EmployeeNo=@EmployeeNo,Name=@Name,Gender=@Gender,IdCard=@IdCard,Phone=@Phone,Company=@Company,Department=@Department,BirthDate=@BirthDate,HireDate=@HireDate,CertificateNo=@CertificateNo,CertIssueDate=@CertIssueDate,CertExpireDate=@CertExpireDate,Status=@Status,Remark=@Remark WHERE Id=@Id";
                    cmd.Parameters.AddWithValue("@Id", w.Id);
                    AddWelderParams(cmd, w);
                    cmd.ExecuteNonQuery();
                }
            });
        }

        public void DeleteWelder(int id)
        {
            GuardWrite((conn, tran) =>
            {
                using (var cmd = conn.CreateCommand())
                {
                    cmd.Transaction = tran;
                    cmd.CommandText = "DELETE FROM WeldingQualifications WHERE WelderId=@Id; DELETE FROM Welders WHERE Id=@Id;";
                    cmd.Parameters.AddWithValue("@Id", id);
                    cmd.ExecuteNonQuery();
                }
            });
        }

        private void AddWelderParams(SqliteCommand cmd, Welder w)
        {
            cmd.Parameters.AddWithValue("@Name", w.Name ?? "");
            cmd.Parameters.AddWithValue("@EmployeeNo", w.EmployeeNo ?? "");
            cmd.Parameters.AddWithValue("@Gender", w.Gender ?? "");
            cmd.Parameters.AddWithValue("@IdCard", w.IdCard ?? "");
            cmd.Parameters.AddWithValue("@Phone", w.Phone ?? "");
            cmd.Parameters.AddWithValue("@Company", w.Company ?? "");
            cmd.Parameters.AddWithValue("@Department", w.Department ?? "");
            cmd.Parameters.AddWithValue("@BirthDate", w.BirthDate?.ToString("yyyy-MM-dd") ?? "");
            cmd.Parameters.AddWithValue("@HireDate", w.HireDate?.ToString("yyyy-MM-dd") ?? "");
            cmd.Parameters.AddWithValue("@CertificateNo", w.CertificateNo ?? "");
            cmd.Parameters.AddWithValue("@CertIssueDate", w.CertIssueDate?.ToString("yyyy-MM-dd") ?? "");
            cmd.Parameters.AddWithValue("@CertExpireDate", w.CertExpireDate?.ToString("yyyy-MM-dd") ?? "");
            cmd.Parameters.AddWithValue("@Status", w.Status ?? "在职");
            cmd.Parameters.AddWithValue("@Remark", w.Remark ?? "");
        }

        private Welder ReadWelder(SqliteDataReader reader)
        {
            return new Welder
            {
                Id = Convert.ToInt32(reader["Id"]),
                EmployeeNo = reader["EmployeeNo"].ToString(),
                Name = reader["Name"].ToString(),
                Gender = reader["Gender"].ToString(),
                IdCard = reader["IdCard"].ToString(),
                Phone = reader["Phone"].ToString(),
                Company = reader["Company"].ToString(),
                Department = reader["Department"].ToString(),
                BirthDate = ParseDate(reader["BirthDate"]),
                HireDate = ParseDate(reader["HireDate"]),
                CertificateNo = reader["CertificateNo"].ToString(),
                CertIssueDate = ParseDate(reader["CertIssueDate"]),
                CertExpireDate = ParseDate(reader["CertExpireDate"]),
                Status = reader["Status"].ToString(),
                Remark = reader["Remark"].ToString(),
                CreateTime = ParseDate(reader["CreateTime"]) ?? DateTime.MinValue
            };
        }
        #endregion

        #region Qualification CRUD
        public List<WeldingQualification> GetQualificationsByWelderId(int welderId)
        {
            var list = new List<WeldingQualification>();
            using (var conn = GetConnection())
            using (var cmd = conn.CreateCommand())
            {
                cmd.CommandText = "SELECT * FROM WeldingQualifications WHERE WelderId=@WelderId ORDER BY Id";
                cmd.Parameters.AddWithValue("@WelderId", welderId);
                using (var reader = cmd.ExecuteReader())
                {
                    while (reader.Read())
                    {
                        list.Add(ReadQualification(reader));
                    }
                }
            }
            return list;
        }

        public List<WeldingQualification> GetAllQualifications()
        {
            var list = new List<WeldingQualification>();
            using (var conn = GetConnection())
            using (var cmd = conn.CreateCommand())
            {
                cmd.CommandText = "SELECT * FROM WeldingQualifications ORDER BY WelderId, Id";
                using (var reader = cmd.ExecuteReader())
                {
                    while (reader.Read())
                    {
                        list.Add(ReadQualification(reader));
                    }
                }
            }
            return list;
        }

        public List<WeldingQualification> SearchQualifications(string weldMethod, string materialCategory, string position, string fillerMetal, string operatorType = null)
        {
            var list = new List<WeldingQualification>();
            using (var conn = GetConnection())
            using (var cmd = conn.CreateCommand())
            {
                var sql = "SELECT * FROM WeldingQualifications WHERE 1=1";
                if (!string.IsNullOrEmpty(weldMethod))
                {
                    sql += " AND WeldMethod=@WeldMethod";
                    cmd.Parameters.AddWithValue("@WeldMethod", weldMethod);
                }
                if (!string.IsNullOrEmpty(operatorType))
                {
                    sql += " AND OperatorType=@OperatorType";
                    cmd.Parameters.AddWithValue("@OperatorType", operatorType);
                }
                if (!string.IsNullOrEmpty(materialCategory))
                {
                    sql += " AND (MaterialCategory=@MaterialCategory OR MaterialCategory LIKE @MatLike)";
                    cmd.Parameters.AddWithValue("@MaterialCategory", materialCategory);
                    cmd.Parameters.AddWithValue("@MatLike", "%" + materialCategory + "%");
                }
                if (!string.IsNullOrEmpty(position))
                {
                    sql += " AND TestPiecePosition=@Position";
                    cmd.Parameters.AddWithValue("@Position", position);
                }
                if (!string.IsNullOrEmpty(fillerMetal))
                {
                    sql += " AND FillerMetalCategory=@FillerMetal";
                    cmd.Parameters.AddWithValue("@FillerMetal", fillerMetal);
                }
                sql += " ORDER BY WelderId, Id";
                cmd.CommandText = sql;
                using (var reader = cmd.ExecuteReader())
                {
                    while (reader.Read())
                    {
                        list.Add(ReadQualification(reader));
                    }
                }
            }
            return list;
        }

        public int AddQualification(WeldingQualification q)
        {
            return GuardWrite((conn, tran) =>
            {
                using (var cmd = conn.CreateCommand())
                {
                    cmd.Transaction = tran;
                    cmd.CommandText = @"INSERT INTO WeldingQualifications (WelderId,WelderName,ProjectCode,WeldMethod,OperatorType,MaterialCategory,TestPiecePosition,Backing,WeldMetalThickness,OuterDiameter,FillerMetalCategory,WeldingProcessFactor,StackType,StackThickness,ExamDate,CertIssueDate,CertExpireDate,ExamResult,ExamInstitution,CertificateNo,Remark) 
VALUES (@WelderId,@WelderName,@ProjectCode,@WeldMethod,@OperatorType,@MaterialCategory,@TestPiecePosition,@Backing,@WeldMetalThickness,@OuterDiameter,@FillerMetalCategory,@WeldingProcessFactor,@StackType,@StackThickness,@ExamDate,@CertIssueDate,@CertExpireDate,@ExamResult,@ExamInstitution,@CertificateNo,@Remark);
SELECT last_insert_rowid();";
                    AddQualParams(cmd, q);
                    return Convert.ToInt32(cmd.ExecuteScalar());
                }
            });
        }

        public void UpdateQualification(WeldingQualification q)
        {
            GuardWrite((conn, tran) =>
            {
                using (var cmd = conn.CreateCommand())
                {
                    cmd.Transaction = tran;
                    cmd.CommandText = @"UPDATE WeldingQualifications SET WelderId=@WelderId,WelderName=@WelderName,ProjectCode=@ProjectCode,WeldMethod=@WeldMethod,OperatorType=@OperatorType,MaterialCategory=@MaterialCategory,TestPiecePosition=@TestPiecePosition,Backing=@Backing,WeldMetalThickness=@WeldMetalThickness,OuterDiameter=@OuterDiameter,FillerMetalCategory=@FillerMetalCategory,WeldingProcessFactor=@WeldingProcessFactor,StackType=@StackType,StackThickness=@StackThickness,ExamDate=@ExamDate,CertIssueDate=@CertIssueDate,CertExpireDate=@CertExpireDate,ExamResult=@ExamResult,ExamInstitution=@ExamInstitution,CertificateNo=@CertificateNo,Remark=@Remark WHERE Id=@Id";
                    cmd.Parameters.AddWithValue("@Id", q.Id);
                    AddQualParams(cmd, q);
                    cmd.ExecuteNonQuery();
                }
            });
        }

        public void DeleteQualification(int id)
        {
            GuardWrite((conn, tran) =>
            {
                using (var cmd = conn.CreateCommand())
                {
                    cmd.Transaction = tran;
                    cmd.CommandText = "DELETE FROM WeldingQualifications WHERE Id=@Id";
                    cmd.Parameters.AddWithValue("@Id", id);
                    cmd.ExecuteNonQuery();
                }
            });
        }

        private void AddQualParams(SqliteCommand cmd, WeldingQualification q)
        {
            cmd.Parameters.AddWithValue("@WelderId", q.WelderId);
            cmd.Parameters.AddWithValue("@WelderName", q.WelderName ?? "");
            cmd.Parameters.AddWithValue("@ProjectCode", q.ProjectCode ?? "");
            cmd.Parameters.AddWithValue("@WeldMethod", q.WeldMethod ?? "");
            cmd.Parameters.AddWithValue("@OperatorType", q.OperatorType ?? "");
            cmd.Parameters.AddWithValue("@MaterialCategory", q.MaterialCategory ?? "");
            cmd.Parameters.AddWithValue("@TestPiecePosition", q.TestPiecePosition ?? "");
            cmd.Parameters.AddWithValue("@Backing", q.Backing ?? "");
            cmd.Parameters.AddWithValue("@WeldMetalThickness", q.WeldMetalThickness ?? "");
            cmd.Parameters.AddWithValue("@OuterDiameter", q.OuterDiameter ?? "");
            cmd.Parameters.AddWithValue("@FillerMetalCategory", q.FillerMetalCategory ?? "");
            cmd.Parameters.AddWithValue("@WeldingProcessFactor", q.WeldingProcessFactor ?? "");
            cmd.Parameters.AddWithValue("@StackType", q.StackType ?? "");
            cmd.Parameters.AddWithValue("@StackThickness", q.StackThickness ?? "");
            cmd.Parameters.AddWithValue("@ExamDate", q.ExamDate?.ToString("yyyy-MM-dd") ?? "");
            cmd.Parameters.AddWithValue("@CertIssueDate", q.CertIssueDate?.ToString("yyyy-MM-dd") ?? "");
            cmd.Parameters.AddWithValue("@CertExpireDate", q.CertExpireDate?.ToString("yyyy-MM-dd") ?? "");
            cmd.Parameters.AddWithValue("@ExamResult", q.ExamResult ?? "");
            cmd.Parameters.AddWithValue("@ExamInstitution", q.ExamInstitution ?? "");
            cmd.Parameters.AddWithValue("@CertificateNo", q.CertificateNo ?? "");
            cmd.Parameters.AddWithValue("@Remark", q.Remark ?? "");
        }

        private WeldingQualification ReadQualification(SqliteDataReader reader)
        {
            return new WeldingQualification
            {
                Id = Convert.ToInt32(reader["Id"]),
                WelderId = Convert.ToInt32(reader["WelderId"]),
                WelderName = reader["WelderName"].ToString(),
                ProjectCode = reader["ProjectCode"].ToString(),
                WeldMethod = reader["WeldMethod"].ToString(),
                OperatorType = reader["OperatorType"] == DBNull.Value ? "" : reader["OperatorType"].ToString(),
                MaterialCategory = reader["MaterialCategory"].ToString(),
                TestPiecePosition = reader["TestPiecePosition"].ToString(),
                Backing = reader["Backing"].ToString(),
                WeldMetalThickness = reader["WeldMetalThickness"].ToString(),
                OuterDiameter = reader["OuterDiameter"].ToString(),
                FillerMetalCategory = reader["FillerMetalCategory"].ToString(),
                WeldingProcessFactor = reader["WeldingProcessFactor"].ToString(),
                StackType = reader["StackType"] == DBNull.Value ? "" : reader["StackType"].ToString(),
                StackThickness = reader["StackThickness"] == DBNull.Value ? "" : reader["StackThickness"].ToString(),
                ExamDate = ParseDate(reader["ExamDate"]),
                CertIssueDate = ParseDate(reader["CertIssueDate"]),
                CertExpireDate = ParseDate(reader["CertExpireDate"]),
                ExamResult = reader["ExamResult"].ToString(),
                ExamInstitution = reader["ExamInstitution"].ToString(),
                CertificateNo = reader["CertificateNo"].ToString(),
                Remark = reader["Remark"].ToString(),
                CreateTime = ParseDate(reader["CreateTime"]) ?? DateTime.MinValue
            };
        }
        #endregion

        #region Lookup Tables
        public List<KeyValuePair<string, string>> GetWeldMethods()
        {
            return GetLookupTable("WeldMethods");
        }

        public List<KeyValuePair<string, string>> GetMaterialCategories()
        {
            return GetLookupTable("MaterialCategories");
        }

        public List<KeyValuePair<string, string>> GetTestPiecePositions()
        {
            return GetLookupTable("TestPiecePositions");
        }

        /// <summary>试件位置：Item1=代号, Item2=名称, Item3=类别（板材对接焊缝/管材对接焊缝...）</summary>
        public List<Tuple<string, string, string>> GetTestPiecePositionsWithCategory()
        {
            var list = new List<Tuple<string, string, string>>();
            using (var conn = GetConnection())
            using (var cmd = conn.CreateCommand())
            {
                cmd.CommandText = "SELECT Code, Name, Category FROM TestPiecePositions ORDER BY Id";
                using (var reader = cmd.ExecuteReader())
                {
                    while (reader.Read())
                    {
                        list.Add(Tuple.Create(
                            reader["Code"].ToString(),
                            reader["Name"].ToString(),
                            reader["Category"].ToString()));
                    }
                }
            }
            return list;
        }

        public List<KeyValuePair<string, string>> GetFillerMetalCategories()
        {
            return GetLookupTable("FillerMetalCategories");
        }

        public List<KeyValuePair<string, string>> GetWeldingProcessFactors()
        {
            return GetLookupTable("WeldingProcessFactors");
        }

        /// <summary>读取焊接工艺因数代号 → 自动化级别(手工焊/机动焊/自动焊/摩擦焊)，供下拉分组使用</summary>
        public List<KeyValuePair<string, string>> GetWeldingProcessFactorLevels()
        {
            var list = new List<KeyValuePair<string, string>>();
            using (var conn = GetConnection())
            using (var cmd = conn.CreateCommand())
            {
                cmd.CommandText = "SELECT Code, AutomationLevel FROM WeldingProcessFactors ORDER BY Id";
                using (var reader = cmd.ExecuteReader())
                {
                    while (reader.Read())
                        list.Add(new KeyValuePair<string, string>(reader["Code"].ToString(), reader["AutomationLevel"].ToString()));
                }
            }
            return list;
        }

        /// <summary>读取全部母材牌号明细（联表带出类别名称），用于牌号反查</summary>
        public List<MaterialGradeRow> GetAllMaterialGrades()
        {
            var list = new List<MaterialGradeRow>();
            using (var conn = GetConnection())
            using (var cmd = conn.CreateCommand())
            {
                cmd.CommandText = @"
SELECT mg.CategoryCode, mc.Name AS CategoryName, mg.Grade, mg.UnifiedNumber
FROM MaterialGrades mg
LEFT JOIN MaterialCategories mc ON mc.Code = mg.CategoryCode
ORDER BY mg.Id";
                using (var reader = cmd.ExecuteReader())
                {
                    while (reader.Read())
                    {
                        list.Add(new MaterialGradeRow
                        {
                            CategoryCode = reader["CategoryCode"].ToString(),
                            CategoryName = reader["CategoryName"] == DBNull.Value ? "" : reader["CategoryName"].ToString(),
                            Grade = reader["Grade"] == DBNull.Value ? "" : reader["Grade"].ToString(),
                            UnifiedNumber = reader["UnifiedNumber"] == DBNull.Value ? "" : reader["UnifiedNumber"].ToString()
                        });
                    }
                }
            }
            return list;
        }

        /// <summary>读取全部填充金属牌号明细（联表带出类别名称），用于牌号反查</summary>
        public List<FillerGradeRow> GetAllFillerMetalGrades()
        {
            var list = new List<FillerGradeRow>();
            using (var conn = GetConnection())
            using (var cmd = conn.CreateCommand())
            {
                cmd.CommandText = @"
SELECT fg.CategoryCode, fc.Name AS CategoryName, fg.Model, fg.Grade
FROM FillerMetalGrades fg
LEFT JOIN FillerMetalCategories fc ON fc.Code = fg.CategoryCode
ORDER BY fg.Id";
                using (var reader = cmd.ExecuteReader())
                {
                    while (reader.Read())
                    {
                        list.Add(new FillerGradeRow
                        {
                            CategoryCode = reader["CategoryCode"].ToString(),
                            CategoryName = reader["CategoryName"] == DBNull.Value ? "" : reader["CategoryName"].ToString(),
                            Model = reader["Model"] == DBNull.Value ? "" : reader["Model"].ToString(),
                            Grade = reader["Grade"] == DBNull.Value ? "" : reader["Grade"].ToString()
                        });
                    }
                }
            }
            return list;
        }

        private List<KeyValuePair<string, string>> GetLookupTable(string tableName)
        {
            var list = new List<KeyValuePair<string, string>>();
            using (var conn = GetConnection())
            using (var cmd = conn.CreateCommand())
            {
                cmd.CommandText = $"SELECT Code, Name FROM {tableName} ORDER BY Id";
                using (var reader = cmd.ExecuteReader())
                {
                    while (reader.Read())
                    {
                        list.Add(new KeyValuePair<string, string>(reader["Code"].ToString(), reader["Name"].ToString()));
                    }
                }
            }
            return list;
        }

        #endregion

        private DateTime? ParseDate(object value)
        {
            if (value == null || value == DBNull.Value) return null;
            var s = value.ToString();
            if (string.IsNullOrEmpty(s)) return null;
            if (DateTime.TryParse(s, out var dt)) return dt;
            return null;
        }
    }
}
