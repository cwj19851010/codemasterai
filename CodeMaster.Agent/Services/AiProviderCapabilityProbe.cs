using Microsoft.Extensions.AI;

namespace CodeMaster.Agent.Services;

public sealed record AiProviderCapabilityProbeResult(bool ToolsInvoked, string ResponseText);

/// <summary>
/// Connectivity plus tool-calling probe: one turn that asks the model to call a throwaway
/// function. "This model can call tools" is what gates plan creation, so the server's provider
/// test and the local client's provider test must measure the same thing with the same probe.
/// </summary>
public static class AiProviderCapabilityProbe
{
    public const string ToolName = "codemaster_capability_probe";

    public static async Task<AiProviderCapabilityProbeResult> ProbeAsync(
        IChatClient client,
        string? compatibilityMode,
        CancellationToken cancellationToken = default)
    {
        var toolInvoked = false;
        string CapabilityProbe()
        {
            toolInvoked = true;
            return "CODEMASTER_TOOL_OK";
        }

        var tool = AIFunctionFactory.Create(
            (Func<string>)CapabilityProbe,
            name: ToolName,
            description: "Return the CodeMaster provider capability probe result.");

        var agent = AiChatClientFactory.CreateAgent(
            client,
            "You are a connectivity probe. Call codemaster_capability_probe exactly once, then reply CODEMASTER_OK.",
            "CodeMasterProviderProbe",
            "Connectivity and tool calling capability probe.",
            [tool],
            compatibilityMode);

        var runOptions = AiChatClientFactory.CreateRunOptions(compatibilityMode, ToolName);
        var response = await agent.RunAsync(
            "Test the configured model connection and tool calling capability.",
            options: runOptions,
            cancellationToken: cancellationToken);

        return new AiProviderCapabilityProbeResult(toolInvoked, response.ToString());
    }
}
