using RimLang.Core.Localization.Models;
using RimLang.Core.ModFiles;
using System.Text.RegularExpressions;
using System.Xml;

namespace RimLang.Core.Declension;

/// <summary>
/// Название, которое нужно просклонять.
/// </summary>
/// <param name="Word">Слово или словосочетание, например «хлопушка с герметиком».</param>
/// <param name="DefType">Тип Def, в котором оно встретилось первым.</param>
public sealed record WordEntry(string Word, string DefType);

/// <summary>
/// Итог сбора слов.
/// </summary>
/// <param name="Words">Новые слова: без повторов и без тех, что уже есть в Case.txt.</param>
/// <param name="AlreadyDeclined">Сколько слов пропущено, потому что они уже есть в Case.txt.</param>
/// <param name="NotRussian">Сколько названий пропущено, потому что в них нет русских букв (ещё не переведены).</param>
/// <param name="BrokenFiles">Файлы, которые не удалось прочитать, с причиной.</param>
public sealed record WordCollection(
    IReadOnlyList<WordEntry> Words,
    int AlreadyDeclined,
    int NotRussian,
    IReadOnlyList<(string FilePath, string Error)> BrokenFiles);

/// <summary>
/// Собирает названия (<c>.label</c>, <c>.chargeNoun</c>) из файлов DefInjected нужных типов Def.
/// </summary>
public static partial class WordCollector
{
    /// <summary>
    /// Собирает слова. Одно и то же слово попадает в список один раз, с первым типом Def из <paramref name="defTypes"/>.
    /// </summary>
    /// <param name="files">Файлы перевода из <see cref="ModFolderScanner.Scan"/>.</param>
    /// <param name="defTypes">Типы Def в порядке, в котором они пойдут в файлы.</param>
    /// <param name="existingWords">Слова, которые уже есть в Case.txt: они пропускаются.</param>
    public static WordCollection Collect(
        IEnumerable<TranslationFileInfo> files,
        IReadOnlyList<string> defTypes,
        IReadOnlySet<string> existingWords,
        Action<string>? validateFile = null,
        CancellationToken cancellationToken = default)
    {
        var filesByDefType = files
            .Where(file => file.DefType is not null
                && file.Category.Equals(TranslationFileInfo.DefInjected, StringComparison.OrdinalIgnoreCase))
            .ToLookup(file => file.DefType!, StringComparer.OrdinalIgnoreCase);

        var words = new List<WordEntry>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var notRussian = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var alreadyDeclined = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var brokenFiles = new List<(string, string)>();

        foreach (string defType in defTypes)
        {
            foreach (TranslationFileInfo file in filesByDefType[defType])
            {
                cancellationToken.ThrowIfCancellationRequested();
                LanguageFile languageFile;
                try
                {
                    validateFile?.Invoke(file.FullPath);
                    languageFile = TranslationFileReader.Read(file.FullPath);
                }
                catch (Exception exception) when (exception is XmlException or InvalidDataException or IOException or UnauthorizedAccessException)
                {
                    brokenFiles.Add((file.FullPath, exception.Message));
                    continue;
                }

                foreach (LanguageObject entry in languageFile.Entries.Where(entry => IsNameKey(entry.Key)))
                {
                    string word = entry.Value.Trim();
                    if (word.Length == 0)
                        continue;

                    if (!CyrillicRegex().IsMatch(word))
                        notRussian.Add(word);
                    else if (existingWords.Contains(word))
                        alreadyDeclined.Add(word);
                    else if (seen.Add(word))
                        words.Add(new WordEntry(word, defType));
                }
            }
        }

        return new WordCollection(words, alreadyDeclined.Count, notRussian.Count, brokenFiles);
    }

    /// <summary>
    /// Ключ названия: <c>X.label</c> (кроме стадий и атак) или <c>X.chargeNoun</c>.
    /// </summary>
    public static bool IsNameKey(string key)
    {
        const StringComparison cmp = StringComparison.OrdinalIgnoreCase;

        if (key.EndsWith(".chargeNoun", cmp))
            return true;

        return key.EndsWith(".label", cmp)
            && !key.Contains(".stages.", cmp)
            && !key.Contains(".verbs.", cmp);
    }

    [GeneratedRegex(@"\p{IsCyrillic}")]
    private static partial Regex CyrillicRegex();
}
