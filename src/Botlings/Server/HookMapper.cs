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

    public static bool IsOwnTool(string toolName) => OwnToolPrefixes.Any(p => toolName.StartsWith(p, StringComparison.Ordinal));

    /// <summary>The detail a botling shows while a question prompt waits on the user.</summary>
    const string QuestionDetail = "question";

    static readonly HashSet<string> AskingTools = new(StringComparer.Ordinal) { "AskUserQuestion", "ExitPlanMode" };

    public static AgentSnapshot? Apply(AgentSnapshot current, string hookEvent, string? toolName, string? notificationType, string? message)
    {
        switch (hookEvent)
        {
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

            case "SessionEnd":
                return current with { State = AgentState.Offline, Detail = null, Declared = false, SessionUrl = null, DesktopSession = null, Asleep = false };

            default:
                return null;
        }
    }

    static AgentSnapshot Thinking(AgentSnapshot current) =>
        current with { State = AgentState.Thinking, Detail = null, Declared = false };
}
