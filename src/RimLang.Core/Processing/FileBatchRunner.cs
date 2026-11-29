namespace RimLang.Core.Processing;

/// <summary>
/// Обрабатывает список файлов одной функцией, по нескольку файлов одновременно.
/// Файлы перевода независимы друг от друга, поэтому порядок обработки не важен;
/// результаты возвращаются в порядке исходного списка.
/// </summary>
public sealed class FileBatchRunner
{
    /// <summary>
    /// Сколько файлов обрабатывается одновременно. 1 — строго по очереди.
    /// По умолчанию равно числу ядер процессора.
    /// </summary>
    public int MaxDegreeOfParallelism { get; init; } = Environment.ProcessorCount;

    /// <summary>
    /// Обрабатывает все файлы.
    /// Исключение внутри <paramref name="processFile"/> не останавливает обработку: файл получает статус
    /// <see cref="FileStatus.Failed"/> с текстом ошибки.
    /// </summary>
    /// <param name="files">Полные пути к файлам.</param>
    /// <param name="processFile">Обработка одного файла. Должна быть безопасной для вызова из нескольких потоков.</param>
    /// <param name="progress">Получает отчёт после каждого обработанного файла. Может быть <c>null</c>.</param>
    /// <param name="cancellationToken">Отмена: уже начатые файлы дорабатываются, новые не берутся.</param>
    /// <exception cref="OperationCanceledException">Обработка отменена.</exception>
    public async Task<IReadOnlyList<FileResult>> RunAsync(
        IReadOnlyList<string> files,
        Func<string, FileResult> processFile,
        IProgress<BatchProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        var results = new FileResult[files.Count];
        int processed = 0;

        var options = new ParallelOptions
        {
            MaxDegreeOfParallelism = Math.Max(1, MaxDegreeOfParallelism),
            CancellationToken = cancellationToken
        };

        await Parallel.ForEachAsync(Enumerable.Range(0, files.Count), options, (index, _) =>
        {
            results[index] = ProcessSafely(files[index], processFile);

            int done = Interlocked.Increment(ref processed);
            progress?.Report(new BatchProgress(done, files.Count));

            return ValueTask.CompletedTask;
        });

        return results;
    }

    private static FileResult ProcessSafely(string filePath, Func<string, FileResult> processFile)
    {
        try
        {
            return processFile(filePath);
        }
        catch (Exception exception)
        {
            return FileResult.Failed(filePath, exception.Message);
        }
    }
}
