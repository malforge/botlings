using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Botlings.Model;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Botlings.Server;

/// <summary>
/// Hosts /hook (Claude Code hooks) and /mcp (MCP over streamable HTTP), loopback-only, and /peer for other
/// Botlings instances, which listens on the network only when a token is configured.
/// </summary>
public static class ServerHost
{
    /// <summary>
    /// Stops the server and waits for it, from any thread. The stop runs on the thread pool: ASP.NET Core resumes on
    /// the caller's synchronization context, and the UI thread's has stopped running work once the app quits.
    /// </summary>
    public static void Stop(WebApplication app) => Task.Run(() => app.StopAsync()).GetAwaiter().GetResult();

    /// <summary>How to use the tools, sent to every session that connects.</summary>
    const string Instructions = """
        Botlings shows each Claude Code session as a botling in a strip on the user's screen, so the user can see where
        every agent stands without reading its transcript. Hooks set thinking, needs_you (a question prompt is open) and
        done (the turn ended) by themselves. Keep the botling truthful for what hooks cannot see:

        - When a turn ends waiting, call set_state with waiting_agent, waiting_pr or waiting_task and a short detail,
          such as the other agent's name or "PR 1234". Otherwise the botling shows done and the user assumes you are.
        - When blocked on the user without a question prompt open, such as a sign-in only they can do, set needs_you.
        - When told to go to sleep, set sleeping. On waking for work, set the state that fits, usually done.
        - Use emote for moments worth a reaction: happy on a merged PR or green build, sad on a red one, love on a
          thank-you, confused on a puzzling bug. Sparingly, at most once a turn.

        Pass the session's own working directory as workingDirectory. The session's link is found automatically.
        Botlings restarts now and then; a call that fails because it cannot be reached is worth retrying on a later
        turn rather than abandoning for the rest of the session.
        """;

    public static async Task<WebApplication> StartAsync(BotlingsConfig config, AgentRegistry registry)
    {
        // Only local network sync listens beyond this machine; the relay connects outward, and hooks and MCP stay local.
        var peering = config.LocalNetworkOn;

        var builder = WebApplication.CreateSlimBuilder();
        builder.Logging.ClearProviders();
        builder.WebHost.ConfigureKestrel(k => k.Listen(peering ? IPAddress.Any : IPAddress.Loopback, config.Port));
        builder.Services.AddSingleton(registry);
        builder.Services.ConfigureHttpJsonOptions(o => o.SerializerOptions.Converters.Add(new System.Text.Json.Serialization.JsonStringEnumConverter()));
        builder.Services.AddMcpServer(o =>
            {
                o.ServerInfo = new() { Name = "botlings", Version = "0.1.0" };
                o.ServerInstructions = Instructions;
            })
            .WithHttpTransport(o => o.Stateless = true)
            .WithTools<BotlingsTools>();

        var app = builder.Build();

        // Only this machine's sessions may change its agents. A browser always marks its requests, so a web page
        // cannot reach the loopback endpoints from inside the user's own machine either.
        app.Use(async (context, next) =>
        {
            var local = context.Connection.RemoteIpAddress is { } ip && IPAddress.IsLoopback(ip);
            var browser = context.Request.Headers.ContainsKey("Origin") || context.Request.Headers.ContainsKey("Sec-Fetch-Site");
            if (browser || (!local && !context.Request.Path.StartsWithSegments("/peer")))
            {
                context.Response.StatusCode = StatusCodes.Status403Forbidden;
                return;
            }
            await next();
        });

        app.MapPost("/hook", async (HttpRequest request) =>
        {
            JsonDocument doc;
            try { doc = await JsonDocument.ParseAsync(request.Body); }
            catch (JsonException) { return Results.BadRequest(); }

            using (doc)
            {
                var root = doc.RootElement;
                var cwd = Str(root, "cwd");
                var hookEvent = Str(root, "hook_event_name");
                if (cwd is null || hookEvent is null)
                    return Results.BadRequest();

                var transcript = Str(root, "transcript_path");
                var agentId = Str(root, "agent_id");
                if (hookEvent == "PreToolUse" && Str(root, "tool_name") is { } tool && HookMapper.IsOwnTool(tool) && transcript is not null)
                    registry.NoteOwnTool(cwd, transcript);
                AgentSnapshot Change(AgentSnapshot current)
                {
                    var next = HookMapper.Apply(
                        current, hookEvent, Str(root, "tool_name"), Str(root, "notification_type"), Str(root, "message"), agentId, Str(root, "reason"), Str(root, "source")) ?? current;
                    next = HookMapper.Track(next, hookEvent, agentId, DateTimeOffset.Now);
                    return AgentRegistry.WithTranscript(next, transcript) with { LastHook = DateTimeOffset.Now, Silent = false };
                }
                // A session's start wakes a botling its folder already has, and its end updates the one it holds; neither adds
                // one, so a run that opens and closes without a prompt leaves nothing behind. After /clear the fresh session
                // starts under a new transcript and takes over the botling just cleared.
                if (transcript is not null && hookEvent is "SessionStart" or "SessionEnd")
                {
                    if (registry.UpdateShown(transcript, Change) is null && hookEvent == "SessionStart")
                        registry.TakeFreeSeat(cwd, transcript, Change);
                }
                else
                    registry.Update(cwd, transcript, Change);
                return Results.NoContent();
            }
        });

        app.MapGet("/agents", () => registry.All().Select(a => $"{a.Name} ({a.Host}): {a.State} {a.Detail}"));
        app.MapMcp("/mcp");

        if (peering)
        {
            var sync = new PeerSync(config, registry);
            app.Lifetime.ApplicationStopping.Register(sync.Dispose);

            var expected = Encoding.UTF8.GetBytes(config.Token);

            app.MapPost("/peer", async (HttpRequest request) =>
            {
                var given = Encoding.UTF8.GetBytes(request.Headers[PeerSync.TokenHeader].ToString());
                if (!CryptographicOperations.FixedTimeEquals(given, expected))
                    return Results.Unauthorized();

                if (request.HttpContext.Features.Get<Microsoft.AspNetCore.Http.Features.IHttpMaxRequestBodySizeFeature>() is { IsReadOnly: false } limit)
                    limit.MaxRequestBodySize = PeerInput.MaxBodyBytes;
                List<AgentSnapshot>? snapshots;
                try { snapshots = await JsonSerializer.DeserializeAsync<List<AgentSnapshot>>(request.Body, PeerSync.Json); }
                catch (Exception e) when (e is JsonException or BadHttpRequestException) { return Results.BadRequest(); }
                if (snapshots is null || snapshots.Count > PeerInput.MaxSnapshots)
                    return Results.BadRequest();
                var port = int.TryParse(request.Headers[PeerSync.PortHeader].ToString(), out var p) ? p : (int?)null;
                var complete = request.Headers[PeerSync.CompleteHeader].ToString();
                sync.Receive(snapshots, request.HttpContext.Connection.RemoteIpAddress, port, complete.Length > 0 ? complete : null);
                return Results.NoContent();
            });
        }

        if (NtfyRelay.Enabled(config))
        {
            var relay = new NtfyRelay(config, registry);
            app.Lifetime.ApplicationStopping.Register(relay.Dispose);
            app.MapGet("/relay", () => relay.Status);
        }

        await app.StartAsync();
        return app;
    }

    static string? Str(JsonElement root, string name) =>
        root.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
}
