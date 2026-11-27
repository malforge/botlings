namespace Botlings.Model;

/// <summary>
/// Maps a checkout folder name to an agent name; matches any segment of the session's working directory.
/// <see cref="Hue"/> (0-360) tints the agent's botling; <see cref="Number"/>, when set, is printed on it.
/// </summary>
public sealed record AgentMapping(string Folder, string Name, int? Hue = null, int? Number = null);
