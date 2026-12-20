using RimLang.Application.Files;
using RimLang.Application.Plugins;
using RimLang.Core.Common;
using RimLang.Core.ModFiles;
using RimLang.Core.Processing;
using RimLang.Core.Processors;
using RimLang.Core.Services;

namespace RimLang.ModKit.Logic;

public sealed record ModKitProgress(string Label, bool Cancellable, int Processed = 0, int Total = 0, bool StopRequested = false);

public sealed record FileToolRun(bool PreviewOnly, bool Cancelled, IReadOnlyList<ResultRow> Rows);

public sealed record ModKitSnapshot
{
    public long Version { get; init; }
    public string ModFolder { get; init; } = string.Empty;
    public string Language { get; init; } = string.Empty;
    public IReadOnlyList<string> Languages { get; init; } = [];
    public string ToolId { get; init; } = "structure";
    public string ReportFolder { get; init; } = string.Empty;
    public bool DarkTheme { get; init; }
    public bool CheckDeclaration { get; init; } = true;
    public IReadOnlyDictionary<string, FileToolRun> FileRuns { get; init; } = new Dictionary<string, FileToolRun>();
    public CommentComparisonInput Comments { get; init; } = new();
    public TextComparisonInput SameText { get; init; } = new();
    public DeclensionInput Declension { get; init; } = new();
    public PluginOperationsSnapshot PluginOperations { get; init; } = new();
    public ModKitProgress? Progress { get; init; }
    public bool IsExiting { get; init; }
    public string? Warning { get; init; }
    public string? Error { get; init; }
    public bool IsRunning => Progress is not null;
    public FileToolRun? Run => FileRuns.GetValueOrDefault(ToolId);
}

public delegate FileResult ProcessEncodingFile(EncodingFixer fixer, string path, Action<string> validate);

/// <summary>Одна рабочая область и одна выполняемая операция на процесс.</summary>
public sealed partial class ModKitWorkspace : IDisposable
{
    private readonly object _sync = new();
    private readonly string _settingsFile;
    private readonly ModKitSettings _settings;
    private readonly ProcessEncodingFile _processEncoding;
    private readonly IMorpherService? _morpher;
    private readonly PluginCatalog _plugins;
    private volatile ModKitSnapshot _snapshot;
    private CancellationTokenSource? _cancellation;
    private Task? _job;

    public ModKitWorkspace(string settingsFile, ProcessEncodingFile? processEncoding = null, IMorpherService? morpher = null)
    {
        _settingsFile = settingsFile;
        _processEncoding = processEncoding ?? ((fixer, path, validate) => fixer.Process(path, validate));
        _morpher = morpher;
        _plugins = new PluginCatalog(Path.Combine(Path.GetDirectoryName(Path.GetFullPath(settingsFile))!, "plugins"));
        _settings = ModKitSettings.Load(settingsFile);
        _snapshot = new ModKitSnapshot
        {
            ToolId = ToolCatalog.FindOrDefault(_settings.LastToolId).Id,
            ReportFolder = _settings.ReportFolder ?? string.Empty,
            DarkTheme = _settings.DarkTheme,
            PluginOperations = ReadPluginState(new PluginOperationsSnapshot())
        };

        if (!string.IsNullOrWhiteSpace(_settings.ModFolder))
        {
            try
            {
                SetFolder(_settings.ModFolder);
            }
            catch (Exception exception) when (IsPathError(exception))
            {
                _snapshot = _snapshot with { Warning = $"Последняя папка недоступна. {exception.Message}" };
            }
        }
    }

    public ModKitSnapshot Snapshot => _snapshot;

    public void Dispose() => _plugins.Dispose();

    public string? SelectModFolder(string path, long version)
    {
        lock (_sync)
        {
            if (!CanChange(version))
                return "Рабочая область изменилась. Повторите выбор папки.";
            try
            {
                SetFolder(path);
                SaveSettings();
                return null;
            }
            catch (Exception exception) when (IsPathError(exception))
            {
                return $"Не удалось открыть папку мода. {exception.Message}";
            }
        }
    }

    public bool SelectLanguage(string language, long version)
    {
        lock (_sync)
        {
            if (!CanChange(version) || !_snapshot.Languages.Contains(language, StringComparer.Ordinal))
                return false;
            if (_snapshot.Language != language)
            {
                _settings.Language = language;
                ResetTools(_snapshot with { Language = language });
                SaveSettings();
            }
            return true;
        }
    }

    public bool SelectTool(string id, long version)
    {
        lock (_sync)
        {
            if (!CanChange(version) || !ToolCatalog.All.Any(tool => tool.Id == id))
                return false;
            if (_snapshot.ToolId != id)
            {
                Edit(_snapshot with { ToolId = id, Error = null });
                if (id == "same-text" && _snapshot.SameText.Modules.Count == 0)
                    LoadModules();
                _settings.LastToolId = id;
                SaveSettings();
            }
            return true;
        }
    }

    public void ToggleTheme()
    {
        lock (_sync)
        {
            _settings.DarkTheme = !_snapshot.DarkTheme;
            _snapshot = _snapshot with { DarkTheme = _settings.DarkTheme };
            SaveSettings();
        }
    }

    public void Stop(long version)
    {
        lock (_sync)
        {
            if (_snapshot.Version == version && _snapshot.Progress is { Cancellable: true })
                RequestCancellation();
        }
    }

    public Task PrepareExitAsync(bool stopOperation)
    {
        lock (_sync)
        {
            _snapshot = _snapshot with { IsExiting = true };
            if (stopOperation)
                RequestCancellation();
            return _job ?? Task.CompletedTask;
        }
    }

    public string? SaveReport(string path, bool replace, long version)
    {
        lock (_sync)
        {
            if (!CanChange(version) || ReportWriter(_snapshot) is not { } write)
                return "Результат изменился. Выберите отчёт ещё раз.";

            try
            {
                if (!Path.GetExtension(path).Equals(".txt", StringComparison.OrdinalIgnoreCase))
                    return "Укажите файл с расширением .txt.";

                string directory = Path.GetDirectoryName(path)!;
                AtomicTextFile.Write(path, replace,
                    candidate => LocalPathPicker.RequireFileWithin(directory, candidate,
                        allowMissing: candidate == path && !replace), write);
                _settings.ReportFolder = directory;
                _snapshot = _snapshot with { ReportFolder = directory };
                SaveSettings();
                return null;
            }
            catch (Exception exception) when (IsPathError(exception))
            {
                return $"Не удалось сохранить отчёт. {exception.Message}";
            }
        }
    }

    private void SetFolder(string folder)
    {
        LocalPathPicker.RequireDirectoryWithoutLinks(folder);
        IReadOnlyList<string> languages = ModFolderScanner.FindLanguages(folder, skipLinks: true);
        string language = languages.FirstOrDefault(name =>
            name.Equals(_settings.Language, StringComparison.OrdinalIgnoreCase)) ?? languages.FirstOrDefault() ?? string.Empty;
        _settings.ModFolder = folder;
        if (language.Length > 0)
            _settings.Language = language;
        ResetTools(_snapshot with { ModFolder = folder, Language = language, Languages = languages });
    }

    private void ResetTools(ModKitSnapshot state)
    {
        Edit(state with
        {
            FileRuns = new Dictionary<string, FileToolRun>(),
            CheckDeclaration = true,
            Comments = new CommentComparisonInput { CurrentPath = state.ModFolder },
            SameText = new TextComparisonInput(),
            Declension = new DeclensionInput(),
            Error = null
        });
        if (_snapshot.ToolId == "same-text")
            LoadModules();
    }

    private void SaveSettings()
    {
        try
        {
            _settings.Save(_settingsFile);
            _snapshot = _snapshot with { Warning = null };
        }
        catch (Exception exception) when (IsPathError(exception))
        {
            _snapshot = _snapshot with { Warning = $"Не удалось сохранить настройки. {exception.Message}" };
        }
    }

    private bool CanChange(long version) => _snapshot.Version == version && !_snapshot.IsRunning && !_snapshot.IsExiting;

    private void Edit(ModKitSnapshot state) => _snapshot = state with { Version = _snapshot.Version + 1 };

    private void Publish(Func<ModKitSnapshot, ModKitSnapshot> update)
    {
        lock (_sync)
            _snapshot = update(_snapshot);
    }

    // All callers reserve the operation while holding _sync.
    private void Start(string label, bool cancellable, Func<CancellationToken, Task> work)
    {
        _cancellation = new CancellationTokenSource();
        CancellationToken token = _cancellation.Token;
        Edit(_snapshot with { Progress = new ModKitProgress(label, cancellable), Error = null });
        _job = Task.Run(async () =>
        {
            try
            {
                await work(token);
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested)
            {
            }
            catch (Exception exception)
            {
                Publish(state => state with { Error = $"Не удалось завершить операцию. {exception.Message}" });
            }
            finally
            {
                lock (_sync)
                {
                    _snapshot = _snapshot with { Progress = null };
                    _cancellation!.Dispose();
                    _cancellation = null;
                }
            }
        });
    }

    private void SetProgress(int processed, int total) => Publish(state =>
        state with { Progress = state.Progress! with { Processed = processed, Total = total } });

    private void RequestCancellation()
    {
        if (_cancellation is null)
            return;
        _cancellation.Cancel();
        _snapshot = _snapshot with { Progress = _snapshot.Progress! with { StopRequested = true } };
    }

    private static bool IsPathError(Exception exception) =>
        exception is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException;
}
