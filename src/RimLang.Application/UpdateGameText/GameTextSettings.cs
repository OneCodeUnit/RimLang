using System;
using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using RimLang.UpdateGameText.Logic;
using RimLang.Core.Modules.GameLocalization;

namespace RimLang.UpdateGameText;

public sealed record GameTextInstallation(string GamePath, string Repository, string Language);

/// <summary>
/// Настройки отдельного приложения обновления локализации.
/// </summary>
public sealed class GameTextSettings
{
    public const string DefaultRepository = "Ludeon/RimWorld-ru";
    public const string DefaultLanguage = "Russian (GitHub)";
    public const string InitialSha = "00000000";

    public string GamePath { get; set; } = string.Empty;

    public string Repository { get; set; } = DefaultRepository;

    public string Language { get; set; } = DefaultLanguage;

    public string Sha { get; set; } = InitialSha;

    public bool DebugMode { get; set; } = false;

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public GameTextInstallation? InstalledFor { get; set; }

    internal string GetStoredRevision() => GitHubTranslationSource.IsRevision(Sha) &&
        GamePath is { } gamePath && Path.IsPathFullyQualified(gamePath) &&
        Repository is { } repository && GitHubTranslationSource.IsRepositoryName(repository) &&
        Language is { } language && TranslationArchive.IsPathSegment(language) &&
        (InstalledFor is null || InstalledFor == new GameTextInstallation(gamePath, repository, language))
            ? Sha : InitialSha;

    internal void BindStoredRevision()
    {
        Sha = GetStoredRevision();
        InstalledFor = Sha == InitialSha ? null : new GameTextInstallation(GamePath, Repository, Language);
    }

    /// <summary>
    /// Загружает настройки из файла. Если файла нет или он повреждён, возвращает настройки по умолчанию.
    /// </summary>
    /// <param name="path">Полный путь к файлу настроек.</param>
    public static GameTextSettings Load(string path)
    {
        try
        {
            if (!File.Exists(path))
                return new GameTextSettings();

            GameTextSettings? settings = JsonSerializer.Deserialize<GameTextSettings>(
                File.ReadAllText(path));

            return settings ?? new GameTextSettings();
        }
        catch (JsonException)
        {
            return new GameTextSettings();
        }
        catch (IOException)
        {
            return new GameTextSettings();
        }
    }

    /// <summary>
    /// Сохраняет настройки в файл. Сначала пишет во временный файл, чтобы сбой не оставил обрезанный JSON.
    /// </summary>
    /// <param name="path">Полный путь к файлу настроек.</param>
    public void Save(string path)
    {
        string? directory = Path.GetDirectoryName(path);

        if (!string.IsNullOrEmpty(directory))
            Directory.CreateDirectory(directory);

        string temporaryPath = path + ".tmp";
        string json = JsonSerializer.Serialize(
            this,
            new JsonSerializerOptions { WriteIndented = true });

        File.WriteAllText(temporaryPath, json);
        File.Move(temporaryPath, path, overwrite: true);
    }

    public void RestoreDefaults()
    {
        GamePath = string.Empty;
        Repository = DefaultRepository;
        Language = DefaultLanguage;
        Sha = InitialSha;
        DebugMode = false;
        InstalledFor = null;
    }
}
