using RimLang.Application;
using RimLang.ModKit.Logic;
using RimLang.UpdateGameText;

namespace RimLang.Baseline.Tests;

public class ApplicationCompositionTests
{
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
}
