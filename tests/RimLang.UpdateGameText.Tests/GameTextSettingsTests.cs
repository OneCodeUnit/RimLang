using System.IO;

namespace RimLang.UpdateGameText.Tests;

public class GameTextSettingsTests
{
    [Fact]
    public void Load_MissingFile_ReturnsDefaults()
    {
        using var dir = new TempDirectory();

        var settings = GameTextSettings.Load(Path.Combine(dir.Path, "settings.json"));

        Assert.Equal(GameTextSettings.DefaultRepository, settings.Repository);
        Assert.Equal(GameTextSettings.DefaultLanguage, settings.Language);
        Assert.Equal(GameTextSettings.InitialSha, settings.Sha);
        Assert.False(settings.DebugMode);
    }

    [Fact]
    public void Load_CorruptedFile_ReturnsDefaults()
    {
        using var dir = new TempDirectory();
        string path = dir.WriteFile("settings.json", "{ not json");

        var settings = GameTextSettings.Load(path);

        Assert.Equal(GameTextSettings.DefaultRepository, settings.Repository);
    }

    [Fact]
    public void SaveThenLoad_RoundTripsAllValues()
    {
        using var dir = new TempDirectory();
        string path = Path.Combine(dir.Path, "nested", "settings.json");
        var settings = new GameTextSettings
        {
            GamePath = @"C:\Games\RimWorld",
            Repository = "Owner/Repo",
            Language = "Russian",
            Sha = "abcdef123",
            DebugMode = true
        };

        settings.Save(path);
        var loaded = GameTextSettings.Load(path);

        Assert.Equal(@"C:\Games\RimWorld", loaded.GamePath);
        Assert.Equal("Owner/Repo", loaded.Repository);
        Assert.Equal("Russian", loaded.Language);
        Assert.Equal("abcdef123", loaded.Sha);
        Assert.True(loaded.DebugMode);
    }

    [Fact]
    public void Save_DoesNotLeaveTemporaryFileBehind()
    {
        using var dir = new TempDirectory();
        string path = Path.Combine(dir.Path, "settings.json");

        new GameTextSettings().Save(path);

        Assert.True(File.Exists(path));
        Assert.False(File.Exists(path + ".tmp"));
    }

    [Fact]
    public void RestoreDefaults_ResetsEverything()
    {
        var settings = new GameTextSettings
        {
            GamePath = "x",
            Repository = "a/b",
            Language = "German",
            Sha = "123456",
            DebugMode = true
        };

        settings.RestoreDefaults();

        Assert.Equal(string.Empty, settings.GamePath);
        Assert.Equal(GameTextSettings.DefaultRepository, settings.Repository);
        Assert.Equal(GameTextSettings.DefaultLanguage, settings.Language);
        Assert.Equal(GameTextSettings.InitialSha, settings.Sha);
        Assert.False(settings.DebugMode);
    }
}
