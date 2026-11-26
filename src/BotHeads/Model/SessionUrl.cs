using System.Text.RegularExpressions;

namespace BotHeads.Model;

/// <summary>
/// The only link BotHeads ever opens. A click on a head hands it to the claude:// handler, so anything looser could open
/// another route in Claude Desktop, such as a new chat with a prompt filled in.
/// </summary>
public static partial class SessionUrl
{
    public static bool IsValid(string? url) => url is not null && Pattern().IsMatch(url);

    [GeneratedRegex(@"^https://claude\.ai/code/session_[A-Za-z0-9]{1,64}$")]
    private static partial Regex Pattern();
}
