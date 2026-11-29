using System;
using System.IO;

namespace RimLang.ModKit.Tests;

/// <summary>
/// Временная папка для теста. Удаляется вместе с содержимым при освобождении.
/// </summary>
public sealed class TempDirectory : IDisposable
{
    public string Path { get; } =
        System.IO.Path.Combine(System.IO.Path.GetTempPath(), "RimLangTests", Guid.NewGuid().ToString("N"));

    public TempDirectory() => Directory.CreateDirectory(Path);

    /// <summary>Записывает файл (создавая недостающие папки) и возвращает его полный путь.</summary>
    public string WriteFile(string relativePath, string content)
    {
        string fullPath = System.IO.Path.Combine(Path, relativePath);
        Directory.CreateDirectory(System.IO.Path.GetDirectoryName(fullPath)!);
        File.WriteAllText(fullPath, content);
        return fullPath;
    }

    /// <summary>Создаёт пустую папку (вместе с недостающими родительскими) и возвращает её полный путь.</summary>
    public string CreateFolder(string relativePath)
    {
        string fullPath = System.IO.Path.Combine(Path, relativePath);
        Directory.CreateDirectory(fullPath);
        return fullPath;
    }

    public void Dispose()
    {
        if (Directory.Exists(Path))
            Directory.Delete(Path, recursive: true);
    }
}
