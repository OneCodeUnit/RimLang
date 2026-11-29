namespace RimLang.Core.ModFiles;

/// <summary>
/// Находит файлы перевода в папке мода.
/// Поддерживаемая структура: <c>{Мод}\Languages\{Язык}</c> и <c>{Мод}\{Модуль}\Languages\{Язык}</c>,
/// где модуль — папка вроде Common, 1.5 или 1.6.
/// </summary>
public static class ModFolderScanner
{
    private const string LanguagesFolderName = "Languages";

    /// <summary>
    /// Возвращает названия всех языков, найденных в папках Languages мода, по алфавиту.
    /// </summary>
    /// <param name="modPath">Путь к папке мода.</param>
    public static IReadOnlyList<string> FindLanguages(string modPath)
    {
        return FindLanguagesFolders(modPath)
            .SelectMany(folder => Directory.GetDirectories(folder.Path))
            .Select(Path.GetFileName)
            .OfType<string>()
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Order(StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    /// <summary>
    /// Возвращает все XML-файлы выбранного языка во всех модулях мода.
    /// Порядок: сначала по модулю, затем по относительному пути.
    /// </summary>
    /// <param name="modPath">Путь к папке мода.</param>
    /// <param name="language">Название папки языка, например "Russian".</param>
    public static IReadOnlyList<TranslationFileInfo> Scan(string modPath, string language)
    {
        var files = new List<TranslationFileInfo>();

        foreach ((string? module, string languagesPath) in FindLanguagesFolders(modPath))
        {
            string languagePath = Path.Combine(languagesPath, language);
            if (!Directory.Exists(languagePath))
                continue;

            IEnumerable<string> xmlFiles = Directory
                .GetFiles(languagePath, "*.xml", SearchOption.AllDirectories)
                .Order(StringComparer.OrdinalIgnoreCase);

            foreach (string file in xmlFiles)
                files.Add(Describe(file, languagePath, module));
        }

        return files;
    }

    /// <summary>
    /// Описывает файл, лежащий внутри папки языка.
    /// </summary>
    /// <param name="filePath">Полный путь к файлу.</param>
    /// <param name="languagePath">Папка языка, например <c>...\Common\Languages\Russian</c>.</param>
    /// <param name="module">Модуль или <c>null</c> для Languages в корне мода.</param>
    public static TranslationFileInfo Describe(string filePath, string languagePath, string? module)
    {
        string relativePath = Path.GetRelativePath(languagePath, filePath);
        string[] folders = relativePath.Split(
            [Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar],
            StringSplitOptions.RemoveEmptyEntries);

        // Последний сегмент — имя файла, всё до него — папки.
        string category = folders.Length > 1 ? folders[0] : string.Empty;
        string? defType =
            folders.Length > 2 && category.Equals(TranslationFileInfo.DefInjected, StringComparison.OrdinalIgnoreCase)
                ? folders[1]
                : null;

        return new TranslationFileInfo(filePath, module, category, defType, relativePath);
    }

    /// <summary>
    /// Ищет папки Languages в корне мода и на один уровень ниже (в папках модулей).
    /// Для корня модуль равен <c>null</c>.
    /// </summary>
    private static IEnumerable<(string? Module, string Path)> FindLanguagesFolders(string modPath)
    {
        if (!Directory.Exists(modPath))
            yield break;

        string rootLanguages = Path.Combine(modPath, LanguagesFolderName);
        if (Directory.Exists(rootLanguages))
            yield return (null, rootLanguages);

        foreach (string moduleDirectory in Directory.GetDirectories(modPath).Order(StringComparer.OrdinalIgnoreCase))
        {
            string moduleLanguages = Path.Combine(moduleDirectory, LanguagesFolderName);
            if (Directory.Exists(moduleLanguages))
                yield return (Path.GetFileName(moduleDirectory), moduleLanguages);
        }
    }
}
