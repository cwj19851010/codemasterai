using CodeMaster.Agent.Services;
using CodeMaster.Agent.Tools;
using Microsoft.Extensions.AI;

namespace CodeMaster.Agent.Tests.Services;

/// <summary>
/// Both execution paths force the same grounding through this policy, and it drops a requirement
/// the model cannot satisfy. Forcing tool_choice on a function that is absent from the tool list
/// is what produced "The tool specified in tool_choice does not match any of the specified tools".
/// </summary>
public sealed class AiTurnGroundingPolicyTests
{
    private static IList<AITool> Tools(params string[] names) =>
        names.Select(name => (AITool)AIFunctionFactory.Create(() => "ok", name: name)).ToList();

    [Fact]
    public void Completion_requests_require_the_completion_snapshot()
        => Assert.Equal(
            CodeMasterAgentToolCatalog.GetProjectCompletionStatus,
            AiTurnGroundingPolicy.DetermineRequiredTool("请检查项目还剩什么没完成"));

    [Fact]
    public void Plan_requests_require_the_plan_writer()
        => Assert.Equal(
            CodeMasterAgentToolCatalog.UpsertProjectWorkPlan,
            AiTurnGroundingPolicy.DetermineRequiredTool("帮我创建一套完整的工程管理系统，开始生成"));

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("先分析一下需求，不要开始")]
    [InlineData("我们继续讨论一下权限模型")]
    public void Requests_that_need_no_grounding_force_no_tool(string content)
        => Assert.Null(AiTurnGroundingPolicy.DetermineRequiredTool(content));

    [Fact]
    public void A_tool_the_model_was_given_stays_required()
    {
        var tools = Tools(CodeMasterAgentToolCatalog.GetProjectCompletionStatus);

        Assert.Equal(
            CodeMasterAgentToolCatalog.GetProjectCompletionStatus,
            AiTurnGroundingPolicy.Resolve(tools, CodeMasterAgentToolCatalog.GetProjectCompletionStatus));
    }

    [Fact]
    public void A_tool_the_model_was_not_given_is_dropped()
    {
        // A new-plan turn exposes the compiled writer only, so the hand-written one must not be
        // forced even though the request would otherwise require it.
        var tools = Tools(CodeMasterAgentToolCatalog.GetProjectWorkPlan, CodeMasterAgentToolCatalog.SubmitBusinessPlan);

        Assert.Null(AiTurnGroundingPolicy.Resolve(tools, CodeMasterAgentToolCatalog.UpsertProjectWorkPlan));
    }

    [Fact]
    public void No_candidate_means_no_requirement()
        => Assert.Null(AiTurnGroundingPolicy.Resolve(Tools(CodeMasterAgentToolCatalog.GetProjectSummary), null));
}
