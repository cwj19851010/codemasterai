using System.Text.Json;
using CodeMaster.Agent.Contracts;
using CodeMaster.Agent.Services;
using CodeMaster.Agent.Tools;
using Microsoft.Extensions.AI;

namespace CodeMaster.Agent.Tests.Services;

/// <summary>
/// The server declares the tool surface and a local client rebuilds it. These tests pin the two
/// properties that make that safe: a declaration carries everything the model needs, and a
/// proxied call forwards the model's arguments to the server untouched.
/// </summary>
public sealed class AiAgentToolProxyTests
{
    private static IList<AITool> BuildServerTools() => CodeMasterAgentToolCatalog.Create(
        includeProjectSummary: true,
        getProjectSummary: () => Task.FromResult("summary"),
        includeProjectStructure: false,
        getProjectStructure: () => Task.FromResult("project"),
        includeCodegenCatalog: false,
        getCodegenCatalog: () => Task.FromResult("catalog"),
        includeEntityBlueprint: true,
        getEntityBlueprint: _ => Task.FromResult("entity"),
        includeUiPageBlueprint: false,
        getUiPageBlueprint: _ => Task.FromResult("page"),
        includeDictionaryRead: false,
        getProjectDictionaries: _ => Task.FromResult("dictionaries"),
        includeChangeTools: false,
        proposeProjectChangeSet: _ => Task.FromResult("change"),
        proposeUiPageEnhancement: _ => Task.FromResult("ui"),
        includeDictionaryChange: false,
        proposeDictionaryChange: _ => Task.FromResult("dictionary-change"));

    [Fact]
    public void Declarations_carry_name_description_and_parameter_schema()
    {
        var declarations = AiAgentToolProxy.Describe(BuildServerTools());

        Assert.Equal(2, declarations.Count);
        var blueprint = declarations.Single(item => item.Name == CodeMasterAgentToolCatalog.GetEntityBlueprint);
        Assert.False(string.IsNullOrWhiteSpace(blueprint.Description));
        Assert.Contains("entityName", blueprint.ParametersSchema, StringComparison.Ordinal);
    }

    [Fact]
    public void Rebuilt_tools_keep_the_declared_contract()
    {
        var declarations = AiAgentToolProxy.Describe(BuildServerTools());

        var proxies = AiAgentToolProxy.Create(declarations, (_, _, _) => Task.FromResult("ok"));

        var declared = declarations.Single(item => item.Name == CodeMasterAgentToolCatalog.GetEntityBlueprint);
        var proxy = proxies.OfType<AIFunction>().Single(item => item.Name == CodeMasterAgentToolCatalog.GetEntityBlueprint);
        Assert.Equal(declared.Description, proxy.Description);
        Assert.Equal(declared.ParametersSchema, proxy.JsonSchema.GetRawText());
    }

    [Fact]
    public async Task Proxied_call_forwards_the_tool_name_and_arguments_unchanged()
    {
        string? capturedName = null;
        var capturedArguments = default(JsonElement);
        var proxies = AiAgentToolProxy.Create(
            AiAgentToolProxy.Describe(BuildServerTools()),
            (name, arguments, _) =>
            {
                capturedName = name;
                capturedArguments = arguments;
                return Task.FromResult("forwarded");
            });

        var proxy = proxies.OfType<AIFunction>().Single(item => item.Name == CodeMasterAgentToolCatalog.GetEntityBlueprint);
        var result = await proxy.InvokeAsync(new AIFunctionArguments(new Dictionary<string, object?>
        {
            ["query"] = new EntityBlueprintQuery { EntityId = 2077646988983275500, EntityName = "Order" }
        }));

        Assert.Equal("forwarded", result?.ToString());
        Assert.Equal(CodeMasterAgentToolCatalog.GetEntityBlueprint, capturedName);
        var query = capturedArguments.GetProperty("query");
        Assert.Equal("Order", query.GetProperty("entityName").GetString());
        // Ids travel as strings so a JavaScript client cannot lose precision on the way back.
        Assert.Equal("2077646988983275500", query.GetProperty("entityId").GetString());
    }

    [Fact]
    public async Task Proxied_call_without_arguments_forwards_an_empty_object()
    {
        var capturedArguments = default(JsonElement);
        var proxies = AiAgentToolProxy.Create(
            AiAgentToolProxy.Describe(BuildServerTools()),
            (_, arguments, _) =>
            {
                capturedArguments = arguments;
                return Task.FromResult("ok");
            });

        var proxy = proxies.OfType<AIFunction>().Single(item => item.Name == CodeMasterAgentToolCatalog.GetProjectSummary);
        await proxy.InvokeAsync(new AIFunctionArguments(new Dictionary<string, object?>()));

        Assert.Equal("{}", capturedArguments.GetRawText());
    }

    [Fact]
    public void Unparseable_schema_keeps_the_tool_instead_of_dropping_it()
    {
        // The server still validates the call, so losing the tool would be worse than sending the
        // model an empty parameter contract.
        var proxies = AiAgentToolProxy.Create(
            [new AiAgentToolDeclaration { Name = "broken", Description = "d", ParametersSchema = "not json" }],
            (_, _, _) => Task.FromResult("ok"));

        var proxy = Assert.Single(proxies.OfType<AIFunction>());
        Assert.Equal("broken", proxy.Name);
        Assert.Equal("{}", proxy.JsonSchema.GetRawText());
    }

    [Fact]
    public void Nameless_declarations_are_ignored()
    {
        var proxies = AiAgentToolProxy.Create(
            [new AiAgentToolDeclaration { Name = "  ", Description = "d", ParametersSchema = "{}" }],
            (_, _, _) => Task.FromResult("ok"));

        Assert.Empty(proxies);
    }
}
