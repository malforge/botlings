using System.ComponentModel;
using BotHeads.Model;
using ModelContextProtocol.Server;

namespace BotHeads.Server;

[McpServerToolType]
public sealed class BotHeadsTools(AgentRegistry registry)
{
    [McpServerTool(Name = "set_state")]
    [Description("Show what this agent is doing on its BotHead. Use it for states hooks cannot see: waiting on another agent, a pull request or a background task, needing the user, or done. The state holds through the end of the turn and clears on the next prompt or tool call.")]
    public string SetState(
        [Description("Absolute working directory of this session; identifies the agent.")] string workingDirectory,
        [Description("One of: needs_you, waiting_agent, waiting_pr, waiting_task, done, idle, thinking.")] string state,
        [Description("Short detail shown under the head, e.g. 'Rita', 'PR 1234', 'CI build'.")] string? detail = null)
    {
        var parsed = Parse(state);
        if (parsed is null)
            return $"Unknown state '{state}'.";

        var result = registry.Update(workingDirectory, current =>
            current with { State = parsed.Value, Detail = detail, Declared = parsed != AgentState.Thinking });
        return $"{result.Name} is now {result.State}{(detail is null ? "" : $" ({detail})")}.";
    }

    [McpServerTool(Name = "register_session")]
    [Description("Tell BotHeads this session's claude.ai URL, so double-clicking its head opens it. Call once per session, with the URL from the Claude-Session line when you have one.")]
    public string RegisterSession(
        [Description("Absolute working directory of this session; identifies the agent.")] string workingDirectory,
        [Description("The session's URL, https://claude.ai/code/session_...")] string sessionUrl)
    {
        if (!Uri.TryCreate(sessionUrl.Trim(), UriKind.Absolute, out var uri)
            || uri.Scheme != Uri.UriSchemeHttps || uri.Host != "claude.ai" || !uri.AbsolutePath.StartsWith("/code/", StringComparison.Ordinal))
            return "Expected a https://claude.ai/code/... URL.";

        var result = registry.Update(workingDirectory, current => current with { SessionUrl = uri.ToString() });
        return $"Double-clicking {result.Name} now opens {uri}.";
    }

    public static readonly string[] Emotes = ["happy", "sad", "surprised", "wink", "love", "angry", "confused"];

    [McpServerTool(Name = "emote")]
    [Description("Flash an expression on this agent's BotHead for a few seconds, then return to its state face. For moments worth a reaction: a merged PR, a green build, a stubborn bug, a thank-you.")]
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
    [Description("List every agent BotHeads knows about, on this machine and its peers, with state, detail and how long it has held that state.")]
    public string ListAgents() => string.Join('\n', registry.All()
        .OrderBy(a => a.Host).ThenBy(a => a.Name)
        .Select(a => $"{a.Name} ({a.Host}): {a.State}{(a.Detail is null ? "" : $" [{a.Detail}]")}, {(int)(DateTimeOffset.Now - a.Since).TotalMinutes} min"));

    static AgentState? Parse(string state) => state.Trim().ToLowerInvariant().Replace("-", "_") switch
    {
        "needs_you" or "attention" => AgentState.NeedsYou,
        "waiting_agent" => AgentState.WaitingAgent,
        "waiting_pr" => AgentState.WaitingPr,
        "waiting_task" or "waiting" => AgentState.WaitingTask,
        "done" => AgentState.Done,
        "idle" => AgentState.Idle,
        "thinking" => AgentState.Thinking,
        _ => null,
    };
}
