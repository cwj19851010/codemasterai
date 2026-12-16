using System.Text.Json;
using CodeMaster.Agent.Contracts;
using CodeMaster.Agent.Serialization;
using Microsoft.Extensions.AI;

namespace CodeMaster.Agent.Services;

/// <summary>
/// The wire format for the Agent tool surface, and the client-side function that mirrors it.
///
/// The server owns which tools exist, what they are called, how they are described and which
/// parameters they take. A local execution client receives those declarations and rebuilds them
/// as functions that forward the model's raw arguments to the server. A tool added on the
/// server — including an extension tool — therefore reaches the client without a client change,
/// and the two ends can no longer drift apart.
/// </summary>
public static class AiAgentToolProxy
{
    private static readonly JsonElement EmptyObjectSchema = CreateEmptyObjectSchema();

    /// <summary>Projects the server's live tool list onto the declarations sent to a client.</summary>
    public static List<AiAgentToolDeclaration> Describe(IEnumerable<AITool> tools) =>
        tools
            .OfType<AIFunctionDeclaration>()
            .Where(tool => !string.IsNullOrWhiteSpace(tool.Name))
            .Select(tool => new AiAgentToolDeclaration
            {
                Name = tool.Name,
                Description = tool.Description ?? string.Empty,
                ParametersSchema = tool.JsonSchema.ValueKind is JsonValueKind.Undefined or JsonValueKind.Null
                    ? "{}"
                    : tool.JsonSchema.GetRawText()
            })
            .ToList();

    /// <summary>
    /// Rebuilds the declared tools as invocable functions. Every call is forwarded to
    /// <paramref name="invoke"/> with the tool name and the model's arguments, untouched.
    /// </summary>
    public static IList<AITool> Create(
        IEnumerable<AiAgentToolDeclaration> declarations,
        Func<string, JsonElement, CancellationToken, Task<string>> invoke)
    {
        var tools = new List<AITool>();
        foreach (var declaration in declarations)
        {
            if (string.IsNullOrWhiteSpace(declaration.Name))
                continue;

            tools.Add(new ProxiedAgentToolFunction(
                declaration.Name,
                declaration.Description ?? string.Empty,
                ParseSchema(declaration.ParametersSchema),
                invoke));
        }

        return tools;
    }

    private static JsonElement ParseSchema(string? schema)
    {
        if (string.IsNullOrWhiteSpace(schema))
            return EmptyObjectSchema;

        try
        {
            using var document = JsonDocument.Parse(schema);
            return document.RootElement.Clone();
        }
        catch (JsonException)
        {
            // An unparseable schema must not remove the tool; the server still validates the call.
            return EmptyObjectSchema;
        }
    }

    private static JsonElement CreateEmptyObjectSchema()
    {
        using var document = JsonDocument.Parse("{}");
        return document.RootElement.Clone();
    }

    private sealed class ProxiedAgentToolFunction(
        string name,
        string description,
        JsonElement parametersSchema,
        Func<string, JsonElement, CancellationToken, Task<string>> invoke) : AIFunction
    {
        public override string Name => name;

        public override string Description => description;

        public override JsonElement JsonSchema => parametersSchema;

        protected override async ValueTask<object?> InvokeCoreAsync(
            AIFunctionArguments arguments,
            CancellationToken cancellationToken)
        {
            var payload = new Dictionary<string, object?>(StringComparer.Ordinal);
            foreach (var argument in arguments)
                payload[argument.Key] = argument.Value;

            return await invoke(
                name,
                JsonSerializer.SerializeToElement(payload, AgentJsonSerializer.Options),
                cancellationToken);
        }
    }
}
