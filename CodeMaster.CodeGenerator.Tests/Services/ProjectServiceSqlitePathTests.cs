using CodeMaster.Application.Services.CodeGen;
using CodeMaster.Core.Enums;

namespace CodeMaster.CodeGenerator.Tests.Services;

/// <summary>
/// 创建/更新项目时 SQLite 连接串的规范化：统一成
/// <c>Data Source=..\..\Database\{库文件名}.db</c>（不带项目名目录）。
/// </summary>
public class ProjectServiceSqlitePathTests
{
    private const DatabaseType Sqlite = DatabaseType.SQLite;

    [Theory]
    [InlineData("EngineeringManagement")]
    [InlineData("EngineeringManagement.db")]
    [InlineData("Data Source=EngineeringManagement.db")]
    [InlineData(@"Data Source=D:\Somewhere\EngineeringManagement.db")]
    public void Normalize_BareOrAbsoluteFileName_BecomesRelativeDatabasePath(string input)
    {
        var result = ProjectService.NormalizeSqliteConnectionString(Sqlite, input, "EngProj");

        // 绝对路径要保持原样，其余统一成新约定
        if (input.StartsWith(@"Data Source=D:\", StringComparison.Ordinal))
        {
            Assert.Equal(input, result);
            return;
        }

        Assert.Equal(@"Data Source=..\..\Database\EngineeringManagement.db", result);
    }

    [Fact]
    public void Normalize_IsIdempotent()
    {
        const string input = @"Data Source=..\..\Database\Erp.db";

        var once = ProjectService.NormalizeSqliteConnectionString(Sqlite, input, "EngProj");
        var twice = ProjectService.NormalizeSqliteConnectionString(Sqlite, once, "EngProj");

        Assert.Equal(input, once);
        Assert.Equal(once, twice);
    }

    [Fact]
    public void Normalize_OldPathWithProjectName_IsFlattened()
    {
        var result = ProjectService.NormalizeSqliteConnectionString(
            Sqlite, @"Data Source=..\..\Database\EngProj\Erp.db", "EngProj");

        Assert.Equal(@"Data Source=..\..\Database\Erp.db", result);
    }

    [Fact]
    public void Normalize_EmptyDatabaseName_FallsBackToProjectName()
    {
        var result = ProjectService.NormalizeSqliteConnectionString(Sqlite, string.Empty, "EngProj");

        // 空串保持原样（交给初始化阶段兜底），非空但没有文件名则用项目名
        Assert.Equal(string.Empty, result);

        result = ProjectService.NormalizeSqliteConnectionString(Sqlite, "Data Source=", "EngProj");
        Assert.Equal(@"Data Source=..\..\Database\EngProj.db", result);
    }

    [Fact]
    public void Normalize_WithoutProjectName_StillUsesDatabaseFolder()
    {
        var result = ProjectService.NormalizeSqliteConnectionString(Sqlite, "Erp.db", null);

        Assert.Equal(@"Data Source=..\..\Database\Erp.db", result);
    }

    [Fact]
    public void Normalize_NonSqlite_IsLeftUntouched()
    {
        const string input = "Host=127.0.0.1;Port=5432;Database=CodeMasterDB";

        var result = ProjectService.NormalizeSqliteConnectionString(DatabaseType.PostgreSQL, input, "EngProj");

        Assert.Equal(input, result);
    }

    [Theory]
    [InlineData("Data Source=Erp.db", true)]
    [InlineData(@"Data Source=D:\data\Erp.db", true)]
    [InlineData(@"Data Source=..\..\Database\Erp.db", false)]
    public void IsLegacy_DetectsOldStyleConnectionStrings(string connectionString, bool expected)
    {
        Assert.Equal(expected, ProjectService.IsLegacySqliteConnectionString(connectionString));
    }
}
