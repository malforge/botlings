using Botlings.Model;
using Xunit;

namespace Botlings.Tests;

public sealed class RestoreTests : IDisposable
{
    const string Cwd = @"C:\Code\Webshop";
    static readonly BotlingsConfig Config = new() { Agents = [new("Webshop", "Ida")] };
    readonly string _state = Path.Combine(Path.GetTempPath(), $"botlings-restore-{Guid.NewGuid():N}.json");

    public void Dispose() => File.Delete(_state);

    void SaveIda(AgentState state, DateTimeOffset lastHook)
    {
        var before = new AgentRegistry(Config, _state, sessionStarted: lastHook.AddDays(-1));
        before.Update(Cwd, "s.jsonl", a => AgentRegistry.WithTranscript(a, "s.jsonl") with
        {
            State = state, Detail = "PR 1234", LastHook = lastHook, Since = lastHook,
        });
        before.SaveNow();
    }

    static AgentSnapshot Ida(AgentRegistry r) => r.All().Single(a => a.Name == "Ida");

    [Fact]
    public void A_restart_of_the_app_alone_brings_the_agents_back_as_they_were()
    {
        var hook = DateTimeOffset.Now.AddMinutes(-2);
        SaveIda(AgentState.WaitingPr, hook);

        var ida = Ida(new AgentRegistry(Config, _state, sessionStarted: hook.AddHours(-3)));

        Assert.Equal(AgentState.WaitingPr, ida.State);
        Assert.Equal("PR 1234", ida.Detail);
    }

    [Theory]
    [InlineData(AgentState.Done)]
    [InlineData(AgentState.NeedsYou)]
    [InlineData(AgentState.Thinking)]
    public void Agents_last_heard_from_before_the_machine_restarted_come_back_offline(AgentState state)
    {
        var hook = DateTimeOffset.Now.AddDays(-3);
        SaveIda(state, hook);

        var ida = Ida(new AgentRegistry(Config, _state, sessionStarted: DateTimeOffset.Now.AddMinutes(-5)));

        Assert.Equal(AgentState.Offline, ida.State);
        Assert.Null(ida.Detail);
        Assert.Equal("s.jsonl", ida.TranscriptPath);
    }

    [Fact]
    public void The_system_says_when_this_login_began()
    {
        SaveIda(AgentState.Done, new DateTimeOffset(2000, 1, 1, 0, 0, 0, TimeSpan.Zero));
        Assert.Equal(AgentState.Offline, Ida(new AgentRegistry(Config, _state)).State);

        SaveIda(AgentState.Done, DateTimeOffset.Now);
        Assert.Equal(AgentState.Done, Ida(new AgentRegistry(Config, _state)).State);
    }
}
