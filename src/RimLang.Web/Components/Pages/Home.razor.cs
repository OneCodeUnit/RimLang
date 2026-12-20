using Microsoft.AspNetCore.Components;
using MudBlazor;
using RimLang.Application.Files;
using RimLang.ModKit.Logic;
using RimLang.UpdateGameText.Logic;

namespace RimLang.Web.Components.Pages;

public partial class Home : IAsyncDisposable
{
    [Inject] private ModKitWorkspace Workspace { get; set; } = null!;
    [Inject] private GameUpdateWorkspace GameUpdate { get; set; } = null!;
    [Inject] private IDialogService Dialogs { get; set; } = null!;
    [Inject] private LocalApplicationExit ApplicationExit { get; set; } = null!;

    private static readonly MudTheme Theme = new()
    {
        PaletteLight = new PaletteLight { Primary = "#285f58", TextPrimary = "#1e302e", Surface = "#ffffff", Background = "#f4f5f1" },
        PaletteDark = new PaletteDark
        {
            Primary = "#77cbd0", PrimaryContrastText = "#172628", TextPrimary = "#ededee", TextSecondary = "#bdbdc1",
            Surface = "#29292b", Background = "#202022", DrawerBackground = "#242426"
        }
    };

    private readonly CancellationTokenSource _refreshCancellation = new();
    private ModKitSnapshot _snapshot = null!;
    private GameUpdateSnapshot _gameSnapshot = null!;
    private const string GameUpdateId = "game-update";
    private const string PluginsId = "plugins";
    private string? _sectionId;
    private string? _message;
    private bool _dialogOpen;
    private Task? _refreshTask;

    private bool CanNavigate => RendererInfo.IsInteractive && !_snapshot.IsExiting && !_dialogOpen;
    private bool CanSelect => RendererInfo.IsInteractive && !_snapshot.IsRunning && !_snapshot.IsExiting && !_gameSnapshot.IsRunning;
    private bool CanStart => CanSelect && _snapshot.Language.Length > 0 && !_dialogOpen;
    private bool CanSave => CanSelect && !_dialogOpen;

    protected override void OnInitialized() => RefreshSnapshot();

    private void RefreshSnapshot()
    {
        _snapshot = Workspace.Snapshot;
        _gameSnapshot = GameUpdate.Snapshot;
    }

    protected override void OnAfterRender(bool firstRender)
    {
        if (firstRender)
            _refreshTask = RefreshAsync(_refreshCancellation.Token);
    }

    private async Task RefreshAsync(CancellationToken cancellationToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromMilliseconds(200));
        try
        {
            while (await timer.WaitForNextTickAsync(cancellationToken))
            {
                if (!ReferenceEquals(_snapshot, Workspace.Snapshot) || !ReferenceEquals(_gameSnapshot, GameUpdate.Snapshot))
                {
                    await InvokeAsync(() =>
                    {
                        RefreshSnapshot();
                        StateHasChanged();
                    });
                }
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
        }
    }

    private async Task SelectFolderAsync()
    {
        long version = _snapshot.Version;
        var selection = await PickPathAsync("Выбор папки мода", PathPickerMode.Directory, _snapshot.ModFolder);
        if (selection is not null)
        {
            _message = Workspace.SelectModFolder(selection.FullPath, version);
            _snapshot = Workspace.Snapshot;
        }
    }

    private void SelectLanguage(ChangeEventArgs args)
    {
        _message = args.Value is string language && Workspace.SelectLanguage(language, _snapshot.Version)
            ? null : "Выбор языка изменился. Повторите действие.";
        _snapshot = Workspace.Snapshot;
    }

    private void Start(bool previewOnly)
    {
        _message = Workspace.TryStart(_snapshot.Version, previewOnly)
            ? null : "Рабочая область изменилась или операция уже выполняется.";
        _snapshot = Workspace.Snapshot;
    }

    private void ChooseTool(string toolId)
    {
        if (toolId is GameUpdateId or PluginsId)
        {
            _sectionId = toolId;
            if (toolId == PluginsId && !_snapshot.PluginOperations.Scanned && CanSelect)
            {
                Workspace.RefreshPlugins(_snapshot.Version);
                RefreshSnapshot();
            }
            return;
        }

        _sectionId = null;
        if (toolId == _snapshot.ToolId)
            return;
        _message = Workspace.SelectTool(toolId, _snapshot.Version) ? null : "Рабочая область изменилась.";
        _snapshot = Workspace.Snapshot;
    }

    private async Task<string?> SelectGamePathAsync(string initialDirectory) =>
        (await PickPathAsync("Выбор папки RimWorld", PathPickerMode.Directory, initialDirectory))?.FullPath;

    private async Task<string?> SelectPluginPathAsync(string label, PathPickerMode mode, string directory) =>
        (await PickPathAsync(label, mode, directory))?.FullPath;

    private void SelectMobileTool(ChangeEventArgs args)
    {
        if (args.Value is string toolId)
            ChooseTool(toolId);
    }

    private void ToggleTheme()
    {
        Workspace.ToggleTheme();
        _snapshot = Workspace.Snapshot;
    }

    private void SetDeclaration(ChangeEventArgs args)
    {
        Workspace.SetCheckDeclaration(_snapshot.Version, args.Value is true);
        _snapshot = Workspace.Snapshot;
    }

    private void Stop()
    {
        Workspace.Stop(_snapshot.Version);
        _snapshot = Workspace.Snapshot;
    }

    private async Task SaveReportAsync()
    {
        long version = _snapshot.Version;
        string directory = _snapshot.ReportFolder.Length > 0 ? _snapshot.ReportFolder : _snapshot.ModFolder;
        string title = ToolCatalog.FindOrDefault(_snapshot.ToolId).Title;
        var selection = await PickPathAsync("Сохранить отчёт", PathPickerMode.SaveFile, directory,
            $"{title} {DateTime.Now:yyyy-MM-dd HH-mm-ss}.txt");
        if (selection is not null)
        {
            _message = Workspace.SaveReport(selection.FullPath, selection.Replace, version)
                ?? $"Отчёт сохранён в «{selection.FullPath}».";
            _snapshot = Workspace.Snapshot;
        }
    }

    private async Task SelectComparisonPathAsync(bool current)
    {
        ModKitSnapshot state = Workspace.Snapshot;
        string path = current ? state.Comments.CurrentPath : state.Comments.NewPath;
        PathPickerMode mode = state.Comments.CompareFiles ? PathPickerMode.OpenFile : PathPickerMode.Directory;
        string directory = Directory.Exists(path) ? path : Path.GetDirectoryName(path) ?? state.ModFolder;
        var selection = await PickPathAsync(current ? "Текущий перевод" : "Новая версия", mode, directory);
        if (selection is not null)
        {
            bool changed = Workspace.EditCommentComparison(state.Version, input => current
                ? input with { CurrentPath = selection.FullPath, Result = null }
                : input with { NewPath = selection.FullPath, Result = null });
            _message = changed ? null : "Рабочая область изменилась. Повторите выбор.";
            _snapshot = Workspace.Snapshot;
        }
    }

    private async Task<PathPickerDialog.PathPickerSelection?> PickPathAsync(
        string title, PathPickerMode mode, string directory, string suggestedFileName = "")
    {
        _dialogOpen = true;
        try
        {
            var parameters = new DialogParameters<PathPickerDialog>
            {
                { dialog => dialog.InitialDirectory, directory },
                { dialog => dialog.Mode, mode },
                { dialog => dialog.SuggestedFileName, suggestedFileName }
            };
            IDialogReference dialog = await Dialogs.ShowAsync<PathPickerDialog>(title, parameters,
                new DialogOptions { FullWidth = true, MaxWidth = MaxWidth.Medium, CloseOnEscapeKey = true });
            return await dialog.Result is { Canceled: false, Data: PathPickerDialog.PathPickerSelection selection }
                ? selection : null;
        }
        finally
        {
            _dialogOpen = false;
        }
    }

    private async Task ExitAsync()
    {
        bool stopOperation = false;
        if (ApplicationExit.IsOperationRunning)
        {
            IDialogReference dialog = await Dialogs.ShowAsync<ExitDialog>("Выход из RimLang");
            if (await dialog.Result is not { Canceled: false, Data: bool stop })
                return;
            stopOperation = stop;
        }
        await ApplicationExit.ExitAsync(stopOperation);
    }

    public async ValueTask DisposeAsync()
    {
        await _refreshCancellation.CancelAsync();
        if (_refreshTask is not null)
            await _refreshTask;
        _refreshCancellation.Dispose();
    }
}
