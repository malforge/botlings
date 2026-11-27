using Botlings.Model;
using Xunit;

namespace Botlings.Tests;

/// <summary>The app was called BotHeads; its config, state and profiles come along on the first start as Botlings.</summary>
public sealed class LegacyFolderTests : IDisposable
{
    readonly string _root = Path.Combine(Path.GetTempPath(), $"botlings-legacy-{Guid.NewGuid():N}");
    string Legacy => Path.Combine(_root, "BotHeads");
    string Current => Path.Combine(_root, "Botlings");

    [Fact]
    public void The_old_folder_moves_to_the_new_name_with_everything_in_it()
    {
        Directory.CreateDirectory(Path.Combine(Legacy, "profiles", "work"));
        File.WriteAllText(Path.Combine(Legacy, "config.json"), "{\"Token\":\"t\"}");
        File.WriteAllText(Path.Combine(Legacy, "profiles", "work", "state.json"), "[]");

        BotlingsConfig.MoveLegacyFolder(Legacy, Current);

        Assert.False(Directory.Exists(Legacy));
        Assert.Equal("{\"Token\":\"t\"}", File.ReadAllText(Path.Combine(Current, "config.json")));
        Assert.True(File.Exists(Path.Combine(Current, "profiles", "work", "state.json")));
    }

    [Fact]
    public void An_existing_new_folder_is_never_overwritten()
    {
        Directory.CreateDirectory(Legacy);
        Directory.CreateDirectory(Current);
        File.WriteAllText(Path.Combine(Legacy, "config.json"), "old");
        File.WriteAllText(Path.Combine(Current, "config.json"), "new");

        BotlingsConfig.MoveLegacyFolder(Legacy, Current);

        Assert.Equal("new", File.ReadAllText(Path.Combine(Current, "config.json")));
        Assert.True(Directory.Exists(Legacy));
    }

    [Fact]
    public void Nothing_happens_without_an_old_folder()
    {
        BotlingsConfig.MoveLegacyFolder(Legacy, Current);

        Assert.False(Directory.Exists(Current));
    }

    public void Dispose()
    {
        if (Directory.Exists(_root))
            Directory.Delete(_root, recursive: true);
    }
}
