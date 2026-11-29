namespace RimLang.Core.Processing;

/// <summary>
/// Чем закончилась обработка одного файла.
/// </summary>
public enum FileStatus
{
    /// <summary>Файл изменён (или, для проверок, в нём найдена проблема — см. сообщение).</summary>
    Changed,

    /// <summary>Файл не потребовал изменений или был пропущен.</summary>
    Unchanged,

    /// <summary>Файл не удалось обработать.</summary>
    Failed
}

/// <summary>
/// Результат обработки одного файла.
/// </summary>
/// <param name="FilePath">Полный путь к файлу.</param>
/// <param name="Status">Итог обработки.</param>
/// <param name="Message">Подробности для таблицы результатов, например «Добавлено комментариев: 3».</param>
public sealed record FileResult(string FilePath, FileStatus Status, string Message)
{
    public static FileResult Changed(string filePath, string message = "") => new(filePath, FileStatus.Changed, message);

    public static FileResult Unchanged(string filePath, string message = "") => new(filePath, FileStatus.Unchanged, message);

    public static FileResult Failed(string filePath, string message) => new(filePath, FileStatus.Failed, message);
}

/// <summary>
/// Ход пакетной обработки для строки состояния.
/// </summary>
/// <param name="Processed">Сколько файлов уже обработано.</param>
/// <param name="Total">Сколько файлов всего.</param>
public sealed record BatchProgress(int Processed, int Total);
