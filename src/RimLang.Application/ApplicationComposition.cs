using System.Net.Http.Headers;
using RimLang.Application.Settings;
using RimLang.Core.Modules.GameLocalization;
using RimLang.Core.Services;
using RimLang.UpdateGameText.Logic;

namespace RimLang.Application;

/// <summary>
/// Создаёт службы для одного экземпляра приложения и владеет его HTTP-клиентами.
/// </summary>
public sealed class ApplicationComposition : IDisposable
{
    private readonly HttpClient _gitHubClient;
    private readonly HttpClient _morpherClient;
    private readonly IGitHubService _gitHub;

    public ApplicationComposition(string? settingsDirectory = null) : this(settingsDirectory,
        settingsDirectory is null && OperatingSystem.IsWindows()
            ? Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData) : null)
    {
    }

    internal ApplicationComposition(string? settingsDirectory, string? legacyRoamingDirectory)
    {
        string directory = Path.GetFullPath(settingsDirectory ?? GetUserSettingsDirectory());
        ModKitSettingsPath = Path.Combine(directory, "modkit.json");
        GameTextSettingsPath = Path.Combine(directory, "game-text.json");
        if (!string.IsNullOrEmpty(legacyRoamingDirectory))
            LegacySettingsImport.Run(legacyRoamingDirectory, ModKitSettingsPath, GameTextSettingsPath);

        _gitHubClient = new HttpClient { Timeout = TimeSpan.FromSeconds(60) };
        string version = typeof(ApplicationComposition).Assembly.GetName().Version?.ToString() ?? "1.0";
        _gitHubClient.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("RimLang", version));
        _gitHub = new GitHubService(_gitHubClient);

        _morpherClient = new HttpClient { Timeout = TimeSpan.FromSeconds(30) };
        Morpher = new MorpherService(_morpherClient);
    }

    public string ModKitSettingsPath { get; }

    public string GameTextSettingsPath { get; }

    public IMorpherService Morpher { get; }

    public LanguageUpdateWorkflow CreateLanguageUpdateWorkflow() =>
        new(new LanguageUpdater(_gitHub));

    public GameUpdateWorkspace CreateGameUpdateWorkspace() =>
        new(GameTextSettingsPath, new GitHubTranslationSource(_gitHubClient));

    public void Dispose()
    {
        _morpherClient.Dispose();
        _gitHubClient.Dispose();
    }

    private static string GetUserSettingsDirectory()
    {
        string userDirectory = Environment.GetFolderPath(
            Environment.SpecialFolder.LocalApplicationData, Environment.SpecialFolderOption.DoNotVerify);
        if (string.IsNullOrEmpty(userDirectory))
            throw new InvalidOperationException("Не удалось определить каталог данных текущего пользователя.");

        return Path.Combine(userDirectory, "RimLang");
    }
}
