namespace RimLang.Core.ModFiles;

/// <summary>
/// Файл перевода внутри мода и его место в структуре папок.
/// Пример: <c>{Мод}\Common\Languages\Russian\DefInjected\DamageDef\Damages.xml</c> →
/// модуль "Common", категория "DefInjected", тип Def "DamageDef", путь "DefInjected\DamageDef\Damages.xml".
/// </summary>
/// <param name="FullPath">Полный путь к файлу.</param>
/// <param name="Module">
/// Папка модуля, в которой лежит Languages ("Common", "1.6"), или <c>null</c>, если Languages лежит прямо в корне мода.
/// </param>
/// <param name="Category">Первая папка внутри папки языка: "DefInjected", "Keyed", "Strings" или пустая строка.</param>
/// <param name="DefType">Папка типа Def для DefInjected ("DamageDef"), иначе <c>null</c>.</param>
/// <param name="RelativePath">Путь от папки языка до файла, например "Keyed\Misc.xml".</param>
public sealed record TranslationFileInfo(
    string FullPath,
    string? Module,
    string Category,
    string? DefType,
    string RelativePath)
{
    /// <summary>Категория для файлов DefInjected.</summary>
    public const string DefInjected = "DefInjected";

    /// <summary>Категория для файлов Keyed.</summary>
    public const string Keyed = "Keyed";

    /// <summary>true, если папка Languages лежит прямо в корне мода, без модуля.</summary>
    public bool IsInModRoot => Module is null;

    /// <summary>
    /// Папка, внутри которой ключи должны быть уникальны: "DefInjected\DamageDef" или "Keyed".
    /// По ней сопоставляются записи при сравнении версий.
    /// </summary>
    public string KeyScope => DefType is null ? Category : Path.Combine(Category, DefType);
}
