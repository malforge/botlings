using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using BotHeads.Model;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace BotHeads.Server;

/// <summary>
/// Hosts /hook (Claude Code hooks) and /mcp (MCP over streamable HTTP), loopback-only, and /peer for other
/// BotHeads instances, which listens on the network only when a token is configured.
/// </summary>
public static class ServerHost
{
    public static async Task<WebApplication> StartAsync(BotHeadsConfig config, AgentRegistry registry)
    {
        var peering = config.Token.Length > 0;

        var builder = WebApplication.CreateSlimBuilder();
        builder.Logging.ClearProviders();
        builder.WebHost.ConfigureKestrel(k => k.Listen(peering ? IPAddress.Any : IPAddress.Loopback, config.Port));
        builder.Services.AddSingleton(registry);
        builder.Services.ConfigureHttpJsonOptions(o => o.SerializerOptions.Converters.Add(new System.Text.Json.Serialization.JsonStringEnumConverter()));
        builder.Services.AddMcpServer(o => o.ServerInfo = new() { Name = "botheads", Version = "0.1.0" })
            .WithHttpTransport(o => o.Stateless = true)
            .WithTools<BotHeadsTools>();

        var app = builder.Build();

        // Only this machine's sessions may change its agents.
        app.Use(async (context, next) =>
        {
            var local = context.Connection.RemoteIpAddress is { } ip && IPAddress.IsLoopback(ip);
            if (!local && !context.Request.Path.StartsWithSegments("/peer"))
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
                registry.Update(cwd, current =>
                {
                    var next = HookMapper.Apply(
                        current, hookEvent, Str(root, "tool_name"), Str(root, "notification_type"), Str(root, "message")) ?? current;
                    return next with { LastHook = DateTimeOffset.Now, TranscriptPath = transcript ?? next.TranscriptPath, Silent = false };
                });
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

            app.MapPost("/peer", (HttpRequest request, List<AgentSnapshot> snapshots) =>
            {
                var given = Encoding.UTF8.GetBytes(request.Headers[PeerSync.TokenHeader].ToString());
                if (!CryptographicOperations.FixedTimeEquals(given, expected))
                    return Results.Unauthorized();
                var port = int.TryParse(request.Headers[PeerSync.PortHeader].ToString(), out var p) ? p : (int?)null;
                sync.Receive(snapshots, request.HttpContext.Connection.RemoteIpAddress, port);
                return Results.NoContent();
            });
        }

        await app.StartAsync();
        return app;
    }

    static string? Str(JsonElement root, string name) =>
        root.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
}
