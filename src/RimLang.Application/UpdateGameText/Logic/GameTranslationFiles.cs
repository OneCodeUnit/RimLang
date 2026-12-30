using RimLang.Application.Files;

namespace RimLang.UpdateGameText.Logic;

internal sealed class GameTranslationFiles(Action<string>? afterModuleChanged)
{
    private sealed record Change(LanguageFolder Target, string? Source, bool HadTranslation);

    private sealed class Swap(Change change, string workPath, bool createdParent)
    {
        public Change Change { get; } = change;
        public string WorkPath { get; } = workPath;
        public bool CreatedParent { get; } = createdParent;
        public string Staged => Path.Combine(WorkPath, "new");
        public string Backup => Path.Combine(WorkPath, "previous");
        public bool OldMoved { get; set; }
        public bool NewMoved { get; set; }
        public bool KeepBackup { get; set; }
    }

    private static string[] GetModules(string gamePath)
    {
        string data = Path.Combine(gamePath, "Data");
        LocalPathPicker.RequireDirectoryWithoutLinks(data);
        return Directory.GetDirectories(data).Order(StringComparer.Ordinal).ToArray();
    }

    public static LanguageFolder[] FindInstalled(string gamePath, string language) => GetModules(gamePath)
        .Select(module => TargetFor(module, language))
        .Where(folder => DirectoryPresent(folder.LanguagePath))
        .ToArray();

    public async Task<(string[] Modules, string[] Retained)> InstallAsync(string gamePath, string language, string archiveRoot,
        bool dryRun, Action save, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using FileStream? gameLock = dryRun ? null : AcquireGameLock(gamePath);
        string[] sourceFolders = Directory.GetDirectories(archiveRoot)
            .Where(folder => !Path.GetFileName(folder).StartsWith('.') &&
                !Path.GetFileName(folder).Equals("RimWorldUniverse", StringComparison.OrdinalIgnoreCase))
            .ToArray();
        var changes = new List<Change>();
        var usedSources = new HashSet<string>(StringComparer.Ordinal);
        foreach (string module in GetModules(gamePath))
        {
            cancellationToken.ThrowIfCancellationRequested();
            string name = Path.GetFileName(module);
            string[] matches = sourceFolders.Where(source => Path.GetFileName(source)
                .Equals(name, StringComparison.OrdinalIgnoreCase)).ToArray();
            if (matches.Length == 0)
                continue;
            if (matches.Length != 1 || !usedSources.Add(matches[0]))
                throw new InvalidDataException($"В архиве неоднозначно указан перевод модуля «{name}».");

            string source = matches[0];
            if (HasTranslation(source, cancellationToken))
            {
                LanguageFolder target = TargetFor(module, language);
                changes.Add(new Change(target, source, DirectoryPresent(target.LanguagePath)));
            }
        }
        if (changes.Count == 0)
            throw new InvalidDataException("В архиве нет файлов перевода для установленных модулей игры.");

        string[] retained = dryRun ? [] : await ApplyAsync(changes, save, cancellationToken);
        return (changes.Select(change => change.Target.ModuleName).ToArray(), retained);
    }

    private static bool HasTranslation(string source, CancellationToken cancellationToken)
    {
        foreach (string folder in Directory.EnumerateDirectories(source))
        {
            string? extension = Path.GetFileName(folder).ToUpperInvariant() switch
            {
                "KEYED" or "DEFINJECTED" => ".xml",
                "STRINGS" or "WORDINFO" => ".txt",
                _ => null
            };
            if (extension is null)
                continue;

            foreach (string path in Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories))
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (Path.GetExtension(path).Equals(extension, StringComparison.OrdinalIgnoreCase) && new FileInfo(path).Length > 0)
                    return true;
            }
        }
        return false;
    }

    public async Task<string[]> RemoveAsync(string gamePath, string language, IReadOnlyList<string> confirmed,
        Action save, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using FileStream gameLock = AcquireGameLock(gamePath);
        LanguageFolder[] installed = FindInstalled(gamePath, language);
        if (!installed.Select(folder => folder.ModuleName).SequenceEqual(confirmed))
            throw new IOException("Список папок перевода изменился. Запросите удаление ещё раз.");
        return await ApplyAsync(installed.Select(target => new Change(target, null, HadTranslation: true)), save, cancellationToken);
    }

    private static FileStream AcquireGameLock(string gamePath)
    {
        string path = Path.Combine(gamePath, "Data", ".rimlang.lock");
        LocalPathPicker.RequireFileWithin(gamePath, path, allowMissing: true);
        try
        {
            // Keep the file in place so every process opens and locks the same file.
            return new FileStream(path, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
        }
        catch (IOException error)
        {
            throw new IOException("Не удалось заблокировать папку игры. Если в другом экземпляре RimLang идёт установка или удаление, дождитесь завершения и повторите действие.", error);
        }
    }

    private async Task<string[]> ApplyAsync(IEnumerable<Change> changes, Action save, CancellationToken cancellationToken)
    {
        var swaps = new List<Swap>();
        var retained = new List<string>();
        try
        {
            foreach (Change change in changes)
            {
                cancellationToken.ThrowIfCancellationRequested();
                string parent = Path.GetDirectoryName(change.Target.LanguagePath)!;
                bool createdParent = !DirectoryPresent(parent);
                string work = Path.Combine(parent, $".rimlang-{Guid.NewGuid():N}");
                var swap = new Swap(change, work, createdParent);
                swaps.Add(swap);
                Directory.CreateDirectory(work);
                if (change.Source is { } source)
                    await CopyTreeAsync(source, swap.Staged, cancellationToken);
            }

            // Once replacement starts, finish it or restore every directory before releasing the workspace.
            cancellationToken.ThrowIfCancellationRequested();
            foreach (Swap swap in swaps)
            {
                string target = swap.Change.Target.LanguagePath;
                LocalPathPicker.RequireDirectoryWithoutLinks(swap.WorkPath);
                if (DirectoryPresent(target) != swap.Change.HadTranslation)
                    throw new IOException($"Папка перевода модуля «{swap.Change.Target.ModuleName}» изменилась.");
                if (swap.Change.HadTranslation)
                {
                    Directory.Move(target, swap.Backup);
                    swap.OldMoved = true;
                }
                if (swap.Change.Source is not null)
                {
                    Directory.Move(swap.Staged, target);
                    swap.NewMoved = true;
                }
                afterModuleChanged?.Invoke(swap.Change.Target.ModuleName);
            }
            save();
        }
        catch (Exception error)
        {
            foreach (Swap swap in Enumerable.Reverse(swaps))
            {
                if (!swap.NewMoved && !swap.OldMoved)
                    continue;
                try
                {
                    string target = swap.Change.Target.LanguagePath;
                    LocalPathPicker.RequireDirectoryWithoutLinks(swap.WorkPath);
                    if (swap.NewMoved)
                    {
                        LocalPathPicker.RequireDirectoryWithoutLinks(target);
                        Directory.Move(target, swap.Staged);
                    }
                    if (swap.OldMoved)
                        Directory.Move(swap.Backup, target);
                }
                catch (Exception rollbackError) when (rollbackError is IOException or UnauthorizedAccessException)
                {
                    swap.KeepBackup = true;
                    retained.Add(swap.WorkPath);
                }
            }
            if (retained.Count > 0)
                throw new IOException($"Не удалось полностью восстановить перевод. Рабочие папки: {string.Join(", ", retained)}.", error);
            throw;
        }
        finally
        {
            foreach (Swap swap in swaps.Where(swap => !swap.KeepBackup))
            {
                try
                {
                    DeleteWorkDirectory(swap.WorkPath);
                    string parent = Path.GetDirectoryName(swap.WorkPath)!;
                    if (swap.CreatedParent && DirectoryPresent(parent) && !Directory.EnumerateFileSystemEntries(parent).Any())
                        Directory.Delete(parent);
                }
                catch (Exception cleanupError) when (cleanupError is IOException or UnauthorizedAccessException)
                {
                    retained.Add(swap.WorkPath);
                }
            }
        }
        return retained.ToArray();
    }

    private static LanguageFolder TargetFor(string module, string language) =>
        new(Path.GetFileName(module), Path.Combine(module, "Languages", language));

    private static bool DirectoryPresent(string path)
    {
        try
        {
            LocalPathPicker.RequireDirectoryWithoutLinks(path);
            return true;
        }
        catch (Exception error) when (error is FileNotFoundException or DirectoryNotFoundException)
        {
            return false;
        }
    }

    internal static void DeleteWorkDirectory(string path)
    {
        string fullPath = Path.GetFullPath(path);
        if (!Path.GetFileName(fullPath).StartsWith(".rimlang-", StringComparison.Ordinal) &&
            !Path.GetFileName(fullPath).StartsWith("rimlang-archive-", StringComparison.Ordinal))
            throw new IOException("Рабочая папка RimLang имеет неожиданное имя.");
        if (DirectoryPresent(fullPath))
            Directory.Delete(fullPath, recursive: true);
    }

    private static async Task CopyTreeAsync(string source, string destination, CancellationToken cancellationToken)
    {
        Directory.CreateDirectory(destination);
        foreach (string directory in Directory.EnumerateDirectories(source, "*", SearchOption.AllDirectories))
        {
            cancellationToken.ThrowIfCancellationRequested();
            Directory.CreateDirectory(Path.Combine(destination, Path.GetRelativePath(source, directory)));
        }
        foreach (string path in Directory.EnumerateFiles(source, "*", SearchOption.AllDirectories))
        {
            cancellationToken.ThrowIfCancellationRequested();
            string target = Path.Combine(destination, Path.GetRelativePath(source, path));
            await using var input = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 81920, useAsync: true);
            await using var output = new FileStream(target, FileMode.CreateNew, FileAccess.Write, FileShare.None, 81920, useAsync: true);
            await input.CopyToAsync(output, cancellationToken);
        }
    }
}
