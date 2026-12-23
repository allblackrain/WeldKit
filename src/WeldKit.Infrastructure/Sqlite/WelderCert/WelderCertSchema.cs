using Microsoft.Data.Sqlite;

namespace WeldKit.Infrastructure.Sqlite.WelderCert
{
    /// <summary>
    /// 焊工资格库结构（TSG Z6002—2026）：13 张表的建表脚本，
    /// 复刻自原项目 <c>DatabaseService.CreateTables()</c>（每一条 CREATE TABLE 一字未改）。
    /// </summary>
    public static class WelderCertSchema
    {
        /// <summary>建表 + 基础数据种子。幂等，可重复调用。</summary>
        public static void Initialize(string dbPath)
        {
            SqliteDatabasePaths.EnsureDbFile(dbPath);
            using (var conn = new SqliteConnection(new SqliteConnectionStringBuilder
            {
                DataSource = dbPath,
                DefaultTimeout = 30,
                Pooling = false
            }.ToString()))
            {
                conn.Open();
                CreateTables(conn);
                WelderCertSeed.InsertSeedData(conn);
            }
        }

        /// <summary>建表（对应原版 CreateTables）。</summary>
        private static void CreateTables(SqliteConnection conn)
        {
            using (var cmd = conn.CreateCommand())
            {
                cmd.CommandText = @"
CREATE TABLE IF NOT EXISTS Welders (
    Id INTEGER PRIMARY KEY AUTOINCREMENT,
    EmployeeNo TEXT,
    Name TEXT NOT NULL,
    Gender TEXT,
    IdCard TEXT,
    Phone TEXT,
    Company TEXT,
    Department TEXT,
    BirthDate TEXT,
    HireDate TEXT,
    CertificateNo TEXT,
    CertIssueDate TEXT,
    CertExpireDate TEXT,
    Status TEXT DEFAULT '在职',
    Remark TEXT,
    CreateTime TEXT DEFAULT (datetime('now','localtime'))
);

CREATE TABLE IF NOT EXISTS WeldingQualifications (
    Id INTEGER PRIMARY KEY AUTOINCREMENT,
    WelderId INTEGER NOT NULL,
    WelderName TEXT,
    ProjectCode TEXT,
    WeldMethod TEXT,
    OperatorType TEXT,
    MaterialCategory TEXT,
    TestPiecePosition TEXT,
    Backing TEXT,
    WeldMetalThickness TEXT,
    OuterDiameter TEXT,
    FillerMetalCategory TEXT,
    WeldingProcessFactor TEXT,
    StackType TEXT,
    StackThickness TEXT,
    ExamDate TEXT,
    CertIssueDate TEXT,
    CertExpireDate TEXT,
    ExamResult TEXT,
    ExamInstitution TEXT,
    CertificateNo TEXT,
    Remark TEXT,
    CreateTime TEXT DEFAULT (datetime('now','localtime')),
    FOREIGN KEY (WelderId) REFERENCES Welders(Id)
);

CREATE TABLE IF NOT EXISTS WeldMethods (
    Id INTEGER PRIMARY KEY AUTOINCREMENT,
    Code TEXT NOT NULL,
    Name TEXT NOT NULL
);

CREATE TABLE IF NOT EXISTS MaterialCategories (
    Id INTEGER PRIMARY KEY AUTOINCREMENT,
    Code TEXT NOT NULL,
    Name TEXT NOT NULL,
    Species TEXT,
    Examples TEXT
);

CREATE TABLE IF NOT EXISTS TestPiecePositions (
    Id INTEGER PRIMARY KEY AUTOINCREMENT,
    Code TEXT NOT NULL,
    Name TEXT NOT NULL,
    Category TEXT
);

CREATE TABLE IF NOT EXISTS FillerMetalCategories (
    Id INTEGER PRIMARY KEY AUTOINCREMENT,
    Code TEXT NOT NULL,
    Name TEXT NOT NULL,
    Species TEXT,
    Examples TEXT,
    ApplicableRange TEXT,
    StandardNo TEXT
);

CREATE TABLE IF NOT EXISTS WeldingProcessFactors (
    Id INTEGER PRIMARY KEY AUTOINCREMENT,
    Code TEXT NOT NULL,
    Name TEXT NOT NULL,
    AutomationLevel TEXT
);

-- 母材牌号明细表（表A-2 展开为每行一个牌号；不锈钢同时记录牌号与统一数字代号）
CREATE TABLE IF NOT EXISTS MaterialGrades (
    Id INTEGER PRIMARY KEY AUTOINCREMENT,
    CategoryCode TEXT NOT NULL,                 -- 对应 MaterialCategories.Code
    Grade TEXT NOT NULL,                        -- 牌号（如 06Cr19Ni10）
    UnifiedNumber TEXT,                         -- 统一数字代号（如 S30408），可空
    UNIQUE(CategoryCode, Grade, UnifiedNumber)
);

-- 填充金属牌号明细表（表A-3 展开；一列型号、一列牌号）
CREATE TABLE IF NOT EXISTS FillerMetalGrades (
    Id INTEGER PRIMARY KEY AUTOINCREMENT,
    CategoryCode TEXT NOT NULL,                 -- 对应 FillerMetalCategories.Code
    Model TEXT,                                 -- 型号（如 EXX03）
    Grade TEXT,                                 -- 牌号（如 E4315），可空
    UNIQUE(CategoryCode, Model, Grade)
);
-- 原版还有 PositionCoverage / MaterialCoverage / ThicknessCoverage / DiameterCoverage 四张
-- 「覆盖规则表」，两版都是 0 行（预留未用），2026-11-26 连同读取代码一并删除：
-- 覆盖判定实际走 Domain/WelderCert/Rules/CoverageRuleService.cs（按 TSG Z6002 条文硬编码）。
";
                cmd.ExecuteNonQuery();
            }
        }
    }
}
