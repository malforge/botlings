using Botlings.Model;
using Xunit;

namespace Botlings.Tests;

public class AgentRegistryTests
{
    static AgentRegistry Registry() => new(new BotlingsConfig
    {
        Agents = [new("Webshop", "Ida", 115, 1), new("Webshop2", "Lena", 268, 2)],
    });

    [Theory]
    [InlineData(@"C:\Code\Webshop", "Ida")]
    [InlineData(@"C:\Code\Webshop\src\App", "Ida")]
    [InlineData("/Users/x/Code/Webshop2", "Lena")]
    [InlineData(@"C:\Code\Other", "Other")]
    [InlineData(@"C:\Code\Webshop2\Source\Webshop", "Lena")]
    [InlineData("/Users/x/Projects/Webshop2/Source/Webshop/Features", "Lena")]
    [InlineData(@"C:\Code\Webshop\Source\Webshop2", "Ida")]
    public void Name_comes_from_a_whole_folder_segment(string cwd, string name)
    {
        Assert.Equal(name, Registry().NameFor(cwd));
    }

    [Fact]
    public void A_change_handled_late_sees_the_botling_as_it_is_by_then()
    {
        var registry = Registry();
        var raised = new List<AgentSnapshot>();
        registry.Changed += raised.Add;
        // A host that cannot be the machine running the test, whose own botlings peers never overwrite.
        var peer = new AgentSnapshot("Not this machine/Hazel", "Hazel", "Not this machine", AgentState.Thinking, null, DateTimeOffset.Now, false, true);

        registry.ApplyRemote(peer);
        registry.ApplyRemote(peer with { State = AgentState.Done });

        Assert.Equal(AgentState.Thinking, raised[0].State);
        Assert.Equal(AgentState.Done, registry.Find(raised[0].Key)!.State);
        Assert.Null(registry.Find("Not this machine/Nobody"));
    }

    [Fact]
    public void A_session_that_moves_its_shell_elsewhere_stays_its_own_agent()
    {
        var registry = Registry();
        registry.Update(@"C:\Code\Webshop2", @"C:	\lena.jsonl", a => a with { State = AgentState.Done, TranscriptPath = @"C:	\lena.jsonl" });

        var moved = registry.Update(@"C:\Code\Side\Sidecar", @"C:	\lena.jsonl", a => a with { State = AgentState.Thinking });

        Assert.Equal("Lena", moved.Name);
        Assert.DoesNotContain(registry.All(), a => a.Name == "Sidecar");
    }

    [Fact]
    public void The_folder_agent_keeps_its_own_transcript_when_another_also_claims_it()
    {
        var registry = Registry();
        registry.Update(@"C:\Code\Webshop", null, a => a with { TranscriptPath = @"C:	\lena.jsonl" });
        registry.Update(@"C:\Code\Webshop2", null, a => a with { TranscriptPath = @"C:	\lena.jsonl" });

        var lena = registry.Update(@"C:\Code\Webshop2", @"C:	\lena.jsonl", a => a with { State = AgentState.Thinking });

        Assert.Equal("Lena", lena.Name);
    }

    [Fact]
    public void A_new_transcript_goes_by_folder()
    {
        var registry = Registry();

        var ida = registry.Update(@"C:\Code\Webshop", @"C:	
ew.jsonl", a => a with { State = AgentState.Thinking });

        Assert.Equal("Ida", ida.Name);
    }

    [Fact]
    public void Peers_cannot_overwrite_this_machines_agents()
    {
        var registry = Registry();
        var local = registry.All().Single(a => a.Name == "Ida");

        registry.ApplyRemote(local with { State = AgentState.NeedsYou });

        Assert.Equal(AgentState.Offline, registry.All().Single(a => a.Key == local.Key).State);
    }

    [Fact]
    public void Remote_agents_are_stored_as_remote()
    {
        var registry = Registry();
        registry.ApplyRemote(new AgentSnapshot("Other Mac/Hazel", "Hazel", "Other Mac", AgentState.Thinking, null, DateTimeOffset.Now, false, false));

        Assert.True(registry.All().Single(a => a.Name == "Hazel").Remote);
    }

    [Fact]
    public void Unconfigured_agents_get_a_hue_clear_of_every_known_agent()
    {
        var registry = Registry();
        registry.ApplyRemote(new AgentSnapshot("Other Mac/Hazel", "Hazel", "Other Mac", AgentState.Done, null, DateTimeOffset.Now, false, true, 185));
        var other = registry.Update(@"C:\Code\Side\Botlings", a => a with { State = AgentState.Thinking });

        int Distance(int a, int b) => Math.Min(Math.Abs(a - b), 360 - Math.Abs(a - b));
        Assert.All(new[] { 115, 268, 185 }, hue => Assert.True(Distance(other.Hue!.Value, hue) >= 30, $"{other.Hue} vs {hue}"));
    }

    [Fact]
    public void New_agents_carry_their_configured_hue_and_number()
    {
        var registry = Registry();
        var lena = registry.Update(@"C:\Code\Webshop2", a => a with { State = AgentState.Thinking });

        Assert.Equal(268, lena.Hue);
        Assert.Equal(2, lena.Number);
    }
}
