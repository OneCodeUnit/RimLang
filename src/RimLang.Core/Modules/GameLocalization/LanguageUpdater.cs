using RimLang.Core.Common;
using RimLang.Core.Services;
using System.IO.Compression;

namespace RimLang.Core.Modules.GameLocalization;

/// <summary>
/// Обновляет перевод игры, скачивая архив из GitHub и копируя файлы в папку игры.
/// </summary>
public class LanguageUpdater : ILanguageUpdater
{
    private readonly IGitHubService _gitHubService;

    private string _tempSha = string.Empty;
    private string _tempDir = string.Empty;

    public LanguageUpdater(IGitHubService gitHubService)
    {
        _gitHubService = gitHubService;
    }

    public string GetSha() => _tempSha;

    public async Task<OperationResult> CheckVersionAsync(string sha, string repo)
    {
        var json = await _gitHubService.GetLatestCommitAsync(repo);
        if (json?.Sha is not { Length: > 0 } latestSha)
            return OperationResult.Fail("Проверка версии: Ошибка получения данных с GitHub. Что-то с интернетом?");

        string versions = $"Ваша версия - {ShortSha(sha)}, доступная версия - {ShortSha(latestSha)}.";

        if (latestSha == sha)
        {
            _tempSha = string.Empty;
            return OperationResult.Fail($"{versions} Обновление не требуется");
        }

        _tempSha = latestSha;
        return OperationResult.Ok($"{versions} Требуется обновление");
    }

    /// <summary>Первые шесть символов SHA для сообщений; короткие значения возвращаются как есть.</summary>
    private static string ShortSha(string sha) => sha.Length > 6 ? sha[..6] : sha;

    public async Task<OperationResult> DownloadUpdateAsync(string repo)
    {
        ClearDownload();
        using Stream? stream = await _gitHubService.GetArchiveAsync(repo);
        if (stream is null)
            return OperationResult.Fail("Загрузка перевода: Ошибка получения данных с GitHub. Что-то с интернетом?");

        DirectoryInfo temp = Directory.CreateTempSubdirectory("RimLang-translation-");
        try
        {
            using var zipArchive = new ZipArchive(stream);
            zipArchive.ExtractToDirectory(temp.FullName);
            _tempDir = temp.FullName;
        }
        catch
        {
            temp.Delete(recursive: true);
            throw;
        }

        return OperationResult.Ok("Новая версия перевода загружена и извлечена");
    }

    public Task<OperationResult> ApplyUpdateAsync(
        string gamePath,
        string language,
        bool dryRun = false)
    {
        string dataPath = Path.Combine(gamePath, "Data");
        string[] modules = Directory.GetDirectories(dataPath);
        if (modules.Length == 0)
            return Task.FromResult(
                OperationResult.Fail("В указанной папке не обнаружены модули. Не та папка?"));

        for (int i = 0; i < modules.Length; i++)
            modules[i] = Path.GetFileName(modules[i]);

        if (string.IsNullOrEmpty(_tempDir) || !Directory.Exists(_tempDir))
            return Task.FromResult(
                OperationResult.Fail("Перевод не загружен. Сначала выполните загрузку обновления."));

        string[] baseDir = Directory.GetDirectories(_tempDir);
        if (baseDir.Length == 0)
            return Task.FromResult(
                OperationResult.Fail("Архив с переводом пуст: распаковка не дала ни одной папки."));

        string[] directories = Directory.GetDirectories(baseDir[0]);
        StringComparison comparison = StringComparison.OrdinalIgnoreCase;

        string result = dryRun
            ? "Результат проверки без записи:"
            : "Результат:";

        foreach (string directory in directories)
        {
            bool moduleFound = false;

            foreach (string module in modules)
            {
                if (!Path.GetFileName(directory).Equals(module, comparison))
                    continue;

                if (!dryRun)
                    FolderUpdate(module, language, directory, dataPath);

                result += $"{Environment.NewLine}Модуль \"{module}\" " +
                          (dryRun ? "будет обновлён" : "обновлён");

                moduleFound = true;
                break;
            }

            if (!directory.EndsWith("RimWorldUniverse", comparison) &&
                !directory.EndsWith(".github", comparison) &&
                !moduleFound)
            {
                string module = Path.GetFileName(directory);
                result += $"{Environment.NewLine}Не найден модуль \"{module}\"";
            }
        }

        ClearDownload();
        result += dryRun
            ? $"{Environment.NewLine}Проверка завершена: файлы игры не изменены."
            : $"{Environment.NewLine}Обновление завершено!";

        return Task.FromResult(OperationResult.Ok(result));
    }

    private void ClearDownload()
    {
        string path = _tempDir;
        _tempDir = string.Empty;
        if (path.Length > 0 && Directory.Exists(path))
            Directory.Delete(path, recursive: true);
    }

    private static void FolderUpdate(string module, string language, string dirEntry, string dataPath)
    {
        string targetDir = Path.Combine(dataPath, module, "Languages", language);
        if (Directory.Exists(targetDir))
            Directory.Delete(targetDir, true);
        Directory.Move(dirEntry, targetDir);
    }
}
