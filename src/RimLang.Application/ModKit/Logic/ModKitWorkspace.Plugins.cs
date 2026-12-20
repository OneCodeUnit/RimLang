using RimLang.Application.Files;
using RimLang.Application.Plugins;
using RimLang.PluginSdk;

namespace RimLang.ModKit.Logic;

public sealed record PluginRun(string OperationId, bool Running, OperationResult? Result = null,
    string? Error = null, bool Cancelled = false);

public sealed record PluginOperationsSnapshot
{
    public string Directory { get; init; } = string.Empty;
    public bool Scanned { get; init; }
    public IReadOnlyList<PluginInfo> Plugins { get; init; } = [];
    public IReadOnlyList<OperationInfo> Operations { get; init; } = [];
    public PluginRun? Run { get; init; }
    public string? Error { get; init; }
}

public sealed partial class ModKitWorkspace
{
    public bool RefreshPlugins(long version) => ChangePlugins(version, () => { _plugins.Refresh(); return true; });

    public bool SetPluginEnabled(long version, string folder, bool enabled) =>
        ChangePlugins(version, () => enabled ? _plugins.Enable(folder) : _plugins.Disable(folder));

    private bool ChangePlugins(long version, Func<bool> change)
    {
        lock (_sync)
        {
            if (!CanChange(version))
                return false;
            PluginOperationsSnapshot plugins = _snapshot.PluginOperations;
            try
            {
                if (!change())
                    return false;
                plugins = ReadPluginState(plugins) with { Scanned = true, Error = null };
                if (plugins.Run is { } run && !plugins.Operations.Any(operation => operation.Id == run.OperationId))
                    plugins = plugins with { Run = null };
            }
            catch (Exception error) when (IsPathError(error))
            {
                plugins = plugins with { Scanned = true, Error = $"Не удалось прочитать папку расширений. {error.Message}" };
            }
            Edit(_snapshot with { PluginOperations = plugins });
            return true;
        }
    }

    private PluginOperationsSnapshot ReadPluginState(PluginOperationsSnapshot state) => state with
    {
        Directory = _plugins.DirectoryPath,
        Plugins = Array.AsReadOnly(_plugins.Plugins),
        Operations = Array.AsReadOnly(_plugins.Operations)
    };

    public bool TryRunPluginOperation(long version, string id, IReadOnlyDictionary<string, string> values)
    {
        lock (_sync)
        {
            if (!CanChange(version) || _plugins.Find(id) is not { } entry)
                return false;
            var submitted = new Dictionary<string, string>(values, StringComparer.Ordinal);
            var active = new PluginRun(id, Running: true);
            Edit(_snapshot with { PluginOperations = _snapshot.PluginOperations with { Run = active } });
            Start(entry.Description.Title, cancellable: true, token => RunPluginAsync(entry.Operation, entry.Description, submitted, active, token));
            return true;
        }
    }

    private async Task RunPluginAsync(IRimLangOperation operation, OperationDescription description,
        IReadOnlyDictionary<string, string> values, PluginRun active, CancellationToken token)
    {
        PluginRun result = active with { Running = false };
        try
        {
            OperationInput input = ValidateFields(description, values);
            IReadOnlyList<string> errors = operation.Validate(input);
            if (errors.Count > 0)
                throw new InvalidDataException(string.Join(" ", errors));

            var progress = new PluginProgress(update => Publish(state =>
            {
                if (!ReferenceEquals(state.PluginOperations.Run, active) || state.Progress is not { } current)
                    return state;
                return state with { Progress = current with
                {
                    Label = string.IsNullOrWhiteSpace(update.Message) ? description.Title : update.Message,
                    Processed = Math.Max(0, update.Completed),
                    Total = Math.Max(0, update.Total ?? 0)
                } };
            }));
            token.ThrowIfCancellationRequested();
            OperationResult output = await operation.ExecuteAsync(input, progress, token);
            result = result with { Result = output with { Rows = Array.AsReadOnly(output.Rows.ToArray()) } };
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            result = result with { Cancelled = true };
        }
        catch (Exception error)
        {
            result = result with { Error = error.GetBaseException().Message };
        }
        Publish(state => state with { PluginOperations = state.PluginOperations with { Run = result } });
    }

    private static OperationInput ValidateFields(OperationDescription description, IReadOnlyDictionary<string, string> values)
    {
        var input = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (OperationField field in description.Fields)
        {
            string value = values.GetValueOrDefault(field.Id, field.DefaultValue);
            if (field.Required && string.IsNullOrWhiteSpace(value))
                throw new InvalidDataException($"Заполните поле «{field.Label}».");
            if (field.Type == OperationFieldType.Boolean && !bool.TryParse(value, out _))
                throw new InvalidDataException($"Укажите значение флажка «{field.Label}».");
            if (value.Length > 0)
                value = field.Type switch
                {
                    OperationFieldType.File => LocalPathPicker.SelectFile(value, PathPickerMode.OpenFile),
                    OperationFieldType.Directory => LocalPathPicker.ResolveDirectory(value),
                    _ => value
                };
            input.Add(field.Id, value);
        }
        return new OperationInput(input);
    }

    private sealed class PluginProgress(Action<OperationProgress> report) : IProgress<OperationProgress>
    {
        public void Report(OperationProgress value) => report(value);
    }
}
