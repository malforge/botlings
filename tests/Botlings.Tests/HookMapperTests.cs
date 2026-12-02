using Botlings.Model;
using Botlings.Server;
using Xunit;

namespace Botlings.Tests;

public class HookMapperTests
{
    static AgentSnapshot Agent(AgentState state, bool declared = false, string? detail = null) =>
        new("Desk/Ida", "Ida", "Desk", state, detail, DateTimeOffset.Now, declared, false);

    static AgentSnapshot? Apply(AgentSnapshot current, string hook, string? tool = null, string? type = null, string? message = null, string? agentId = null) =>
        HookMapper.Apply(current, hook, tool, type, message, agentId);

    [Theory]
    [InlineData(AgentState.Done, "PreToolUse")]
    [InlineData(AgentState.Done, "PostToolUse")]
    [InlineData(AgentState.WaitingAgent, "PreToolUse")]
    [InlineData(AgentState.NeedsYou, "PostToolUse")]
    public void A_subagent_at_work_leaves_its_session_as_it_is(AgentState state, string hook)
    {
        Assert.Null(Apply(Agent(state), hook, "Bash", agentId: "a8087c0138aeea2af"));
    }

    [Fact]
    public void A_subagent_waiting_on_a_permission_needs_the_user()
    {
        var next = Apply(Agent(AgentState.Done), "Notification", type: "permission_prompt", message: "Claude needs your permission to use Bash", agentId: "a8087c0138aeea2af");

        Assert.Equal(AgentState.NeedsYou, next!.State);
    }

    [Fact]
    public void Prompt_starts_thinking_and_clears_a_declared_wait()
    {
        var next = Apply(Agent(AgentState.WaitingPr, declared: true, detail: "PR 1"), "UserPromptSubmit");
        Assert.Equal(AgentState.Thinking, next!.State);
        Assert.False(next.Declared);
        Assert.Null(next.Detail);
    }

    [Theory]
    [InlineData("AskUserQuestion")]
    [InlineData("ExitPlanMode")]
    public void Asking_the_user_needs_them(string tool)
    {
        Assert.Equal(AgentState.NeedsYou, Apply(Agent(AgentState.Thinking), "PreToolUse", tool)!.State);
    }

    [Fact]
    public void Answer_to_a_question_resumes_thinking()
    {
        Assert.Equal(AgentState.Thinking, Apply(Agent(AgentState.NeedsYou), "PostToolUse", "AskUserQuestion")!.State);
    }

    [Fact]
    public void Ordinary_tool_completion_changes_nothing()
    {
        Assert.Null(Apply(Agent(AgentState.Thinking), "PostToolUse", "Bash"));
    }

    [Fact]
    public void A_tool_finishing_after_a_permission_prompt_means_it_was_granted_and_work_goes_on()
    {
        var asked = Agent(AgentState.NeedsYou, detail: "Claude needs your permission to use Bash");

        var next = Apply(asked, "PostToolUse", "Bash")!;

        Assert.Equal(AgentState.Thinking, next.State);
        Assert.Null(next.Detail);
    }

    [Fact]
    public void A_tool_finishing_leaves_a_declared_call_for_the_user_and_an_open_question_alone()
    {
        Assert.Null(Apply(Agent(AgentState.NeedsYou, declared: true, detail: "sign in"), "PostToolUse", "Bash"));
        Assert.Null(Apply(Agent(AgentState.NeedsYou, detail: "question"), "PostToolUse", "Bash"));
    }

    [Theory]
    [InlineData("mcp__botlings__set_state")]
    [InlineData("mcp__botheads__set_state")]
    public void Own_mcp_tool_calls_do_not_overwrite_the_state_they_set(string tool)
    {
        var waiting = Agent(AgentState.WaitingPr, declared: true);
        Assert.Null(Apply(waiting, "PreToolUse", tool));
        Assert.Null(Apply(waiting, "PostToolUse", tool));
    }

    [Fact]
    public void Stop_after_work_is_done()
    {
        Assert.Equal(AgentState.Done, Apply(Agent(AgentState.Thinking), "Stop")!.State);
    }

    [Fact]
    public void Stop_keeps_a_declared_wait()
    {
        Assert.Null(Apply(Agent(AgentState.WaitingAgent, declared: true), "Stop"));
    }

    [Fact]
    public void Stop_keeps_an_open_question()
    {
        Assert.Null(Apply(Agent(AgentState.NeedsYou), "Stop"));
    }

    [Fact]
    public void Permission_prompt_needs_the_user_with_its_message()
    {
        var next = Apply(Agent(AgentState.Thinking), "Notification", type: "permission_prompt", message: "Allow Bash?");
        Assert.Equal(AgentState.NeedsYou, next!.State);
        Assert.Equal("Allow Bash?", next.Detail);
    }

    [Theory]
    [InlineData("idle_prompt", null)]
    [InlineData(null, "Claude is waiting for your input")]
    public void Idle_reminder_does_not_override_done_or_a_declared_wait(string? type, string? message)
    {
        Assert.Null(Apply(Agent(AgentState.Done), "Notification", type: type, message: message));
        Assert.Null(Apply(Agent(AgentState.WaitingPr, declared: true), "Notification", type: type, message: message));
    }

    [Fact]
    public void Session_end_is_offline_and_start_is_idle()
    {
        Assert.Equal(AgentState.Offline, Apply(Agent(AgentState.Thinking), "SessionEnd")!.State);
        Assert.Equal(AgentState.Idle, Apply(Agent(AgentState.Offline), "SessionStart")!.State);
    }
}
