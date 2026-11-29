using System.Text.Json;
using RimLang.Core.Common;
using RimLang.ModKit.Logic;
using RimLang.UpdateGameText;

namespace RimLang.Application.Settings;

internal static class LegacySettingsImport
{
    public static void Run(string roamingPath, string modKitPath, string gameTextPath)
    {
        Import<ModKitSettings>(Path.Combine(roamingPath, "OliveWizard", "RimLang.ModKit"), modKitPath);
        Import<GameTextSettings>(Path.Combine(roamingPath, "VRE", "RimLang.UpdateGameText"), gameTextPath,
            settings => settings.BindStoredRevision());
    }

    private static void Import<T>(string legacyPath, string destination, Action<T>? prepare = null) where T : class
    {
        if (Path.Exists(destination))
            return;

        try
        {
            var directories = new EnumerationOptions
            {
                AttributesToSkip = FileAttributes.ReparsePoint,
                IgnoreInaccessible = true
            };
            var candidates = new DirectoryInfo(legacyPath).EnumerateDirectories("*", directories)
                .Select(directory => new FileInfo(Path.Combine(directory.FullName, "settings.json")))
                .Where(file => file.Exists)
                .OrderByDescending(file => file.LastWriteTimeUtc)
                .ThenBy(file => file.FullName, StringComparer.Ordinal);
            foreach (FileInfo file in candidates)
            {
                if (Read<T>(file) is not { } settings)
                    continue;

                prepare?.Invoke(settings);
                string json = JsonSerializer.Serialize(settings, new JsonSerializerOptions { WriteIndented = true });
                Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
                AtomicTextFile.Write(destination, replace: false, _ => { }, writer => writer.Write(json));
                return;
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // A missing legacy folder or a competing first launch must not prevent startup.
        }
    }

    private static T? Read<T>(FileInfo file) where T : class
    {
        try
        {
            if ((file.Attributes & FileAttributes.ReparsePoint) == 0)
                return JsonSerializer.Deserialize<T>(File.ReadAllText(file.FullName));
        }
        catch (Exception exception) when (exception is JsonException or IOException or UnauthorizedAccessException)
        {
            // Older, readable versions are still eligible when the latest settings are damaged.
        }
        return null;
    }
}
