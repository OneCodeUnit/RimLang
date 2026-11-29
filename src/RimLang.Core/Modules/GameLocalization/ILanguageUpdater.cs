using RimLang.Core.Common;

namespace RimLang.Core.Modules.GameLocalization;

/// <summary>
/// Управляет обновлением перевода игры из GitHub-репозитория.
/// </summary>
public interface ILanguageUpdater
{
    /// <summary>Проверяет, доступна ли новая версия перевода.</summary>
    Task<OperationResult> CheckVersionAsync(string sha, string repo);

    /// <summary>Скачивает архив с переводом во временную папку.</summary>
    Task<OperationResult> DownloadUpdateAsync(string repo);

    /// <summary>Устанавливает скачанный перевод в папку игры.</summary>
    Task<OperationResult> ApplyUpdateAsync(string gamePath, string language, bool dryRun = false);

    /// <summary>Возвращает SHA последней скачанной версии перевода.</summary>
    string GetSha();
}
