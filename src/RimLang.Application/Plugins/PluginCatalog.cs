using System.Reflection;
using System.Text.Json;
using System.Text.RegularExpressions;
using RimLang.Application.Files;
using RimLang.PluginSdk;

namespace RimLang.Application.Plugins;

public sealed record PluginInfo(string Folder, string Name, string? Version, bool Enabled, string? Error);
public sealed record OperationInfo(string Id, OperationDescription Description);

internal sealed class PluginCatalog(string directory) : IDisposable
{
    private sealed record Manifest(string Id, string Name, string Version, int SdkVersion, string Assembly, string EntryType);
    private sealed record Package(PluginInfo Info, string Path, Manifest? Manifest);
    private sealed record Loaded(PluginLoadContext Context, IRimLangOperation Operation, OperationDescription Description);

    private static readonly JsonSerializerOptions ManifestJson = new(JsonSerializerDefaults.Web);
    private static readonly IRimLangOperation BuiltIn = new StructureOperation();
    private const string BuiltInId = "builtin:structure";
    private readonly Dictionary<string, Package> _packages = new(StringComparer.Ordinal);
    private readonly Dictionary<string, Loaded> _loaded = new(StringComparer.Ordinal);

    public string DirectoryPath { get; } = directory;
    public PluginInfo[] Plugins => _packages.Values.Select(package => package.Info).ToArray();
    public OperationInfo[] Operations => [new(BuiltInId, BuiltIn.Description),
        .. _loaded.Select(pair => new OperationInfo(pair.Key, pair.Value.Description))];

    public void Refresh()
    {
        string[] paths = [];
        if (Directory.Exists(DirectoryPath))
        {
            string root = LocalPathPicker.ResolveDirectory(DirectoryPath);
            paths = Directory.GetDirectories(root).Order(StringComparer.Ordinal).ToArray();
        }

        var packages = paths.Select(ReadPackage).ToDictionary(package => package.Info.Folder, StringComparer.Ordinal);
        foreach (string folder in _loaded.Keys.ToArray())
        {
            if (!packages.TryGetValue(folder, out Package? current) || current.Manifest != _packages[folder].Manifest)
                Disable(folder);
            else
                packages[folder] = current with { Info = current.Info with { Enabled = true } };
        }
        _packages.Clear();
        foreach (var pair in packages)
            _packages.Add(pair.Key, pair.Value);
    }

    public bool Enable(string folder)
    {
        if (!_packages.TryGetValue(folder, out Package? package) || package.Manifest is null ||
            package.Info.Error is not null || _loaded.ContainsKey(folder))
            return false;

        // A manifest modified after discovery needs to be reviewed before loading any code.
        Package current = ReadPackage(package.Path);
        if (current.Manifest != package.Manifest)
        {
            _packages[folder] = current with { Info = current.Info with
                { Error = current.Info.Error ?? "Манифест изменился. Обновите список перед включением." } };
            return true;
        }

        PluginLoadContext? context = null;
        try
        {
            Manifest manifest = package.Manifest;
            string assemblyPath = Path.Combine(package.Path, manifest.Assembly);
            context = new PluginLoadContext(assemblyPath);
            Assembly assembly = context.LoadFromAssemblyPath(assemblyPath);
            Type entry = assembly.GetType(manifest.EntryType, throwOnError: true)!;
            if (!typeof(IRimLangOperation).IsAssignableFrom(entry) || !entry.IsVisible || entry.IsAbstract ||
                entry.Assembly != assembly || entry.GetConstructor(Type.EmptyTypes) is null)
                throw new InvalidDataException("Точка входа должна быть открытым классом IRimLangOperation с конструктором без параметров.");

            var operation = (IRimLangOperation)Activator.CreateInstance(entry)!;
            OperationDescription description = CopyDescription(operation.Description);
            _loaded.Add(folder, new Loaded(context, operation, description));
            _packages[folder] = package with { Info = package.Info with { Enabled = true, Error = null } };
        }
        catch (Exception error)
        {
            context?.Unload();
            string reason = error is BadImageFormatException ? "Файл сборки повреждён или имеет неподдерживаемый формат." : error.GetBaseException().Message;
            _packages[folder] = package with { Info = package.Info with { Error = $"Не удалось загрузить модуль. {reason}" } };
        }
        return true;
    }

    public bool Disable(string folder)
    {
        if (!_loaded.Remove(folder, out Loaded? loaded))
            return false;
        Package package = _packages[folder];
        _packages[folder] = package with { Info = package.Info with { Enabled = false } };
        loaded.Context.Unload();
        return true;
    }

    public (IRimLangOperation Operation, OperationDescription Description)? Find(string id)
    {
        if (id == BuiltInId)
            return (BuiltIn, BuiltIn.Description);
        return _loaded.TryGetValue(id, out Loaded? loaded) ? (loaded.Operation, loaded.Description) : null;
    }

    private static Package ReadPackage(string path)
    {
        string folder = Path.GetFileName(path);
        Manifest? manifest = null;
        try
        {
            LocalPathPicker.RequireDirectoryWithoutLinks(path);
            string manifestPath = Path.Combine(path, "plugin.json");
            LocalPathPicker.RequireFileWithin(path, manifestPath);
            manifest = JsonSerializer.Deserialize<Manifest>(File.ReadAllText(manifestPath), ManifestJson);
            if (manifest is null || manifest.Id != folder || !IsId(folder) || string.IsNullOrWhiteSpace(manifest.Name) ||
                !Version.TryParse(manifest.Version, out _) || string.IsNullOrWhiteSpace(manifest.EntryType) ||
                !IsAssemblyFileName(manifest.Assembly))
                throw new InvalidDataException("Проверьте id, name, version, assembly и entryType в plugin.json.");
            if (manifest.SdkVersion != PluginSdkVersion.Current)
                throw new InvalidDataException($"Требуется SDK {manifest.SdkVersion}. Хост поддерживает SDK {PluginSdkVersion.Current}.");

            LocalPathPicker.RequireFileWithin(path, Path.Combine(path, manifest.Assembly));
            return new Package(new PluginInfo(folder, manifest.Name, manifest.Version, false, null), path, manifest);
        }
        catch (Exception error) when (error is JsonException or IOException or InvalidDataException or UnauthorizedAccessException or ArgumentException)
        {
            string reason = error is JsonException ? "Некорректный JSON в plugin.json." : error.Message;
            return new Package(new PluginInfo(folder, manifest?.Name ?? folder, manifest?.Version, false, reason), path, null);
        }
    }

    private static bool IsAssemblyFileName(string? name) => name is not null &&
        Regex.IsMatch(name, @"\A[A-Za-z0-9][A-Za-z0-9_.-]*\.dll\z", RegexOptions.IgnoreCase);

    private static bool IsId(string id) => Regex.IsMatch(id, @"\A[a-z0-9][a-z0-9-]{0,63}\z");

    private static OperationDescription CopyDescription(OperationDescription description)
    {
        if (description is null || string.IsNullOrWhiteSpace(description.Title) || description.Fields is null)
            throw new InvalidDataException("Операция должна описать название и поля формы.");
        var ids = new HashSet<string>(StringComparer.Ordinal);
        var fields = new List<OperationField>();
        foreach (OperationField field in description.Fields)
        {
            if (field is null || string.IsNullOrEmpty(field.Id) || !IsId(field.Id) || !ids.Add(field.Id) ||
                string.IsNullOrWhiteSpace(field.Label) || !Enum.IsDefined(field.Type) || field.DefaultValue is null ||
                (field.Type == OperationFieldType.Boolean && field.DefaultValue.Length > 0 && !bool.TryParse(field.DefaultValue, out _)))
                throw new InvalidDataException("Операция вернула недопустимое или повторяющееся поле формы.");
            fields.Add(field.Type == OperationFieldType.Boolean && field.DefaultValue.Length == 0
                ? field with { DefaultValue = "false" } : field);
        }
        return new OperationDescription(description.Title, fields.AsReadOnly());
    }

    public void Dispose()
    {
        foreach (string folder in _loaded.Keys.ToArray())
            Disable(folder);
    }
}
