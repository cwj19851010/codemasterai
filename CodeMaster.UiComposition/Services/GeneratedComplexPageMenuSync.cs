using CodeMaster.Application.Dtos.CodeGen;
using CodeMaster.Core.Enums;
using CodeMaster.Domain.Entities.CodeGen;
using CodeMaster.Domain.Entities.System;
using CodeMaster.Infrastructure.Persistence.SqlSugar;
using System.Text.RegularExpressions;
using SqlSugar;
using Yitter.IdGenerator;

namespace CodeMaster.Application.Services.CodeGen;

/// <summary>
/// 把平台的复杂页面定义写进生成项目自己的 <c>sys_menus</c>。
/// </summary>
/// <remarks>
/// 只负责菜单，不负责 Vue 文件（那是 <see cref="ComplexPageGenerationService"/> 的事）。
/// 目录节点正常由实体菜单同步按 <c>cm-module:{moduleId}</c> 建好；但一键生成并不会
/// 调用那一步，所以目录缺失时这里按模块元数据补建一个，保证页面生成完就能在侧边栏看到。
/// 页面菜单用 <c>cm-page:{pageId}</c> 标记，改名或改路由后仍能认回同一条菜单。
/// </remarks>
public static class GeneratedComplexPageMenuSync
{
    public sealed record MenuSyncResult(bool Success, string? Message = null)
    {
        public static MenuSyncResult Skipped(string reason) => new(false, reason);
    }

    public static async Task<MenuSyncResult> SyncAsync(
        Project project,
        ProjectModule module,
        ProjectPageDto page)
    {
        try
        {
            return await SyncCoreAsync(project, module, page);
        }
        catch (Exception ex)
        {
            // Menus are metadata on top of a generated page. A generated database that is
            // missing, locked or misconfigured must not turn a successful page generation
            // into a failure; the caller falls back to the static router entry.
            return MenuSyncResult.Skipped($"复杂页面菜单同步失败：{ex.Message}");
        }
    }

    private static async Task<MenuSyncResult> SyncCoreAsync(
        Project project,
        ProjectModule module,
        ProjectPageDto page)
    {
        var connectionString = ResolveConnectionString(project);
        if (string.IsNullOrWhiteSpace(connectionString))
            return MenuSyncResult.Skipped("项目没有数据库连接串，跳过复杂页面菜单同步");

        if (project.DatabaseType == DatabaseType.SQLite &&
            !File.Exists(ExtractDataSource(connectionString)))
            return MenuSyncResult.Skipped("生成项目的数据库文件不存在，跳过复杂页面菜单同步");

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
            return MenuSyncResult.Skipped("生成项目的数据库里没有 sys_menus 表，跳过复杂页面菜单同步");

        var modulePath = CodeGenNaming.ToPathSegment(module.ModuleName);
        var pageSegment = ResolvePageSegment(page.RoutePath, page.PageKey);
        if (string.IsNullOrWhiteSpace(modulePath) || string.IsNullOrWhiteSpace(pageSegment))
            return MenuSyncResult.Skipped("无法解析页面路由，跳过复杂页面菜单同步");

        var directoryRemark = ProjectModuleMenuPolicy.BuildRemark(module.Id);
        var directory = await db.Queryable<SysMenu>()
            .Where(menu => menu.ParentId == null && menu.MenuType == "M" && menu.Remark == directoryRemark)
            .FirstAsync();
        directory ??= await EnsureDirectoryMenuAsync(db, module, modulePath);

        var pageRemark = ProjectModuleMenuPolicy.BuildComplexPageRemark(page.Id);
        var menu = await db.Queryable<SysMenu>()
            .Where(item => item.Remark == pageRemark)
            .FirstAsync();
        if (menu == null)
        {
            var candidates = await db.Queryable<SysMenu>()
                .Where(item => item.ParentId == directory.Id && item.MenuType == "C")
                .ToListAsync();
            menu = candidates.FirstOrDefault(item =>
                string.Equals(item.Path, pageSegment, StringComparison.OrdinalIgnoreCase) ||
                string.Equals(item.Remark, pageRemark, StringComparison.OrdinalIgnoreCase));
        }

        // Generated projects resolve the route title from TitleKey, and complex pages have
        // no lang-text row like entities do. Use the display name so the sidebar does not
        // show a raw page key; fall back to the camel-cased key only when the name is blank.
        var titleKey = string.IsNullOrWhiteSpace(page.PageName)
            ? ToCamelCase(page.PageKey)
            : page.PageName;
        var component = $"{modulePath}/{pageSegment}/index";
        var permission = $"{modulePath}:{pageSegment}:view";

        if (menu == null)
        {
            menu = new SysMenu
            {
                Id = YitIdHelper.NextId(),
                MenuName = string.IsNullOrWhiteSpace(page.PageName) ? page.PageKey : page.PageName,
                TitleKey = titleKey,
                ParentId = directory.Id,
                OrderNum = page.OrderNum,
                Path = pageSegment,
                Component = component,
                Query = string.Empty,
                MenuType = "C",
                Visible = true,
                Status = 0,
                Icon = string.IsNullOrWhiteSpace(page.Icon) ? "Document" : page.Icon,
                Perms = permission,
                Remark = pageRemark,
                CreateBy = "CodeMaster",
                UpdateUserId = 0,
                CreateTime = DateTime.UtcNow,
                IsDeleted = false
            };
            await db.Insertable(menu).ExecuteCommandAsync();
        }
        else
        {
            menu.MenuName = string.IsNullOrWhiteSpace(page.PageName) ? page.PageKey : page.PageName;
            menu.TitleKey = titleKey;
            menu.ParentId = directory.Id;
            menu.OrderNum = page.OrderNum;
            menu.Path = pageSegment;
            menu.Component = component;
            menu.Icon = string.IsNullOrWhiteSpace(page.Icon) ? "Document" : page.Icon;
            menu.Perms = permission;
            menu.Remark = pageRemark;
            menu.MenuType = "C";
            menu.Visible = true;
            menu.Status = 0;
            menu.IsDeleted = false;
            menu.DeleteTime = null;
            menu.UpdateTime = DateTime.UtcNow;
            await db.Updateable(menu).ExecuteCommandAsync();
        }

        return new MenuSyncResult(true);
    }

    /// <summary>
    /// 一键生成只跑实体文件与复杂页面，不跑 <c>SyncProjectMenusToTargetAsync</c>。
    /// 这里按同样的模块→目录约定补建，后续「更新菜单」会按 remark 认回它并接管。
    /// </summary>
    private static async Task<SysMenu> EnsureDirectoryMenuAsync(
        SqlSugarClient db,
        ProjectModule module,
        string modulePath)
    {
        var menu = new SysMenu
        {
            Id = YitIdHelper.NextId(),
            MenuName = module.ModuleDescription,
            TitleKey = ToCamelCase(module.ModuleName),
            ParentId = null,
            OrderNum = ProjectModuleOrderPolicy.NormalizeForMenu(
                module.OrderNum,
                module.ModuleName,
                module.ModuleDescription,
                module.RoutePath),
            Path = modulePath,
            Component = "Layout",
            Query = string.Empty,
            MenuType = "M",
            Visible = true,
            Status = 0,
            Icon = string.IsNullOrWhiteSpace(module.Icon) ? "FolderOpened" : module.Icon,
            Perms = string.Empty,
            Remark = ProjectModuleMenuPolicy.BuildRemark(module.Id),
            CreateBy = "CodeMaster",
            UpdateUserId = 0,
            CreateTime = DateTime.UtcNow,
            IsDeleted = false
        };
        await db.Insertable(menu).ExecuteCommandAsync();
        return menu;
    }

    /// <summary>
    /// 页面路由是完整的 <c>/module/page</c>，菜单里的 Path 是相对目录的一段；
    /// 路由不在模块下（老数据或自定义页面）时退回 PageKey，保证 Component 指向生成目录。
    /// </summary>
    internal static string ResolvePageSegment(string? routePath, string pageKey)
    {
        var route = (routePath ?? string.Empty).Trim().Trim('/');
        var segments = route.Split('/', StringSplitOptions.RemoveEmptyEntries);
        if (segments.Length == 2)
            return CodeGenNaming.ToPathSegment(segments[1]);
        return CodeGenNaming.ToPathSegment(pageKey);
    }

    private static string ResolveConnectionString(Project project)
    {
        var connectionString = project.ConnectionString ?? string.Empty;
        if (project.DatabaseType != DatabaseType.SQLite)
            return connectionString;

        return ProjectService.ResolveSqliteConnectionString(
            connectionString,
            ResolveProjectRootPath(project),
            project.ProjectName);
    }

    private static string ResolveProjectRootPath(Project project)
    {
        var projectPath = project.ProjectPath ?? string.Empty;
        if (string.IsNullOrWhiteSpace(projectPath))
            return projectPath;
        if (projectPath.EndsWith(project.ProjectName, StringComparison.OrdinalIgnoreCase))
            return projectPath;
        var nested = Path.Combine(projectPath, project.ProjectName);
        return Directory.Exists(nested) ? nested : projectPath;
    }

    private static string ExtractDataSource(string connectionString)
    {
        var match = Regex.Match(connectionString, @"Data Source\s*=\s*([^;]+)", RegexOptions.IgnoreCase);
        return match.Success ? match.Groups[1].Value.Trim().Trim('"') : string.Empty;
    }

    private static DbType ToDbType(DatabaseType databaseType) => databaseType switch
    {
        DatabaseType.MySQL => DbType.MySql,
        DatabaseType.SqlServer => DbType.SqlServer,
        DatabaseType.PostgreSQL => DbType.PostgreSQL,
        DatabaseType.SQLite => DbType.Sqlite,
        DatabaseType.Oracle => DbType.Oracle,
        _ => DbType.SqlServer
    };

    private static string ToCamelCase(string value)
        => string.IsNullOrEmpty(value) ? value : char.ToLowerInvariant(value[0]) + value[1..];
}
