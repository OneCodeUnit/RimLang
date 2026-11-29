using System.ComponentModel;
using System.Diagnostics;
using System.IO.Pipes;
using System.Security.Principal;
using RimLang.Web;

namespace RimLang.Windows;

internal static class Program
{
    [STAThread]
    private static int Main()
    {
        if (!OperatingSystem.IsWindows())
            return 1;

        using var identity = WindowsIdentity.GetCurrent();
        using var process = Process.GetCurrentProcess();
        string pipeName = $"RimLang.{process.SessionId}.{identity.User!.Value}";
        using var mutex = new Mutex(initiallyOwned: false, $@"Local\{pipeName}");

        try
        {
            if (!TakeOwnership(mutex))
            {
                using var client = new NamedPipeClientStream(".", pipeName, PipeDirection.Out, PipeOptions.CurrentUserOnly);
                client.Connect(10_000);
                return 0;
            }

            try
            {
                RunPrimary(pipeName);
            }
            finally
            {
                mutex.ReleaseMutex();
            }
            return 0;
        }
        catch (Exception exception) when (exception is IOException or Win32Exception or
            InvalidOperationException or TimeoutException or UnauthorizedAccessException)
        {
            NativeMethods.ShowError("Не удалось запустить RimLang.");
            return 1;
        }
    }

    private static bool TakeOwnership(Mutex mutex)
    {
        try
        {
            return mutex.WaitOne(0);
        }
        catch (AbandonedMutexException)
        {
            return true;
        }
    }

    private static void RunPrimary(string pipeName)
    {
        LocalWebHost host = LocalWebHost.StartAsync(typeof(Program).Assembly).GetAwaiter().GetResult();
        try
        {
            void OpenBrowser()
            {
                if (!host.TryOpenBrowser())
                    NativeMethods.ShowError("Не удалось открыть браузер по умолчанию.");
            }

            bool exitRequested = false;
            async void RequestExit()
            {
                if (exitRequested)
                    return;

                bool? stopOperation = host.Exit.IsOperationRunning ? NativeMethods.AskHowToExit() : false;
                if (stopOperation is null)
                    return;

                exitRequested = true;
                await host.Exit.ExitAsync(stopOperation.Value);
            }

            using var tray = new TrayWindow(OpenBrowser, RequestExit);
            using var closeOnShutdown = host.ApplicationStopping.Register(tray.Close);
            using var stopping = new CancellationTokenSource();
            Task listener = ListenForActivationAsync(pipeName, tray.RequestOpen, stopping.Token);
            try
            {
                tray.RequestOpen();
                tray.Run();
            }
            finally
            {
                stopping.Cancel();
                listener.GetAwaiter().GetResult();
            }
        }
        finally
        {
            host.DisposeAsync().AsTask().GetAwaiter().GetResult();
        }
    }

    private static async Task ListenForActivationAsync(
        string pipeName, Action open, CancellationToken cancellationToken)
    {
        try
        {
            while (!cancellationToken.IsCancellationRequested)
            {
                await using var server = new NamedPipeServerStream(pipeName, PipeDirection.In, 1,
                    PipeTransmissionMode.Byte, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
                await server.WaitForConnectionAsync(cancellationToken);
                open();
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
        }
    }
}
