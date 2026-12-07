using System.Text.RegularExpressions;
using CodeMaster.Core.Configuration;
using CodeMaster.Core.Enums;
using CodeMaster.Domain.Entities.CodeGen;
using CodeMaster.Infrastructure.Persistence.SqlSugar;
using SqlSugar;

namespace CodeMaster.Application.Services.CodeGen;

/// <summary>
/// 清理生成项目自己数据库里的业务菜单。项目菜单的目录节点带 <c>cm-module:{moduleId}</c> 标记，
/// 页面与按钮是它的子树；重置后这些菜单的元数据已经没了，留在生成库里就是死菜单。
/// </summary>
/// <remarks>
/// 只删业务菜单树和角色-菜单关联，框架菜单（系统管理 / 监控）与业务数据表一律不动。
/// 生成库连不上时不抛错，而是把原因写进 <see cref="MenuResetResult.Message"/> 让主流程继续。
/// </remarks>
public static class GeneratedProjectMenuResetter
{
    private const string ModuleMarker = "cm-module:";
    private const int BatchSize = 200;

    public sealed record MenuResetResult(
        int DeletedMenus,
        int DeletedRoleMenuLinks,
        string? Message = null);

    public sealed class MenuRow
    {
        public long Id { get; set; }
        public long? ParentId { get; set; }
        public string? Remark { get; set; }
    }

    /// <summary>执行清理；任何异常都转成 <see cref="MenuResetResult.Message"/>，不影响元数据重置。</summary>
    public static MenuResetResult Reset(Project project)
    {
        try
        {
            var connectionString = ResolveConnectionString(project);
            if (string.IsNullOrWhiteSpace(connectionString))
                return new MenuResetResult(0, 0, "项目没有数据库连接串，跳过菜单清理");

            if (project.DatabaseType == DatabaseType.SQLite &&
                !File.Exists(ExtractDataSource(connectionString)))
            {
                return new MenuResetResult(0, 0, "生成项目的数据库文件不存在，跳过菜单清理");
            }

            var dbType = ToDbType(project.DatabaseType);
            using var db = new SqlSugarClient(new ConnectionConfig
            {
                ConnectionString = connectionString,
                DbType = dbType,
                IsAutoCloseConnection = true,
                InitKeyType = InitKeyType.Attribute,
                ConfigureExternalServices = SqlSugarSetup.GetConfigureExternalServices(dbType)
            });

            if (!db.DbMaintenance.IsAnyTable("sys_menus", false))
                return new MenuResetResult(0, 0, "生成项目的数据库里没有 sys_menus 表，跳过菜单清理");

            var rows = db.Ado.SqlQuery<MenuRow>(
                "SELECT id, parent_id, remark FROM sys_menus");
            if (rows.Count == 0)
                return new MenuResetResult(0, 0);

            var ids = CollectBusinessMenuIds(rows);
            if (ids.Count == 0)
                return new MenuResetResult(0, 0);

            var deletedLinks = 0;
            if (db.DbMaintenance.IsAnyTable("sys_role_menus", false))
            {
                foreach (var batch in ids.Chunk(BatchSize))
                    deletedLinks += db.Ado.ExecuteCommand(BuildDelete("sys_role_menus", "menu_id", batch), Parameters(batch));
            }

            var deletedMenus = 0;
            foreach (var batch in ids.Chunk(BatchSize))
                deletedMenus += db.Ado.ExecuteCommand(BuildDelete("sys_menus", "id", batch), Parameters(batch));

            return new MenuResetResult(deletedMenus, deletedLinks);
        }
        catch (Exception ex)
        {
            return new MenuResetResult(0, 0, $"菜单清理失败：{ex.Message}");
        }
    }

    /// <summary>取 cm-module 根节点及其整棵子树；不做递归 SQL，四个数据库都通用。</summary>
    internal static HashSet<long> CollectBusinessMenuIds(IReadOnlyList<MenuRow> rows)
    {
        var children = new Dictionary<long, List<long>>();
        foreach (var row in rows)
        {
            if (row.ParentId is not { } parentId)
                continue;
            if (!children.TryGetValue(parentId, out var list))
                children[parentId] = list = new List<long>();
            list.Add(row.Id);
        }

        var ids = new HashSet<long>();
        var queue = new Queue<long>(rows
            .Where(row => row.Remark?.StartsWith(ModuleMarker, StringComparison.OrdinalIgnoreCase) == true)
            .Select(row => row.Id));

        while (queue.Count > 0)
        {
            var id = queue.Dequeue();
            if (!ids.Add(id))
                continue;
            if (children.TryGetValue(id, out var childIds))
            {
                foreach (var childId in childIds)
                    queue.Enqueue(childId);
            }
        }

        return ids;
    }

    private static string BuildDelete(string table, string column, IReadOnlyList<long> ids) =>
        $"DELETE FROM {table} WHERE {column} IN ({string.Join(", ", ids.Select((_, index) => $"@id{index}"))})";

    private static SugarParameter[] Parameters(IReadOnlyList<long> ids) =>
        ids.Select((id, index) => new SugarParameter($"@id{index}", id)).ToArray();

    private static DbType ToDbType(DatabaseType databaseType) => databaseType switch
    {
        DatabaseType.MySQL => DbType.MySql,
        DatabaseType.SqlServer => DbType.SqlServer,
        DatabaseType.PostgreSQL => DbType.PostgreSQL,
        DatabaseType.SQLite => DbType.Sqlite,
        DatabaseType.Oracle => DbType.Oracle,
        _ => throw new NotSupportedException($"Unsupported database type: {databaseType}")
    };

    private static string ResolveConnectionString(Project project)
    {
        var connectionString = project.ConnectionString ?? string.Empty;
        if (project.DatabaseType != DatabaseType.SQLite)
            return connectionString;

        var projectPath = project.ProjectPath ?? string.Empty;
        if (!string.IsNullOrWhiteSpace(project.ProjectName) &&
            !projectPath.EndsWith(project.ProjectName, StringComparison.OrdinalIgnoreCase))
        {
            projectPath = Path.Combine(projectPath, project.ProjectName);
        }

        return ProjectService.ResolveSqliteConnectionString(
            connectionString, projectPath, project.ProjectName);
    }

    private static string ExtractDataSource(string connectionString)
    {
        var match = Regex.Match(connectionString, @"Data Source\s*=\s*([^;]+)", RegexOptions.IgnoreCase);
        return match.Success ? match.Groups[1].Value.Trim().Trim('"') : string.Empty;
    }
}
