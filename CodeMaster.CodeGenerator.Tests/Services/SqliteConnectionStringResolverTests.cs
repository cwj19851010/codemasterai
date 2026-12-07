using CodeMaster.Core.Configuration;

namespace CodeMaster.CodeGenerator.Tests.Services;

/// <summary>
/// SQLite 连接串相对路径解析：新约定是
/// <c>Data Source=..\..\Database\{库文件名}.db</c>，相对项目子目录解析，
/// 最终落在项目目录上一级的 Database 文件夹里（不再按项目名分目录）。
/// </summary>
public class SqliteConnectionStringResolverTests
{
    /// <summary>建一个 {base}/SampleProject/SampleProject.WebApi 结构，返回 WebApi 目录。</summary>
    private static string CreateProjectDirectory(string testName)
    {
        var baseDir = Path.Combine(CodeMasterTestPaths.Root, $"{testName}-{Guid.NewGuid():N}");
        var projectRoot = Path.Combine(baseDir, "SampleProject");
        var webApiDirectory = Path.Combine(projectRoot, "SampleProject.WebApi");
        Directory.CreateDirectory(webApiDirectory);
        return webApiDirectory;
    }

    [Fact]
    public void Resolve_RelativePathUnderDatabase_LandsNextToProjectDirectory()
    {
        var webApiDirectory = CreateProjectDirectory(nameof(Resolve_RelativePathUnderDatabase_LandsNextToProjectDirectory));
        var projectRoot = Path.GetDirectoryName(webApiDirectory)!;
        var baseDir = Path.GetDirectoryName(projectRoot)!;

        var resolved = SqliteConnectionStringResolver.Resolve(
            @"Data Source=..\..\Database\Erp.db",
            webApiDirectory);

        var expected = Path.GetFullPath(Path.Combine(baseDir, "Database", "Erp.db"));
        Assert.Equal("Data Source=" + expected, resolved);
        Assert.True(Directory.Exists(Path.GetDirectoryName(expected)), "库目录应当被自动创建");
    }

    [Fact]
    public void Resolve_SameRelativePath_IsStableFromBothProjectDirectories()
    {
        var webApiDirectory = CreateProjectDirectory(nameof(Resolve_SameRelativePath_IsStableFromBothProjectDirectories));
        var migratorDirectory = Path.Combine(Path.GetDirectoryName(webApiDirectory)!, "SampleProject.Migrator");
        Directory.CreateDirectory(migratorDirectory);

        const string connectionString = @"Data Source=..\..\Database\Erp.db";
        var fromWebApi = SqliteConnectionStringResolver.Resolve(connectionString, webApiDirectory);
        var fromMigrator = SqliteConnectionStringResolver.Resolve(connectionString, migratorDirectory);

        Assert.Equal(fromWebApi, fromMigrator);
    }

    [Fact]
    public void Resolve_OldPathWithProjectName_IsFlattenedToDatabaseFolder()
    {
        var webApiDirectory = CreateProjectDirectory(nameof(Resolve_OldPathWithProjectName_IsFlattenedToDatabaseFolder));
        var projectRoot = Path.GetDirectoryName(webApiDirectory)!;
        var baseDir = Path.GetDirectoryName(projectRoot)!;

        var resolved = SqliteConnectionStringResolver.Resolve(
            @"Data Source=..\..\Database\SampleProject\Erp.db",
            webApiDirectory);
        var platformResolved = SqliteConnectionStringResolver.ResolveForProject(
            @"Data Source=..\..\Database\SampleProject\Erp.db",
            projectRoot,
            "SampleProject");

        var expected = "Data Source=" + Path.GetFullPath(Path.Combine(baseDir, "Database", "Erp.db"));
        Assert.Equal(expected, resolved);
        Assert.Equal(expected, platformResolved);
    }

    [Fact]
    public void Resolve_AbsolutePath_IsLeftUntouched()
    {
        var webApiDirectory = CreateProjectDirectory(nameof(Resolve_AbsolutePath_IsLeftUntouched));
        var absolute = Path.Combine(webApiDirectory, "local.db");
        var connectionString = $"Data Source={absolute}";

        var resolved = SqliteConnectionStringResolver.Resolve(connectionString, webApiDirectory);

        Assert.Equal(connectionString, resolved);
    }

    [Fact]
    public void Resolve_BareFileName_PrefersExistingLegacyMigratorFile()
    {
        var webApiDirectory = CreateProjectDirectory(nameof(Resolve_BareFileName_PrefersExistingLegacyMigratorFile));
        var projectRoot = Path.GetDirectoryName(webApiDirectory)!;
        var legacyDirectory = Path.Combine(projectRoot, "SampleProject.Migrator");
        Directory.CreateDirectory(legacyDirectory);
        var legacyFile = Path.Combine(legacyDirectory, "Erp.db");
        File.WriteAllText(legacyFile, string.Empty);

        var resolved = SqliteConnectionStringResolver.Resolve("Data Source=Erp.db", webApiDirectory);

        Assert.Equal("Data Source=" + legacyFile, resolved);
    }

    [Fact]
    public void Resolve_BareFileName_WithoutLegacyFile_FallsBackToDatabaseFolder()
    {
        var webApiDirectory = CreateProjectDirectory(nameof(Resolve_BareFileName_WithoutLegacyFile_FallsBackToDatabaseFolder));
        var baseDir = Path.GetDirectoryName(Path.GetDirectoryName(webApiDirectory)!)!;

        var resolved = SqliteConnectionStringResolver.Resolve("Data Source=Erp.db", webApiDirectory);

        var expected = Path.GetFullPath(Path.Combine(baseDir, "Database", "Erp.db"));
        Assert.Equal("Data Source=" + expected, resolved);
    }

    [Fact]
    public void Resolve_NonSqliteConnectionString_IsLeftUntouched()
    {
        const string connectionString = "Host=127.0.0.1;Port=5432;Database=CodeMasterDB;Username=postgres;Password=postgres";
        var webApiDirectory = CreateProjectDirectory(nameof(Resolve_NonSqliteConnectionString_IsLeftUntouched));

        Assert.Equal(connectionString, SqliteConnectionStringResolver.Resolve(connectionString, webApiDirectory));
    }

    [Fact]
    public void BuildRelativeConnectionString_ProducesPathRelativeToProjectDirectory()
    {
        var connectionString = SqliteConnectionStringResolver.BuildRelativeConnectionString("Erp");

        Assert.Equal(@"Data Source=..\..\Database\Erp.db", connectionString);
        Assert.Equal(@"..\..\Database\Erp.db", SqliteConnectionStringResolver.TryGetDataSource(connectionString));
    }

    [Fact]
    public void BuildAbsolutePath_PlacesFileNextToProjectDirectory()
    {
        var projectRoot = Path.Combine(CodeMasterTestPaths.Root, "BuildAbsolutePath", "SampleProject");

        var absolute = SqliteConnectionStringResolver.BuildAbsolutePath(projectRoot, "Erp.db");

        var expected = Path.GetFullPath(Path.Combine(CodeMasterTestPaths.Root, "BuildAbsolutePath", "Database", "Erp.db"));
        Assert.Equal(expected, absolute);
    }

    [Fact]
    public void FindProjectDirectory_WalksUpToTheDirectoryWithCsproj()
    {
        var webApiDirectory = CreateProjectDirectory(nameof(FindProjectDirectory_WalksUpToTheDirectoryWithCsproj));
        File.WriteAllText(Path.Combine(webApiDirectory, "SampleProject.WebApi.csproj"), "<Project />");
        var binDirectory = Path.Combine(webApiDirectory, "bin", "Debug", "net10.0");
        Directory.CreateDirectory(binDirectory);

        var found = SqliteConnectionStringResolver.FindProjectDirectory(binDirectory);

        Assert.Equal(Path.GetFullPath(webApiDirectory), found);
    }

    [Fact]
    public void RuntimeResolver_And_PlatformResolver_AgreeOnTheSameFile()
    {
        var webApiDirectory = CreateProjectDirectory(nameof(RuntimeResolver_And_PlatformResolver_AgreeOnTheSameFile));
        var projectRoot = Path.GetDirectoryName(webApiDirectory)!;

        var connectionString = SqliteConnectionStringResolver.BuildRelativeConnectionString("Erp");
        var runtimePath = SqliteConnectionStringResolver.Resolve(connectionString, webApiDirectory);
        var platformPath = SqliteConnectionStringResolver.ResolveForProject(connectionString, projectRoot, "SampleProject");

        Assert.Equal(platformPath, runtimePath);
    }

    [Fact]
    public void ResolveForProject_MapsRelativePathToCanonicalAbsolutePath()
    {
        var baseDir = Path.Combine(CodeMasterTestPaths.Root, $"ResolveForProject-{Guid.NewGuid():N}");
        var projectRoot = Path.Combine(baseDir, "SampleProject");
        Directory.CreateDirectory(projectRoot);

        var resolved = SqliteConnectionStringResolver.ResolveForProject(
            @"Data Source=..\..\Database\Erp.db",
            projectRoot,
            "SampleProject");

        var expected = Path.GetFullPath(Path.Combine(baseDir, "Database", "Erp.db"));
        Assert.Equal("Data Source=" + expected, resolved);
        Assert.True(Directory.Exists(Path.GetDirectoryName(expected)));
    }

    [Fact]
    public void ResolveForProject_KeepsLegacyMigratorFileForBareFileName()
    {
        var baseDir = Path.Combine(CodeMasterTestPaths.Root, $"ResolveForProjectLegacy-{Guid.NewGuid():N}");
        var projectRoot = Path.Combine(baseDir, "SampleProject");
        var migratorDirectory = Path.Combine(projectRoot, "SampleProject.Migrator");
        Directory.CreateDirectory(migratorDirectory);
        var legacyFile = Path.Combine(migratorDirectory, "Erp.db");
        File.WriteAllText(legacyFile, string.Empty);

        var resolved = SqliteConnectionStringResolver.ResolveForProject(
            "Data Source=Erp.db",
            projectRoot,
            "SampleProject");

        Assert.Equal("Data Source=" + legacyFile, resolved);
    }
}
