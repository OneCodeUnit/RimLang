using System.Text;

namespace RimLang.Core.Common;

public static class AtomicTextFile
{
    /// <summary>Публикует готовый текст из временного файла на том же томе.</summary>
    public static void Write(string path, bool replace, Action<string> validatePath, Action<TextWriter> write)
    {
        validatePath(path);
        UnixFileMode? permissions = null;
        if (replace)
        {
            // Сохраняем требование доступа на запись к текущему файлу, не обрезая его.
            using var existing = new FileStream(path, FileMode.Open, FileAccess.Write, FileShare.Read);
            validatePath(path);
            if (!OperatingSystem.IsWindows())
                permissions = File.GetUnixFileMode(path);
        }

        string temporary = Path.Combine(Path.GetDirectoryName(path)!, $".rimlang-{Guid.NewGuid():N}.tmp");
        bool created = false;
        try
        {
            var options = new FileStreamOptions { Mode = FileMode.CreateNew, Access = FileAccess.Write };
            if (permissions is not null && !OperatingSystem.IsWindows())
                options.UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite;

            using (var stream = new FileStream(temporary, options))
            {
                created = true;
                validatePath(temporary);
                using var writer = new StreamWriter(stream, new UTF8Encoding(encoderShouldEmitUTF8Identifier: true));
                write(writer);
            }

            validatePath(temporary);
            if (!OperatingSystem.IsWindows() && permissions is { } mode)
                File.SetUnixFileMode(temporary, mode);
            validatePath(path);
            if (replace)
                File.Replace(temporary, path, destinationBackupFileName: null);
            else
                File.Move(temporary, path);
            created = false;
        }
        finally
        {
            if (created)
            {
                validatePath(temporary);
                File.Delete(temporary);
            }
        }
    }
}
