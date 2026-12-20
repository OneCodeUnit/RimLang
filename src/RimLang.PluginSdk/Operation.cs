namespace RimLang.PluginSdk;

public static class PluginSdkVersion
{
    public const int Current = 1;
}

public enum OperationFieldType { Text, Boolean, File, Directory }

public sealed record OperationField(string Id, string Label, OperationFieldType Type,
    bool Required = false, string DefaultValue = "");

public sealed record OperationDescription(string Title, IReadOnlyList<OperationField> Fields);

public sealed class OperationInput(IReadOnlyDictionary<string, string> values)
{
    public string this[string id] => values[id];
    public bool GetBoolean(string id) => bool.Parse(this[id]);
}

public sealed record OperationProgress(int Completed, int? Total = null, string? Message = null);
public sealed record OperationRow(string Name, string Status, string? Message = null);
public sealed record OperationResult(string Summary, IReadOnlyList<OperationRow> Rows);

/// <summary>Описывает одну операцию, которую RimLang показывает и выполняет в своём интерфейсе.</summary>
public interface IRimLangOperation
{
    OperationDescription Description { get; }
    IReadOnlyList<string> Validate(OperationInput input) => [];
    Task<OperationResult> ExecuteAsync(OperationInput input, IProgress<OperationProgress> progress, CancellationToken cancellationToken);
}
