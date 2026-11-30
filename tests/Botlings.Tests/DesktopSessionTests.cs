using Botlings.Model;
using Botlings.Server;
using Xunit;

namespace Botlings.Tests;

/// <summary>
/// A session started in Claude Desktop has no claude.ai link in its transcript, but the app keeps a record of it under its
/// own id, which a claude:// link opens.
/// </summary>
public sealed class DesktopSessionTests : IDisposable
{
    const string Cwd = @"C:\Code\Webshop";
    const string Cli = "ca02261b-d1c4-43cf-b45a-3797f0b785e7";
    const string Local = "local_923be243-c14c-4774-9852-32bc517647d5";
    readonly string _root = Path.Combine(Path.GetTempPath(), $"botlings-desktop-{Guid.NewGuid():N}");
    readonly string _transcript;

    public DesktopSessionTests()
    {
        Directory.CreateDirectory(_root);
        _transcript = Path.Combine(_root, Cli + ".jsonl");
        File.WriteAllText(_transcript, "{}");
    }

    public void Dispose() => Directory.Delete(_root, recursive: true);

    void Record(string sessionId, string cliSessionId)
    {
        var folder = Path.Combine(_root, "claude-code-sessions", "account", "org");
        Directory.CreateDirectory(folder);
        File.WriteAllText(Path.Combine(folder, $"{Guid.NewGuid():N}.json"), $$"""{"sessionId":"{{sessionId}}","cliSessionId":"{{cliSessionId}}","cwd":"C:\\Code\\Webshop"}""");
    }

    [Fact]
    public void The_record_naming_the_transcript_gives_the_desktop_id()
    {
        Record("local_aaaaaaaa-0000-0000-0000-000000000000", "11111111-2222-3333-4444-555555555555");
        Record(Local, Cli);

        Assert.Equal(Local, DesktopSessions.Find(_transcript, [_root]));
    }

    [Theory]
    [InlineData("session_01Abc")]
    [InlineData("local_../../new")]
    [InlineData("local_abc?prompt=hi")]
    public void An_id_the_link_could_be_bent_by_is_not_taken(string sessionId)
    {
        Record(sessionId, Cli);

        Assert.Null(DesktopSessions.Find(_transcript, [_root]));
    }

    [Fact]
    public void A_session_the_app_has_no_record_of_finds_nothing()
    {
        Assert.Null(DesktopSessions.Find(_transcript, [_root, Path.Combine(_root, "missing")]));
    }

    [Fact]
    public void The_link_continues_that_session_in_the_app()
    {
        Assert.Equal($"claude://code/continue?session={Local}", DesktopSessions.Link(Local));
    }

    [Fact]
    public void A_desktop_session_without_a_url_gets_its_desktop_id()
    {
        Record(Local, Cli);
        var registry = new AgentRegistry(new BotlingsConfig()) { DesktopRoots = [_root] };
        registry.Update(Cwd, _transcript, a => AgentRegistry.WithTranscript(a, _transcript));

        registry.DiscoverSessionUrls();

        Assert.Equal(Local, registry.All().Single().DesktopSession);
    }

    [Fact]
    public void A_new_transcript_drops_the_old_desktop_id()
    {
        var registry = new AgentRegistry(new BotlingsConfig()) { DesktopRoots = [_root] };
        registry.Update(Cwd, "old.jsonl", a => a with { TranscriptPath = "old.jsonl", DesktopSession = Local });

        registry.Update(Cwd, "old.jsonl", a => AgentRegistry.WithTranscript(a, "new.jsonl"));

        Assert.Null(registry.All().Single().DesktopSession);
    }

    [Fact]
    public void The_desktop_id_stays_on_this_machine()
    {
        var agent = new AgentSnapshot("Desk/Ida 2", "Ida 2", "Desk", AgentState.Thinking, null, DateTimeOffset.Now, false, false, DesktopSession: Local);

        Assert.Null(PeerInput.Outgoing(agent).DesktopSession);
    }
}
