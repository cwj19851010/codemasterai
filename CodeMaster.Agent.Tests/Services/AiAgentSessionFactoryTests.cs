using System.Runtime.CompilerServices;
using CodeMaster.Agent.Services;
using Microsoft.Agents.AI;
using Microsoft.Extensions.AI;

namespace CodeMaster.Agent.Tests.Services;

/// <summary>
/// A stored session lets a turn continue a conversation instead of replaying its whole history.
/// Unreadable state must fall back to a fresh session rather than fail the turn.
/// </summary>
public sealed class AiAgentSessionFactoryTests
{
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public async Task Missing_session_state_starts_a_new_session(string? sessionJson)
    {
        var agent = BuildAgent(new EchoClient());

        var (session, restored) = await AiAgentSessionFactory.RestoreOrCreateAsync(agent, sessionJson);

        Assert.NotNull(session);
        Assert.False(restored);
    }

    [Fact]
    public async Task Unreadable_session_state_starts_a_new_session_instead_of_failing_the_turn()
    {
        var agent = BuildAgent(new EchoClient());

        var (session, restored) = await AiAgentSessionFactory.RestoreOrCreateAsync(agent, "{ not json");

        Assert.NotNull(session);
        Assert.False(restored);
    }

    [Fact]
    public async Task Stored_session_state_continues_the_conversation()
    {
        var client = new EchoClient();
        var agent = BuildAgent(client);
        var original = await agent.CreateSessionAsync();
        await agent.RunAsync("第一轮", original);
        var json = (await agent.SerializeSessionAsync(original)).GetRawText();

        var (session, restored) = await AiAgentSessionFactory.RestoreOrCreateAsync(agent, json);
        await agent.RunAsync("第二轮", session);

        Assert.True(restored);
        Assert.Contains(client.LastMessages, message => message.Role == ChatRole.User && message.Text == "第一轮");
    }

    private static ChatClientAgent BuildAgent(IChatClient client) =>
        AiChatClientFactory.CreateAgent(client, "test", "test", "test", [], "Standard");

    private sealed class EchoClient : IChatClient
    {
        public List<ChatMessage> LastMessages { get; private set; } = [];

        public Task<ChatResponse> GetResponseAsync(IEnumerable<ChatMessage> messages, ChatOptions? options = null, CancellationToken cancellationToken = default)
        {
            LastMessages = messages.ToList();
            return Task.FromResult(new ChatResponse(new ChatMessage(ChatRole.Assistant, "ok")) { FinishReason = ChatFinishReason.Stop });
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
