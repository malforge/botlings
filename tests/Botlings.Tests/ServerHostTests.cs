using System.Net;
using System.Net.Sockets;
using System.Text;
using Botlings.Model;
using Botlings.Server;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Botlings.Tests;

public class ServerHostTests
{
    static int FreePort()
    {
        var probe = new TcpListener(IPAddress.Loopback, 0);
        probe.Start();
        var port = ((IPEndPoint)probe.LocalEndpoint).Port;
        probe.Stop();
        return port;
    }

    [Theory]
    [InlineData("/hook")]
    [InlineData("/mcp")]
    public async Task A_web_page_cannot_reach_the_local_endpoints(string path)
    {
        var config = new BotlingsConfig { Port = FreePort(), Agents = [new("Webshop", "Ida")] };
        var registry = new AgentRegistry(config);
        var app = await ServerHost.StartAsync(config, registry);
        try
        {
            using var http = new HttpClient();
            using var request = new HttpRequestMessage(HttpMethod.Post, $"http://127.0.0.1:{config.Port}{path}")
            {
                Content = new StringContent("""{"cwd":"C:/Code/Webshop","hook_event_name":"UserPromptSubmit"}""", Encoding.UTF8, "text/plain"),
            };
            request.Headers.Add("Origin", "https://evil.example");

            var response = await http.SendAsync(request, TestContext.Current.CancellationToken);

            Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
            Assert.Equal(AgentState.Offline, registry.All().Single(a => a.Name == "Ida").State);
        }
        finally
        {
            await app.StopAsync(TestContext.Current.CancellationToken);
        }
    }

    [Fact]
    public async Task A_session_that_opens_and_closes_without_doing_anything_shows_no_botling()
    {
        var config = new BotlingsConfig { Port = FreePort() };
        var registry = new AgentRegistry(config);
        var app = await ServerHost.StartAsync(config, registry);
        try
        {
            using var http = new HttpClient();
            foreach (var hook in new[] { "SessionStart", "SessionEnd" })
            {
                var json = $$"""{"cwd":"C:/Code/Wiki","transcript_path":"C:/t/830a8fff.jsonl","hook_event_name":"{{hook}}"}""";
                var response = await http.PostAsync($"http://127.0.0.1:{config.Port}/hook", new StringContent(json, Encoding.UTF8, "application/json"), TestContext.Current.CancellationToken);
                response.EnsureSuccessStatusCode();
            }

            Assert.Empty(registry.All());
        }
        finally
        {
            await app.StopAsync(TestContext.Current.CancellationToken);
        }
    }

    [Fact]
    public async Task A_started_session_shows_its_folders_botling_ready_before_its_first_prompt()
    {
        var config = new BotlingsConfig { Port = FreePort(), Agents = [new("Webshop", "Ida")] };
        var registry = new AgentRegistry(config);
        var app = await ServerHost.StartAsync(config, registry);
        try
        {
            using var http = new HttpClient();
            const string Json = """{"cwd":"C:/Code/Webshop","transcript_path":"C:/t/5b1f.jsonl","hook_event_name":"SessionStart","source":"startup"}""";
            var response = await http.PostAsync($"http://127.0.0.1:{config.Port}/hook", new StringContent(Json, Encoding.UTF8, "application/json"), TestContext.Current.CancellationToken);
            response.EnsureSuccessStatusCode();

            var ida = registry.All().Single();
            Assert.Equal(AgentState.Idle, ida.State);
            Assert.Equal("C:/t/5b1f.jsonl", ida.TranscriptPath);
        }
        finally
        {
            await app.StopAsync(TestContext.Current.CancellationToken);
        }
    }

    [Fact]
    public async Task A_connecting_session_is_told_how_to_keep_its_botling_truthful()
    {
        var config = new BotlingsConfig { Port = FreePort() };
        var app = await ServerHost.StartAsync(config, new AgentRegistry(config));
        try
        {
            using var http = new HttpClient();
            using var request = new HttpRequestMessage(HttpMethod.Post, $"http://127.0.0.1:{config.Port}/mcp")
            {
                Content = new StringContent(
                    """{"jsonrpc":"2.0","id":1,"method":"initialize","params":{"protocolVersion":"2025-06-18","capabilities":{},"clientInfo":{"name":"test","version":"1"}}}""",
                    Encoding.UTF8, "application/json"),
            };
            request.Headers.Add("Accept", "application/json, text/event-stream");

            var response = await http.SendAsync(request, TestContext.Current.CancellationToken);
            var body = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);

            Assert.Contains("\"instructions\"", body);
            Assert.Contains("waiting_agent", body);
        }
        finally
        {
            await app.StopAsync(TestContext.Current.CancellationToken);
        }
    }

    [Fact]
    public async Task A_subagents_tool_call_leaves_its_finished_session_free_but_alive()
    {
        var config = new BotlingsConfig { Port = FreePort() };
        var registry = new AgentRegistry(config);
        var app = await ServerHost.StartAsync(config, registry);
        try
        {
            using var http = new HttpClient();
            async Task Hook(string json)
            {
                var response = await http.PostAsync($"http://127.0.0.1:{config.Port}/hook", new StringContent(json, Encoding.UTF8, "application/json"), TestContext.Current.CancellationToken);
                response.EnsureSuccessStatusCode();
            }
            const string Session = """ "cwd":"C:/Code/Webshop2","transcript_path":"C:/t/e8cd1714.jsonl" """;
            await Hook($$"""{{{Session}},"hook_event_name":"Stop"}""");
            var stopped = registry.All().Single().LastHook;

            await Hook($$"""{{{Session}},"hook_event_name":"PreToolUse","tool_name":"Bash","agent_id":"af44e6d6796280fe7","agent_type":"general-purpose"}""");

            var agent = registry.All().Single();
            Assert.Equal(AgentState.Done, agent.State);
            Assert.True(agent.LastHook >= stopped);
        }
        finally
        {
            await app.StopAsync(TestContext.Current.CancellationToken);
        }
    }

    [Theory]
    [InlineData(false, false, true)]
    [InlineData(false, true, true)]
    [InlineData(true, false, false)]
    public async Task Only_the_local_network_listens_beyond_this_machine(bool localNetwork, bool relay, bool loopbackOnly)
    {
        var config = new BotlingsConfig
        {
            Port = FreePort(),
            Token = "key",
            LocalNetwork = localNetwork,
            Relay = relay ? new RelaySettings { Server = "http://127.0.0.1:9", Topic = "botlings-test" } : null,
        };
        var app = await ServerHost.StartAsync(config, new AgentRegistry(config));
        try
        {
            var addresses = app.Services.GetRequiredService<Microsoft.AspNetCore.Hosting.Server.IServer>()
                .Features.Get<Microsoft.AspNetCore.Hosting.Server.Features.IServerAddressesFeature>()!.Addresses;

            Assert.Equal(loopbackOnly, addresses.All(a => a.Contains("127.0.0.1")));
        }
        finally
        {
            ServerHost.Stop(app);
        }
    }
}
