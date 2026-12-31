namespace RimLang.Application.Files;

public enum PathPickerMode
{
    Directory,
    OpenFile,
    SaveFile
}

public sealed record LocalPathEntry(string Name, string FullPath, bool IsDirectory);

public sealed record LocalDirectoryListing(string FullPath, string? Parent, IReadOnlyList<LocalPathEntry> Entries);

public static class LocalPathPicker
{
    public static LocalDirectoryListing Browse(string path, PathPickerMode mode)
    {
        string directory = ResolveDirectory(path);
        var options = new EnumerationOptions { AttributesToSkip = FileAttributes.ReparsePoint, IgnoreInaccessible = false };
        List<LocalPathEntry> entries = new DirectoryInfo(directory).EnumerateFileSystemInfos("*", options)
            .Where(entry => mode != PathPickerMode.Directory || entry is DirectoryInfo)
            .OrderByDescending(entry => entry is DirectoryInfo)
            .ThenBy(entry => entry.Name, StringComparer.OrdinalIgnoreCase)
            .Select(entry => new LocalPathEntry(entry.Name, entry.FullName, entry is DirectoryInfo))
            .ToList();
        return new LocalDirectoryListing(directory, Path.GetDirectoryName(directory), entries);
    }

    public static string ResolveDirectory(string path)
    {
        int remainingLinks = 40;
        return ResolveDirectory(path, ref remainingLinks);
    }

    private static string ResolveDirectory(string path, ref int remainingLinks)
    {
        string fullPath = GetAbsoluteLocalPath(path);
        (string root, string[] parts) = SplitPath(fullPath);
        RequirePhysicalDirectory(root);
        string current = root;
        foreach (string part in parts)
        {
            var entry = new DirectoryInfo(Path.Combine(current, part));
            FileAttributes attributes = File.GetAttributes(entry.FullName);
            if (attributes.HasFlag(FileAttributes.ReparsePoint))
            {
                if (--remainingLinks < 0 || entry.ResolveLinkTarget(returnFinalTarget: false) is not { } target)
                    throw new IOException("Не удалось определить цель ссылки.");

                current = ResolveDirectory(target.FullName, ref remainingLinks);
                continue;
            }

            if (!attributes.HasFlag(FileAttributes.Directory))
                throw new IOException("Выбранный путь ведёт к файлу. Укажите папку.");

            current = entry.FullName;
        }
        return current;
    }

    public static string SelectFile(string path, PathPickerMode mode)
    {
        string absolutePath = GetAbsoluteLocalPath(path);
        string? parent = Path.GetDirectoryName(absolutePath);
        if (parent is null || Path.EndsInDirectorySeparator(path))
            throw new IOException("Укажите имя файла.");

        string file = Path.Combine(ResolveDirectory(parent), Path.GetFileName(absolutePath));
        RequireFileWithin(Path.GetDirectoryName(file)!, file, allowMissing: mode == PathPickerMode.SaveFile);
        return file;
    }

    public static void RequireFileWithin(string root, string path, bool allowMissing = false, bool allowMissingDirectories = false)
    {
        string fullPath = GetAbsoluteLocalPath(path);
        string rootPrefix = Path.EndsInDirectorySeparator(root) ? root : root + Path.DirectorySeparatorChar;
        if (!fullPath.StartsWith(rootPrefix, StringComparison.Ordinal))
            throw new IOException("Файл находится за пределами выбранной папки.");

        if (!CheckDirectories(Path.GetDirectoryName(fullPath)!, allowMissingDirectories))
            return;
        FileAttributes attributes;
        try
        {
            attributes = File.GetAttributes(fullPath);
        }
        catch (FileNotFoundException) when (allowMissing)
        {
            return;
        }

        if ((attributes & (FileAttributes.ReparsePoint | FileAttributes.Directory | FileAttributes.Device)) != 0 ||
            (!OperatingSystem.IsWindows() && !UnixFileType.IsRegular(fullPath)))
            throw new IOException("Выбранный путь должен вести к обычному файлу без ссылок.");
    }

    public static void RequireDirectoryWithoutLinks(string path) => CheckDirectories(path, allowMissing: false);

    private static bool CheckDirectories(string path, bool allowMissing)
    {
        (string root, string[] parts) = SplitPath(GetAbsoluteLocalPath(path));
        RequirePhysicalDirectory(root);
        string current = root;
        foreach (string part in parts)
        {
            current = Path.Combine(current, part);
            try
            {
                RequirePhysicalDirectory(current);
            }
            catch (Exception exception) when (allowMissing && exception is FileNotFoundException or DirectoryNotFoundException)
            {
                return false;
            }
        }
        return true;
    }

    private static void RequirePhysicalDirectory(string path)
    {
        FileAttributes attributes = File.GetAttributes(path);
        if ((attributes & (FileAttributes.Directory | FileAttributes.ReparsePoint)) != FileAttributes.Directory)
            throw new IOException("Выбранный путь больше не ведёт к папке без ссылок.");
    }

    private static string GetAbsoluteLocalPath(string path)
    {
        if (!Path.IsPathFullyQualified(path))
            throw new IOException("Укажите абсолютный путь.");

        if (OperatingSystem.IsWindows() && (path[1] != ':' || path.AsSpan(2).Contains(':')))
            throw new IOException("Укажите путь на локальном диске, например C:\\Mods.");

        return Path.GetFullPath(path);
    }

    private static (string Root, string[] Parts) SplitPath(string path)
    {
        string root = Path.GetPathRoot(path)!;
        return (root, path[root.Length..].Split(Path.DirectorySeparatorChar, StringSplitOptions.RemoveEmptyEntries));
    }
}
