using RimLang.Core.Common;
using RimLang.Core.Modules.GameLocalization;
using System;
using System.Threading.Tasks;

namespace RimLang.UpdateGameText.Logic;

/// <summary>
/// Порядок обновления перевода: проверка версии, подтверждение, загрузка, установка.
/// Форма только показывает сообщения и спрашивает подтверждение, а все шаги описаны здесь.
/// </summary>
public sealed class LanguageUpdateWorkflow
{
    private readonly ILanguageUpdater _languageUpdater;

    public LanguageUpdateWorkflow(ILanguageUpdater languageUpdater)
    {
        _languageUpdater = languageUpdater;
    }

    /// <summary>
    /// Выполняет обновление перевода.
    /// </summary>
    /// <param name="settings">Настройки. При успешной установке в них записывается новый SHA.</param>
    /// <param name="gamePath">Корневая папка игры.</param>
    /// <param name="confirm">Спрашивает пользователя; получает текст вопроса, возвращает true при согласии.</param>
    /// <param name="log">Выводит сообщение в журнал.</param>
    /// <returns>
    /// true, если перевод установлен и SHA в настройках изменился (их нужно сохранить).
    /// В режиме отладки файлы игры не меняются и всегда возвращается false.
    /// </returns>
    public async Task<bool> RunAsync(
        GameTextSettings settings,
        string gamePath,
        Func<string, bool> confirm,
        Action<string> log)
    {
        string repository = settings.Repository;

        log("Проверка доступного обновления...");
        OperationResult checkResult = await _languageUpdater.CheckVersionAsync(settings.Sha, repository);
        log(checkResult.Message);

        if (!checkResult.IsSuccess)
            return false;

        if (!confirm($"{checkResult.Message}{Environment.NewLine}{Environment.NewLine}Скачать и установить обновление?"))
        {
            log("Установка отменена пользователем.");
            return false;
        }

        log("Загрузка и распаковка обновления...");
        // Распаковка архива синхронная — без Task.Run она заморозит интерфейс.
        OperationResult downloadResult = await Task.Run(() => _languageUpdater.DownloadUpdateAsync(repository));
        log(downloadResult.Message);

        if (!downloadResult.IsSuccess)
            return false;

        log("Установка локализации...");
        OperationResult applyResult = await Task.Run(
            () => _languageUpdater.ApplyUpdateAsync(gamePath, settings.Language, settings.DebugMode));
        log(applyResult.Message);

        if (!applyResult.IsSuccess)
            return false;

        if (settings.DebugMode)
        {
            log("Отладочная проверка завершена.");
            return false;
        }

        settings.Sha = _languageUpdater.GetSha();
        log("Локализация успешно обновлена.");
        return true;
    }
}
