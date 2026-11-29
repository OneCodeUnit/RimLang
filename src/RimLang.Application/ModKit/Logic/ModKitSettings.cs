using System.IO;
using System.Text.Json;

namespace RimLang.ModKit.Logic;

/// <summary>
/// Настройки ModKit, которые сохраняются между запусками.
/// </summary>
public sealed class ModKitSettings
{
    public const string DefaultLanguage = "Russian";

    /// <summary>Последняя открытая папка мода.</summary>
    public string ModFolder { get; set; } = string.Empty;

    /// <summary>Папка языка внутри Languages, с которой работают инструменты.</summary>
    public string Language { get; set; } = DefaultLanguage;

    /// <summary>Идентификатор последнего выбранного инструмента (см. <see cref="ToolCatalog"/>).</summary>
    public string LastToolId { get; set; } = string.Empty;

    /// <summary>Последний каталог, в котором был сохранён отчёт.</summary>
    public string ReportFolder { get; set; } = string.Empty;

    public bool DarkTheme { get; set; }

    /// <summary>
    /// Загружает настройки из файла. Если файла нет или он повреждён, возвращает настройки по умолчанию.
    /// </summary>
    /// <param name="path">Полный путь к файлу настроек.</param>
    public static ModKitSettings Load(string path)
    {
        try
        {
            if (!File.Exists(path))
                return new ModKitSettings();

            ModKitSettings? settings = JsonSerializer.Deserialize<ModKitSettings>(File.ReadAllText(path));

            return settings ?? new ModKitSettings();
        }
        catch (JsonException)
        {
            return new ModKitSettings();
        }
        catch (IOException)
        {
            return new ModKitSettings();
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
        string json = JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true });

        File.WriteAllText(temporaryPath, json);
        File.Move(temporaryPath, path, overwrite: true);
    }
}
