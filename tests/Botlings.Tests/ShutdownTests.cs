using System.Net;
using System.Net.Sockets;
using Botlings.Model;
using Botlings.Server;
using Xunit;

namespace Botlings.Tests;

/// <summary>Quitting stops the server from the UI thread after its dispatcher has ended; that must still return, relay or not.</summary>
public sealed class ShutdownTests
{
    /// <summary>The UI thread after the app's lifetime ends: work posted back to it never runs.</summary>
    sealed class EndedDispatcher : SynchronizationContext
    {
        public override void Post(SendOrPostCallback d, object? state) { }
    }

    static int FreePort()
    {
        var probe = new TcpListener(IPAddress.Loopback, 0);
        probe.Start();
        var port = ((IPEndPoint)probe.LocalEndpoint).Port;
        probe.Stop();
        return port;
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void The_server_stops_from_an_ended_ui_thread(bool relay)
    {
        var config = new BotlingsConfig
        {
            Port = FreePort(),
            Token = relay ? "secret" : "",
            // Nothing listens on the discard port, so the goodbye fails fast and the relay's own wait is covered too.
            Relay = relay ? new RelaySettings { Server = "http://127.0.0.1:9", Topic = "botlings-test" } : null,
        };
        var app = ServerHost.StartAsync(config, new AgentRegistry(config)).GetAwaiter().GetResult();
        var stopped = false;
        var ui = new Thread(() =>
        {
            SynchronizationContext.SetSynchronizationContext(new EndedDispatcher());
            ServerHost.Stop(app);
            stopped = true;
        }) { IsBackground = true };

        ui.Start();
        ui.Join(TimeSpan.FromSeconds(15));

        Assert.True(stopped);
    }
}
