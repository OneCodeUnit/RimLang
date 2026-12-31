using System.IO.Pipes;
using System.Runtime.InteropServices;
using RimLang.Web;

namespace RimLang.MacOS;

internal static class Program
{
    [DllImport("RimLangMenu")]
    private static extern void RunMenu(Action openBrowser, Action requestExit);

    [DllImport("RimLangMenu")]
    private static extern void StopMenu();

    [DllImport("RimLangMenu")]
    private static extern int AskHowToExit();

    private static int Main()
    {
        if (!OperatingSystem.IsMacOS())
            return 1;

        string name = $"RimLang.{Environment.UserName}";
        using var instance = new Mutex(true, name, out bool primary);
        if (!primary)
        {
            using var client = new NamedPipeClientStream(".", name, PipeDirection.Out, PipeOptions.CurrentUserOnly);
            client.Connect(10_000);
            return 0;
        }

        try
        {
            RunPrimary(name);
            return 0;
        }
        finally
        {
            instance.ReleaseMutex();
        }
    }

    private static void RunPrimary(string name)
    {
        // AppKit must run on the original main thread.
        LocalWebHost host = LocalWebHost.StartAsync(typeof(Program).Assembly).GetAwaiter().GetResult();
        try
        {
            void OpenBrowser()
            {
                if (!host.TryOpenBrowser())
                    Console.Error.WriteLine("Не удалось открыть браузер по умолчанию.");
            }

            Task? exit = null;
            void RequestExit()
            {
                if (exit is not null)
                    return;

                int choice = host.Exit.IsOperationRunning ? AskHowToExit() : 0;
                if (choice >= 0)
                    exit = host.Exit.ExitAsync(stopOperation: choice == 1);
            }

            using var stopping = new CancellationTokenSource();
            using var registration = host.ApplicationStopping.Register(StopMenu);
            Task listener = ListenForActivationAsync(name, OpenBrowser, stopping.Token);
            try
            {
                RunMenu(OpenBrowser, RequestExit);
                exit?.GetAwaiter().GetResult();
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
        string name, Action open, CancellationToken cancellationToken)
    {
        try
        {
            while (true)
            {
                await using var server = new NamedPipeServerStream(name, PipeDirection.In, 1,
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
