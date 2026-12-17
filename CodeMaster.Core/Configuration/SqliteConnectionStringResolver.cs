using System.Text.RegularExpressions;

namespace CodeMaster.Core.Configuration;

/// <summary>
/// SQLite 连接串里相对路径的解析规则。
///
/// 生成项目采用下面这条约定：
/// <code>Data Source=..\Database\{数据库名}.db</code>
/// 它相对的是 <b>项目子目录</b>（<c>{项目}.WebApi</c> / <c>{项目}.Migrator</c>），
/// 所以库文件最终落在 <b>项目目录内部</b> 的 <c>Database\</c> 里（与两个子目录同级），
/// 不再按项目名分目录，也不会落到项目目录的上一级。
///
/// 之所以要显式解析，而不是依赖进程工作目录：<c>dotnet run</c> 不会把工作目录切到
/// 项目目录，`--no-launch-profile`、`dotnet exec`、发布后直接跑 exe 更是各不相同。
/// WebApi 与 Migrator 若各自按工作目录解析同一个相对路径，就会落到两个库文件上
/// （「迁移建了一个库、服务连了另一个库」）。按项目目录解析后两端必然一致。
///
/// 注意：两个子项目目录同层，所以这条相对路径对 WebApi 与 Migrator 都成立；
/// 即便没有本解析器（老模板），只要工作目录是项目目录，结果也一样。
/// 历史项目库在上一级 Database 目录，本解析器仍会把它们压平到项目内的 Database 目录。
/// </summary>
public static class SqliteConnectionStringResolver
{
    /// <summary>库文件所在的目录名（与项目目录同级）。</summary>
    public const string DatabaseFolderName = "Database";

    /// <summary>库文件默认扩展名。</summary>
    public const string DefaultExtension = ".db";

    private static readonly Regex DataSourceRegex =
        new(@"Data\s*Source\s*=\s*([^;]+)", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private static readonly object AnchorCacheLock = new();
    private static string? _cachedAnchor;
    private static bool _anchorResolved;

    /// <summary>
    /// 取连接串里的 Data Source 值（去引号、去空白）。取不到返回 null。
    /// </summary>
    public static string? TryGetDataSource(string? connectionString)
    {
        if (string.IsNullOrWhiteSpace(connectionString))
            return null;

        var match = DataSourceRegex.Match(connectionString);
        if (!match.Success)
            return null;

        var value = match.Groups[1].Value.Trim().Trim('"').Trim();
        return string.IsNullOrWhiteSpace(value) ? null : value;
    }

    /// <summary>
    /// 把连接串里的相对 Data Source 解析成绝对路径；其它情况原样返回。
    /// </summary>
    /// <param name="connectionString">原始连接串。</param>
    /// <param name="anchorDirectory">
    /// 相对路径的基准目录（项目子目录，如 <c>Xxx.WebApi</c>）。
    /// 为 null 时从 <see cref="AppContext.BaseDirectory"/> 向上找最近的含 *.csproj 的目录。
    /// </param>
    public static string Resolve(string? connectionString, string? anchorDirectory = null)
    {
        if (string.IsNullOrWhiteSpace(connectionString))
            return connectionString ?? string.Empty;

        var dataSource = TryGetDataSource(connectionString);
        if (dataSource is null || IsSelfContained(dataSource))
            return connectionString;

        var resolved = ResolveDataSource(dataSource, anchorDirectory);
        if (string.Equals(resolved, dataSource, StringComparison.Ordinal))
            return connectionString;

        return DataSourceRegex.Replace(connectionString, _ => "Data Source=" + resolved);
    }

    /// <summary>
    /// 解析单个 Data Source 值。
    ///
    /// <list type="bullet">
    /// <item>绝对路径、<c>:memory:</c>、<c>file:</c> 原样返回。</item>
    /// <item>带目录的相对路径 → 相对项目子目录解析；若路径里带 <c>Database</c> 段，
    /// 一律折算成项目内的 <c>Database\{库文件名}</c>（兼容早期「上一级 Database」及带项目名子目录的写法）。</item>
    /// <item>裸文件名 → 兼容老项目：<c>{项目}.Migrator</c> 下已有该文件就用它，否则落到 Database 目录。</item>
    /// </list>
    /// </summary>
    public static string ResolveDataSource(string dataSource, string? anchorDirectory = null)
    {
        if (string.IsNullOrWhiteSpace(dataSource) || IsSelfContained(dataSource))
            return dataSource;

        var anchor = string.IsNullOrWhiteSpace(anchorDirectory)
            ? FindProjectDirectory() ?? Directory.GetCurrentDirectory()
            : Path.GetFullPath(anchorDirectory);

        if (HasDirectory(dataSource))
        {
            // 早期约定是「上一级 Database\{项目名}\{库}.db」，现在统一压平到「项目内 Database\{库}.db」；
            // 运行时与平台侧都按文件名定位，避免同一个项目出现两个库文件。
            // anchor 是项目子目录（{项目}.WebApi / {项目}.Migrator），上一级即项目根目录。
            if (IsUnderDatabaseFolder(dataSource))
            {
                var canonical = Path.GetFullPath(Path.Combine(
                    anchor, "..", DatabaseFolderName, Path.GetFileName(dataSource)));
                return EnsureDirectory(canonical);
            }

            return EnsureDirectory(Path.GetFullPath(Path.Combine(anchor, dataSource)));
        }

        // 裸文件名：老项目把库放在 {项目}\{项目}.Migrator 下
        var projectName = ResolveProjectName(anchor);
        if (projectName is not null)
        {
            var legacyPath = Path.Combine(anchor, "..", projectName + ".Migrator", dataSource);
            if (File.Exists(legacyPath))
                return Path.GetFullPath(legacyPath);

            // anchor 是项目子目录，上一级即项目根目录。
            return EnsureDirectory(Path.GetFullPath(BuildAbsolutePath(Path.Combine(anchor, ".."), dataSource)));
        }

        return Path.GetFullPath(dataSource);
    }

    /// <summary>
    /// 按新约定拼出绝对路径：<c>{项目根}\Database\{库文件名}</c>（库在项目目录内部）。
    /// </summary>
    /// <param name="projectRoot">项目根目录（含 .sln 的那一层）。</param>
    public static string BuildAbsolutePath(string projectRoot, string databaseFileName)
    {
        return Path.Combine(Path.GetFullPath(projectRoot), DatabaseFolderName, EnsureExtension(databaseFileName));
    }

    /// <summary>
    /// 按新约定拼出相对连接串：<c>Data Source=..\Database\{库文件名}</c>。
    /// （相对项目子目录，因此从 WebApi / Migrator 目录出发都指向项目内 Database 里的同一个文件）
    /// </summary>
    public static string BuildRelativeConnectionString(string databaseFileName)
    {
        var relative = Path.Combine(
            "..",
            DatabaseFolderName,
            EnsureExtension(databaseFileName));
        return "Data Source=" + relative;
    }

    /// <summary>
    /// 新约定的库文件所在目录（绝对路径），用于提前建目录。
    /// </summary>
    public static string GetDatabaseDirectory(string projectRoot)
    {
        return Path.Combine(Path.GetFullPath(projectRoot), DatabaseFolderName);
    }

    /// <summary>
    /// 按项目根目录把连接串里的相对路径换算成新约定的绝对路径。
    ///
    /// 平台侧（SqlSugar 连目标库）知道项目根目录，直接算规范位置，不依赖连接串里
    /// 写了几层 <c>..</c>，避免「同一项目两个库文件」。
    /// </summary>
    /// <param name="projectName">仅用于识别老项目 <c>{项目}.Migrator</c> 下已有的库文件。</param>
    public static string ResolveForProject(string? connectionString, string projectRoot, string? projectName = null)
    {
        if (string.IsNullOrWhiteSpace(connectionString) || string.IsNullOrWhiteSpace(projectRoot))
            return connectionString ?? string.Empty;

        var dataSource = TryGetDataSource(connectionString);
        if (dataSource is null || IsSelfContained(dataSource))
            return connectionString;

        // 只有老写法（裸文件名）才回退到 {项目}.Migrator 下的旧文件；
        // 已经是 Database 下的路径就一律压平到 Database\{库文件名}。
        if (!HasDirectory(dataSource) && !string.IsNullOrWhiteSpace(projectName))
        {
            var legacyPath = Path.Combine(projectRoot, projectName + ".Migrator", Path.GetFileName(dataSource));
            if (File.Exists(legacyPath))
                return DataSourceRegex.Replace(connectionString, _ => "Data Source=" + Path.GetFullPath(legacyPath));
        }

        var absolute = EnsureDirectory(BuildAbsolutePath(projectRoot, Path.GetFileName(dataSource)));
        return DataSourceRegex.Replace(connectionString, _ => "Data Source=" + absolute);
    }

    /// <summary>
    /// 从启动目录向上找最近的、含 *.csproj 的目录（即项目子目录）。找不到返回 null。
    /// </summary>
    public static string? FindProjectDirectory(string? startDirectory = null)
    {
        if (string.IsNullOrWhiteSpace(startDirectory))
        {
            lock (AnchorCacheLock)
            {
                if (_anchorResolved)
                    return _cachedAnchor;
            }
        }

        var directory = new DirectoryInfo(Path.GetFullPath(startDirectory ?? AppContext.BaseDirectory));
        string? found = null;
        for (var depth = 0; directory is not null && depth < 8; depth++, directory = directory.Parent)
        {
            if (directory.EnumerateFiles("*.csproj").Any())
            {
                found = directory.FullName;
                break;
            }
        }

        if (string.IsNullOrWhiteSpace(startDirectory))
        {
            lock (AnchorCacheLock)
            {
                _cachedAnchor = found;
                _anchorResolved = true;
            }
        }

        return found;
    }

    /// <summary>
    /// 项目名 = 项目根目录的目录名（项目子目录的上一级）。仅用于老项目库文件兼容。
    /// </summary>
    private static string? ResolveProjectName(string anchorDirectory)
    {
        var parent = Directory.GetParent(Path.GetFullPath(anchorDirectory));
        return parent?.Name;
    }

    private static bool IsSelfContained(string dataSource) =>
        Path.IsPathRooted(dataSource)
        || string.Equals(dataSource, ":memory:", StringComparison.OrdinalIgnoreCase)
        || dataSource.StartsWith("file:", StringComparison.OrdinalIgnoreCase);

    private static bool HasDirectory(string dataSource) =>
        dataSource.Contains('\\') || dataSource.Contains('/');

    private static bool IsUnderDatabaseFolder(string dataSource) =>
        dataSource.Split('\\', '/').Any(p => string.Equals(p, DatabaseFolderName, StringComparison.OrdinalIgnoreCase));

    private static string EnsureExtension(string databaseFileName)
    {
        var name = databaseFileName.Trim().Trim('"').Trim();
        if (string.IsNullOrWhiteSpace(name))
            return name;

        return Path.HasExtension(name) ? name : name + DefaultExtension;
    }

    /// <summary>
    /// SQLite 只创建库文件、不创建上级目录，目录不存在会报
    /// "unable to open database file"，所以这里顺手把目录建出来。
    /// </summary>
    private static string EnsureDirectory(string absolutePath)
    {
        var directory = Path.GetDirectoryName(absolutePath);
        if (!string.IsNullOrWhiteSpace(directory))
            Directory.CreateDirectory(directory);

        return absolutePath;
    }
}
