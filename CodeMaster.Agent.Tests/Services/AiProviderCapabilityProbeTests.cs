using System.Runtime.CompilerServices;
using CodeMaster.Agent.Services;
using Microsoft.Extensions.AI;

namespace CodeMaster.Agent.Tests.Services;

/// <summary>
/// "This model can call tools" is what gates plan creation, and both the server's provider test
/// and the local client's provider test measure it with this probe. A model that answers without
/// calling the probe function must not be recorded as tool-capable.
/// </summary>
public sealed class AiProviderCapabilityProbeTests
{
    [Fact]
    public async Task A_model_that_calls_the_probe_function_is_tool_capable()
    {
        var result = await AiProviderCapabilityProbe.ProbeAsync(new ProbeClient(callTool: true), "Standard");

        Assert.True(result.ToolsInvoked);
        Assert.Equal("CODEMASTER_OK", result.ResponseText);
    }

    [Fact]
    public async Task A_model_that_only_answers_is_not_tool_capable()
    {
        var result = await AiProviderCapabilityProbe.ProbeAsync(new ProbeClient(callTool: false), "Standard");

        Assert.False(result.ToolsInvoked);
        Assert.Equal("CODEMASTER_OK", result.ResponseText);
    }

    private sealed class ProbeClient(bool callTool) : IChatClient
    {
        private int _step;

        public Task<ChatResponse> GetResponseAsync(IEnumerable<ChatMessage> messages, ChatOptions? options = null, CancellationToken cancellationToken = default)
        {
            var step = _step++;
            if (callTool && step == 0)
            {
                return Task.FromResult(new ChatResponse(new ChatMessage(ChatRole.Assistant,
                    [new FunctionCallContent("probe-1", AiProviderCapabilityProbe.ToolName, new Dictionary<string, object?>())]))
                { FinishReason = ChatFinishReason.ToolCalls });
            }

            return Task.FromResult(new ChatResponse(new ChatMessage(ChatRole.Assistant, "CODEMASTER_OK"))
            { FinishReason = ChatFinishReason.Stop });
        }

        public async IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(IEnumerable<ChatMessage> messages, ChatOptions? options = null,
            [EnumeratorCancellation] CancellationToken cancellationToken = default)
        {
            var response = await GetResponseAsync(messages, options, cancellationToken);
            foreach (var update in response.ToChatResponseUpdates()) yield return update;
        }

        public object? GetService(Type serviceType, object? serviceKey = null) =>
            serviceType == typeof(ChatClientMetadata) ? new ChatClientMetadata("test") : null;

        public void Dispose() { }
    }
}
