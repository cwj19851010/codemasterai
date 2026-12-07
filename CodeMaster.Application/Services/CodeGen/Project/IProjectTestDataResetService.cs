using CodeMaster.Application.Dtos.CodeGen;
using CodeMaster.Core.Services;

namespace CodeMaster.Application.Services.CodeGen;

/// <summary>
/// Puts a project back to the state it had right after initialization, so a failed Agent run can be
/// retried without creating a brand new project.
/// </summary>
/// <remarks>
/// Platform metadata is removed first: Agent conversations/plans/tasks plus the modules, entities,
/// fields, relations, views, pages, data sources, OpenAPI bindings and print templates derived from
/// them. Then the orphaned generated code slices on disk and the business menu tree in the generated
/// project's own database are cleaned up, so a stale entity cannot break the next build.
/// <para>
/// The <c>sys_project</c> row, framework code and the generated project's business data tables all
/// survive. Slices with hand-written members are kept. The Agent simply starts from an empty
/// blueprint again.
/// </para>
/// </remarks>
public interface IProjectTestDataResetService : IApplicationService
{
    Task<ProjectResetResultDto> ResetAsync(long projectId);
}
