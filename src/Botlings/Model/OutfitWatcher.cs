namespace Botlings.Model;

/// <summary>
/// Reports when anything under the outfit roots changes, once the burst of file events has settled, so an outfit being
/// copied in or saved from an image editor takes effect without a restart. A root that does not exist yet is watched
/// from its nearest existing parent, so creating it counts too.
/// </summary>
public sealed class OutfitWatcher : IDisposable
{
    readonly List<FileSystemWatcher> _watchers = [];
    readonly string[] _roots;
    readonly Timer _settle;
    readonly TimeSpan _delay;

    public OutfitWatcher(IEnumerable<string> roots, TimeSpan settle, Action changed)
    {
        _roots = [.. roots.Select(r => Path.TrimEndingDirectorySeparator(Path.GetFullPath(r)))];
        _delay = settle;
        _settle = new Timer(_ => changed());
        foreach (var watched in _roots.Select(NearestExisting).OfType<string>().Distinct(StringComparer.OrdinalIgnoreCase))
        {
            var watcher = new FileSystemWatcher(watched)
            {
                IncludeSubdirectories = true,
                NotifyFilter = NotifyFilters.FileName | NotifyFilters.DirectoryName | NotifyFilters.LastWrite | NotifyFilters.Size,
            };
            watcher.Created += (_, e) => Seen(e.FullPath);
            watcher.Changed += (_, e) => Seen(e.FullPath);
            watcher.Deleted += (_, e) => Seen(e.FullPath);
            watcher.Renamed += (_, e) => { Seen(e.OldFullPath); Seen(e.FullPath); };
            watcher.EnableRaisingEvents = true;
            _watchers.Add(watcher);
        }
    }

    void Seen(string path)
    {
        if (_roots.Any(root => path.Equals(root, StringComparison.OrdinalIgnoreCase)
                || path.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)))
            _settle.Change(_delay, Timeout.InfiniteTimeSpan);
    }

    static string? NearestExisting(string path)
    {
        for (var dir = path; !string.IsNullOrEmpty(dir); dir = Path.GetDirectoryName(dir))
        {
            if (Directory.Exists(dir))
                return dir;
        }
        return null;
    }

    public void Dispose()
    {
        foreach (var watcher in _watchers)
            watcher.Dispose();
        _settle.Dispose();
    }
}
