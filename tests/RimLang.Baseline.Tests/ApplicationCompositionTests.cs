using RimLang.Application;
using RimLang.Application.Files;
using RimLang.ModKit.Logic;
using RimLang.UpdateGameText;

namespace RimLang.Baseline.Tests;

public class ApplicationCompositionTests
{
    private const string Sha = "0123456789abcdef0123456789abcdef01234567";

    [Fact]
    public void SettingsFiles_KeepTheTwoConfigurationsUnderTheChosenDirectory()
    {
        using var workspace = new TemporaryDirectory();
        string settingsDirectory = Path.Combine(workspace.Path, "settings");
        using var application = new ApplicationComposition(settingsDirectory);

        new ModKitSettings { ModFolder = "mod folder" }.Save(application.ModKitSettingsPath);
        new GameTextSettings { GamePath = "game folder" }.Save(application.GameTextSettingsPath);

        Assert.Equal(Path.Combine(settingsDirectory, "modkit.json"), application.ModKitSettingsPath);
        Assert.Equal(Path.Combine(settingsDirectory, "game-text.json"), application.GameTextSettingsPath);
        Assert.Equal("mod folder", ModKitSettings.Load(application.ModKitSettingsPath).ModFolder);
        Assert.Equal("game folder", GameTextSettings.Load(application.GameTextSettingsPath).GamePath);
    }

    [Fact]
    public void FirstLaunch_ImportsEachLegacyFileAndKeepsOriginalsAfterSubsequentLaunches()
    {
        using var workspace = new TemporaryDirectory();
        string roaming = Path.Combine(workspace.Path, "roaming");
        string profile = Path.Combine(workspace.Path, "profile");
        string modPath = Path.Combine(workspace.Path, "Каталог мода");
        string gamePath = Path.Combine(workspace.Path, "Каталог игры");
        Directory.CreateDirectory(Path.Combine(modPath, "Languages", "Русский"));
        Directory.CreateDirectory(Path.Combine(gamePath, "Data"));
        modPath = LocalPathPicker.ResolveDirectory(modPath);
        string oldModKit = ModKitPath(roaming, "0.1+commit");
        string oldGameText = GameTextPath(roaming);
        new ModKitSettings { ModFolder = modPath, Language = "Русский", LastToolId = "rename" }.Save(oldModKit);
        new GameTextSettings
        {
            GamePath = gamePath, Language = "Русский тестовый", Repository = "owner/translation", Sha = Sha, DebugMode = true
        }.Save(oldGameText);
        byte[] originalModKit = File.ReadAllBytes(oldModKit);
        byte[] originalGameText = File.ReadAllBytes(oldGameText);

        using (var first = new ApplicationComposition(profile, roaming))
        {
            var modKit = ModKitSettings.Load(first.ModKitSettingsPath);
            Assert.Equal(modPath, modKit.ModFolder);
            Assert.Equal("Русский", modKit.Language);
            var mod = new ModKitWorkspace(first.ModKitSettingsPath).Snapshot;
            Assert.Equal("rename", mod.ToolId);
            Assert.Equal("Русский", mod.Language);
            Assert.Equal(modPath, mod.ModFolder);
            var game = first.CreateGameUpdateWorkspace().Snapshot;
            Assert.Equal(gamePath, game.Options.GamePath);
            Assert.Equal("Русский тестовый", game.Options.Language);
            Assert.Equal("owner/translation", game.Options.Repository);
            Assert.Equal(Sha, game.InstalledRevision);
            Assert.True(game.Options.DryRun);
            Assert.Equal(originalModKit, File.ReadAllBytes(oldModKit));
            Assert.Equal(originalGameText, File.ReadAllBytes(oldGameText));

            new ModKitSettings { LastToolId = "comments" }.Save(first.ModKitSettingsPath);
            new GameTextSettings().Save(first.GameTextSettingsPath);
        }

        using var second = new ApplicationComposition(profile, roaming);
        Assert.Equal("comments", new ModKitWorkspace(second.ModKitSettingsPath).Snapshot.ToolId);
        Assert.Empty(second.CreateGameUpdateWorkspace().Snapshot.Options.GamePath);
        Assert.Equal(GameTextSettings.InitialSha, second.CreateGameUpdateWorkspace().Snapshot.InstalledRevision);
        Assert.Equal(originalModKit, File.ReadAllBytes(oldModKit));
        Assert.Equal(originalGameText, File.ReadAllBytes(oldGameText));
    }

    [Fact]
    public void NewProfile_StartsWithDefaultsWhenLegacyFilesAreAbsentOrDamaged()
    {
        using var workspace = new TemporaryDirectory();
        string roaming = Path.Combine(workspace.Path, "roaming");
        string profile = Path.Combine(workspace.Path, "profile");
        string legacyModKit = ModKitPath(roaming, "0.1");
        Directory.CreateDirectory(Path.GetDirectoryName(legacyModKit)!);
        File.WriteAllText(legacyModKit, "{ invalid");

        using var application = new ApplicationComposition(profile, roaming);
        Assert.False(Directory.Exists(profile));
        Assert.Equal("structure", new ModKitWorkspace(application.ModKitSettingsPath).Snapshot.ToolId);
        var game = application.CreateGameUpdateWorkspace().Snapshot;
        Assert.Equal(GameTextSettings.DefaultRepository, game.Options.Repository);
        Assert.Equal(GameTextSettings.InitialSha, game.InstalledRevision);
        Assert.Equal("{ invalid", File.ReadAllText(legacyModKit));
    }

    [Fact]
    public void Import_UsesNewestReadableLegacyVersionAndLeavesDamagedNewFileInPlace()
    {
        using var workspace = new TemporaryDirectory();
        string roaming = Path.Combine(workspace.Path, "roaming");
        string profile = Path.Combine(workspace.Path, "profile");
        var older = ModKitPath(roaming, "0.1+old");
        var latest = ModKitPath(roaming, "0.1+latest");
        var damaged = ModKitPath(roaming, "0.1+damaged");
        new ModKitSettings { LastToolId = "encoding" }.Save(older);
        new ModKitSettings { LastToolId = "rename" }.Save(latest);
        Directory.CreateDirectory(Path.GetDirectoryName(damaged)!);
        File.WriteAllText(damaged, "{ invalid legacy");
        var now = DateTime.UtcNow;
        File.SetLastWriteTimeUtc(older, now.AddMinutes(-5));
        File.SetLastWriteTimeUtc(latest, now.AddMinutes(-3));
        File.SetLastWriteTimeUtc(damaged, now.AddMinutes(-1));
        new GameTextSettings { GamePath = Path.Combine(workspace.Path, "game"), Sha = Sha }.Save(GameTextPath(roaming));
        Directory.CreateDirectory(profile);
        string newGame = Path.Combine(profile, "game-text.json");
        File.WriteAllText(newGame, "{ invalid current");

        using var application = new ApplicationComposition(profile, roaming);
        Assert.Equal("rename", ModKitSettings.Load(application.ModKitSettingsPath).LastToolId);
        Assert.Equal("{ invalid current", File.ReadAllText(newGame));
        Assert.Equal(GameTextSettings.InitialSha, application.CreateGameUpdateWorkspace().Snapshot.InstalledRevision);
    }

    [Fact]
    public void Import_DiscardsShaWithoutGamePathButKeepsOtherSettings()
    {
        using var workspace = new TemporaryDirectory();
        string roaming = Path.Combine(workspace.Path, "roaming");
        string source = GameTextPath(roaming);
        new GameTextSettings { Repository = "owner/translation", Sha = Sha, DebugMode = true }.Save(source);

        using var application = new ApplicationComposition(Path.Combine(workspace.Path, "profile"), roaming);
        var settings = GameTextSettings.Load(application.GameTextSettingsPath);
        Assert.Equal(GameTextSettings.InitialSha, settings.Sha);
        Assert.Equal("owner/translation", settings.Repository);
        Assert.True(settings.DebugMode);
        Assert.Equal(Sha, GameTextSettings.Load(source).Sha);
    }

    [Fact]
    public void ImportedSha_IsIgnoredWhenItsStoredConfigurationDiffers()
    {
        using var workspace = new TemporaryDirectory();
        string roaming = Path.Combine(workspace.Path, "roaming");
        string legacyGame = GameTextPath(roaming);
        string gamePath = Path.Combine(workspace.Path, "game");
        new GameTextSettings { GamePath = gamePath, Sha = Sha }.Save(legacyGame);

        using var application = new ApplicationComposition(Path.Combine(workspace.Path, "profile"), roaming);
        GameTextSettings settings = GameTextSettings.Load(application.GameTextSettingsPath);
        Assert.Equal(new GameTextInstallation(gamePath, GameTextSettings.DefaultRepository, GameTextSettings.DefaultLanguage), settings.InstalledFor);

        settings.Repository = "other/translation";
        settings.Save(application.GameTextSettingsPath);
        var snapshot = application.CreateGameUpdateWorkspace().Snapshot;
        Assert.Equal("other/translation", snapshot.Options.Repository);
        Assert.Equal(GameTextSettings.InitialSha, snapshot.InstalledRevision);
    }

    private static string ModKitPath(string roaming, string version) =>
        Path.Combine(roaming, "OliveWizard", "RimLang.ModKit", version, "settings.json");

    private static string GameTextPath(string roaming) =>
        Path.Combine(roaming, "VRE", "RimLang.UpdateGameText", "1.0+commit", "settings.json");
}
