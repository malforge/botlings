using System.ComponentModel;
using Botlings.Model;
using ModelContextProtocol.Server;

namespace Botlings.Server;

[McpServerToolType]
public sealed class BotlingsTools(AgentRegistry registry)
{
    [McpServerTool(Name = "set_state")]
    [Description("Show what this agent is doing on its botling. Use it for states hooks cannot see: waiting on another agent, a pull request or a background task, needing the user, or done. The state holds through the end of the turn and clears on the next prompt or tool call.")]
    public string SetState(
        [Description("Absolute working directory of this session; identifies the agent.")] string workingDirectory,
        [Description("One of: waiting_agent (blocked on another agent), waiting_pr (blocked on a pull request: review, CI, merge), waiting_task (blocked on a background task or build), needs_you (blocked on the user, when no question prompt is open), done (finished, ready for new work), idle (nothing at all in flight and no session work left), sleeping (going to sleep until the next work period; activity shows while it lasts, then the botling dozes off again until you set any other state, which marks you awake), thinking (working; hooks normally show this). A finished turn shows done by itself and a question prompt shows needs_you by itself, so set those only to correct the botling.")] string state,
        [Description("Short detail shown under the botling, e.g. 'Rita', 'PR 1234', 'CI build'.")] string? detail = null)
    {
        var parsed = Parse(state);
        if (parsed is null)
            return $"Unknown state '{state}'.";

        var result = registry.Update(workingDirectory, current =>
            current with { State = parsed.Value, Detail = detail, Declared = parsed != AgentState.Thinking, Asleep = parsed == AgentState.Sleeping });
        return $"{result.Name} is now {result.State}{(detail is null ? "" : $" ({detail})")}.";
    }

    [McpServerTool(Name = "register_session")]
    [Description("Tell Botlings this session's claude.ai URL, so clicking its botling opens it. Botlings usually finds it in the transcript; call this only to correct it.")]
    public string RegisterSession(
        [Description("Absolute working directory of this session; identifies the agent.")] string workingDirectory,
        [Description("The session's URL, https://claude.ai/code/session_...")] string sessionUrl)
    {
        var url = sessionUrl.Trim();
        if (!SessionUrl.IsValid(url))
            return "Expected a https://claude.ai/code/session_... URL, with nothing after the session id.";

        var result = registry.Update(workingDirectory, current => current with { SessionUrl = url });
        return $"Clicking {result.Name} now opens {url}.";
    }

    [McpServerTool(Name = "set_color")]
    [Description("Choose the colour of this agent's botling. It persists across restarts. Pick something clear of the other agents' colours (see list_agents).")]
    public string SetColor(
        [Description("Absolute working directory of this session; identifies the agent.")] string workingDirectory,
        [Description("A hue in degrees (0-359), a #RRGGBB colour, or a name: red, orange, amber, yellow, lime, green, mint, teal, cyan, sky, blue, indigo, violet, purple, magenta, pink, rose, or white.")] string color)
    {
        if (ColorHue.IsWhite(color))
            return $"{registry.SetWhite(workingDirectory).Name} is now white.";

        if (ColorHue.Parse(color) is not { } hue)
            return $"Could not read '{color}' as a colour.";

        var result = registry.SetHue(workingDirectory, hue);
        var near = registry.All()
            .Where(a => a.Key != result.Key && a.Hue is { } h && Math.Min(Math.Abs(h - hue), 360 - Math.Abs(h - hue)) < 25)
            .Select(a => a.Name).ToList();
        return $"{result.Name} is now hue {hue}." + (near.Count > 0 ? $" Close to {string.Join(", ", near)}; consider another." : "");
    }

    public static readonly string[] Emotes = ["happy", "sad", "surprised", "wink", "love", "angry", "confused"];

    [McpServerTool(Name = "emote")]
    [Description("Flash an expression on this agent's botling for a few seconds, then return to its state face. For moments worth a reaction: a merged PR, a green build, a stubborn bug, a thank-you.")]
    public string Emote(
        [Description("Absolute working directory of this session; identifies the agent.")] string workingDirectory,
        [Description("One of: happy, sad, surprised, wink, love, angry, confused.")] string emote,
        [Description("How long to show it, 1-30 seconds.")] int seconds = 5)
    {
        var name = emote.Trim().ToLowerInvariant();
        if (!Emotes.Contains(name))
            return $"Unknown emote '{emote}'. Use one of: {string.Join(", ", Emotes)}.";

        var until = DateTimeOffset.Now.AddSeconds(Math.Clamp(seconds, 1, 30));
        var result = registry.Update(workingDirectory, current => current with { Emote = name, EmoteUntil = until });
        return $"{result.Name} shows {name}.";
    }

    [McpServerTool(Name = "list_agents", ReadOnly = true)]
    [Description("List every agent Botlings knows about, on this machine and its peers, with state, detail and how long it has held that state.")]
    public string ListAgents() => string.Join('\n', registry.All()
        .OrderBy(a => a.Host).ThenBy(a => a.Name)
        .Select(a => $"{a.Name} ({a.Host}): {a.State}{(a.Detail is null ? "" : $" [{a.Detail}]")}, {(int)(DateTimeOffset.Now - a.Since).TotalMinutes} min, hue {a.Hue?.ToString() ?? "-"}"));

    static AgentState? Parse(string state) => state.Trim().ToLowerInvariant().Replace("-", "_") switch
    {
        "needs_you" or "attention" => AgentState.NeedsYou,
        "waiting_agent" => AgentState.WaitingAgent,
        "waiting_pr" => AgentState.WaitingPr,
        "waiting_task" or "waiting" => AgentState.WaitingTask,
        "done" => AgentState.Done,
        "idle" => AgentState.Idle,
        "thinking" => AgentState.Thinking,
        "sleeping" or "asleep" or "sleep" => AgentState.Sleeping,
        _ => null,
    };
}
