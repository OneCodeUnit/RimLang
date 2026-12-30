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
    public static IReadOnlyList<string> FindLanguages(string modPath) => FindLanguages(modPath, skipLinks: false);

    public static IReadOnlyList<string> FindLanguages(string modPath, bool skipLinks)
    {
        return FindLanguagesFolders(modPath, skipLinks)
            .SelectMany(folder => GetDirectories(folder.Path, skipLinks))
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
    public static IReadOnlyList<TranslationFileInfo> Scan(string modPath, string language) =>
        Scan(modPath, language, skipLinks: false);

    public static IReadOnlyList<TranslationFileInfo> Scan(string modPath, string language, bool skipLinks) =>
        Scan(modPath, language, skipLinks, out _);

    internal static IReadOnlyList<TranslationFileInfo> Scan(string modPath, string language, bool skipLinks,
        out bool hasLanguagesFolder)
    {
        var files = new List<TranslationFileInfo>();
        hasLanguagesFolder = false;

        foreach ((string? module, string languagesPath) in FindLanguagesFolders(modPath, skipLinks))
        {
            hasLanguagesFolder = true;
            string languagePath = Path.Combine(languagesPath, language);
            if (!HasDirectory(languagePath, skipLinks))
                continue;

            IEnumerable<string> xmlFiles = skipLinks
                ? Directory.EnumerateFiles(languagePath, "*.xml", WithoutLinks(recursive: true))
                : Directory.GetFiles(languagePath, "*.xml", SearchOption.AllDirectories);

            foreach (string file in xmlFiles.Order(StringComparer.OrdinalIgnoreCase))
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
    private static IEnumerable<(string? Module, string Path)> FindLanguagesFolders(string modPath, bool skipLinks)
    {
        if (!HasDirectory(modPath, skipLinks))
            yield break;

        string rootLanguages = Path.Combine(modPath, LanguagesFolderName);
        if (HasDirectory(rootLanguages, skipLinks))
            yield return (null, rootLanguages);

        foreach (string moduleDirectory in GetDirectories(modPath, skipLinks).Order(StringComparer.OrdinalIgnoreCase))
        {
            string moduleLanguages = Path.Combine(moduleDirectory, LanguagesFolderName);
            if (HasDirectory(moduleLanguages, skipLinks))
                yield return (Path.GetFileName(moduleDirectory), moduleLanguages);
        }
    }

    private static IEnumerable<string> GetDirectories(string path, bool skipLinks) => skipLinks
        ? Directory.EnumerateDirectories(path, "*", WithoutLinks(recursive: false))
        : Directory.GetDirectories(path);

    private static bool HasDirectory(string path, bool skipLinks)
    {
        if (!skipLinks)
            return Directory.Exists(path);

        try
        {
            FileAttributes attributes = File.GetAttributes(path);
            return (attributes & (FileAttributes.Directory | FileAttributes.ReparsePoint)) == FileAttributes.Directory;
        }
        catch (Exception exception) when (exception is FileNotFoundException or DirectoryNotFoundException)
        {
            return false;
        }
    }

    private static EnumerationOptions WithoutLinks(bool recursive) => new()
    {
        AttributesToSkip = FileAttributes.ReparsePoint,
        IgnoreInaccessible = false,
        RecurseSubdirectories = recursive,
        MatchType = MatchType.Win32
    };
}
