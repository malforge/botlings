using Botlings.Model;
using Xunit;

namespace Botlings.Tests;

/// <summary>Editing, adding or removing an outfit takes effect without a restart.</summary>
public sealed class OutfitWatcherTests : IDisposable
{
    readonly string _root = Path.Combine(Path.GetTempPath(), $"botlings-watch-{Guid.NewGuid():N}");

    public OutfitWatcherTests() => Directory.CreateDirectory(_root);

    [Fact]
    public async Task A_change_anywhere_in_a_outfit_folder_is_reported_once_it_settles()
    {
        var changes = 0;
        var settled = new TaskCompletionSource();
        using var watcher = new OutfitWatcher([_root, Path.Combine(_root, "missing")], TimeSpan.FromMilliseconds(200), () =>
        {
            Interlocked.Increment(ref changes);
            settled.TrySetResult();
        });

        var outfit = Path.Combine(_root, "hat");
        Directory.CreateDirectory(outfit);
        for (var i = 0; i < 5; i++)
            await File.WriteAllTextAsync(Path.Combine(outfit, $"f{i}.png"), "x", TestContext.Current.CancellationToken);

        await settled.Task.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
        await Task.Delay(500, TestContext.Current.CancellationToken);
        Assert.Equal(1, changes);
    }

    [Fact]
    public async Task A_outfits_folder_created_later_is_watched_too()
    {
        var late = Path.Combine(_root, "later");
        var settled = new TaskCompletionSource();
        using var watcher = new OutfitWatcher([late], TimeSpan.FromMilliseconds(100), () => settled.TrySetResult());

        Directory.CreateDirectory(Path.Combine(late, "skull"));

        await settled.Task.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
    }

    public void Dispose()
    {
        if (Directory.Exists(_root))
            Directory.Delete(_root, recursive: true);
    }
}
