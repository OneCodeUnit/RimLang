using RimLang.Core.ModFiles;

namespace RimLang.Core.Comparison;

/// <summary>
/// Файлы перевода в папке, выбранной для сравнения. Папка может быть папкой мода
/// (в ней ищутся <c>Languages\{Язык}</c>, как в <see cref="ModFolderScanner"/>) или сразу папкой языка.
/// </summary>
public static class TranslationFolder
{
    public static IReadOnlyList<TranslationFileInfo> Scan(string folderPath, string language, bool skipLinks = false)
    {
        IReadOnlyList<TranslationFileInfo> modFiles = ModFolderScanner.Scan(folderPath, language, skipLinks);
        if (modFiles.Count > 0 || !Directory.Exists(folderPath))
            return modFiles;

        IEnumerable<string> files = skipLinks
            ? Directory.EnumerateFiles(folderPath, "*.xml", new EnumerationOptions
            {
                RecurseSubdirectories = true,
                AttributesToSkip = FileAttributes.ReparsePoint,
                IgnoreInaccessible = false,
                MatchType = MatchType.Win32
            })
            : Directory.GetFiles(folderPath, "*.xml", SearchOption.AllDirectories);
        return files
            .Order(StringComparer.OrdinalIgnoreCase)
            .Select(file => ModFolderScanner.Describe(file, folderPath, module: null))
            .ToList();
    }

    /// <summary>Путь для показа: с модулем впереди, например «1.6\DefInjected\ThingDef\Items.xml».</summary>
    public static string DisplayPath(TranslationFileInfo file) =>
        file.Module is null ? file.RelativePath : Path.Combine(file.Module, file.RelativePath);
}
