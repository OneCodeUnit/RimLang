using RimLang.Core.ModFiles;
using RimLang.Core.Processing;
using RimLang.Core.Processors;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace RimLang.ModKit.Logic;

/// <summary>
/// Флажок в параметрах инструмента.
/// </summary>
/// <param name="Id">Ключ, по которому инструмент читает значение.</param>
/// <param name="Text">Подпись рядом с флажком.</param>
/// <param name="DefaultValue">Состояние по умолчанию.</param>
public sealed record ToolOption(string Id, string Text, bool DefaultValue);

/// <summary>
/// Инструмент, который обрабатывает файлы перевода по одному и показывает результат по каждому файлу.
/// Здесь только связь окна с RimLang.Core: сама обработка файлов — в процессорах Core.
/// </summary>
public abstract class FileTool
{
    /// <summary>Идентификатор из <see cref="ToolCatalog"/>.</summary>
    public abstract string Id { get; }

    /// <summary>Флажки, которые показываются над кнопками.</summary>
    public virtual IReadOnlyList<ToolOption> Options => [];

    /// <summary>Есть ли кнопка «Предпросмотр»: показать, что изменится, ничего не записывая.</summary>
    public virtual bool SupportsPreview => false;

    /// <summary>Текст основной кнопки.</summary>
    public virtual string RunText => "Запустить";

    /// <summary>
    /// Обрабатывает файлы.
    /// </summary>
    /// <param name="files">Файлы выбранного языка из папки мода.</param>
    /// <param name="options">Значения флажков по <see cref="ToolOption.Id"/>.</param>
    /// <param name="previewOnly">true — только показать, что изменится.</param>
    /// <param name="progress">Ход обработки для строки состояния.</param>
    /// <param name="cancellationToken">Кнопка «Остановить».</param>
    /// <returns>Результаты в порядке <paramref name="files"/>.</returns>
    public abstract Task<IReadOnlyList<FileResult>> RunAsync(
        IReadOnlyList<TranslationFileInfo> files,
        IReadOnlyDictionary<string, bool> options,
        bool previewOnly,
        IProgress<BatchProgress>? progress,
        CancellationToken cancellationToken);

    /// <summary>
    /// Как назвать статус в таблице. Проверка структуры, например, называет <see cref="FileStatus.Unchanged"/> «Ошибок нет».
    /// </summary>
    public virtual string StatusText(FileStatus status, bool previewOnly) => status switch
    {
        FileStatus.Changed => previewOnly ? "Изменится" : "Изменён",
        FileStatus.Unchanged => "Без изменений",
        _ => "Ошибка"
    };

    /// <summary>
    /// Запускает процессор Core на всех файлах через <see cref="FileBatchRunner"/>.
    /// </summary>
    protected static Task<IReadOnlyList<FileResult>> RunProcessorAsync(
        IFileProcessor processor,
        IReadOnlyList<TranslationFileInfo> files,
        IProgress<BatchProgress>? progress,
        CancellationToken cancellationToken)
    {
        string[] paths = files.Select(file => file.FullPath).ToArray();
        return new FileBatchRunner().RunAsync(paths, processor.Process, progress, cancellationToken);
    }
}

/// <summary>
/// Проверка структуры (StructureChecker). Файлы не изменяются.
/// </summary>
public sealed class StructureTool : FileTool
{
    public const string CheckDeclarationOption = "declaration";

    public override string Id => "structure";

    public override string RunText => "Проверить";

    public override IReadOnlyList<ToolOption> Options { get; } =
    [
        new(CheckDeclarationOption, "Проверять декларацию <?xml version=\"1.0\" encoding=\"utf-8\"?>", true)
    ];

    public override Task<IReadOnlyList<FileResult>> RunAsync(
        IReadOnlyList<TranslationFileInfo> files,
        IReadOnlyDictionary<string, bool> options,
        bool previewOnly,
        IProgress<BatchProgress>? progress,
        CancellationToken cancellationToken)
    {
        var checker = new StructureChecker
        {
            CheckDeclaration = options.GetValueOrDefault(CheckDeclarationOption, true)
        };
        return RunProcessorAsync(checker, files, progress, cancellationToken);
    }

    public override string StatusText(FileStatus status, bool previewOnly) =>
        status == FileStatus.Failed ? "Ошибка" : "Ошибок нет";
}

/// <summary>
/// Исправление кодировки (EncodingFixer).
/// </summary>
public sealed class EncodingTool : FileTool
{
    public override string Id => "encoding";

    public override string RunText => "Исправить";

    public override bool SupportsPreview => true;

    public override Task<IReadOnlyList<FileResult>> RunAsync(
        IReadOnlyList<TranslationFileInfo> files,
        IReadOnlyDictionary<string, bool> options,
        bool previewOnly,
        IProgress<BatchProgress>? progress,
        CancellationToken cancellationToken)
    {
        return RunProcessorAsync(new EncodingFixer { PreviewOnly = previewOnly }, files, progress, cancellationToken);
    }
}

/// <summary>
/// Комментарии EN (CommentInserter).
/// </summary>
public sealed class CommentsTool : FileTool
{
    public override string Id => "comments";

    public override Task<IReadOnlyList<FileResult>> RunAsync(
        IReadOnlyList<TranslationFileInfo> files,
        IReadOnlyDictionary<string, bool> options,
        bool previewOnly,
        IProgress<BatchProgress>? progress,
        CancellationToken cancellationToken)
    {
        return RunProcessorAsync(new CommentInserter(), files, progress, cancellationToken);
    }
}

/// <summary>
/// Переименование файлов (FileRenamer): сначала план, затем применение.
/// </summary>
public sealed class RenameTool : FileTool
{
    public override string Id => "rename";

    public override string RunText => "Переименовать";

    public override bool SupportsPreview => true;

    public override async Task<IReadOnlyList<FileResult>> RunAsync(
        IReadOnlyList<TranslationFileInfo> files,
        IReadOnlyDictionary<string, bool> options,
        bool previewOnly,
        IProgress<BatchProgress>? progress,
        CancellationToken cancellationToken)
    {
        IReadOnlyList<RenamePlanItem> plan = FileRenamer.Plan(files);

        if (previewOnly)
            return plan.Select(Describe).ToList();

        Dictionary<string, RenamePlanItem> planByPath = plan.ToDictionary(item => item.File.FullPath);
        string[] paths = plan.Select(item => item.File.FullPath).ToArray();

        return await new FileBatchRunner().RunAsync(
            paths, path => FileRenamer.Apply(planByPath[path]), progress, cancellationToken);
    }

    /// <summary>Строка плана в виде результата для таблицы предпросмотра.</summary>
    public static FileResult Describe(RenamePlanItem item)
    {
        string path = item.File.FullPath;

        return item.Action switch
        {
            RenameAction.Rename => FileResult.Changed(path, $"Станет {item.NewName}"),
            RenameAction.AlreadyRenamed => FileResult.Unchanged(path, "Уже переименован"),
            RenameAction.InModRoot => FileResult.Unchanged(path, "Пропущен: Languages в корне мода"),
            _ => FileResult.Failed(path, $"Файл {item.NewName} уже существует")
        };
    }

    public override string StatusText(FileStatus status, bool previewOnly) => status switch
    {
        FileStatus.Changed => previewOnly ? "Будет переименован" : "Переименован",
        FileStatus.Unchanged => "Пропущен",
        _ => "Конфликт"
    };
}

/// <summary>
/// Инструменты, которые уже подключены к окну.
/// </summary>
public static class FileTools
{
    public static IReadOnlyList<FileTool> All { get; } =
    [
        new StructureTool(),
        new EncodingTool(),
        new RenameTool(),
        new CommentsTool()
    ];

    /// <summary>Возвращает инструмент по идентификатору из <see cref="ToolCatalog"/> или <c>null</c>, если он ещё не готов.</summary>
    public static FileTool? Find(string id) => All.FirstOrDefault(tool => tool.Id == id);
}
