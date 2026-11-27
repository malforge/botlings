using System.Buffers.Binary;
using Botlings.Model;
using Xunit;

namespace Botlings.Tests;

/// <summary>A skin is a folder of pictures under fixed names; nothing in it can point anywhere else or be anything but a PNG.</summary>
public sealed class SkinFolderTests : IDisposable
{
    readonly string _root = Path.Combine(Path.GetTempPath(), $"botlings-skins-{Guid.NewGuid():N}");

    string Skin(string name, string? manifest = """{"name":"Chrome","author":"Someone","tintOpacity":0.5}""")
    {
        var dir = Path.Combine(_root, name);
        Directory.CreateDirectory(dir);
        if (manifest is not null)
            File.WriteAllText(Path.Combine(dir, "skin.json"), manifest);
        return dir;
    }

    static void Png(string dir, string file, int width = 208, int height = 168)
    {
        var path = Path.Combine(dir, file);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var bytes = new byte[33];
        new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A }.CopyTo(bytes, 0);
        BinaryPrimitives.WriteInt32BigEndian(bytes.AsSpan(8), 13);
        "IHDR"u8.CopyTo(bytes.AsSpan(12));
        BinaryPrimitives.WriteInt32BigEndian(bytes.AsSpan(16), width);
        BinaryPrimitives.WriteInt32BigEndian(bytes.AsSpan(20), height);
        File.WriteAllBytes(path, bytes);
    }

    [Fact]
    public void A_complete_skin_lists_its_layers_by_state_and_emote()
    {
        var dir = Skin("chrome");
        Png(dir, "shell.png");
        Png(dir, "tint.png");
        Png(dir, "face/default.png");
        Png(dir, "face/needs_you.png");
        Png(dir, "emote/happy.png");

        var skin = SkinFolder.Read(dir)!;

        Assert.Equal("chrome", skin.Id);
        Assert.Equal("Chrome", skin.Name);
        Assert.Equal(0.5, skin.TintOpacity);
        Assert.Equal(Path.Combine(dir, "tint.png"), skin.Tint);
        Assert.Null(skin.Overlay);
        Assert.Equal(Path.Combine(dir, "face", "needs_you.png"), skin.Faces[AgentState.NeedsYou]);
        Assert.False(skin.Faces.ContainsKey(AgentState.Thinking));
        Assert.Equal(Path.Combine(dir, "emote", "happy.png"), skin.Emotes["happy"]);
    }

    [Fact]
    public void A_skin_needs_a_manifest_and_a_shell()
    {
        var noManifest = Skin("a", manifest: null);
        Png(noManifest, "shell.png");
        var noShell = Skin("b");
        Png(noShell, "face/default.png");

        Assert.Null(SkinFolder.Read(noManifest));
        Assert.Null(SkinFolder.Read(noShell));
    }

    [Fact]
    public void A_file_that_is_not_a_png_is_left_out()
    {
        var dir = Skin("fake");
        Png(dir, "shell.png");
        File.WriteAllText(Path.Combine(dir, "tint.png"), "<svg onload=...>");
        var badShell = Skin("fakeshell");
        File.WriteAllText(Path.Combine(badShell, "shell.png"), "MZ");

        Assert.Null(SkinFolder.Read(dir)!.Tint);
        Assert.Null(SkinFolder.Read(badShell));
    }

    [Fact]
    public void An_oversized_picture_is_left_out()
    {
        var dir = Skin("huge");
        Png(dir, "shell.png");
        Png(dir, "face/default.png", 8000, 8000);

        Assert.Null(SkinFolder.Read(dir)!.DefaultFace);
    }

    [Fact]
    public void The_manifest_is_cleaned_up()
    {
        var dir = Skin("odd", """{"name":"Evil\u0007Skull Of Doom Forever And Ever More","tintOpacity":7}""");
        Png(dir, "shell.png");

        var skin = SkinFolder.Read(dir)!;

        Assert.Equal("EvilSkull Of Doom Forever And Ev", skin.Name);
        Assert.Equal(1, skin.TintOpacity);
    }

    [Fact]
    public void A_broken_manifest_falls_back_to_the_folder_name()
    {
        var dir = Skin("plain", "not json");
        Png(dir, "shell.png");

        Assert.Equal("plain", SkinFolder.Read(dir)!.Name);
    }

    [Fact]
    public void A_users_skin_replaces_a_bundled_one_of_the_same_folder_name()
    {
        var bundled = Path.Combine(_root, "bundled");
        var user = Path.Combine(_root, "user");
        foreach (var (root, name) in new[] { (bundled, "One"), (user, "Mine") })
        {
            var dir = Path.Combine(root, "skull");
            Directory.CreateDirectory(dir);
            File.WriteAllText(Path.Combine(dir, "skin.json"), $$"""{"name":"{{name}}"}""");
            Png(dir, "shell.png");
        }

        var skins = SkinFolder.Discover(bundled, user, Path.Combine(_root, "missing"));

        Assert.Equal("Mine", Assert.Single(skins).Name);
    }

    public void Dispose()
    {
        if (Directory.Exists(_root))
            Directory.Delete(_root, recursive: true);
    }
}
