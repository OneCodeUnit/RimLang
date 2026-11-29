using RimLang.ModKit.Logic;
using RimLang.UpdateGameText.Logic;

namespace RimLang.Web;

public sealed class LocalApplicationExit(ModKitWorkspace workspace, GameUpdateWorkspace gameUpdate, IHostApplicationLifetime lifetime)
    : IHostedService, IDisposable
{
    private CancellationTokenRegistration _stopRegistration;

    public bool IsOperationRunning => workspace.Snapshot.IsRunning || gameUpdate.Snapshot.IsRunning;

    public async Task ExitAsync(bool stopOperation)
    {
        await PrepareExitAsync(stopOperation);
        lifetime.StopApplication();
    }

    Task IHostedService.StartAsync(CancellationToken cancellationToken)
    {
        _stopRegistration = lifetime.ApplicationStopping.Register(() =>
        {
            _ = PrepareExitAsync(stopOperation: true);
        });
        return Task.CompletedTask;
    }

    // Join the worker even if the network shutdown deadline has passed.
    Task IHostedService.StopAsync(CancellationToken cancellationToken) => PrepareExitAsync(stopOperation: true);

    private Task PrepareExitAsync(bool stopOperation) =>
        Task.WhenAll(workspace.PrepareExitAsync(stopOperation), gameUpdate.PrepareExitAsync(stopOperation));

    public void Dispose() => _stopRegistration.Dispose();
}
