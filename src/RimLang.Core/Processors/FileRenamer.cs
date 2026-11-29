using RimLang.Core.ModFiles;
using RimLang.Core.Processing;

namespace RimLang.Core.Processors;

/// <summary>
/// Что будет сделано с файлом при переименовании.
/// </summary>
public enum RenameAction
{
    /// <summary>Файл будет переименован.</summary>
    Rename,

    /// <summary>Имя уже оканчивается на название модуля.</summary>
    AlreadyRenamed,

    /// <summary>Languages лежит в корне мода: модуля нет, переименовывать нечем.</summary>
    InModRoot,

    /// <summary>Файл с новым именем уже существует.</summary>
    Conflict
}

/// <summary>
/// Строка плана переименования.
/// </summary>
/// <param name="File">Исходный файл.</param>
/// <param name="NewPath">Новый полный путь; <c>null</c>, если файл не переименовывается.</param>
/// <param name="Action">Что будет сделано.</param>
public sealed record RenamePlanItem(TranslationFileInfo File, string? NewPath, RenameAction Action)
{
    /// <summary>Новое имя файла без папки или <c>null</c>.</summary>
    public string? NewName => NewPath is null ? null : Path.GetFileName(NewPath);
}

/// <summary>
/// Добавляет к имени файла название модуля, чтобы одинаковые имена из Common, 1.5 и 1.6 не путались:
/// <c>Common\Languages\Russian\DefInjected\DamageDef\Damages.xml</c> → <c>Damages_Common.xml</c>.
/// Работает в два шага: <see cref="Plan"/> показывает, что будет сделано, <see cref="Apply"/> переименовывает.
/// </summary>
public static class FileRenamer
{
    /// <summary>
    /// Составляет план переименования. Файлы не трогаются.
    /// </summary>
    /// <param name="files">Файлы перевода, например из <see cref="ModFolderScanner.Scan"/>.</param>
    public static IReadOnlyList<RenamePlanItem> Plan(IEnumerable<TranslationFileInfo> files)
    {
        return files.Select(PlanOne).ToList();
    }

    /// <summary>
    /// Переименовывает файл по строке плана. Строки, которые не требуют переименования, возвращаются без изменений.
    /// </summary>
    public static FileResult Apply(RenamePlanItem item)
    {
        string path = item.File.FullPath;

        switch (item.Action)
        {
            case RenameAction.AlreadyRenamed:
                return FileResult.Unchanged(path, "Уже переименован");
            case RenameAction.InModRoot:
                return FileResult.Unchanged(path, "Пропущен: Languages в корне мода");
            case RenameAction.Conflict:
                return FileResult.Failed(path, $"Файл {item.NewName} уже существует");
        }

        try
        {
            File.Move(path, item.NewPath!, overwrite: false);
            return FileResult.Changed(path, $"Переименован в {item.NewName}");
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return FileResult.Failed(path, $"Не удалось переименовать: {exception.Message}");
        }
    }

    private static RenamePlanItem PlanOne(TranslationFileInfo file)
    {
        if (file.Module is null)
            return new RenamePlanItem(file, null, RenameAction.InModRoot);

        string nameWithoutExtension = Path.GetFileNameWithoutExtension(file.FullPath);
        string suffix = "_" + file.Module;

        if (nameWithoutExtension.EndsWith(suffix, StringComparison.OrdinalIgnoreCase))
            return new RenamePlanItem(file, null, RenameAction.AlreadyRenamed);

        string newPath = Path.Combine(
            Path.GetDirectoryName(file.FullPath)!,
            nameWithoutExtension + suffix + Path.GetExtension(file.FullPath));

        RenameAction action = File.Exists(newPath) ? RenameAction.Conflict : RenameAction.Rename;
        return new RenamePlanItem(file, newPath, action);
    }
}
