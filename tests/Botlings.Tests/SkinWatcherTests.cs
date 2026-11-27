using Botlings.Model;
using Xunit;

namespace Botlings.Tests;

/// <summary>Editing, adding or removing a skin takes effect without a restart.</summary>
public sealed class SkinWatcherTests : IDisposable
{
    readonly string _root = Path.Combine(Path.GetTempPath(), $"botlings-watch-{Guid.NewGuid():N}");

    public SkinWatcherTests() => Directory.CreateDirectory(_root);

    [Fact]
    public async Task A_change_anywhere_in_a_skin_folder_is_reported_once_it_settles()
    {
        var changes = 0;
        var settled = new TaskCompletionSource();
        using var watcher = new SkinWatcher([_root, Path.Combine(_root, "missing")], TimeSpan.FromMilliseconds(200), () =>
        {
            Interlocked.Increment(ref changes);
            settled.TrySetResult();
        });

        var skin = Path.Combine(_root, "skull", "face");
        Directory.CreateDirectory(skin);
        for (var i = 0; i < 5; i++)
            await File.WriteAllTextAsync(Path.Combine(skin, $"f{i}.png"), "x", TestContext.Current.CancellationToken);

        await settled.Task.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
        await Task.Delay(500, TestContext.Current.CancellationToken);
        Assert.Equal(1, changes);
    }

    [Fact]
    public async Task A_skins_folder_created_later_is_watched_too()
    {
        var late = Path.Combine(_root, "later");
        var settled = new TaskCompletionSource();
        using var watcher = new SkinWatcher([late], TimeSpan.FromMilliseconds(100), () => settled.TrySetResult());

        Directory.CreateDirectory(Path.Combine(late, "skull"));

        await settled.Task.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
    }

    public void Dispose()
    {
        if (Directory.Exists(_root))
            Directory.Delete(_root, recursive: true);
    }
}
