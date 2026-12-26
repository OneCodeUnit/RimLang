using RimLang.Core.Localization.Models;
using RimLang.Core.ModFiles;
using System.Xml;

namespace RimLang.Core.Comparison;

/// <summary>
/// Запись файла для сравнения. Совпадает, если одинаковы ключ, перевод и комментарий EN.
/// Комментарий хранится сжатым (<see cref="CommentText.Normalize"/>).
/// </summary>
public sealed record TextEntry(string Key, string Value, string? Comment);

/// <summary>Итог сравнения пары файлов с одинаковым путём.</summary>
public enum FilePairState
{
    /// <summary>Все записи совпадают.</summary>
    Same,

    /// <summary>Есть записи только в одной из папок.</summary>
    Different,

    /// <summary>Файл есть только в старой папке.</summary>
    OnlyOld,

    /// <summary>Файл есть только в новой папке.</summary>
    OnlyNew,

    /// <summary>Один из файлов не читается.</summary>
    Failed
}

/// <summary>
/// Сравнение файла из старой папки с файлом по тому же пути из новой.
/// </summary>
/// <param name="RelativePath">Путь внутри папки языка, например «DefInjected\DamageDef\Damages.xml».</param>
/// <param name="State">Итог.</param>
/// <param name="CommonCount">Сколько записей совпадает.</param>
/// <param name="OnlyOld">Записи, которых нет в новой папке.</param>
/// <param name="OnlyNew">Записи, которых нет в старой папке.</param>
/// <param name="Error">Почему файл не прочитан (для <see cref="FilePairState.Failed"/>).</param>
public sealed record FilePairComparison(
    string RelativePath,
    FilePairState State,
    int CommonCount,
    IReadOnlyList<TextEntry> OnlyOld,
    IReadOnlyList<TextEntry> OnlyNew,
    string? Error = null);

/// <summary>
/// Сравнивает файлы с одинаковым путём в двух папках версий мода (например, 1.5 и 1.6):
/// какие совпадают полностью, а в каких есть записи только в одной из папок.
/// </summary>
public static class FolderTextComparer
{
    /// <summary>
    /// Сравнивает файлы. Пары находятся по пути внутри папки языка, без учёта регистра.
    /// Порядок: по пути.
    /// </summary>
    public static IReadOnlyList<FilePairComparison> Compare(
        IReadOnlyList<TranslationFileInfo> oldFiles,
        IReadOnlyList<TranslationFileInfo> newFiles, Action<string>? validateFile = null)
    {
        var oldByPath = oldFiles.ToLookup(file => file.RelativePath, StringComparer.OrdinalIgnoreCase);
        var newByPath = newFiles.ToLookup(file => file.RelativePath, StringComparer.OrdinalIgnoreCase);

        return oldByPath.Select(group => group.Key)
            .Union(newByPath.Select(group => group.Key), StringComparer.OrdinalIgnoreCase)
            .Order(StringComparer.OrdinalIgnoreCase)
            .Select(path => CompareGroup(path, oldByPath[path], newByPath[path], validateFile))
            .ToList();
    }

    /// <summary>
    /// Сравнивает два файла. Если одного нет (<c>null</c>), файл помечается как есть только в одной папке.
    /// </summary>
    public static FilePairComparison ComparePair(string relativePath, string? oldFile, string? newFile,
        Action<string>? validateFile = null)
    {
        if (oldFile is null)
            return new FilePairComparison(relativePath, FilePairState.OnlyNew, 0, [], []);
        if (newFile is null)
            return new FilePairComparison(relativePath, FilePairState.OnlyOld, 0, [], []);

        List<TextEntry> oldEntries;
        List<TextEntry> newEntries;
        try
        {
            validateFile?.Invoke(oldFile);
            oldEntries = ReadEntries(oldFile);
            validateFile?.Invoke(newFile);
            newEntries = ReadEntries(newFile);
        }
        catch (Exception exception) when (exception is XmlException or InvalidDataException or IOException or UnauthorizedAccessException)
        {
            return new FilePairComparison(relativePath, FilePairState.Failed, 0, [], [], exception.Message);
        }

        // Сравнение как мультимножеств: повтор записи в одном файле должен найти пару в другом.
        var remaining = new Dictionary<TextEntry, int>();
        foreach (TextEntry entry in newEntries)
            remaining[entry] = remaining.GetValueOrDefault(entry) + 1;

        var onlyOld = new List<TextEntry>();
        int common = 0;
        foreach (TextEntry entry in oldEntries)
        {
            if (remaining.GetValueOrDefault(entry) > 0)
            {
                remaining[entry]--;
                common++;
            }
            else
            {
                onlyOld.Add(entry);
            }
        }

        var onlyNew = new List<TextEntry>();
        foreach (TextEntry entry in newEntries)
        {
            if (remaining.GetValueOrDefault(entry) > 0)
            {
                remaining[entry]--;
                onlyNew.Add(entry);
            }
        }

        FilePairState state = onlyOld.Count == 0 && onlyNew.Count == 0 ? FilePairState.Same : FilePairState.Different;
        return new FilePairComparison(relativePath, state, common, onlyOld, onlyNew);
    }

    private static List<TextEntry> ReadEntries(string filePath) => TranslationFileReader.Read(filePath).Entries
        .Select(entry => new TextEntry(entry.Key, entry.Value, CommentText.Normalize(entry.Comment)))
        .ToList();

    private static FilePairComparison CompareGroup(string path, IEnumerable<TranslationFileInfo> oldFiles,
        IEnumerable<TranslationFileInfo> newFiles, Action<string>? validateFile)
    {
        bool oldConflict = oldFiles.Count() > 1;
        bool newConflict = newFiles.Count() > 1;
        if (!oldConflict && !newConflict)
            return ComparePair(path, oldFiles.SingleOrDefault()?.FullPath, newFiles.SingleOrDefault()?.FullPath, validateFile);

        var files = oldConflict && newConflict ? oldFiles.Concat(newFiles) : oldConflict ? oldFiles : newFiles;
        string[] conflicts = files
            .Select(file => file.RelativePath)
            .Distinct(StringComparer.Ordinal)
            .Order(StringComparer.Ordinal)
            .ToArray();
        string where = oldConflict && newConflict ? "в обоих модулях" : oldConflict ? "в первом модуле" : "во втором модуле";
        return new FilePairComparison(conflicts[0], FilePairState.Failed, 0, [], [],
            $"Неоднозначные пути {where} без учёта регистра: {string.Join(", ", conflicts)}.");
    }
}
