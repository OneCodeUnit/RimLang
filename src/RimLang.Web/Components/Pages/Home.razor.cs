using Microsoft.AspNetCore.Components;
using MudBlazor;
using RimLang.Application.Files;
using RimLang.ModKit.Logic;

namespace RimLang.Web.Components.Pages;

public partial class Home : IAsyncDisposable
{
    [Inject] private EncodingWorkspace Workspace { get; set; } = null!;
    [Inject] private IDialogService Dialogs { get; set; } = null!;
    [Inject] private LocalApplicationExit ApplicationExit { get; set; } = null!;

    private static readonly MudTheme Theme = new()
    {
        PaletteLight = new PaletteLight { Primary = "#21594f", TextPrimary = "#182b2a" }
    };

    private readonly CancellationTokenSource _refreshCancellation = new();
    private EncodingWorkspaceSnapshot _snapshot = null!;
    private string? _message;
    private bool _dialogOpen;
    private Task? _refreshTask;

    private bool CanSelect => RendererInfo.IsInteractive && !_snapshot.IsRunning && !_snapshot.IsExiting;
    private bool CanStart => CanSelect && _snapshot.Language.Length > 0 && !_dialogOpen;

    protected override void OnInitialized() => _snapshot = Workspace.Snapshot;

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
                if (!ReferenceEquals(_snapshot, Workspace.Snapshot))
                {
                    await InvokeAsync(() =>
                    {
                        _snapshot = Workspace.Snapshot;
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

    private void Stop()
    {
        Workspace.Stop(_snapshot.Version);
        _snapshot = Workspace.Snapshot;
    }

    private async Task SaveReportAsync()
    {
        long version = _snapshot.Version;
        string directory = _snapshot.ReportFolder.Length > 0 ? _snapshot.ReportFolder : _snapshot.ModFolder;
        var selection = await PickPathAsync("Сохранить отчёт", PathPickerMode.SaveFile, directory,
            $"Исправление кодировки {DateTime.Now:yyyy-MM-dd HH-mm-ss}.txt");
        if (selection is not null)
        {
            _message = Workspace.SaveReport(selection.FullPath, selection.Replace, version)
                ?? $"Отчёт сохранён в «{selection.FullPath}».";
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
