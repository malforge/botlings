using Botlings.Model;

namespace Botlings.Server;

/// <summary>Turns one Claude Code hook event into a state change, or null for no change.</summary>
public static class HookMapper
{
    /// <summary>
    /// This app's own MCP tools, which set the state themselves. A session keeps the server name it started with, so one
    /// that registered the server under the app's former name, botheads, still calls its tools by that name.
    /// </summary>
    static readonly string[] OwnToolPrefixes = ["mcp__botlings__", "mcp__botheads__"];

    public const string Glitch = AgentSnapshot.Glitch;

    static readonly TimeSpan GlitchLength = TimeSpan.FromSeconds(1.6);

    public static bool IsOwnTool(string toolName) => OwnToolPrefixes.Any(p => toolName.StartsWith(p, StringComparison.Ordinal));

    /// <summary>The detail a botling shows while a question prompt waits on the user.</summary>
    const string QuestionDetail = "question";

    static readonly HashSet<string> AskingTools = new(StringComparer.Ordinal) { "AskUserQuestion", "ExitPlanMode" };

    /// <param name="agentId">
    /// Set when the hook fires inside a subagent, whose hooks name its session's transcript. Its tool calls say nothing
    /// about the session itself: a background subagent works while the session waits for the user, and a foreground one
    /// runs inside the session's own open tool call. Only its call for the user's permission is news.
    /// </param>
    /// <param name="source">What started a session: after compaction it is the same session carrying on.</param>
    public static AgentSnapshot? Apply(
        AgentSnapshot current, string hookEvent, string? toolName, string? notificationType, string? message, string? agentId = null, string? reason = null,
        string? source = null)
    {
        if (agentId is not null && hookEvent != "Notification")
            return null;
        var next = Map(current, hookEvent, toolName, notificationType, message, reason, source);
        // Anything the session does after compacting, its restart included, says the compaction is over.
        if (hookEvent != "PreCompact" && (next ?? current) is { Emote: AgentSnapshot.Compact } compacted)
            next = compacted with { Emote = null, EmoteUntil = null };
        return next;
    }

    static AgentSnapshot? Map(AgentSnapshot current, string hookEvent, string? toolName, string? notificationType, string? message, string? reason, string? source)
    {
        switch (hookEvent)
        {
            case "PreCompact":
                return current with { Emote = AgentSnapshot.Compact, EmoteUntil = DateTimeOffset.Now + AgentSnapshot.LongestCompact };

            case "SessionStart" when source == "compact":
                return null;

            case "SessionStart":
                return current with { State = AgentState.Idle, Detail = null, Declared = false, Asleep = false };

            case "UserPromptSubmit":
                return Thinking(current);

            case "PreToolUse":
                if (toolName is null || IsOwnTool(toolName))
                    return null;
                if (AskingTools.Contains(toolName))
                    return current with { State = AgentState.NeedsYou, Detail = QuestionDetail, Declared = false };
                return Thinking(current);

            case "PostToolUse":
                if (toolName is null || IsOwnTool(toolName))
                    return null;
                if (AskingTools.Contains(toolName))
                    return Thinking(current);
                // No hook marks a permission being granted; the tool finishing is the first sign of it. A call for the
                // user the agent declared itself, or an open question, still stands.
                return current is { State: AgentState.NeedsYou, Declared: false } && current.Detail != QuestionDetail ? Thinking(current) : null;

            case "Notification":
                // The idle reminder repeats what Stop already said; a permission prompt is new information.
                var idle = notificationType == "idle_prompt"
                    || (notificationType is null && message?.Contains("waiting for your input", StringComparison.OrdinalIgnoreCase) == true);
                if (idle && (current.Declared || current.State is AgentState.Done or AgentState.NeedsYou))
                    return null;
                return current with { State = AgentState.NeedsYou, Detail = idle ? null : message, Declared = false };

            case "Stop":
                return current.Declared || current.State == AgentState.NeedsYou
                    ? null
                    : current with { State = AgentState.Done, Detail = null };

            case "SessionEnd" when reason == "clear":
                // /clear wipes the memory but not the session: the face glitches, and the fresh session carries on here.
                return current with
                {
                    State = AgentState.Idle, Detail = null, Declared = false, Asleep = false, SessionUrl = null, DesktopSession = null,
                    Emote = Glitch, EmoteUntil = DateTimeOffset.Now + GlitchLength, ClearedAt = DateTimeOffset.Now,
                };

            case "SessionEnd":
                return current with { State = AgentState.Offline, Detail = null, Declared = false, SessionUrl = null, DesktopSession = null, Asleep = false };

            default:
                return null;
        }
    }

    /// <summary>
    /// Keeps count of the subagents a session runs, each a drone around its botling: from its launch, or failing that
    /// its first hook, until it stops or the session ends. Each hook from one marks it alive.
    /// </summary>
    public static AgentSnapshot Track(AgentSnapshot current, string hookEvent, string? agentId, DateTimeOffset now)
    {
        if (hookEvent == "SessionEnd")
            return current.Subagents is null ? current : current.WithSubagents(new Dictionary<string, DateTimeOffset>());
        if (agentId is null)
            return current;
        var subagents = new Dictionary<string, DateTimeOffset>(current.Subagents ?? new Dictionary<string, DateTimeOffset>(), StringComparer.Ordinal);
        if (hookEvent == "SubagentStop")
        {
            if (!subagents.Remove(agentId))
                return current;
        }
        else
        {
            subagents[agentId] = now;
        }
        return current.WithSubagents(subagents);
    }

    static AgentSnapshot Thinking(AgentSnapshot current) =>
        current with { State = AgentState.Thinking, Detail = null, Declared = false };
}
