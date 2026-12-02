using Botlings.Model;
using Xunit;

namespace Botlings.Tests;

/// <summary>A session's own transcript names its claude.ai URL, so a click on the botling works without the agent registering it.</summary>
public class SessionDiscoveryTests : IDisposable
{
    const string Own = "https://claude.ai/code/session_01OwnSessionAbc";
    const string Other = "https://claude.ai/code/session_01SomeoneElse";
    const string Cwd = @"C:\Code\Webshop";
    readonly string _transcript = Path.GetTempFileName();

    public void Dispose() => File.Delete(_transcript);

    void Write(params string[] lines) => File.WriteAllLines(_transcript, lines);

    [Fact]
    public void The_url_named_most_often_is_the_sessions_own()
    {
        Write($"Claude-Session: {Own}", $"quoted Claude-Session: {Other}", $"Claude-Session: {Own}");

        Assert.Equal(Own, SessionUrlFinder.Find(_transcript));
    }

    [Fact]
    public void A_remote_control_session_is_found_by_its_own_status_record()
    {
        Write(
            $$"""{"type":"system","subtype":"bridge_status","content":"/remote-control is active","url":"{{Other}}"}""",
            $$$"""{"type":"attachment","attachment":{"type":"remote_session_change","url":"{{{Own}}}"}}""");

        Assert.Equal(Own, SessionUrlFinder.Find(_transcript));
    }

    [Fact]
    public void The_status_record_outranks_quoted_attribution_lines()
    {
        Write(
            $"Claude-Session: {Other}", $"Claude-Session: {Other}",
            $$"""{"type":"system","subtype":"bridge_status","url":"{{Own}}"}""");

        Assert.Equal(Own, SessionUrlFinder.Find(_transcript));
    }

    [Fact]
    public void A_message_that_merely_quotes_a_status_record_is_not_one()
    {
        var quoted = $$"""{"type":"system","subtype":"bridge_status","url":"{{Other}}"}""".Replace("\"", "\\\"");
        Write($$$"""{"type":"user","message":{"content":"{{{quoted}}}"}}""", $"Claude-Session: {Own}");

        Assert.Equal(Own, SessionUrlFinder.Find(_transcript));
    }

    [Fact]
    public void A_url_with_more_after_the_id_is_not_taken()
    {
        Write("Claude-Session: https://claude.ai/code/session_01Abc/../new");

        Assert.Null(SessionUrlFinder.Find(_transcript));
    }

    [Fact]
    public void A_missing_transcript_finds_nothing()
    {
        Assert.Null(SessionUrlFinder.Find(Path.Combine(Path.GetTempPath(), "no-such-transcript.jsonl")));
    }

    [Fact]
    public void An_agent_without_a_url_gets_one_from_its_transcript()
    {
        Write($"Claude-Session: {Own}");
        var registry = new AgentRegistry(new BotlingsConfig { Agents = [new("Webshop", "Ida")] });
        registry.Update(Cwd, a => a with { TranscriptPath = _transcript });

        registry.DiscoverSessionUrls();

        Assert.Equal(Own, registry.All().Single(a => a.Name == "Ida").SessionUrl);
    }

    [Fact]
    public void A_new_transcript_drops_the_old_sessions_url()
    {
        var registry = new AgentRegistry(new BotlingsConfig { Agents = [new("Webshop", "Ida")] });
        registry.Update(Cwd, a => a with { TranscriptPath = "old.jsonl", SessionUrl = Own });

        registry.Update(Cwd, a => AgentRegistry.WithTranscript(a, "new.jsonl"));

        Assert.Null(registry.All().Single(a => a.Name == "Ida").SessionUrl);
    }
}
