using RimLang.Core.Models.GitHub;
using RimLang.Core.Modules.GameLocalization;
using RimLang.Core.Services;
using RimLang.UpdateGameText;
using RimLang.UpdateGameText.Logic;

namespace RimLang.Baseline.Tests;

[CollectionDefinition("Game update", DisableParallelization = true)]
public class GameUpdateCollection;

[Collection("Game update")]
public class GameUpdateBaselineTests
{
    [Fact]
    public async Task Workflow_UpdatesTwoModulesAndPreservesOtherLanguage()
    {
        using var workspace = new TemporaryDirectory();
        string fixtures = Path.Combine(AppContext.BaseDirectory, "Fixtures", "GameUpdate");
        string game = Path.Combine(workspace.Path, "Game");
        string[] modules = ["Core", "Royalty"];
        string fixtureGame = Path.Combine(fixtures, "Game");
        foreach (string source in Directory.GetFiles(fixtureGame, "*", SearchOption.AllDirectories))
        {
            string target = Path.Combine(game, Path.GetRelativePath(fixtureGame, source));
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.Copy(source, target);
        }

        var settings = new GameTextSettings { GamePath = game };
        string language = settings.Language;
        Assert.True(GameFolder.CanUpdate(game, settings.Repository, language));
        Assert.False(GameFolder.CanUpdate(workspace.Path, settings.Repository, language));

        var github = new FixtureGitHubService(Path.Combine(fixtures, "archive.zip"));
        var log = new List<string>();
        using var extraction = new TemporaryDirectory();
        // The source updater uses a process-wide extraction path derived from the OS temp directory.
        string[] tempVariables = OperatingSystem.IsWindows() ? ["TEMP", "TMP"] : ["TMPDIR"];
        string?[] savedValues = tempVariables.Select(Environment.GetEnvironmentVariable).ToArray();
        try
        {
            foreach (string variable in tempVariables)
                Environment.SetEnvironmentVariable(variable, extraction.Path);
            Assert.Equal(extraction.Path, Path.TrimEndingDirectorySeparator(Path.GetTempPath()));

            var workflow = new LanguageUpdateWorkflow(new LanguageUpdater(github));
            Assert.False(await workflow.RunAsync(settings, game, _ => false, log.Add));
            Assert.Contains("Установка отменена пользователем.", log);
            Assert.Equal(0, github.Downloads);
            Assert.Equal(GameTextSettings.InitialSha, settings.Sha);

            settings.DebugMode = true;
            Assert.False(await workflow.RunAsync(settings, game, _ => true, log.Add));
            Assert.Contains("Отладочная проверка завершена.", log);
            Assert.Equal(GameTextSettings.InitialSha, settings.Sha);
            foreach (string module in modules)
            {
                string translation = Path.Combine("Data", module, "Languages", language);
                string legacy = Path.Combine(translation, "Legacy.xml");
                Assert.Equal(File.ReadAllBytes(Path.Combine(fixtureGame, legacy)),
                    File.ReadAllBytes(Path.Combine(game, legacy)));
                Assert.False(Directory.Exists(Path.Combine(game, translation, "Keyed")));
            }

            settings.DebugMode = false;
            Assert.True(await workflow.RunAsync(settings, game, _ => true, log.Add));
            Assert.Equal(FixtureGitHubService.LatestSha, settings.Sha);
            foreach (string module in modules)
            {
                string translation = Path.Combine(game, "Data", module, "Languages", language);
                Assert.False(File.Exists(Path.Combine(translation, "Legacy.xml")));
                Assert.Equal($"<LanguageData><Greeting>Новый перевод {module}</Greeting></LanguageData>",
                    File.ReadAllText(Path.Combine(translation, "Keyed", "Strings.xml")).TrimEnd());
            }

            Assert.False(await workflow.RunAsync(settings, game,
                _ => throw new InvalidOperationException("The current version must not ask for confirmation."), log.Add));
            Assert.Contains("Обновление не требуется", log[^1]);
            Assert.Equal(2, github.Downloads);
        }
        finally
        {
            for (int index = 0; index < tempVariables.Length; index++)
                Environment.SetEnvironmentVariable(tempVariables[index], savedValues[index]);
        }

        List<LanguageFolder> folders = GameFolder.FindLanguageFolders(game, language);
        Assert.Equal(modules, folders.Select(folder => folder.ModuleName).Order(StringComparer.Ordinal));
        GameFolder.DeleteLanguageFolders(folders);
        Assert.Empty(GameFolder.FindLanguageFolders(game, language));
        foreach (string module in modules)
        {
            string otherLanguage = Path.Combine("Data", module, "Languages", "English", "Keyed", "Strings.xml");
            Assert.Equal(File.ReadAllBytes(Path.Combine(fixtureGame, otherLanguage)),
                File.ReadAllBytes(Path.Combine(game, otherLanguage)));
        }

        string settingsFile = Path.Combine(workspace.Path, "settings.json");
        settings.RestoreDefaults();
        settings.Save(settingsFile);
        GameTextSettings reloaded = GameTextSettings.Load(settingsFile);
        Assert.Empty(reloaded.GamePath);
        Assert.Equal(GameTextSettings.DefaultRepository, reloaded.Repository);
        Assert.Equal(GameTextSettings.DefaultLanguage, reloaded.Language);
        Assert.Equal(GameTextSettings.InitialSha, reloaded.Sha);
        Assert.False(reloaded.DebugMode);
    }

    private sealed class FixtureGitHubService(string archive) : IGitHubService
    {
        public const string LatestSha = "1234567890123456789012345678901234567890";

        public int Downloads { get; private set; }

        public Task<Root?> GetLatestReleaseAsync() => Task.FromResult<Root?>(null);

        public Task<Root?> GetLatestCommitAsync(string repo) =>
            Task.FromResult<Root?>(new Root { Sha = LatestSha });

        public Task<Stream?> GetArchiveAsync(string repo, string branch = "master")
        {
            Downloads++;
            return Task.FromResult<Stream?>(File.OpenRead(archive));
        }
    }
}
