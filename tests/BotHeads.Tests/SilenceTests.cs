using BotHeads.Model;
using Xunit;

namespace BotHeads.Tests;

public class SilenceTests
{
    const string Cwd = @"C:\Code\Webshop";

    static AgentRegistry Registry() => new(new BotHeadsConfig { Agents = [new("Webshop", "Ida")] });

    static AgentSnapshot Ida(AgentRegistry r) => r.All().Single(a => a.Name == "Ida");

    static void Think(AgentRegistry r, DateTimeOffset lastHook, string? transcript = null) =>
        r.Update(Cwd, a => a with { State = AgentState.Thinking, LastHook = lastHook, TranscriptPath = transcript, Silent = false });

    [Fact]
    public void Thinking_with_no_sign_of_life_past_the_limit_is_flagged()
    {
        var r = Registry();
        var now = DateTimeOffset.Now;
        Think(r, now - AgentRegistry.SilenceLimit - TimeSpan.FromMinutes(1));

        r.CheckSilence(now);

        Assert.True(Ida(r).Silent);
    }

    [Fact]
    public void Recent_hook_is_not_silent()
    {
        var r = Registry();
        var now = DateTimeOffset.Now;
        Think(r, now - TimeSpan.FromMinutes(2));

        r.CheckSilence(now);

        Assert.False(Ida(r).Silent);
    }

    [Fact]
    public void Recent_transcript_write_counts_as_life()
    {
        var transcript = Path.GetTempFileName();
        try
        {
            var r = Registry();
            var now = DateTimeOffset.Now;
            File.WriteAllText(transcript, "x");
            Think(r, now - TimeSpan.FromHours(1), transcript);

            r.CheckSilence(now);

            Assert.False(Ida(r).Silent);
        }
        finally
        {
            File.Delete(transcript);
        }
    }

    [Fact]
    public void Done_is_never_flagged()
    {
        var r = Registry();
        var now = DateTimeOffset.Now;
        r.Update(Cwd, a => a with { State = AgentState.Done, LastHook = now - TimeSpan.FromHours(3) });

        r.CheckSilence(now);

        Assert.False(Ida(r).Silent);
    }
}
