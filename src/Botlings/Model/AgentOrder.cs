namespace Botlings.Model;

/// <summary>
/// The strip's left-to-right order. It uses only what every machine knows about a botling, so all machines show the same
/// order: numbered agents first by number, then the rest by name and host.
/// </summary>
public sealed class AgentOrder : IComparer<AgentSnapshot>
{
    public static readonly AgentOrder Comparer = new();

    public int Compare(AgentSnapshot? x, AgentSnapshot? y)
    {
        if (ReferenceEquals(x, y))
            return 0;
        if (x is null)
            return -1;
        if (y is null)
            return 1;

        var byNumber = (x.Number ?? int.MaxValue).CompareTo(y.Number ?? int.MaxValue);
        if (byNumber != 0)
            return byNumber;
        var byName = StringComparer.OrdinalIgnoreCase.Compare(x.Name, y.Name);
        return byName != 0 ? byName : StringComparer.OrdinalIgnoreCase.Compare(x.Host, y.Host);
    }
}
