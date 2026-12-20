using RimLang.Core.Localization.Models;
using RimLang.Core.ModFiles;
using System.Xml;

namespace RimLang.Core.Comparison;

/// <summary>Что случилось с ключом в новой версии.</summary>
public enum CommentChangeKind
{
    /// <summary>Английский текст в комментарии изменился.</summary>
    Changed,

    /// <summary>Ключ появился в новой версии.</summary>
    Added,

    /// <summary>Ключа больше нет в новой версии.</summary>
    Removed,

    /// <summary>
    /// Ключ найден только с одной стороны, а на другой есть нечитаемый файл в той же области поиска.
    /// </summary>
    Uncertain
}

/// <summary>
/// Изменение одного ключа.
/// </summary>
/// <param name="Key">Ключ, например «VGE_GravEngine.label».</param>
/// <param name="OldText">Комментарий EN в текущем переводе («Было»).</param>
/// <param name="NewText">Комментарий EN в новой версии («Стало»).</param>
/// <param name="Kind">Тип изменения.</param>
public sealed record CommentChange(string Key, string? OldText, string? NewText, CommentChangeKind Kind);

/// <summary>
/// Изменения, отнесённые к одному файлу. Изменённые и удалённые ключи относятся к файлу текущего перевода,
/// новые — к файлу новой версии.
/// </summary>
/// <param name="DisplayPath">Путь для показа, с модулем впереди.</param>
/// <param name="FullPath">Полный путь к файлу.</param>
/// <param name="Changes">Изменения в порядке ключей в файле.</param>
public sealed record FileCommentChanges(string DisplayPath, string FullPath, IReadOnlyList<CommentChange> Changes);

/// <summary>
/// Итог сравнения двух папок.
/// </summary>
public sealed record CommentComparison(
    IReadOnlyList<FileCommentChanges> Files,
    IReadOnlyList<(string FilePath, string Error)> BrokenFiles)
{
    public int Count(CommentChangeKind kind) => Files.Sum(file => file.Changes.Count(change => change.Kind == kind));
}

/// <summary>
/// Ищет, где изменился английский текст (комментарии <c>&lt;!-- EN: … --&gt;</c>) между текущим переводом
/// и новой версией. Сам перевод не сравнивается.
/// </summary>
public static class CommentChangeFinder
{
    /// <summary>
    /// Сравнивает две папки. Ключ ищется во всех файлах той же папки (модуль + Keyed или DefInjected\ТипDef),
    /// поэтому перенос ключа в другой файл той же папки изменением не считается.
    /// </summary>
    public static CommentComparison CompareFolders(
        IReadOnlyList<TranslationFileInfo> currentFiles,
        IReadOnlyList<TranslationFileInfo> newFiles, Action<string>? validateFile = null)
    {
        var brokenFiles = new List<(string, string)>();
        var incompleteCurrent = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var incompleteNew = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        List<FileEntries> current = ReadAll(currentFiles, brokenFiles, incompleteCurrent, validateFile);
        List<FileEntries> updated = ReadAll(newFiles, brokenFiles, incompleteNew, validateFile);

        var currentByScope = KeysByScope(current);
        var newByScope = KeysByScope(updated);
        var noKeys = new Dictionary<string, LanguageObject>(StringComparer.Ordinal);

        var result = new List<FileCommentChanges>();

        foreach (FileEntries file in current)
        {
            string scope = Scope(file.File);
            Dictionary<string, LanguageObject> newKeys = newByScope.GetValueOrDefault(scope, noKeys);
            AddIfAny(result, file.File, FindChangedAndRemoved(file.Entries, newKeys, incompleteNew.Contains(scope)));
        }

        foreach (FileEntries file in updated)
        {
            string scope = Scope(file.File);
            Dictionary<string, LanguageObject> currentKeys = currentByScope.GetValueOrDefault(scope, noKeys);
            CommentChangeKind kind = incompleteCurrent.Contains(scope) ? CommentChangeKind.Uncertain : CommentChangeKind.Added;
            List<CommentChange> added = file.Entries
                .Where(entry => !currentKeys.ContainsKey(entry.Key))
                .Select(entry => new CommentChange(entry.Key, null, entry.Comment, kind))
                .ToList();
            AddIfAny(result, file.File, added);
        }

        // Если у файла есть и изменения, и новые ключи (одинаковый путь в обеих версиях), показываем его одной строкой.
        List<FileCommentChanges> merged = result
            .GroupBy(file => file.DisplayPath, StringComparer.OrdinalIgnoreCase)
            .Select(group => group.Count() == 1
                ? group.First()
                : group.First() with { Changes = group.SelectMany(file => file.Changes).ToList() })
            .OrderBy(file => file.DisplayPath, StringComparer.OrdinalIgnoreCase)
            .ToList();

        return new CommentComparison(merged, brokenFiles);
    }

    /// <summary>
    /// Сравнивает два файла напрямую, без поиска ключей в соседних файлах.
    /// </summary>
    /// <exception cref="XmlException">XML одного из файлов повреждён.</exception>
    /// <exception cref="InvalidDataException">Корневой элемент не LanguageData.</exception>
    public static IReadOnlyList<CommentChange> CompareFiles(string currentFile, string newFile)
    {
        List<LanguageObject> current = TranslationFileReader.Read(currentFile).Entries;
        List<LanguageObject> updated = TranslationFileReader.Read(newFile).Entries;

        Dictionary<string, LanguageObject> newKeys = KeyIndex(updated);
        Dictionary<string, LanguageObject> currentKeys = KeyIndex(current);

        List<CommentChange> changes = FindChangedAndRemoved(current, newKeys);
        changes.AddRange(updated
            .Where(entry => !currentKeys.ContainsKey(entry.Key))
            .Select(entry => new CommentChange(entry.Key, null, entry.Comment, CommentChangeKind.Added)));
        return changes;
    }

    /// <summary>
    /// Одинаков ли текст комментариев. Пробелы и переносы строк не учитываются: у списков они зависят от отступов.
    /// </summary>
    public static bool SameText(string? a, string? b) =>
        string.Equals(CommentText.Normalize(a), CommentText.Normalize(b), StringComparison.Ordinal);

    private static List<CommentChange> FindChangedAndRemoved(
        IEnumerable<LanguageObject> currentEntries,
        Dictionary<string, LanguageObject> newKeys, bool incompleteNew = false)
    {
        var changes = new List<CommentChange>();

        foreach (LanguageObject entry in currentEntries)
        {
            if (!newKeys.TryGetValue(entry.Key, out LanguageObject? newEntry))
            {
                CommentChangeKind kind = incompleteNew ? CommentChangeKind.Uncertain : CommentChangeKind.Removed;
                changes.Add(new CommentChange(entry.Key, entry.Comment, null, kind));
                continue;
            }

            // Без комментария с одной из сторон сравнивать нечего.
            if (entry.Comment is not null && newEntry.Comment is not null && !SameText(entry.Comment, newEntry.Comment))
                changes.Add(new CommentChange(entry.Key, entry.Comment, newEntry.Comment, CommentChangeKind.Changed));
        }

        return changes;
    }

    private static void AddIfAny(List<FileCommentChanges> result, TranslationFileInfo file, List<CommentChange> changes)
    {
        if (changes.Count > 0)
            result.Add(new FileCommentChanges(TranslationFolder.DisplayPath(file), file.FullPath, changes));
    }

    private static string Scope(TranslationFileInfo file) => (file.Module ?? string.Empty) + "|" + file.KeyScope;

    private static Dictionary<string, Dictionary<string, LanguageObject>> KeysByScope(IEnumerable<FileEntries> files) =>
        files.GroupBy(file => Scope(file.File), StringComparer.OrdinalIgnoreCase)
            .ToDictionary(group => group.Key, group => KeyIndex(group), StringComparer.OrdinalIgnoreCase);

    private static Dictionary<string, LanguageObject> KeyIndex(IEnumerable<FileEntries> files) =>
        KeyIndex(files.SelectMany(file => file.Entries));

    private static Dictionary<string, LanguageObject> KeyIndex(IEnumerable<LanguageObject> entries)
    {
        // Повтор ключа — ошибка в файле; берём первое вхождение, как игра.
        var index = new Dictionary<string, LanguageObject>(StringComparer.Ordinal);
        foreach (LanguageObject entry in entries)
            index.TryAdd(entry.Key, entry);
        return index;
    }

    private static List<FileEntries> ReadAll(IEnumerable<TranslationFileInfo> files, List<(string, string)> brokenFiles,
        HashSet<string> incompleteScopes, Action<string>? validateFile)
    {
        var result = new List<FileEntries>();

        foreach (TranslationFileInfo file in files)
        {
            try
            {
                validateFile?.Invoke(file.FullPath);
                result.Add(new FileEntries(file, TranslationFileReader.Read(file.FullPath).Entries));
            }
            catch (Exception exception) when (exception is XmlException or InvalidDataException or IOException or UnauthorizedAccessException)
            {
                brokenFiles.Add((file.FullPath, exception.Message));
                incompleteScopes.Add(Scope(file));
            }
        }

        return result;
    }

    private sealed record FileEntries(TranslationFileInfo File, List<LanguageObject> Entries);
}
