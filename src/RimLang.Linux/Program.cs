using System.ComponentModel;
using System.Diagnostics;
using System.IO.Pipes;
using RimLang.Web;

namespace RimLang.Linux;

internal static class Program
{
    private static int Main()
    {
        if (!OperatingSystem.IsLinux())
            return 1;

        string name = $"RimLang.Linux.{Environment.UserName}";
        using var instance = new Mutex(true, name, out bool primary);
        try
        {
            if (!primary)
            {
                using var client = new NamedPipeClientStream(".", name, PipeDirection.Out, PipeOptions.CurrentUserOnly);
                client.Connect(10_000);
                return 0;
            }

            RunPrimary(name);
            return 0;
        }
        catch (Exception exception) when (exception is IOException or TimeoutException or UnauthorizedAccessException)
        {
            Console.Error.WriteLine("Не удалось запустить RimLang или связаться с работающим экземпляром.");
            return 1;
        }
        finally
        {
            if (primary)
                instance.ReleaseMutex();
        }
    }

    private static void RunPrimary(string name)
    {
        LocalWebHost host = LocalWebHost.StartAsync(typeof(Program).Assembly).GetAwaiter().GetResult();
        try
        {
            using var stopping = new CancellationTokenSource();
            using var server = new NamedPipeServerStream(name, PipeDirection.In, 1,
                PipeTransmissionMode.Byte, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
            Task listener = ListenAsync(server, host, stopping.Token);
            try
            {
                OpenBrowser(host);
                var tray = new TrayMenu(() => OpenBrowser(host), host.Exit);
                if (!tray.TryRun(host.ApplicationStopping))
                {
                    Console.WriteLine("Повторный запуск откроет RimLang. Для выхода нажмите «Выйти» в браузере или Ctrl+C.");
                    host.ApplicationStopping.WaitHandle.WaitOne();
                }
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

    private static async Task ListenAsync(NamedPipeServerStream server, LocalWebHost host, CancellationToken token)
    {
        try
        {
            while (true)
            {
                await server.WaitForConnectionAsync(token);
                server.Disconnect();
                OpenBrowser(host);
            }
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
        }
    }

    private static void OpenBrowser(LocalWebHost host)
    {
        try
        {
            _ = OpenBrowserAsync(host.CreateBrowserFileUri());
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            Console.Error.WriteLine("Не удалось создать временную страницу входа в RimLang.");
        }
    }

    private static async Task OpenBrowserAsync(Uri uri)
    {
        string? browser = Environment.GetEnvironmentVariable("BROWSER");
        foreach (string? command in new[] { "xdg-open", "gio", browser, "sensible-browser", "x-www-browser" })
        {
            if (string.IsNullOrWhiteSpace(command))
                continue;

            var start = new ProcessStartInfo(command)
            {
                // Не выводим диагностические сообщения внешних программ.
                RedirectStandardError = true,
                RedirectStandardOutput = true
            };
            if (command == "gio")
                start.ArgumentList.Add("open");
            start.ArgumentList.Add(uri.LocalPath);
            try
            {
                using Process? process = Process.Start(start);
                if (process is null)
                    continue;

                await Task.WhenAll(process.StandardOutput.BaseStream.CopyToAsync(Stream.Null),
                    process.StandardError.BaseStream.CopyToAsync(Stream.Null), process.WaitForExitAsync());
                if (process.ExitCode == 0)
                    return;
            }
            catch (Exception exception) when (exception is Win32Exception or IOException or InvalidOperationException)
            {
                // Try the next installed launcher.
            }
        }
        Console.Error.WriteLine("Не удалось открыть браузер. Настройте браузер по умолчанию и запустите RimLang ещё раз.");
    }
}
