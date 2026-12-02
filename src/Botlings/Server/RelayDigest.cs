using Botlings.Model;

namespace Botlings.Server;

/// <summary>
/// One machine's botlings as sent through the relay. <see cref="NextBy"/> is when the next digest is due at the latest,
/// so a receiver knows when silence means the machine is gone. <see cref="Goodbye"/> says it is leaving now.
/// <see cref="Complete"/> says <see cref="Agents"/> is every botling the machine has, none left out to fit.
/// </summary>
public sealed record RelayDigest(string Host, DateTimeOffset SentAt, DateTimeOffset NextBy, bool Goodbye, IReadOnlyList<AgentSnapshot> Agents, bool Complete = false);
