using System.Text.Json;
using CodeMaster.Application.Dtos.CodeGen;
using CodeMaster.Application.Services.CodeGen;
using CodeMaster.LocalAgent.Extensibility;
using CodeMaster.LocalAgent.Models;

namespace CodeMaster.LocalAgent.Tests.Services;

public class UiCompositionLocalActionHandlerTests
{
    [Theory]
    [InlineData("inspectExternalChange")]
    [InlineData("INSPECTEXTERNALCHANGE")]
    public void InspectHandler_handles_only_inspect_action(string action)
    {
        var handler = new ComplexPageExternalInspectLocalActionHandler();

        Assert.True(handler.CanHandle(action));
        Assert.False(handler.CanHandle("importExternalTemplate"));
        Assert.False(handler.ReportCompletion);
    }

    [Fact]
    public void ImportHandler_handles_only_import_action()
    {
        var handler = new ComplexPageExternalImportLocalActionHandler();

        Assert.True(handler.CanHandle("importExternalTemplate"));
        Assert.False(handler.CanHandle("inspectExternalChange"));
        Assert.True(handler.ReportCompletion);
    }

    [Fact]
    public void ImportHandler_configure_completion_marks_applied_when_backup_exists()
    {
        var handler = new ComplexPageExternalImportLocalActionHandler();
        var completion = new LocalExecutionCompleteDto { Action = "importExternalTemplate" };
        var result = LocalExecutionResult.OkData(new ComplexPageExternalChangeDto
        {
            PageId = 123,
            CurrentVueHash = "new-hash",
            BackupDirectory = "/tmp/backup"
        });

        handler.ConfigureCompletion(completion, BuildRequest(123, 9), result);

        var payload = completion.Extensions[ProjectPageModuleContract.Key];
        var parsed = payload.Deserialize<ProjectPageExecutionCompletion>();
        Assert.NotNull(parsed);
        Assert.Equal(123, parsed!.PageId);
        Assert.Equal("new-hash", parsed.LastGeneratedVueHash);
        Assert.True(parsed.Applied);
    }

    [Fact]
    public void ImportHandler_configure_completion_marks_not_applied_without_backup()
    {
        var handler = new ComplexPageExternalImportLocalActionHandler();
        var completion = new LocalExecutionCompleteDto { Action = "importExternalTemplate" };
        var result = LocalExecutionResult.OkData(new ComplexPageExternalChangeDto
        {
            PageId = 123,
            CurrentVueHash = "new-hash",
            Changed = true,
            Error = "Vue source changed externally. Confirm to import the template into the tree definition."
        });

        handler.ConfigureCompletion(completion, BuildRequest(123, 9), result);

        var payload = completion.Extensions[ProjectPageModuleContract.Key];
        var parsed = payload.Deserialize<ProjectPageExecutionCompletion>();
        Assert.NotNull(parsed);
        Assert.Equal(123, parsed!.PageId);
        Assert.False(parsed.Applied);
    }

    private static LocalExecutionRequest BuildRequest(long pageId, long projectId)
    {
        return new LocalExecutionRequest
        {
            Action = "importExternalTemplate",
            ServerBaseUrl = "http://codemaster.test",
            AccessToken = "token",
            Payload = JsonDocument.Parse($"{{\"pageId\":{pageId},\"projectId\":{projectId},\"confirmed\":true}}")
                .RootElement
                .Clone()
        };
    }
}
