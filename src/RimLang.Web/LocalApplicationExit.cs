using RimLang.ModKit.Logic;

namespace RimLang.Web;

public sealed class LocalApplicationExit(EncodingWorkspace workspace, IHostApplicationLifetime lifetime)
    : IHostedService, IDisposable
{
    private CancellationTokenRegistration _stopRegistration;

    public bool IsOperationRunning => workspace.Snapshot.IsRunning;

    public async Task ExitAsync(bool stopOperation)
    {
        await workspace.PrepareExitAsync(stopOperation);
        lifetime.StopApplication();
    }

    Task IHostedService.StartAsync(CancellationToken cancellationToken)
    {
        _stopRegistration = lifetime.ApplicationStopping.Register(() =>
        {
            _ = workspace.PrepareExitAsync(stopOperation: true);
        });
        return Task.CompletedTask;
    }

    // Join the worker even if the network shutdown deadline has passed.
    Task IHostedService.StopAsync(CancellationToken cancellationToken) => workspace.PrepareExitAsync(stopOperation: true);

    public void Dispose() => _stopRegistration.Dispose();
}
