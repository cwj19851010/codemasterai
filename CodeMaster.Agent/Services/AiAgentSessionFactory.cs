using System.Text.Json;
using Microsoft.Agents.AI;

namespace CodeMaster.Agent.Services;

/// <summary>
/// Restores the agent session persisted by the previous turn. Shared so the server path and a
/// local execution client continue a conversation the same way, including the fallback when the
/// stored state is unreadable or was produced by an incompatible agent version.
/// </summary>
public static class AiAgentSessionFactory
{
    public static async Task<(AgentSession Session, bool Restored)> RestoreOrCreateAsync(
        ChatClientAgent agent,
        string? sessionJson)
    {
        if (!string.IsNullOrWhiteSpace(sessionJson))
        {
            try
            {
                using var document = JsonDocument.Parse(sessionJson);
                return (await agent.DeserializeSessionAsync(document.RootElement.Clone()), true);
            }
            catch
            {
                // Invalid or incompatible session state is safely rebuilt from persisted messages.
            }
        }

        return (await agent.CreateSessionAsync(), false);
    }
}
