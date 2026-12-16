using System.Text.Json;
using CodeMaster.Application.Dtos.CodeGen;
using CodeMaster.Application.Services.CodeGen;
using CodeMaster.Core.Entities;
using CodeMaster.Domain.Entities.CodeGen;
using CodeMaster.LocalAgent.Extensibility;
using CodeMaster.LocalAgent.Models;
using CodeMaster.LocalAgent.Services;
using CodeMaster.UiComposition.Entities;
using SqlSugar;

namespace CodeMaster.LocalAgent.Extensibility;

public sealed class UiCompositionLocalMetadataContributor : ILocalMetadataBundleContributor
{
    private static readonly Type[] Types =
    [
        typeof(ProjectPage),
        typeof(PageDataSource),
        typeof(PageComponentBinding),
        typeof(PageEntityDependency),
        typeof(PageLayoutPreset),
        typeof(PageDisplayTemplate),
        typeof(ProjectDataSource),
        typeof(PageDataSourceBinding)
    ];

    public IReadOnlyCollection<Type> EntityTypes => Types;

    public async Task RestoreAsync(GenerationBundleDto bundle, ISqlSugarClient db)
    {
        if (!bundle.Extensions.TryGetValue(ProjectPageModuleContract.Key, out var payload))
            return;

        var extension = payload.Deserialize<ProjectPageBundleExtension>()
            ?? throw new InvalidOperationException("UI composition generation metadata is invalid.");
        Normalize(extension.Pages);
        Normalize(extension.DataSources);
        Normalize(extension.ComponentBindings);
        Normalize(extension.EntityDependencies);
        Normalize(extension.LayoutPresets);
        Normalize(extension.DisplayTemplates);
        Normalize(extension.ProjectDataSources);
        Normalize(extension.DataSourceBindings);

        await InsertAsync(db, extension.Pages);
        await InsertAsync(db, extension.DataSources);
        await InsertAsync(db, extension.ComponentBindings);
        await InsertAsync(db, extension.EntityDependencies);
        await InsertAsync(db, extension.LayoutPresets);
        await InsertAsync(db, extension.DisplayTemplates);
        await InsertAsync(db, extension.ProjectDataSources);
        await InsertAsync(db, extension.DataSourceBindings);
    }

    private static async Task InsertAsync<T>(ISqlSugarClient db, List<T> rows) where T : class, new()
    {
        if (rows.Count > 0)
            await db.Insertable(rows).ExecuteCommandAsync();
    }

    private static void Normalize<T>(IEnumerable<T> rows) where T : EntityBase
    {
        foreach (var row in rows)
        {
            row.CreateBy ??= "LocalAgent";
            row.UpdateUserId ??= 0;
            if (row.CreateTime == default)
                row.CreateTime = DateTime.UtcNow;
            foreach (var property in row.GetType().GetProperties())
            {
                if (property.PropertyType == typeof(string) && property.CanRead && property.CanWrite && property.GetValue(row) == null)
                    property.SetValue(row, string.Empty);
            }
        }
    }
}

public sealed class UiCompositionLocalCodegenActionHandler : ILocalCodegenActionHandler
{
    public bool CanHandle(string action) =>
        string.Equals(action, "generateComplexPage", StringComparison.OrdinalIgnoreCase);

    public bool ReportCompletion => true;

    public async Task<LocalExecutionResult> ExecuteAsync(LocalCodegenActionContext context)
    {
        var request = context.Request;
        var pageId = GetRequiredLong(request.Payload, "pageId", "id");
        var projectId = GetRequiredLong(request.Payload, "projectId");
        var bundle = await context.ServerClient.GetGenerationBundleAsync(
            request.ServerBaseUrl,
            projectId,
            request.AccessToken);
        ValidateBundle(bundle);

        var extension = bundle.Extensions[ProjectPageModuleContract.Key]
            .Deserialize<ProjectPageBundleExtension>()
            ?? throw new InvalidOperationException("UI composition generation metadata is invalid.");
        if (!extension.Pages.Any(page => page.Id == pageId && page.ProjectId == projectId && !page.IsDeleted))
            throw new InvalidOperationException($"Project page {pageId} was not included in the generation bundle.");

        var overridePath = GetString(request.Payload, "projectPath") ?? GetString(request.Payload, "targetPath");
        if (!string.IsNullOrWhiteSpace(overridePath))
            bundle.Project.ProjectPath = ResolveProjectPath(bundle.Project.ProjectName, overridePath);

        using var metadata = await context.MetadataStore.CreateAsync(bundle, bundle.Project.ProjectPath);
        var pageService = new ProjectPageService(metadata.Db);
        var generationService = new ComplexPageGenerationService(metadata.Db, pageService);
        var result = await generationService.GenerateAsync(
            pageId,
            GetBoolean(request.Payload, "incremental", defaultValue: true));
        return result.Success
            ? LocalExecutionResult.OkData(result)
            : LocalExecutionResult.Fail(result.Error ?? "Complex page generation failed");
    }

    public void ConfigureCompletion(
        LocalExecutionCompleteDto completion,
        LocalExecutionRequest request,
        LocalExecutionResult result)
    {
        completion.Extensions[ProjectPageModuleContract.Key] = JsonSerializer.SerializeToElement(
            new ProjectPageExecutionCompletion
            {
                PageId = GetRequiredLong(request.Payload, "pageId", "id"),
                LastGeneratedVueHash = (result.Data as ComplexPageGenerationResultDto)?.VueHash
            });
    }

    public static void ValidateBundle(GenerationBundleDto bundle)
    {
        if (!bundle.ExtensionVersions.TryGetValue(ProjectPageModuleContract.Key, out var version))
            throw new InvalidOperationException("The generation bundle does not contain UI composition metadata.");
        if (version < ProjectPageModuleContract.Version)
            throw new InvalidOperationException($"UI composition metadata version {version} is too old.");
        if (version > ProjectPageModuleContract.Version)
            throw new InvalidOperationException($"Unsupported UI composition metadata version {version}.");
    }

    private static long GetRequiredLong(JsonElement payload, params string[] names)
    {
        foreach (var name in names)
        {
            if (!TryGetProperty(payload, name, out var value))
                continue;
            if (value.ValueKind == JsonValueKind.Number && value.TryGetInt64(out var number))
                return number;
            if (value.ValueKind == JsonValueKind.String && long.TryParse(value.GetString(), out number))
                return number;
        }

        throw new InvalidOperationException($"Required value is missing: {string.Join('/', names)}");
    }

    private static string? GetString(JsonElement payload, string name)
    {
        return TryGetProperty(payload, name, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString()
            : null;
    }

    private static bool GetBoolean(JsonElement payload, string name, bool defaultValue)
    {
        if (!TryGetProperty(payload, name, out var value))
            return defaultValue;
        return value.ValueKind switch
        {
            JsonValueKind.True => true,
            JsonValueKind.False => false,
            JsonValueKind.String when bool.TryParse(value.GetString(), out var parsed) => parsed,
            _ => defaultValue
        };
    }

    private static bool TryGetProperty(JsonElement element, string name, out JsonElement value)
    {
        if (element.ValueKind == JsonValueKind.Object)
        {
            foreach (var property in element.EnumerateObject())
            {
                if (string.Equals(property.Name, name, StringComparison.OrdinalIgnoreCase))
                {
                    value = property.Value;
                    return true;
                }
            }
        }

        value = default;
        return false;
    }

    private static string ResolveProjectPath(string projectName, string path)
    {
        if (!Path.IsPathRooted(path))
            throw new InvalidOperationException("Project path must be absolute.");
        var fullPath = Path.GetFullPath(path);
        return fullPath.EndsWith(projectName, StringComparison.OrdinalIgnoreCase)
            ? fullPath
            : Path.Combine(fullPath, projectName);
    }
}

/// <summary>
/// 复杂页面外部改动检测：读取客户端本机生成的 Vue 文件并与服务端记录的上次生成哈希比对。
/// 只读，不回写服务端状态。
/// </summary>
public sealed class ComplexPageExternalInspectLocalActionHandler : ILocalCodegenActionHandler
{
    public bool CanHandle(string action) =>
        string.Equals(action, "inspectExternalChange", StringComparison.OrdinalIgnoreCase);

    public bool ReportCompletion => false;

    public async Task<LocalExecutionResult> ExecuteAsync(LocalCodegenActionContext context)
    {
        var (metadata, pageId) = await ComplexPageLocalActionSupport.OpenPageMetadataAsync(context);
        using var metadataScope = metadata;
        var pageService = new ProjectPageService(metadata.Db);
        var externalSync = new ComplexPageExternalSyncService(metadata.Db, pageService);
        return LocalExecutionResult.OkData(await externalSync.InspectAsync(pageId));
    }

    public void ConfigureCompletion(
        LocalExecutionCompleteDto completion,
        LocalExecutionRequest request,
        LocalExecutionResult result)
    {
    }
}

/// <summary>
/// 复杂页面外部模板导入：把客户端本机 Vue 模板写回组件树并备份，完成后把
/// NeedsSync 状态与最新 Vue 哈希回写服务端元数据。
/// </summary>
public sealed class ComplexPageExternalImportLocalActionHandler : ILocalCodegenActionHandler
{
    public bool CanHandle(string action) =>
        string.Equals(action, "importExternalTemplate", StringComparison.OrdinalIgnoreCase);

    public bool ReportCompletion => true;

    public async Task<LocalExecutionResult> ExecuteAsync(LocalCodegenActionContext context)
    {
        var (metadata, pageId) = await ComplexPageLocalActionSupport.OpenPageMetadataAsync(context);
        using var metadataScope = metadata;
        var pageService = new ProjectPageService(metadata.Db);
        var externalSync = new ComplexPageExternalSyncService(metadata.Db, pageService);
        var confirmed = ComplexPageLocalActionSupport.GetBoolean(
            context.Request.Payload,
            "confirmed",
            defaultValue: false);
        return LocalExecutionResult.OkData(await externalSync.ImportTemplateAsync(pageId, confirmed));
    }

    public void ConfigureCompletion(
        LocalExecutionCompleteDto completion,
        LocalExecutionRequest request,
        LocalExecutionResult result)
    {
        var change = result.Data as ComplexPageExternalChangeDto;
        completion.Extensions[ProjectPageModuleContract.Key] = JsonSerializer.SerializeToElement(
            new ProjectPageExecutionCompletion
            {
                PageId = ComplexPageLocalActionSupport.GetRequiredLong(request.Payload, "pageId", "id"),
                LastGeneratedVueHash = change?.CurrentVueHash,
                Applied = change != null && !string.IsNullOrWhiteSpace(change.BackupDirectory)
            });
    }
}

internal static class ComplexPageLocalActionSupport
{
    public static async Task<(LocalMetadataContext Metadata, long PageId)> OpenPageMetadataAsync(
        LocalCodegenActionContext context)
    {
        var request = context.Request;
        var pageId = GetRequiredLong(request.Payload, "pageId", "id");
        var projectId = GetOptionalLong(request.Payload, "projectId");
        if (!projectId.HasValue)
        {
            var page = await context.ServerClient.GetProjectPageAsync(
                request.ServerBaseUrl,
                pageId,
                request.AccessToken);
            projectId = page.ProjectId;
        }

        var bundle = await context.ServerClient.GetGenerationBundleAsync(
            request.ServerBaseUrl,
            projectId.Value,
            request.AccessToken);
        UiCompositionLocalCodegenActionHandler.ValidateBundle(bundle);

        var extension = bundle.Extensions[ProjectPageModuleContract.Key]
            .Deserialize<ProjectPageBundleExtension>()
            ?? throw new InvalidOperationException("UI composition generation metadata is invalid.");
        if (!extension.Pages.Any(page => page.Id == pageId && page.ProjectId == projectId.Value && !page.IsDeleted))
            throw new InvalidOperationException($"Project page {pageId} was not included in the generation bundle.");

        var overridePath = GetString(request.Payload, "projectPath") ?? GetString(request.Payload, "targetPath");
        if (!string.IsNullOrWhiteSpace(overridePath))
            bundle.Project.ProjectPath = ResolveProjectPath(bundle.Project.ProjectName, overridePath);

        var metadata = await context.MetadataStore.CreateAsync(bundle, bundle.Project.ProjectPath);
        try
        {
            // 服务端记录的 TargetDirectory 是服务端机器上的路径；本地执行必须按客户端项目目录重新解析。
            await metadata.Db.Updateable<ProjectPage>()
                .SetColumns(page => new ProjectPage { TargetDirectory = null })
                .Where(page => page.Id == pageId)
                .ExecuteCommandAsync();
            return (metadata, pageId);
        }
        catch
        {
            metadata.Dispose();
            throw;
        }
    }

    public static long GetRequiredLong(JsonElement payload, params string[] names)
    {
        foreach (var name in names)
        {
            if (!TryGetProperty(payload, name, out var value))
                continue;
            if (value.ValueKind == JsonValueKind.Number && value.TryGetInt64(out var number))
                return number;
            if (value.ValueKind == JsonValueKind.String && long.TryParse(value.GetString(), out number))
                return number;
        }

        throw new InvalidOperationException($"Required value is missing: {string.Join('/', names)}");
    }

    public static long? GetOptionalLong(JsonElement payload, params string[] names)
    {
        foreach (var name in names)
        {
            if (!TryGetProperty(payload, name, out var value))
                continue;
            if (value.ValueKind == JsonValueKind.Number && value.TryGetInt64(out var number) && number > 0)
                return number;
            if (value.ValueKind == JsonValueKind.String && long.TryParse(value.GetString(), out number) && number > 0)
                return number;
        }

        return null;
    }

    public static string? GetString(JsonElement payload, string name)
    {
        return TryGetProperty(payload, name, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString()
            : null;
    }

    public static bool GetBoolean(JsonElement payload, string name, bool defaultValue)
    {
        if (!TryGetProperty(payload, name, out var value))
            return defaultValue;
        return value.ValueKind switch
        {
            JsonValueKind.True => true,
            JsonValueKind.False => false,
            JsonValueKind.String when bool.TryParse(value.GetString(), out var parsed) => parsed,
            _ => defaultValue
        };
    }

    public static bool TryGetProperty(JsonElement element, string name, out JsonElement value)
    {
        if (element.ValueKind == JsonValueKind.Object)
        {
            foreach (var property in element.EnumerateObject())
            {
                if (string.Equals(property.Name, name, StringComparison.OrdinalIgnoreCase))
                {
                    value = property.Value;
                    return true;
                }
            }
        }

        value = default;
        return false;
    }

    public static string ResolveProjectPath(string projectName, string path)
    {
        if (!Path.IsPathRooted(path))
            throw new InvalidOperationException("Project path must be absolute.");
        var fullPath = Path.GetFullPath(path);
        return fullPath.EndsWith(projectName, StringComparison.OrdinalIgnoreCase)
            ? fullPath
            : Path.Combine(fullPath, projectName);
    }
}
