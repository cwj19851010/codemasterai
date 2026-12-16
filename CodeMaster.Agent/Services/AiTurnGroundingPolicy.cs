using System.Text.RegularExpressions;
using CodeMaster.Agent.Tools;
using Microsoft.Extensions.AI;

namespace CodeMaster.Agent.Services;

/// <summary>
/// Decides which tool a turn must call before it may answer, and drops that requirement when
/// the model was never given the tool. Both execution paths use it, so a turn forces the same
/// grounding on the server and on a local client.
/// </summary>
public static class AiTurnGroundingPolicy
{
    private static readonly string[] CompletionIntent =
    [
        "剩余", "进度", "状态", "待办", "还有什么", "继续", "推进",
        "完成项目", "完成整个项目", "项目完成", "整个项目", "交付", "检查项目", "重新检查"
    ];

    /// <summary>
    /// The tool a code-mode turn has to call before answering, or null when the request only
    /// needs the model's own reasoning.
    /// </summary>
    public static string? DetermineRequiredTool(string? userContent)
    {
        var normalized = Regex.Replace(userContent ?? string.Empty, @"\s+", string.Empty);
        if (normalized.Length == 0 ||
            normalized.Contains("继续讨论", StringComparison.Ordinal) ||
            normalized.Contains("继续分析", StringComparison.Ordinal))
            return null;

        if (CompletionIntent.Any(item => normalized.Contains(item, StringComparison.OrdinalIgnoreCase)))
            return CodeMasterAgentToolCatalog.GetProjectCompletionStatus;

        return AiProjectPlanTurn.RequiresPlan(userContent)
            ? CodeMasterAgentToolCatalog.UpsertProjectWorkPlan
            : null;
    }

    /// <summary>
    /// A forced tool_choice that names a function absent from <paramref name="tools"/> is rejected
    /// by the provider with "The tool specified in tool_choice does not match any of the specified
    /// tools", so a requirement this turn cannot satisfy must be dropped instead of sent.
    /// </summary>
    public static string? Resolve(IEnumerable<AITool> tools, string? candidate) =>
        candidate != null && tools.Any(tool => string.Equals(tool.Name, candidate, StringComparison.Ordinal))
            ? candidate
            : null;
}
