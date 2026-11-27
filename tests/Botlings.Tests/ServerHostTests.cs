using System.Net;
using System.Net.Sockets;
using System.Text;
using Botlings.Model;
using Botlings.Server;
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
}
