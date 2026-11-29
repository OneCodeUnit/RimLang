using RimLang.Core.Processing;

namespace RimLang.Core.Processors;

/// <summary>
/// Обработчик одного файла перевода.
/// Реализации не хранят состояния между вызовами, поэтому один экземпляр можно вызывать
/// из нескольких потоков (см. <see cref="FileBatchRunner"/>).
/// </summary>
public interface IFileProcessor
{
    /// <summary>
    /// Обрабатывает файл по указанному пути.
    /// </summary>
    /// <param name="filePath">Полный путь к файлу.</param>
    /// <returns>Итог для таблицы результатов: изменён, без изменений или ошибка с описанием.</returns>
    FileResult Process(string filePath);
}
