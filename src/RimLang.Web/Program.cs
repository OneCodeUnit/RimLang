using RimLang.Web;

if (args is not ([] or ["--no-browser"]))
{
    Console.Error.WriteLine("Использование: RimLang.Web [--no-browser]");
    return 2;
}

await using LocalWebHost host = await LocalWebHost.StartAsync();
Console.WriteLine($"RimLang: {host.Address}");

if (args.Length == 0)
{
    if (!host.TryOpenBrowser())
        Console.Error.WriteLine("Не удалось открыть браузер по умолчанию.");
}
else if (!Console.IsInputRedirected)
{
    Console.WriteLine("Нажмите Enter, чтобы открыть RimLang. Ctrl+C завершает работу.");
    _ = Task.Run(() =>
    {
        if (Console.ReadLine() is not null && !host.TryOpenBrowser())
            Console.Error.WriteLine("Не удалось открыть браузер по умолчанию.");
    });
}

await host.WaitForShutdownAsync();
return 0;
