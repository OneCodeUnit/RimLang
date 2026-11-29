using RimLang.ModKit.Logic;
using System.IO;

namespace RimLang.ModKit.Tests;

public class ModKitSettingsTests
{
    [Fact]
    public void Load_MissingFile_ReturnsDefaults()
    {
        using var dir = new TempDirectory();

        var settings = ModKitSettings.Load(Path.Combine(dir.Path, "settings.json"));

        Assert.Equal(string.Empty, settings.ModFolder);
        Assert.Equal(ModKitSettings.DefaultLanguage, settings.Language);
        Assert.Equal(string.Empty, settings.LastToolId);
    }

    [Fact]
    public void Load_CorruptedFile_ReturnsDefaults()
    {
        using var dir = new TempDirectory();
        string path = dir.WriteFile("settings.json", "{ not json");

        var settings = ModKitSettings.Load(path);

        Assert.Equal(ModKitSettings.DefaultLanguage, settings.Language);
    }

    [Fact]
    public void SaveThenLoad_RoundTripsAllValues()
    {
        using var dir = new TempDirectory();
        string path = Path.Combine(dir.Path, "nested", "settings.json");
        var settings = new ModKitSettings
        {
            ModFolder = @"D:\Translations\Some Mod",
            Language = "German",
            LastToolId = "rename"
        };

        settings.Save(path);
        var loaded = ModKitSettings.Load(path);

        Assert.Equal(@"D:\Translations\Some Mod", loaded.ModFolder);
        Assert.Equal("German", loaded.Language);
        Assert.Equal("rename", loaded.LastToolId);
    }

    [Fact]
    public void Save_DoesNotLeaveTemporaryFileBehind()
    {
        using var dir = new TempDirectory();
        string path = Path.Combine(dir.Path, "settings.json");

        new ModKitSettings().Save(path);

        Assert.True(File.Exists(path));
        Assert.False(File.Exists(path + ".tmp"));
    }
}
