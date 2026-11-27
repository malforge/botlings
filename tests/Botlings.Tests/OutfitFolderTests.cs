using System.Buffers.Binary;
using Botlings.Model;
using Xunit;

namespace Botlings.Tests;

/// <summary>An outfit is a folder of pictures under fixed names; nothing in it can point anywhere else or be anything but a PNG.</summary>
public sealed class OutfitFolderTests : IDisposable
{
    readonly string _root = Path.Combine(Path.GetTempPath(), $"botlings-outfits-{Guid.NewGuid():N}");

    string Outfit(string name, string? manifest = """{"name":"Santa hats","author":"Someone","tintOpacity":0.5}""")
    {
        var dir = Path.Combine(_root, name);
        Directory.CreateDirectory(dir);
        if (manifest is not null)
            File.WriteAllText(Path.Combine(dir, "outfit.json"), manifest);
        return dir;
    }

    static void Png(string dir, string file, int width = 208, int height = 168)
    {
        var bytes = new byte[33];
        new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A }.CopyTo(bytes, 0);
        BinaryPrimitives.WriteInt32BigEndian(bytes.AsSpan(8), 13);
        "IHDR"u8.CopyTo(bytes.AsSpan(12));
        BinaryPrimitives.WriteInt32BigEndian(bytes.AsSpan(16), width);
        BinaryPrimitives.WriteInt32BigEndian(bytes.AsSpan(20), height);
        File.WriteAllBytes(Path.Combine(dir, file), bytes);
    }

    [Fact]
    public void An_outfit_is_an_overlay_and_an_optional_colour_mask()
    {
        var dir = Outfit("santa");
        Png(dir, "overlay.png");
        Png(dir, "tint.png");

        var outfit = OutfitFolder.Read(dir)!;

        Assert.Equal("santa", outfit.Id);
        Assert.Equal("Santa hats", outfit.Name);
        Assert.Equal("Someone", outfit.Author);
        Assert.Equal(0.5, outfit.TintOpacity);
        Assert.Equal(Path.Combine(dir, "overlay.png"), outfit.Overlay);
        Assert.Equal(Path.Combine(dir, "tint.png"), outfit.Tint);
    }

    [Fact]
    public void An_outfit_needs_a_manifest_and_an_overlay()
    {
        var noManifest = Outfit("a", manifest: null);
        Png(noManifest, "overlay.png");
        var noOverlay = Outfit("b");
        Png(noOverlay, "tint.png");

        Assert.Null(OutfitFolder.Read(noManifest));
        Assert.Null(OutfitFolder.Read(noOverlay));
    }

    [Fact]
    public void A_file_that_is_not_a_png_is_left_out()
    {
        var dir = Outfit("fake");
        Png(dir, "overlay.png");
        File.WriteAllText(Path.Combine(dir, "tint.png"), "<svg onload=...>");
        var badOverlay = Outfit("fakeoverlay");
        File.WriteAllText(Path.Combine(badOverlay, "overlay.png"), "MZ");

        Assert.Null(OutfitFolder.Read(dir)!.Tint);
        Assert.Null(OutfitFolder.Read(badOverlay));
    }

    [Fact]
    public void An_oversized_picture_is_left_out()
    {
        var dir = Outfit("huge");
        Png(dir, "overlay.png");
        Png(dir, "tint.png", 8000, 8000);

        Assert.Null(OutfitFolder.Read(dir)!.Tint);
    }

    [Fact]
    public void The_manifest_is_cleaned_up()
    {
        var dir = Outfit("odd", """{"name":"Evil\u0007Hat Of Doom Forever And Ever More More","tintOpacity":7}""");
        Png(dir, "overlay.png");

        var outfit = OutfitFolder.Read(dir)!;

        Assert.Equal("EvilHat Of Doom Forever And Ever", outfit.Name);
        Assert.Equal(1, outfit.TintOpacity);
    }

    [Fact]
    public void A_broken_manifest_falls_back_to_the_folder_name()
    {
        var dir = Outfit("plain", "not json");
        Png(dir, "overlay.png");

        Assert.Equal("plain", OutfitFolder.Read(dir)!.Name);
    }

    [Fact]
    public void A_users_outfit_replaces_a_bundled_one_of_the_same_folder_name()
    {
        var bundled = Path.Combine(_root, "bundled");
        var user = Path.Combine(_root, "user");
        foreach (var (root, name) in new[] { (bundled, "One"), (user, "Mine") })
        {
            var dir = Path.Combine(root, "hat");
            Directory.CreateDirectory(dir);
            File.WriteAllText(Path.Combine(dir, "outfit.json"), $$"""{"name":"{{name}}"}""");
            Png(dir, "overlay.png");
        }

        var outfits = OutfitFolder.Discover(bundled, user, Path.Combine(_root, "missing"));

        Assert.Equal("Mine", Assert.Single(outfits).Name);
    }

    public void Dispose()
    {
        if (Directory.Exists(_root))
            Directory.Delete(_root, recursive: true);
    }
}
