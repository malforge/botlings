using Botlings.Model;
using Botlings.Server;
using Xunit;

namespace Botlings.Tests;

/// <summary>
/// While a session compacts its conversation, its botling's face shows data being compressed; the session carries on as it
/// was once compaction is over.
/// </summary>
public class CompactTests
{
    static AgentSnapshot Agent(AgentState state, string? detail = null) =>
        new("Desk/Ida", "Ida", "Desk", state, detail, DateTimeOffset.Now, false, false, TranscriptPath: "a.jsonl");

    static AgentSnapshot? Apply(AgentSnapshot current, string hook, string? source = null, string? tool = null) =>
        HookMapper.Apply(current, hook, tool, null, null, source: source);

    [Theory]
    [InlineData(AgentState.Thinking)]
    [InlineData(AgentState.Done)]
    public void Compacting_shows_on_the_face_and_leaves_the_state(AgentState state)
    {
        var next = Apply(Agent(state, "PR 12"), "PreCompact")!;

        Assert.Equal(state, next.State);
        Assert.Equal("PR 12", next.Detail);
        Assert.Equal(AgentSnapshot.Compact, next.Emote);
        Assert.True(next.Emoting);
    }

    [Fact]
    public void The_restart_after_compacting_ends_it_and_leaves_the_session_at_work()
    {
        var compacting = Apply(Agent(AgentState.Thinking), "PreCompact")!;

        var next = Apply(compacting, "SessionStart", source: "compact")!;

        Assert.Equal(AgentState.Thinking, next.State);
        Assert.Null(next.Emote);
    }

    [Fact]
    public void Any_later_sign_from_the_session_ends_it_too()
    {
        var compacting = Apply(Agent(AgentState.Thinking), "PreCompact")!;

        var next = Apply(compacting, "PreToolUse", tool: "Bash")!;

        Assert.Equal(AgentState.Thinking, next.State);
        Assert.Null(next.Emote);
    }

    [Fact]
    public void A_restart_after_compacting_leaves_another_emote_alone()
    {
        var happy = Agent(AgentState.Done) with { Emote = "happy", EmoteUntil = DateTimeOffset.Now.AddSeconds(5) };

        Assert.Equal("happy", (Apply(happy, "SessionStart", source: "compact") ?? happy).Emote);
    }

    [Fact]
    public void Other_machines_see_a_long_compaction_through()
    {
        var compacting = Apply(Agent(AgentState.Thinking), "PreCompact")!;

        var received = PeerInput.Accept(PeerInput.Outgoing(compacting) with { Host = "Not this machine" })!;

        Assert.Equal(AgentSnapshot.Compact, received.Emote);
        Assert.True(received.EmoteUntil > DateTimeOffset.Now.AddMinutes(4));
    }
}
