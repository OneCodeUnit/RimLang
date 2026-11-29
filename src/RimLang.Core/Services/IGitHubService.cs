using RimLang.Core.Models.GitHub;

namespace RimLang.Core.Services;

/// <summary>
/// Сервис для получения данных из GitHub API.
/// </summary>
public interface IGitHubService
{
    /// <summary>Получает информацию о последнем релизе приложения.</summary>
    Task<Root?> GetLatestReleaseAsync();

    /// <summary>Получает последний коммит в репозитории перевода.</summary>
    Task<Root?> GetLatestCommitAsync(string repo);

    /// <summary>Скачивает архив репозитория.</summary>
    Task<Stream?> GetArchiveAsync(string repo, string branch = "master");
}