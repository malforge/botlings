using Botlings.Model;
using Botlings.Server;
using Xunit;

namespace Botlings.Tests;

/// <summary>
/// Every Claude Code session is its own botling. Folders only name it: a mapping (a full path or a folder name), else
/// the repository it works in. A mapped agent is a seat that a new session takes over once the last one has ended.
/// </summary>
public sealed class SessionIdentityTests : IDisposable
{
    const string Webshop = @"C:\Code\Webshop";
    readonly string _root = Path.Combine(Path.GetTempPath(), $"botlings-identity-{Guid.NewGuid():N}");

    static AgentRegistry Registry(params AgentMapping[] agents) => new(new BotlingsConfig { Agents = [.. agents] });

    static AgentRegistry Ida() => Registry(new AgentMapping("Webshop", "Ida", 115, 1));

    static AgentSnapshot Hook(AgentRegistry r, string cwd, string transcript, string hook, DateTimeOffset? at = null) =>
        r.Update(cwd, transcript, a => (HookMapper.Apply(AgentRegistry.WithTranscript(a, transcript), hook, null, null, null)
            ?? AgentRegistry.WithTranscript(a, transcript)) with { LastHook = at ?? DateTimeOffset.Now });

    static AgentSnapshot Named(AgentRegistry r, string name) => r.All().Single(a => a.Name == name);

    [Fact]
    public void A_session_that_only_starts_and_ends_gets_no_botling()
    {
        var r = Registry();

        r.UpdateShown("x.jsonl", a => a with { State = AgentState.Idle });
        r.UpdateShown("x.jsonl", a => a with { State = AgentState.Offline });

        Assert.Empty(r.All());
    }

    [Fact]
    public void A_session_with_a_botling_still_starts_and_ends_on_it()
    {
        var r = Registry();
        Hook(r, Webshop, "a.jsonl", "UserPromptSubmit");

        var ended = r.UpdateShown("a.jsonl", a => a with { State = AgentState.Offline });

        Assert.Equal(AgentState.Offline, ended!.State);
        Assert.Equal(AgentState.Offline, r.All().Single().State);
    }

    [Fact]
    public void Two_sessions_in_one_folder_are_two_botlings()
    {
        var r = Ida();

        var first = Hook(r, Webshop, "a.jsonl", "UserPromptSubmit");
        var second = Hook(r, Webshop + @"\src", "b.jsonl", "UserPromptSubmit");

        Assert.Equal("Ida", first.Name);
        Assert.Equal("Ida 2", second.Name);
        Assert.NotEqual(first.Hue, second.Hue);
        Assert.Null(second.Number);
    }

    [Fact]
    public void A_sessions_hooks_stay_with_its_own_botling()
    {
        var r = Ida();
        Hook(r, Webshop, "a.jsonl", "UserPromptSubmit");
        Hook(r, Webshop, "b.jsonl", "UserPromptSubmit");

        Hook(r, Webshop, "a.jsonl", "Stop");
        Hook(r, Webshop, "b.jsonl", "PreToolUse");

        Assert.Equal(AgentState.Done, Named(r, "Ida").State);
        Assert.Equal(AgentState.Thinking, Named(r, "Ida 2").State);
    }

    [Fact]
    public void A_new_session_takes_over_the_seat_of_one_that_ended()
    {
        var r = Ida();
        Hook(r, Webshop, "a.jsonl", "UserPromptSubmit");
        r.Update(Webshop, "a.jsonl", a => a with { SessionUrl = "https://claude.ai/code/session_01OLD" });
        Hook(r, Webshop, "a.jsonl", "SessionEnd");

        var next = Hook(r, Webshop, "c.jsonl", "UserPromptSubmit");

        Assert.Equal("Ida", next.Name);
        Assert.Equal(115, next.Hue);
        Assert.Equal(1, next.Number);
        Assert.Null(next.SessionUrl);
        Assert.Single(r.All());
    }

    [Fact]
    public void A_seat_gone_quiet_past_the_limit_is_taken_over()
    {
        var r = Ida();
        Hook(r, Webshop, "a.jsonl", "Stop", DateTimeOffset.Now - AgentRegistry.SilenceLimit - TimeSpan.FromMinutes(1));

        Assert.Equal("Ida", Hook(r, Webshop, "c.jsonl", "UserPromptSubmit").Name);
    }

    [Fact]
    public void A_seat_waiting_on_the_user_is_never_taken_over()
    {
        var r = Ida();
        Hook(r, Webshop, "a.jsonl", "Notification", DateTimeOffset.Now - TimeSpan.FromHours(3));

        Assert.Equal("Ida 2", Hook(r, Webshop, "c.jsonl", "UserPromptSubmit").Name);
        Assert.Equal(AgentState.NeedsYou, Named(r, "Ida").State);
    }

    [Fact]
    public void A_displaced_session_that_comes_back_gets_a_botling_of_its_own()
    {
        var r = Ida();
        Hook(r, Webshop, "a.jsonl", "Stop", DateTimeOffset.Now - AgentRegistry.SilenceLimit - TimeSpan.FromMinutes(1));
        Hook(r, Webshop, "c.jsonl", "UserPromptSubmit");

        var back = Hook(r, Webshop, "a.jsonl", "UserPromptSubmit");

        Assert.Equal("Ida 2", back.Name);
        Assert.Equal(AgentState.Thinking, Named(r, "Ida").State);
    }

    [Fact]
    public void An_unmapped_session_is_named_after_its_repository()
    {
        var repo = Path.Combine(_root, "weather-app");
        Directory.CreateDirectory(Path.Combine(repo, ".git"));
        var deep = Path.Combine(repo, "src", "Api");
        Directory.CreateDirectory(deep);

        Assert.Equal("weather-app", Registry().NameFor(deep));
    }

    [Fact]
    public void A_worktree_or_submodule_marker_file_counts_as_a_repository()
    {
        var repo = Path.Combine(_root, "wt");
        Directory.CreateDirectory(repo);
        File.WriteAllText(Path.Combine(repo, ".git"), "gitdir: elsewhere");

        Assert.Equal("wt", Registry().NameFor(Path.Combine(repo, "src")));
    }

    [Fact]
    public void A_relative_directory_is_never_looked_up_on_disk()
    {
        // The tests run from inside this repository, so a lookup relative to the process would find it.
        Assert.Equal("Api", Registry().NameFor(Path.Combine("src", "Api")));
    }

    [Fact]
    public void Outside_any_repository_the_folder_names_the_session()
    {
        Assert.Equal("scratch", Registry().NameFor(Path.Combine(_root, "notes", "scratch")));
    }

    [Fact]
    public void Two_repositories_with_one_name_are_told_apart_by_number()
    {
        var r = Registry();

        var a = Hook(r, @"C:\Work\app", "a.jsonl", "UserPromptSubmit");
        var b = Hook(r, @"D:\Hobby\app", "b.jsonl", "UserPromptSubmit");

        Assert.Equal("app", a.Name);
        Assert.Equal("app 2", b.Name);
    }

    [Fact]
    public void A_full_path_mapping_beats_a_folder_name_and_the_longest_path_wins()
    {
        var r = Registry(
            new AgentMapping("Webshop", "Ida"),
            new AgentMapping(@"D:\Old", "Archive"),
            new AgentMapping(@"D:\Old\Webshop", "Fossil"));

        Assert.Equal("Fossil", r.NameFor(@"D:\Old\Webshop\src"));
        Assert.Equal("Archive", r.NameFor(@"D:\Old\Other"));
        Assert.Equal("Ida", r.NameFor(@"C:\Code\Webshop"));
    }

    [Fact]
    public void A_path_mapping_matches_whole_folders_only()
    {
        var r = Registry(new AgentMapping(@"C:\Code\Webshop", "Ida"));

        Assert.Equal("Ida", r.NameFor(@"C:\Code\Webshop"));
        Assert.Equal("Ida", r.NameFor(@"c:/code/webshop/src"));
        Assert.NotEqual("Ida", r.NameFor(@"C:\Code\Webshop2"));
    }

    [Fact]
    public void A_tool_call_goes_to_the_session_that_announced_it()
    {
        var r = Ida();
        var tools = new BotlingsTools(r);
        Hook(r, Webshop, "a.jsonl", "UserPromptSubmit");
        Hook(r, Webshop, "b.jsonl", "UserPromptSubmit");

        r.NoteOwnTool(Webshop, "b.jsonl");
        tools.SetState(Webshop, "waiting_pr", "PR 7");

        Assert.Equal(AgentState.WaitingPr, Named(r, "Ida 2").State);
        Assert.Equal(AgentState.Thinking, Named(r, "Ida").State);
    }

    [Fact]
    public void A_brand_new_sessions_first_tool_call_gives_it_a_botling()
    {
        var r = Ida();
        var tools = new BotlingsTools(r);
        Hook(r, Webshop, "a.jsonl", "UserPromptSubmit");

        r.NoteOwnTool(Webshop, "b.jsonl");
        tools.SetState(Webshop, "waiting_task", "build");

        Assert.Equal(AgentState.WaitingTask, Named(r, "Ida 2").State);
        Assert.Equal(AgentState.Thinking, Named(r, "Ida").State);
    }

    [Fact]
    public void Without_an_announcement_a_tool_call_goes_to_the_folders_latest_session()
    {
        var r = Ida();
        var tools = new BotlingsTools(r);
        Hook(r, Webshop, "a.jsonl", "UserPromptSubmit", DateTimeOffset.Now.AddMinutes(-5));
        Hook(r, Webshop, "b.jsonl", "UserPromptSubmit", DateTimeOffset.Now);

        tools.SetState(Webshop, "waiting_agent", "Rita");

        Assert.Equal(AgentState.WaitingAgent, Named(r, "Ida 2").State);
    }

    [Fact]
    public void Recolouring_a_numbered_botling_leaves_the_seat_and_the_config_alone()
    {
        var config = new BotlingsConfig { Agents = [new("Webshop", "Ida", 115, 1)] };
        var r = new AgentRegistry(config);
        Hook(r, Webshop, "a.jsonl", "UserPromptSubmit");
        Hook(r, Webshop, "b.jsonl", "UserPromptSubmit");

        r.NoteOwnTool(Webshop, "b.jsonl");
        new BotlingsTools(r).SetColor(Webshop, "violet");

        Assert.Equal(262, Named(r, "Ida 2").Hue);
        Assert.Equal(115, Named(r, "Ida").Hue);
        Assert.Equal(115, Assert.Single(config.Agents).Hue);
    }

    [Fact]
    public void An_ended_unmapped_botling_goes_away_after_a_while_and_a_seat_stays()
    {
        var r = Ida();
        Hook(r, Webshop, "a.jsonl", "UserPromptSubmit");
        Hook(r, Webshop, "a.jsonl", "SessionEnd");
        Hook(r, @"C:\Code\Other", "x.jsonl", "UserPromptSubmit");
        Hook(r, @"C:\Code\Other", "x.jsonl", "SessionEnd");

        r.ClearEnded(DateTimeOffset.Now + AgentRegistry.EndedLinger - TimeSpan.FromMinutes(1));
        Assert.Contains(r.All(), a => a.Name == "Other");

        r.ClearEnded(DateTimeOffset.Now + AgentRegistry.EndedLinger + TimeSpan.FromMinutes(1));
        Assert.DoesNotContain(r.All(), a => a.Name == "Other");
        Assert.Contains(r.All(), a => a.Name == "Ida");
    }

    [Fact]
    public void A_new_user_starts_with_no_agents()
    {
        Assert.Empty(BotlingsConfig.CreateDefault().Agents);
    }

    public void Dispose()
    {
        if (Directory.Exists(_root))
            Directory.Delete(_root, recursive: true);
    }
}
