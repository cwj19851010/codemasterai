using System.Text.Json;
using CodeMaster.Application.Dtos.CodeGen;
using CodeMaster.Application.Services.CodeGen;
using CodeMaster.Domain.Entities.CodeGen;
using CodeMaster.Infrastructure.Persistence.SqlSugar;
using SqlSugar;

namespace CodeMaster.UiComposition.Tests;

public class ProjectPageExecutionCompletionHandlerTests : IDisposable
{
    private readonly SqlSugarClient _db;
    private readonly ProjectPageExecutionCompletionHandler _handler;

    public ProjectPageExecutionCompletionHandlerTests()
    {
        _db = new SqlSugarClient(new ConnectionConfig
        {
            ConnectionString = $"Data Source={Path.Combine(CodeMasterTestPaths.Root, $"page_completion_{Guid.NewGuid():N}.db")}",
            DbType = DbType.Sqlite,
            IsAutoCloseConnection = true,
            InitKeyType = InitKeyType.Attribute,
            ConfigureExternalServices = SqlSugarSetup.GetConfigureExternalServices(DbType.Sqlite)
        });
        _db.CodeFirst.InitTables(typeof(ProjectPage));
        _db.Insertable(new ProjectPage
        {
            Id = 77,
            ProjectId = 1,
            ModuleId = 2,
            PageKey = "order-list",
            PageName = "Order list",
            RoutePath = "/sales/order-list",
            LayoutJson = "{}",
            SyncStatus = PageSyncStatus.Generated,
            LastGeneratedVueHash = "old-hash",
            CreateBy = "test",
            UpdateUserId = 0
        }).ExecuteCommand();
        _handler = new ProjectPageExecutionCompletionHandler(_db);
    }

    [Fact]
    public async Task ImportExternalTemplate_marks_page_needs_sync_and_updates_hash()
    {
        await _handler.HandleAsync(
            BuildCompletion("importExternalTemplate", new ProjectPageExecutionCompletion
            {
                PageId = 77,
                LastGeneratedVueHash = "new-hash",
                Applied = true
            }),
            DateTime.UtcNow);

        var page = await _db.Queryable<ProjectPage>().InSingleAsync(77);
        Assert.Equal(PageSyncStatus.NeedsSync, page.SyncStatus);
        Assert.Equal("new-hash", page.LastGeneratedVueHash);
        Assert.Null(page.LastGeneratedTime);
    }

    [Fact]
    public async Task ImportExternalTemplate_not_applied_leaves_page_unchanged()
    {
        await _handler.HandleAsync(
            BuildCompletion("importExternalTemplate", new ProjectPageExecutionCompletion
            {
                PageId = 77,
                LastGeneratedVueHash = "new-hash",
                Applied = false
            }),
            DateTime.UtcNow);

        var page = await _db.Queryable<ProjectPage>().InSingleAsync(77);
        Assert.Equal(PageSyncStatus.Generated, page.SyncStatus);
        Assert.Equal("old-hash", page.LastGeneratedVueHash);
    }

    [Fact]
    public async Task GenerateComplexPage_still_marks_page_generated_with_timestamp()
    {
        var completedAt = new DateTime(2026, 12, 16, 8, 30, 0, DateTimeKind.Utc);
        await _db.Updateable<ProjectPage>()
            .SetColumns(item => new ProjectPage { SyncStatus = PageSyncStatus.NeedsSync })
            .Where(item => item.Id == 77)
            .ExecuteCommandAsync();

        await _handler.HandleAsync(
            BuildCompletion("generateComplexPage", new ProjectPageExecutionCompletion
            {
                PageId = 77,
                LastGeneratedVueHash = "generated-hash"
            }),
            completedAt);

        var page = await _db.Queryable<ProjectPage>().InSingleAsync(77);
        Assert.Equal(PageSyncStatus.Generated, page.SyncStatus);
        Assert.Equal("generated-hash", page.LastGeneratedVueHash);
        Assert.Equal(completedAt, page.LastGeneratedTime);
    }

    private static LocalExecutionCompleteDto BuildCompletion(
        string action,
        ProjectPageExecutionCompletion completion)
    {
        return new LocalExecutionCompleteDto
        {
            Action = action,
            ProjectId = 1,
            Extensions =
            {
                [ProjectPageModuleContract.Key] = JsonSerializer.SerializeToElement(completion)
            }
        };
    }

    public void Dispose()
    {
        _db.Dispose();
    }
}
