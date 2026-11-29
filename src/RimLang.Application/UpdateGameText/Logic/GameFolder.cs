using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace RimLang.UpdateGameText.Logic;

/// <summary>
/// Папка перевода одного модуля игры (Data\{Модуль}\Languages\{Язык}).
/// </summary>
/// <param name="ModuleName">Название модуля, например «Core» или «Royalty».</param>
/// <param name="LanguagePath">Полный путь к папке установленного перевода.</param>
public sealed record LanguageFolder(string ModuleName, string LanguagePath);

/// <summary>
/// Проверки и поиск папок в каталоге игры. Не зависит от интерфейса, поэтому легко проверяется тестами.
/// </summary>
public static class GameFolder
{
    private const string DataFolderName = "Data";
    private const string LanguagesFolderName = "Languages";

    /// <summary>
    /// Проверяет, что в указанной папке есть каталог Data, то есть это корневая папка игры.
    /// </summary>
    public static bool HasDataFolder(string gamePath) =>
        Directory.Exists(Path.Combine(gamePath, DataFolderName));

    /// <summary>
    /// Проверяет, что значение — имя одной папки. Иначе путь может выйти за пределы
    /// каталога Languages, а удаление перевода — снести модуль игры целиком.
    /// </summary>
    public static bool IsValidLanguageName(string language) =>
        !string.IsNullOrWhiteSpace(language) &&
        language.IndexOfAny(Path.GetInvalidFileNameChars()) < 0 &&
        language.IndexOfAny(['/', '\\']) < 0 &&
        language != "." &&
        language != "..";

    /// <summary>
    /// Можно ли запускать обновление: игра найдена, репозиторий и название языка заданы корректно.
    /// </summary>
    public static bool CanUpdate(string gamePath, string repository, string language) =>
        HasDataFolder(gamePath) &&
        !string.IsNullOrWhiteSpace(repository) &&
        IsValidLanguageName(language);

    /// <summary>
    /// Находит во всех модулях игры папки установленного перевода выбранного языка.
    /// Если путь или язык некорректны, возвращает пустой список.
    /// </summary>
    public static List<LanguageFolder> FindLanguageFolders(string gamePath, string language)
    {
        string dataPath = Path.Combine(gamePath, DataFolderName);

        if (!IsValidLanguageName(language) || !Directory.Exists(dataPath))
            return [];

        return Directory
            .GetDirectories(dataPath)
            .Select(modulePath => new LanguageFolder(
                Path.GetFileName(modulePath),
                Path.Combine(modulePath, LanguagesFolderName, language)))
            .Where(folder => Directory.Exists(folder.LanguagePath))
            .ToList();
    }

    /// <summary>
    /// Удаляет папки перевода вместе с содержимым. Папки модулей и других языков не затрагиваются.
    /// </summary>
    public static void DeleteLanguageFolders(IEnumerable<LanguageFolder> folders)
    {
        foreach (LanguageFolder folder in folders)
            Directory.Delete(folder.LanguagePath, recursive: true);
    }
}
