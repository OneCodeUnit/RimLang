using System.IO.Compression;

namespace RimLang.Core.Modules.GameLocalization;

internal static class TranslationArchive
{
    private const long MaxExpandedBytes = 1024L * 1024 * 1024;
    private static readonly string[] WindowsDeviceNames =
        ["CON", "PRN", "AUX", "NUL", "CONIN$", "CONOUT$"];

    private const long MaxDownloadBytes = 512L * 1024 * 1024;

    internal static bool IsValidLanguageName(string language) =>
        !string.IsNullOrWhiteSpace(language) &&
        language.IndexOfAny(Path.GetInvalidFileNameChars()) < 0 &&
        language.IndexOfAny(['/', '\\']) < 0 &&
        language != "." &&
        language != "..";

    internal static async Task CopyDownloadAsync(Stream source, Stream destination, CancellationToken token)
    {
        byte[] buffer = new byte[81920];
        long totalBytes = 0;
        int read;
        while ((read = await source.ReadAsync(buffer, token)) > 0)
        {
            totalBytes += read;
            if (totalBytes > MaxDownloadBytes)
                throw new InvalidDataException("Архив перевода превышает 512 МиБ.");
            await destination.WriteAsync(buffer.AsMemory(0, read), token);
        }
    }

    internal static bool IsPathSegment(string name)
    {
        if (!IsValidLanguageName(name) || name.IndexOfAny(['<', '>', ':', '"', '|', '?', '*']) >= 0 ||
            name.Any(char.IsControl) || name.EndsWith('.') || name.EndsWith(' '))
            return false;

        string stem = name.Split('.', 2)[0].TrimEnd();
        return !WindowsDeviceNames.Contains(stem, StringComparer.OrdinalIgnoreCase) &&
            !(stem.Length == 4 && "123456789¹²³".Contains(stem[3]) &&
                (stem.StartsWith("COM", StringComparison.OrdinalIgnoreCase) || stem.StartsWith("LPT", StringComparison.OrdinalIgnoreCase)));
    }

    public static async Task<string> ExtractAsync(string archivePath, string destination, CancellationToken cancellationToken)
    {
        using FileStream stream = File.OpenRead(archivePath);
        ZipDirectory.Validate(stream, cancellationToken);
        using var archive = new ZipArchive(stream);

        string destinationRoot = Path.GetFullPath(destination);
        if (!Path.EndsInDirectorySeparator(destinationRoot))
            destinationRoot += Path.DirectorySeparatorChar;
        string? root = null;
        long remainingBytes = MaxExpandedBytes;
        byte[] buffer = new byte[81920];
        foreach (ZipArchiveEntry entry in archive.Entries)
        {
            cancellationToken.ThrowIfCancellationRequested();
            bool directory = entry.FullName.EndsWith('/');
            string[] parts = (directory ? entry.FullName[..^1] : entry.FullName).Split('/');
            if (parts.Any(part => !IsPathSegment(part)) || !directory && parts.Length < 2 ||
                ((entry.ExternalAttributes >> 16) & 0xF000) == 0xA000 ||
                (entry.ExternalAttributes & (int)FileAttributes.ReparsePoint) != 0)
                throw new InvalidDataException("Архив содержит недопустимый путь или ссылку.");

            root ??= parts[0];
            if (parts[0] != root)
                throw new InvalidDataException("В архиве ожидается одна корневая папка GitHub.");

            string path = Path.GetFullPath(Path.Combine(destinationRoot, Path.Combine(parts)));
            if (!path.StartsWith(destinationRoot, StringComparison.Ordinal))
                throw new InvalidDataException("Путь в архиве выходит за пределы папки распаковки.");

            if (directory)
            {
                if (entry.Length != 0)
                    throw new InvalidDataException("Архив содержит запись папки с данными.");
                Directory.CreateDirectory(path);
                continue;
            }

            if (entry.Length < 0 || entry.Length > remainingBytes)
                throw new InvalidDataException("Превышен лимит распаковки архива в 1 ГиБ.");
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            await using Stream source = entry.Open();
            await using var file = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None, 81920, useAsync: true);
            long bytes = 0;
            int read;
            while ((read = await source.ReadAsync(buffer, cancellationToken)) > 0)
            {
                remainingBytes -= read;
                bytes += read;
                if (remainingBytes < 0 || bytes > entry.Length)
                    throw new InvalidDataException("Превышен заявленный размер файла или лимит распаковки архива в 1 ГиБ.");
                await file.WriteAsync(buffer.AsMemory(0, read), cancellationToken);
            }
            if (bytes != entry.Length)
                throw new InvalidDataException("Архив содержит неполный файл.");
        }

        return Path.Combine(destination, root ?? throw new InvalidDataException("Архив перевода пуст."));
    }
}
