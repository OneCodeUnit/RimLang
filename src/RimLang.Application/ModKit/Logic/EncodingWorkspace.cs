using RimLang.Application.Files;
using RimLang.Core.Common;
using RimLang.Core.ModFiles;
using RimLang.Core.Processing;
using RimLang.Core.Processors;

namespace RimLang.ModKit.Logic;

public enum EncodingRunStatus
{
    Running,
    Completed,
    Cancelled,
    Failed
}

public sealed record EncodingRun(bool PreviewOnly, EncodingRunStatus Status, int Processed, int Total,
    IReadOnlyList<ResultRow> Rows, string? Error, bool StopRequested = false);

public sealed record EncodingWorkspaceSnapshot(long Version, string ModFolder, string Language,
    IReadOnlyList<string> Languages, string ReportFolder, EncodingRun? Run, bool IsExiting, string? Warning)
{
    public bool IsRunning => Run?.Status == EncodingRunStatus.Running;
}

public delegate FileResult ProcessEncodingFile(EncodingFixer fixer, string path, Action<string> validate);

/// <summary>Одна общая рабочая область на процесс. Задача и её отмена живут независимо от вкладок.</summary>
public sealed class EncodingWorkspace
{
    private const string ToolTitle = "Исправление кодировки";
    private readonly object _sync = new();
    private readonly string _settingsFile;
    private readonly ModKitSettings _settings;
    private readonly ProcessEncodingFile _processFile;
    private volatile EncodingWorkspaceSnapshot _snapshot;
    private CancellationTokenSource? _cancellation;
    private Task? _job;

    public EncodingWorkspace(string settingsFile, ProcessEncodingFile? processFile = null)
    {
        _settingsFile = settingsFile;
        _processFile = processFile ?? ((fixer, path, validate) => fixer.Process(path, validate));
        _settings = ModKitSettings.Load(settingsFile);
        _snapshot = new EncodingWorkspaceSnapshot(0, string.Empty, string.Empty, [],
            _settings.ReportFolder ?? string.Empty, null, false, null);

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

    public EncodingWorkspaceSnapshot Snapshot => _snapshot;

    public string? SelectModFolder(string path, long expectedVersion)
    {
        lock (_sync)
        {
            if (!CanChange(expectedVersion))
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

    public bool SelectLanguage(string language, long expectedVersion)
    {
        lock (_sync)
        {
            if (!CanChange(expectedVersion) || !_snapshot.Languages.Contains(language, StringComparer.Ordinal))
                return false;

            if (language != _snapshot.Language)
            {
                _settings.Language = language;
                _snapshot = _snapshot with { Version = _snapshot.Version + 1, Language = language, Run = null };
                SaveSettings();
            }
            return true;
        }
    }

    public bool TryStart(long expectedVersion, bool previewOnly)
    {
        lock (_sync)
        {
            if (!CanChange(expectedVersion) || _snapshot.Language.Length == 0)
                return false;

            _cancellation = new CancellationTokenSource();
            CancellationToken token = _cancellation.Token;
            _snapshot = _snapshot with
            {
                Version = _snapshot.Version + 1,
                Run = new EncodingRun(previewOnly, EncodingRunStatus.Running, 0, 0, [], null)
            };
            EncodingWorkspaceSnapshot started = _snapshot;
            _job = Task.Run(() => ProcessFiles(started, token));
            return true;
        }
    }

    public void Stop(long expectedVersion)
    {
        lock (_sync)
        {
            if (_snapshot.Version == expectedVersion)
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

    public string? SaveReport(string path, bool replace, long expectedVersion)
    {
        lock (_sync)
        {
            if (!CanChange(expectedVersion) || _snapshot.Run is not { Rows.Count: > 0 } run)
                return "Результат изменился. Выберите отчёт ещё раз.";

            try
            {
                if (!Path.GetExtension(path).Equals(".txt", StringComparison.OrdinalIgnoreCase))
                    return "Укажите файл с расширением .txt.";

                string directory = Path.GetDirectoryName(path)!;
                string title = run.PreviewOnly ? $"{ToolTitle}. Предпросмотр" : ToolTitle;
                AtomicTextFile.Write(path, replace,
                    candidate => LocalPathPicker.RequireFileWithin(directory, candidate, allowMissing: candidate == path && !replace),
                    writer => ResultRows.WriteReport(writer, $"{title}. {ResultRows.Summarize(run.Rows)}", run.Rows));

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

    private bool CanChange(long expectedVersion) =>
        _snapshot.Version == expectedVersion && !_snapshot.IsRunning && !_snapshot.IsExiting;

    private void SetFolder(string folder)
    {
        LocalPathPicker.RequireDirectoryWithoutLinks(folder);
        IReadOnlyList<string> languages = ModFolderScanner.FindLanguages(folder, skipLinks: true);
        string language = languages.FirstOrDefault(name =>
            name.Equals(_settings.Language, StringComparison.OrdinalIgnoreCase)) ?? languages.FirstOrDefault() ?? string.Empty;
        _settings.ModFolder = folder;
        if (language.Length > 0)
            _settings.Language = language;
        _settings.LastToolId = "encoding";
        _snapshot = _snapshot with
        {
            Version = _snapshot.Version + 1, ModFolder = folder, Language = language, Languages = languages, Run = null
        };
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

    private void ProcessFiles(EncodingWorkspaceSnapshot started, CancellationToken cancellationToken)
    {
        EncodingRunStatus status = EncodingRunStatus.Completed;
        string? error = null;
        IReadOnlyList<TranslationFileInfo> files = [];
        var results = new List<FileResult>();
        bool previewOnly = started.Run!.PreviewOnly;
        var fixer = new EncodingFixer { PreviewOnly = previewOnly };
        try
        {
            cancellationToken.ThrowIfCancellationRequested();
            LocalPathPicker.RequireDirectoryWithoutLinks(started.ModFolder);
            files = ModFolderScanner.Scan(started.ModFolder, started.Language, skipLinks: true);
            SetProgress(0, files.Count);

            void Validate(string path) => LocalPathPicker.RequireFileWithin(started.ModFolder, path);
            foreach (TranslationFileInfo file in files)
            {
                cancellationToken.ThrowIfCancellationRequested();
                results.Add(_processFile(fixer, file.FullPath, Validate));
                SetProgress(results.Count, files.Count);
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            status = EncodingRunStatus.Cancelled;
        }
        catch (Exception exception)
        {
            status = EncodingRunStatus.Failed;
            error = $"Не удалось завершить обработку. {exception.Message}";
        }
        finally
        {
            IReadOnlyList<ResultRow> rows = ResultRows.Build(files.Take(results.Count).ToArray(),
                results, new EncodingTool(), previewOnly);
            lock (_sync)
            {
                _snapshot = _snapshot with { Run = new EncodingRun(previewOnly, status, results.Count, files.Count, rows, error) };
                _cancellation!.Dispose();
                _cancellation = null;
            }
        }
    }

    private void SetProgress(int processed, int total)
    {
        lock (_sync)
            _snapshot = _snapshot with { Run = _snapshot.Run! with { Processed = processed, Total = total } };
    }

    private void RequestCancellation()
    {
        if (_cancellation is null)
            return;

        _cancellation.Cancel();
        _snapshot = _snapshot with { Run = _snapshot.Run! with { StopRequested = true } };
    }

    private static bool IsPathError(Exception exception) =>
        exception is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException;
}
