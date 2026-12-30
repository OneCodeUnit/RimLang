using System.Collections.Concurrent;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Playwright;
using RimLang.Application;
using RimLang.Application.Files;
using RimLang.ModKit.Logic;
using RimLang.Web;
using static Microsoft.Playwright.Assertions;

namespace RimLang.Browser.Tests;

public class EncodingBrowserTests
{
    private static readonly string[] Fixtures = ["windows-1251.xml", "utf-8.xml", "utf-16le.xml", "utf-16be.xml"];
    private static readonly TimeSpan OperationTimeout = TimeSpan.FromSeconds(45);

    [Fact]
    public async Task Encoding_UsesOneOperationAcrossReloadAndSecondTabWithoutInternet()
    {
        DirectoryInfo temporary = Directory.CreateTempSubdirectory("RimLang-browser-");
        string root = LocalPathPicker.ResolveDirectory(temporary.FullName);
        string mod = Path.Combine(root, "Мод с переводом");
        string russian = Directory.CreateDirectory(Path.Combine(mod, "Languages", "Russian", "Keyed")).FullName;
        string english = Directory.CreateDirectory(Path.Combine(mod, "Languages", "English", "Keyed")).FullName;
        string englishFile = Path.Combine(english, Fixtures[0]);
        string fixtureDirectory = Path.Combine(AppContext.BaseDirectory, "Fixtures");
        byte[] expected = await File.ReadAllBytesAsync(Path.Combine(fixtureDirectory, "normalized.xml"));
        foreach (string name in Fixtures)
            File.Copy(Path.Combine(fixtureDirectory, name), Path.Combine(russian, name));
        File.Copy(Path.Combine(fixtureDirectory, Fixtures[0]), englishFile);

        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var release = new ManualResetEventSlim();
        int applyCalls = 0;
        string settings = Path.Combine(root, "settings", "modkit.json");
        var workspace = new ModKitWorkspace(settings, (fixer, path, validate) =>
        {
            if (!fixer.PreviewOnly && Interlocked.Increment(ref applyCalls) == 1)
            {
                started.TrySetResult();
                if (!release.Wait(OperationTimeout))
                    throw new TimeoutException("Не получен сигнал продолжить проверку.");
            }
            return fixer.Process(path, validate);
        });

        try
        {
            using var certificate = TestBrowser.CreateCertificate();
            await using LocalWebHost host = await LocalWebHost.StartAsync(loopbackCertificate: certificate,
                configureServices: services =>
                {
                    services.AddSingleton(_ => new ApplicationComposition(Path.GetDirectoryName(settings)));
                    services.AddSingleton(workspace);
                });
            try
            {
                using IPlaywright playwright = await Playwright.CreateAsync();
                await using IBrowser browser = await TestBrowser.LaunchAsync(playwright);
                await using IBrowserContext context = await browser.NewContextAsync(new()
                {
                    Locale = "ru-RU",
                    IgnoreHTTPSErrors = certificate is not null, ServiceWorkers = ServiceWorkerPolicy.Block
                });
                var nonLocal = new ConcurrentBag<string>();
                string origin = host.Address.GetLeftPart(UriPartial.Authority);
                await context.RouteAsync("**/*", async route =>
                {
                    if (new Uri(route.Request.Url).GetLeftPart(UriPartial.Authority) == origin)
                        await route.ContinueAsync();
                    else
                    {
                        nonLocal.Add(route.Request.Url);
                        await route.AbortAsync();
                    }
                });

                IPage page = await context.NewPageAsync();
                await OpenLaunchAsync(page, host);
                ILocator reconnectImage = page.Locator("#components-reconnect-modal img.reconnect-animation");
                await page.WaitForFunctionAsync("image => image.complete && image.naturalWidth > 0", await reconnectImage.ElementHandleAsync());
                await Button(page, "Исправление кодировки").ClickAsync();
                await Expect(page.GetByRole(AriaRole.Heading, new() { Name = "Исправление кодировки" })).ToBeVisibleAsync();
                await Button(page, "Выбрать папку").ClickAsync();
                ILocator dialog = page.GetByRole(AriaRole.Dialog);
                ILocator input = dialog.GetByLabel("Абсолютный путь");
                await Expect(dialog.GetByText("Enter открывает введённую папку.", new() { Exact = false })).ToContainTextAsync("нажмите «Выбрать»");
                await TestBrowser.FillAsync(input, "относительный путь");
                await input.PressAsync("Enter");
                await Expect(dialog.GetByRole(AriaRole.Alert)).ToContainTextAsync("абсолютный путь");
                await Expect(dialog.GetByText("Открыта папка:", new() { Exact = false })).ToBeVisibleAsync();
                await TestBrowser.FillAsync(input, root);
                await input.PressAsync("Enter");
                await Expect(dialog.GetByText("Открыта папка:", new() { Exact = false })).ToHaveCountAsync(0);
                ILocator firstEntry = dialog.Locator(".picker-entry").First;
                LocatorBoundingBoxResult row = (await firstEntry.BoundingBoxAsync())!;
                LocatorBoundingBoxResult entryName = (await firstEntry.Locator("span").BoundingBoxAsync())!;
                Assert.InRange(entryName.X - row.X, 0, 20);
                await Expect(dialog.Locator(".entry-kind")).ToHaveCountAsync(0);
                await Button(dialog, "Папка Мод с переводом").ClickAsync();
                await Expect(input).ToHaveValueAsync(mod);
                await Button(dialog, "Выбрать").ClickAsync();
                await Expect(page.GetByLabel("Папка мода")).ToHaveValueAsync(mod);
                await Expect(page.GetByLabel("Язык")).ToHaveValueAsync("Russian");
                await page.GetByLabel("Язык").SelectOptionAsync("English");
                await page.GetByLabel("Язык").SelectOptionAsync("Russian");

                await Button(page, "Предпросмотр").ClickAsync();
                await Expect(page.GetByRole(AriaRole.Cell, new() { Name = "Изменится", Exact = true }))
                    .ToHaveCountAsync(Fixtures.Length);
                foreach (string name in Fixtures)
                    Assert.Equal(await File.ReadAllBytesAsync(Path.Combine(fixtureDirectory, name)),
                        await File.ReadAllBytesAsync(Path.Combine(russian, name)));

                await Button(page, "Исправить").ClickAsync();
                await started.Task.WaitAsync(OperationTimeout);
                await page.ReloadAsync();
                await Expect(page.GetByRole(AriaRole.Progressbar)).ToBeVisibleAsync();
                await Expect(Button(page, "Исправить")).ToBeDisabledAsync();

                IPage otherTab = await context.NewPageAsync();
                await otherTab.GotoAsync(host.Address.AbsoluteUri);
                await Expect(otherTab.GetByRole(AriaRole.Progressbar)).ToBeVisibleAsync();
                await Expect(Button(otherTab, "Исправить")).ToBeDisabledAsync();
                await Button(otherTab, "Выйти").ClickAsync();
                ILocator exit = otherTab.GetByRole(AriaRole.Dialog);
                await Expect(Button(exit, "Дождаться и выйти")).ToBeVisibleAsync();
                await Expect(Button(exit, "Остановить и выйти")).ToBeVisibleAsync();
                await Button(exit, "Отмена").ClickAsync();

                release.Set();
                await Expect(page.GetByRole(AriaRole.Cell, new() { Name = "Изменён", Exact = true }))
                    .ToHaveCountAsync(Fixtures.Length);
                await Expect(otherTab.GetByRole(AriaRole.Cell, new() { Name = "Изменён", Exact = true }))
                    .ToHaveCountAsync(Fixtures.Length);
                Assert.Equal(Fixtures.Length, applyCalls);
                foreach (string name in Fixtures)
                    Assert.Equal(expected, await File.ReadAllBytesAsync(Path.Combine(russian, name)));
                Assert.Equal(await File.ReadAllBytesAsync(Path.Combine(fixtureDirectory, Fixtures[0])),
                    await File.ReadAllBytesAsync(englishFile));

                await Button(otherTab, "Исправить").ClickAsync();
                await Expect(page.Locator(".file-status").Filter(new() { HasText = "Без изменений" }))
                    .ToHaveCountAsync(Fixtures.Length);
                Assert.Equal(2 * Fixtures.Length, applyCalls);

                await Button(page, "Сохранить отчёт").ClickAsync();
                ILocator report = page.GetByRole(AriaRole.Dialog);
                await Button(report, "Вверх").ClickAsync();
                await Expect(report.GetByLabel("Абсолютный путь")).ToHaveValueAsync(root);
                await TestBrowser.FillAsync(report.GetByLabel("Имя файла"), "Итог.txt");
                await Button(report, "Сохранить").ClickAsync();
                await Expect(page.GetByText("Отчёт сохранён", new() { Exact = false })).ToBeVisibleAsync();
                string reportPath = Path.Combine(root, "Итог.txt");
                Assert.Equal(new byte[] { 0xEF, 0xBB, 0xBF }, (await File.ReadAllBytesAsync(reportPath))[..3]);
                Assert.Contains("utf-16le.xml", await File.ReadAllTextAsync(reportPath));
                Assert.Empty(nonLocal);

                var restored = new ModKitWorkspace(settings);
                Assert.Equal(mod, restored.Snapshot.ModFolder);
                Assert.Equal("Russian", restored.Snapshot.Language);
                Assert.Equal(root, restored.Snapshot.ReportFolder);

                Task shutdown = host.WaitForShutdownAsync();
                await Button(page, "Выйти").ClickAsync();
                await shutdown.WaitAsync(TimeSpan.FromSeconds(15));
                Assert.True(host.ApplicationStopping.IsCancellationRequested);
                await Expect(page.GetByRole(AriaRole.Dialog).GetByText("Соединение с RimLang потеряно"))
                    .ToBeVisibleAsync(new() { Timeout = 15000 });
                await Expect(reconnectImage).ToBeVisibleAsync();
                LocatorBoundingBoxResult reconnectBounds = (await page.Locator("#components-reconnect-modal").BoundingBoxAsync())!;
                PageViewportSizeResult viewport = page.ViewportSize!;
                Assert.InRange(Math.Abs(reconnectBounds.X + reconnectBounds.Width / 2 - viewport.Width / 2.0), 0, 2);
                Assert.InRange(Math.Abs(reconnectBounds.Y + reconnectBounds.Height / 2 - viewport.Height / 2.0), 0, 2);
            }
            finally
            {
                release.Set();
                await workspace.PrepareExitAsync(stopOperation: true).WaitAsync(OperationTimeout);
            }
        }
        finally
        {
            temporary.Delete(recursive: true);
        }
    }

    private static async Task OpenLaunchAsync(IPage page, LocalWebHost host)
    {
        try
        {
            await page.GotoAsync(host.CreateLaunchUri().AbsoluteUri);
        }
        catch (PlaywrightException)
        {
            throw new InvalidOperationException("Браузер не открыл локальную страницу входа.");
        }
    }

    private static ILocator Button(IPage page, string name) =>
        page.GetByRole(AriaRole.Button, new() { Name = name, Exact = true });

    private static ILocator Button(ILocator group, string name) =>
        group.GetByRole(AriaRole.Button, new() { Name = name, Exact = true });
}
