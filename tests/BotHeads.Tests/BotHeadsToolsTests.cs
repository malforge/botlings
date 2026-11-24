using BotHeads.Model;
using BotHeads.Server;
using Xunit;

namespace BotHeads.Tests;

public class BotHeadsToolsTests
{
    const string Cwd = @"C:\Code\Webshop";

    static (BotHeadsTools Tools, AgentRegistry Registry) Create()
    {
        var registry = new AgentRegistry(new BotHeadsConfig { Agents = [new("Webshop", "Ida")] });
        return (new BotHeadsTools(registry), registry);
    }

    static AgentSnapshot Ida(AgentRegistry registry) => registry.All().Single(a => a.Name == "Ida");

    [Fact]
    public void Registered_session_url_is_kept_without_changing_state()
    {
        var (tools, registry) = Create();
        tools.RegisterSession(Cwd, "https://claude.ai/code/session_01ABC");

        Assert.Equal("https://claude.ai/code/session_01ABC", Ida(registry).SessionUrl);
        Assert.Equal(AgentState.Offline, Ida(registry).State);
    }

    [Theory]
    [InlineData("http://claude.ai/code/session_01ABC")]
    [InlineData("https://evil.example/code/session_01ABC")]
    [InlineData("https://claude.ai/chat/123")]
    [InlineData("file:///C:/Windows/System32/calc.exe")]
    [InlineData("not a url")]
    public void Only_claude_code_session_urls_are_accepted(string url)
    {
        var (tools, registry) = Create();
        tools.RegisterSession(Cwd, url);

        Assert.Null(Ida(registry).SessionUrl);
    }

    [Fact]
    public void Hooks_keep_the_url_and_session_end_drops_it()
    {
        var (tools, registry) = Create();
        tools.RegisterSession(Cwd, "https://claude.ai/code/session_01ABC");

        registry.Update(Cwd, a => HookMapper.Apply(a, "UserPromptSubmit", null, null, null));
        Assert.NotNull(Ida(registry).SessionUrl);

        registry.Update(Cwd, a => HookMapper.Apply(a, "SessionEnd", null, null, null));
        Assert.Null(Ida(registry).SessionUrl);
    }
}
