namespace Botlings.Server;

/// <summary>A message read from an ntfy subscription: its id, when the server received it, and its text.</summary>
public sealed record NtfyMessage(string Id, DateTimeOffset Time, string Text);
