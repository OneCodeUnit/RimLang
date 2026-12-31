using RimLang.Application.Files;
using System.Text.Json;
using RimLang.Core.Modules.GameLocalization;

namespace RimLang.UpdateGameText.Logic;

public sealed record GameUpdateOptions(string GamePath, string Repository, string Language, bool DryRun);

public enum GameUpdateStatus { Ready, Checking, Current, UpdateAvailable, Installing, DryRun, Installed, DeletePending, Deleting, Deleted, ResetPending, Failed }

public sealed record GameUpdateSnapshot(long Version, GameUpdateOptions Options, string InstalledRevision)
{
    public GameUpdateStatus Status { get; init; }
    public string? CheckedRevision { get; init; }
    public string? Message { get; init; }
    public IReadOnlyList<string> Modules { get; init; } = [];
    public bool IsRunning => Status is GameUpdateStatus.Checking or GameUpdateStatus.Installing or GameUpdateStatus.Deleting;
    public bool MatchesInstalledRevision => CheckedRevision is not null &&
        string.Equals(InstalledRevision, CheckedRevision, StringComparison.OrdinalIgnoreCase);
}

public sealed class GameUpdateWorkspace
{
    private readonly object _sync = new();
    private readonly string _settingsPath;
    private readonly IGameTranslationSource _source;
    private readonly GameTranslationFiles _files;
    private GameUpdateSnapshot _snapshot;
    private CancellationTokenSource? _cancellation;
    private Task _operation = Task.CompletedTask;
    private bool _exiting;

    public GameUpdateWorkspace(string settingsPath, IGameTranslationSource source) : this(settingsPath, source, null) { }

    internal GameUpdateWorkspace(string settingsPath, IGameTranslationSource source, Action<string>? afterModuleChanged)
    {
        _settingsPath = settingsPath;
        _source = source;
        _files = new GameTranslationFiles(afterModuleChanged);
        GameTextSettings settings = GameTextSettings.Load(settingsPath);
        _snapshot = FromSettings(settings, 0);
    }

    public GameUpdateSnapshot Snapshot
    {
        get { lock (_sync) return _snapshot; }
    }

    public bool SaveOptions(long version, GameUpdateOptions options) => Edit(version, current =>
    {
        string path = options.GamePath.Trim();
        if (path.Length > 0)
        {
            if (!Path.IsPathFullyQualified(path))
                throw new IOException("Выберите корневую папку игры с каталогом Data.");
            path = Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
            ValidateGamePath(path);
        }
        options = new GameUpdateOptions(path, options.Repository.Trim(), options.Language.Trim(), options.DryRun);
        ValidateNames(options);
        string sha = current.Options with { DryRun = options.DryRun } == options
            ? current.InstalledRevision : GameTextSettings.InitialSha;
        Persist(options, sha);
        return new GameUpdateSnapshot(current.Version, options, sha) { Message = "Настройки сохранены." };
    });

    public bool Check(long version) => Start(version, GameUpdateStatus.Checking, "Проверяем версию на GitHub…", async (state, token) =>
    {
        Validate(state.Options);
        string revision;
        try
        {
            revision = await _source.GetRevisionAsync(state.Options.Repository, token);
            if (!GitHubTranslationSource.IsRevision(revision))
                throw new InvalidDataException("Некорректный SHA последней ревизии.");
        }
        catch (Exception error) when (!token.IsCancellationRequested &&
            error is HttpRequestException or IOException or InvalidDataException or JsonException or OperationCanceledException)
        {
            throw new IOException($"Не удалось проверить версию на GitHub. {ErrorDetail(error)}", error);
        }

        bool current = string.Equals(state.InstalledRevision, revision, StringComparison.OrdinalIgnoreCase) &&
            GameTranslationFiles.FindInstalled(state.Options.GamePath, state.Options.Language).Length > 0;
        return state with
        {
            Status = current ? GameUpdateStatus.Current : GameUpdateStatus.UpdateAvailable,
            CheckedRevision = revision,
            Message = current ? "Сохранённая ревизия перевода совпадает с GitHub." : "Доступна версия перевода. Подтвердите продолжение."
        };
    });

    public bool PreviewReinstall(long version) => Edit(version, state => state with
    {
        Status = GameUpdateStatus.UpdateAvailable,
        Message = state.Options.DryRun
            ? "Проверить файлы и модули этой ревизии в пробном режиме?"
            : "Переустановить перевод проверенной ревизии? Файлы этого языка в модулях из архива будут заменены."
    }, GameUpdateStatus.Current);

    public bool Install(long version) => Start(version, GameUpdateStatus.Installing, "Загружаем и готовим перевод…",
        InstallAsync, GameUpdateStatus.UpdateAvailable);

    public bool PreviewDelete(long version) => Edit(version, state =>
    {
        Validate(state.Options);
        if (state.Options.DryRun)
            return Ready(state, "Удаление отключено в режиме пробного запуска.");
        string[] modules = GameTranslationFiles.FindInstalled(state.Options.GamePath, state.Options.Language)
            .Select(folder => folder.ModuleName).ToArray();
        return modules.Length == 0 ? Ready(state, "Папки выбранного перевода не найдены.") : Ready(state) with
        {
            Status = GameUpdateStatus.DeletePending,
            Modules = Array.AsReadOnly(modules),
            Message = $"Удалить перевод «{state.Options.Language}» из указанных модулей?"
        };
    });

    public bool Delete(long version) => Start(version, GameUpdateStatus.Deleting, "Удаляем перевод…", async (state, token) =>
    {
        string[] retained = await _files.RemoveAsync(state.Options.GamePath, state.Options.Language, state.Modules,
            () => Persist(state.Options, GameTextSettings.InitialSha), token);
        return state with
        {
            Status = GameUpdateStatus.Deleted, InstalledRevision = GameTextSettings.InitialSha,
            Message = WithCleanupMessage("Перевод удалён.", retained)
        };
    }, GameUpdateStatus.DeletePending);

    public bool PreviewReset(long version) => Edit(version, state => Ready(state, "Восстановить настройки по умолчанию?") with
    {
        Status = GameUpdateStatus.ResetPending
    });

    public bool Reset(long version) => Edit(version, state =>
    {
        var defaults = new GameTextSettings();
        defaults.Save(_settingsPath);
        return FromSettings(defaults, state.Version) with { Message = "Настройки сброшены." };
    }, GameUpdateStatus.ResetPending);

    public bool Decline(long version) => Edit(version, state => state.Status switch
    {
        GameUpdateStatus.UpdateAvailable => Ready(state, "Обновление отменено."),
        GameUpdateStatus.DeletePending => Ready(state, "Удаление отменено."),
        GameUpdateStatus.ResetPending => Ready(state, "Сброс настроек отменён."),
        _ => state
    });

    public Task PrepareExitAsync(bool stopOperation)
    {
        lock (_sync)
        {
            _exiting = true;
            if (stopOperation)
                _cancellation?.Cancel();
            return _operation;
        }
    }

    private bool Edit(long version, Func<GameUpdateSnapshot, GameUpdateSnapshot> edit, GameUpdateStatus? required = null)
    {
        lock (_sync)
        {
            if (!CanChange(version, required))
                return false;
            try { Publish(edit(_snapshot)); }
            catch (Exception error) when (IsOperationError(error)) { Publish(Fail(_snapshot, error)); }
            return true;
        }
    }

    private bool Start(long version, GameUpdateStatus status, string message,
        Func<GameUpdateSnapshot, CancellationToken, Task<GameUpdateSnapshot>> operation, GameUpdateStatus? required = null)
    {
        lock (_sync)
        {
            if (!CanChange(version, required))
                return false;
            GameUpdateSnapshot input = _snapshot;
            Publish((required is null ? Ready(input) : input) with { Status = status, Message = message });
            var cancellation = new CancellationTokenSource();
            _cancellation = cancellation;
            _operation = Task.Run(async () =>
            {
                GameUpdateSnapshot result;
                try { result = await operation(input, cancellation.Token); }
                catch (OperationCanceledException) when (cancellation.IsCancellationRequested)
                {
                    result = Ready(input, "Операция остановлена.");
                }
                catch (Exception error) { result = Fail(input, error); }
                lock (_sync)
                {
                    Publish(result);
                    _cancellation = null;
                    cancellation.Dispose();
                }
            });
            return true;
        }
    }

    private async Task<GameUpdateSnapshot> InstallAsync(GameUpdateSnapshot state, CancellationToken token)
    {
        Validate(state.Options);
        string revision = state.CheckedRevision!;
        string scratch = LocalPathPicker.ResolveDirectory(Directory.CreateTempSubdirectory("rimlang-archive-").FullName);
        string[] modules;
        var retained = new List<string>();
        try
        {
            string archivePath = Path.Combine(scratch, "translation.zip");
            await using (FileStream archive = File.Create(archivePath))
            {
                try { await _source.DownloadAsync(state.Options.Repository, revision, archive, token); }
                catch (Exception error) when (!token.IsCancellationRequested &&
                    error is HttpRequestException or IOException or InvalidDataException or OperationCanceledException)
                {
                    throw new IOException($"Не удалось загрузить архив перевода. {ErrorDetail(error)}", error);
                }
            }
            string root = await TranslationArchive.ExtractAsync(archivePath, Path.Combine(scratch, "extracted"), token);
            (string[] affected, string[] workDirectories) = await _files.InstallAsync(state.Options.GamePath, state.Options.Language,
                root, state.Options.DryRun, () => Persist(state.Options, revision), token);
            modules = affected;
            retained.AddRange(workDirectories);
        }
        finally
        {
            try { GameTranslationFiles.DeleteWorkDirectory(scratch); }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException) { retained.Add(scratch); }
        }

        return state with
        {
            Status = state.Options.DryRun ? GameUpdateStatus.DryRun : GameUpdateStatus.Installed,
            InstalledRevision = state.Options.DryRun ? state.InstalledRevision : revision,
            Message = WithCleanupMessage(state.Options.DryRun ? "Пробный запуск завершён." : "Перевод установлен.", retained),
            Modules = Array.AsReadOnly(modules)
        };
    }

    private bool CanChange(long version, GameUpdateStatus? required) => !_exiting && !_snapshot.IsRunning &&
        _snapshot.Version == version && (required is null || _snapshot.Status == required);

    private void Publish(GameUpdateSnapshot state) => _snapshot = state with { Version = _snapshot.Version + 1 };

    private static GameUpdateSnapshot Ready(GameUpdateSnapshot state, string? message = null) =>
        new(state.Version, state.Options, state.InstalledRevision) { Message = message };

    private static GameUpdateSnapshot Fail(GameUpdateSnapshot state, Exception error) =>
        Ready(state, ErrorDetail(error)) with { Status = GameUpdateStatus.Failed };

    private static string ErrorDetail(Exception error) => error is OperationCanceledException
        ? "Превышено время ожидания ответа."
        : error.Message;

    private static bool IsOperationError(Exception error) => error is IOException or HttpRequestException or
        InvalidDataException or UnauthorizedAccessException or ArgumentException or NotSupportedException or OperationCanceledException;

    private static string WithCleanupMessage(string message, IEnumerable<string> retained)
    {
        string paths = string.Join(", ", retained);
        return paths.Length == 0 ? message : $"{message} Остались временные папки ({paths}).";
    }

    private static void Validate(GameUpdateOptions options)
    {
        ValidateNames(options);
        ValidateGamePath(options.GamePath);
    }

    private static void ValidateNames(GameUpdateOptions options)
    {
        if (!GitHubTranslationSource.IsRepositoryName(options.Repository))
            throw new IOException("Укажите репозиторий в формате владелец/репозиторий.");
        if (!TranslationArchive.IsPathSegment(options.Language))
            throw new IOException("Укажите допустимое имя папки языка.");
    }

    private static void ValidateGamePath(string path)
    {
        if (!Path.IsPathFullyQualified(path) || !GameFolder.HasDataFolder(path))
            throw new IOException("Выберите корневую папку игры с каталогом Data.");
        LocalPathPicker.RequireDirectoryWithoutLinks(Path.Combine(path, "Data"));
    }

    private static GameUpdateSnapshot FromSettings(GameTextSettings settings, long version) => new(version,
        new GameUpdateOptions(settings.GamePath ?? string.Empty, settings.Repository ?? GameTextSettings.DefaultRepository,
            settings.Language ?? GameTextSettings.DefaultLanguage, settings.DebugMode),
        settings.GetStoredRevision());

    private void Persist(GameUpdateOptions options, string revision)
    {
        var settings = new GameTextSettings
        {
            GamePath = options.GamePath, Repository = options.Repository, Language = options.Language,
            Sha = revision, DebugMode = options.DryRun
        };
        settings.BindStoredRevision();
        settings.Save(_settingsPath);
    }
}
