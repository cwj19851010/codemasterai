using CodeMaster.Application.Dtos.CodeGen;
using CodeMaster.Core.Exceptions;
using CodeMaster.Domain.Entities.CodeGen;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using SqlSugar;

namespace CodeMaster.Application.Services.CodeGen;

/// <summary>
/// Physical deletes, leaf first. Soft delete is deliberately not used here: a reset that leaves
/// <c>is_deleted</c> rows behind keeps colliding with unique indexes and with the "same name"
/// checks that ignore the soft-delete flag.
/// </summary>
public class ProjectTestDataResetService : IProjectTestDataResetService
{
    private const string PlanScoped =
        "plan_id IN (SELECT id FROM sys_ai_project_work_plan WHERE project_id = @projectId)";

    private const string EntityScoped =
        "module_entity_id IN (SELECT id FROM sys_module_entity WHERE project_id = @projectId)";

    private const string PageScoped =
        "page_id IN (SELECT id FROM sys_project_page WHERE project_id = @projectId)";

    private const string DocumentScoped =
        "document_id IN (SELECT id FROM sys_openapi_document WHERE project_id = @projectId)";

    /// <summary>
    /// Deletion order matters: every table appears after the tables that reference it.
    /// </summary>
    private static readonly (string Table, string Where)[] Steps =
    [
        // Agent runtime state.
        ("sys_ai_project_work_checkpoint", PlanScoped),
        ("sys_ai_project_work_attempt", PlanScoped),
        ("sys_ai_project_work_batch_task", PlanScoped),
        ("sys_ai_project_work_batch", PlanScoped),
        ("sys_ai_project_work_task_dependency", PlanScoped),
        ("sys_ai_project_work_task", PlanScoped),
        ("sys_ai_project_work_stage", PlanScoped),
        ("sys_ai_project_work_plan", "project_id = @projectId"),
        ("sys_ai_tool_execution", "project_id = @projectId"),
        ("sys_ai_agent_event", "project_id = @projectId"),
        ("sys_ai_message", "project_id = @projectId"),
        ("sys_ai_conversation", "project_id = @projectId"),

        // Design-time metadata derived from the blueprint.
        ("sys_entity_field", EntityScoped),
        ("sys_one_to_many_relation", EntityScoped),
        ("sys_entity_relation",
            "source_entity_id IN (SELECT id FROM sys_module_entity WHERE project_id = @projectId) " +
            "OR target_entity_id IN (SELECT id FROM sys_module_entity WHERE project_id = @projectId)"),
        ("sys_page_component_binding", PageScoped),
        ("sys_page_data_source_binding", PageScoped),
        ("sys_page_entity_dependency", PageScoped),
        ("sys_page_data_source", PageScoped),
        ("sys_openapi_member_binding", DocumentScoped),
        ("sys_openapi_schema_binding", "project_id = @projectId"),
        ("sys_openapi_document", "project_id = @projectId"),
        ("sys_project_view_field_lineage", "project_id = @projectId"),
        ("sys_project_view_dependency", "project_id = @projectId"),
        ("sys_project_view_definition", "project_id = @projectId"),
        ("sys_print_template", "project_id = @projectId"),
        ("sys_project_data_source", "project_id = @projectId"),
        ("sys_project_page", "project_id = @projectId"),
        ("sys_module_entity", "project_id = @projectId"),
        ("project_modules", "project_id = @projectId")
    ];

    private readonly ISqlSugarClient _db;

    public ProjectTestDataResetService(ISqlSugarClient db)
    {
        _db = db;
    }

    /// <summary>
    /// Kept out of the dynamic API catalog: this is a destructive maintenance action, not a data
    /// source that page designers or the Agent may pick from.
    /// </summary>
    [NonAction]
    public async Task<ProjectResetResultDto> ResetAsync(long projectId, bool skipArtifacts = false)
    {
        var project = await _db.Queryable<Project>().InSingleAsync(projectId)
                      ?? throw new BusinessException(StatusCodes.Status404NotFound, "项目不存在");

        var result = new ProjectResetResultDto
        {
            ProjectId = projectId,
            ProjectName = project.ProjectName
        };

        // One transaction for the whole reset: a half-wiped project is worse than a failed reset.
        // Respect an ambient transaction instead of committing one owned by the caller.
        var ownsTransaction = _db.Ado.Transaction == null;
        if (ownsTransaction)
            await _db.Ado.BeginTranAsync();

        try
        {
            foreach (var (table, where) in Steps)
            {
                if (!_db.DbMaintenance.IsAnyTable(table, false))
                    continue;

                var deleted = await _db.Ado.ExecuteCommandAsync(
                    $"DELETE FROM {table} WHERE {where}",
                    new { projectId });

                if (deleted <= 0)
                    continue;

                result.DeletedRows += deleted;
                result.Tables.Add(new ProjectResetTableDto { Table = table, DeletedRows = deleted });
            }

            if (ownsTransaction)
                await _db.Ado.CommitTranAsync();
        }
        catch
        {
            if (ownsTransaction)
                await _db.Ado.RollbackTranAsync();
            throw;
        }

        // 元数据已经清空，磁盘上和生成库里遗留的业务产物也就没有对应的"存活实体"了。
        // 这两步都不在平台库的事务里：文件删不掉 / 生成库连不上不能让已经成功的元数据重置回滚。
        if (!skipArtifacts)
        {
            SweepGeneratedCode(project, result);
            ResetGeneratedDatabase(project, result);
        }

        return result;
    }

    private static void SweepGeneratedCode(Project project, ProjectResetResultDto result)
    {
        try
        {
            var sweep = GeneratedCodeOrphanSweeper.SweepAll(ResolveProjectRoot(project), project.ProjectName);
            result.DeletedCodeFiles = sweep.DeletedFiles.Count;
            result.DeletedCodeDirectories.AddRange(sweep.DeletedDirectories);
            result.KeptCodeSlices.AddRange(sweep.KeptSlices.Select(slice =>
                new ProjectResetKeptSliceDto
                {
                    Module = slice.ModuleName,
                    Entity = slice.EntityName,
                    Reason = slice.Reason
                }));
        }
        catch (Exception ex)
        {
            result.Warnings.Add($"生成代码清理失败：{ex.Message}");
        }
    }

    private static void ResetGeneratedDatabase(Project project, ProjectResetResultDto result)
    {
        var menus = GeneratedProjectMenuResetter.Reset(project);
        result.DeletedGeneratedMenus = menus.DeletedMenus;
        result.DeletedRoleMenuLinks = menus.DeletedRoleMenuLinks;
        if (!string.IsNullOrWhiteSpace(menus.Message))
            result.Warnings.Add(menus.Message);
    }

    private static string ResolveProjectRoot(Project project)
    {
        var path = project.ProjectPath ?? string.Empty;
        if (!string.IsNullOrWhiteSpace(project.ProjectName) &&
            !path.EndsWith(project.ProjectName, StringComparison.OrdinalIgnoreCase))
        {
            path = Path.Combine(path, project.ProjectName);
        }

        return path;
    }
}
