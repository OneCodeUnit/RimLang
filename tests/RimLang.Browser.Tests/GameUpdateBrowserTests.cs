using System.IO.Compression;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Playwright;
using RimLang.Application.Files;
using RimLang.ModKit.Logic;
using RimLang.UpdateGameText;
using RimLang.UpdateGameText.Logic;
using RimLang.Web;
using static Microsoft.Playwright.Assertions;

namespace RimLang.Browser.Tests;

public sealed class GameUpdateBrowserTests
{
    private const string Revision = "abcdef0123456789abcdef0123456789abcdef01";

    [Fact]
    public async Task GameUpdate_UsesSharedConfirmationAndInstallsPinnedRevision()
    {
        DirectoryInfo temp = Directory.CreateTempSubdirectory("RimLang-game-browser-");
        string root = LocalPathPicker.ResolveDirectory(temp.FullName);
        string game = Path.Combine(root, "Моя игра");
        string languages = Path.Combine(game, "Data", "Core", "Languages");
        Directory.CreateDirectory(Path.Combine(languages, "English"));
        string english = Path.Combine(languages, "English", "Keep.xml");
        File.WriteAllText(english, "English");
        string settings = Path.Combine(root, "settings", "game-text.json");
        var source = new TestGitHub();
        var workspace = new GameUpdateWorkspace(settings, source);
        try
        {
            using var certificate = TestBrowser.CreateCertificate();
            await using LocalWebHost host = await LocalWebHost.StartAsync(loopbackCertificate: certificate, configureServices: services =>
            {
                services.AddSingleton(workspace);
                services.AddSingleton(new ModKitWorkspace(Path.Combine(root, "settings", "modkit.json")));
            });
            using IPlaywright playwright = await Playwright.CreateAsync();
            await using IBrowser browser = await TestBrowser.LaunchAsync(playwright);
            await using IBrowserContext context = await browser.NewContextAsync(new() { IgnoreHTTPSErrors = certificate is not null, ServiceWorkers = ServiceWorkerPolicy.Block });
            string origin = host.Address.GetLeftPart(UriPartial.Authority);
            Uri page = host.CreateBrowserFileUri();
            await context.RouteAsync("**/*", route => route.Request.Url == page.AbsoluteUri || new Uri(route.Request.Url).GetLeftPart(UriPartial.Authority) == origin
                ? route.ContinueAsync() : route.AbortAsync());
            IPage first = await context.NewPageAsync();
            try { await first.GotoAsync(page.AbsoluteUri, new() { WaitUntil = WaitUntilState.Commit }); }
            catch (PlaywrightException) { throw new InvalidOperationException("Браузер не открыл локальную страницу входа."); }

            await Button(first, "Перевод игры").ClickAsync();
            Assert.False(File.Exists(page.LocalPath));
            await Button(first, "Выбрать папку игры").ClickAsync();
            ILocator picker = first.GetByRole(AriaRole.Dialog);
            await TestBrowser.FillAsync(picker.GetByLabel("Абсолютный путь"), game);
            await picker.GetByRole(AriaRole.Button, new() { Name = "Выбрать", Exact = true }).ClickAsync();
            await Expect(first.GetByLabel("Папка RimWorld")).ToHaveValueAsync(game);
            await TestBrowser.FillAsync(first.GetByLabel("Репозиторий GitHub"), "owner/test-repo");
            await TestBrowser.FillAsync(first.GetByLabel("Имя папки языка"), "Русский тестовый");
            ILocator dryRun = first.GetByLabel("Пробный запуск (без записи)");
            await dryRun.CheckAsync();
            await Button(first, "Сохранить настройки").ClickAsync();
            await Expect(Button(first, "Удалить перевод")).ToBeDisabledAsync();
            await Button(first, "Проверить версию").ClickAsync();
            await Button(first, "Запустить dry-run").ClickAsync();
            await Expect(first.GetByRole(AriaRole.Status)).ToContainTextAsync("Пробный запуск завершён.");
            string installed = Path.Combine(languages, "Русский тестовый", "Keyed", "Update.xml");
            Assert.False(File.Exists(installed));
            Assert.Equal(GameTextSettings.InitialSha, GameTextSettings.Load(settings).Sha);

            await dryRun.UncheckAsync();
            await Button(first, "Сохранить настройки").ClickAsync();
            IPage second = await context.NewPageAsync();
            await second.GotoAsync(host.Address.AbsoluteUri);
            await second.SetViewportSizeAsync(390, 844);
            await second.GetByLabel("Инструмент", new() { Exact = true }).SelectOptionAsync("game-update");
            await Expect(second.GetByRole(AriaRole.Heading, new() { Name = "Перевод игры", Exact = true })).ToBeVisibleAsync();
            Assert.True(await second.Locator("body").EvaluateAsync<bool>("e => e.scrollWidth <= e.clientWidth + 1"));
            await Button(first, "Проверить версию").ClickAsync();
            await Expect(Button(second, "Установить перевод")).ToBeEnabledAsync();
            await Button(second, "Отмена").ClickAsync();
            await Expect(first.GetByRole(AriaRole.Status)).ToContainTextAsync("Обновление отменено.");
            Assert.Equal(1, source.Downloads);

            source.InstallGate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            await Button(first, "Проверить версию").ClickAsync();
            await Expect(Button(second, "Установить перевод")).ToBeEnabledAsync();
            await Button(first, "Установить перевод").ClickAsync();
            await Expect(second.GetByRole(AriaRole.Progressbar)).ToBeVisibleAsync();
            await Expect(Button(second, "Установить перевод")).ToHaveCountAsync(0);
            await Expect(Button(second, "Удалить перевод")).ToBeDisabledAsync();
            source.InstallGate.SetResult();
            await Expect(second.GetByRole(AriaRole.Status)).ToContainTextAsync("Перевод установлен.");
            Assert.Equal(2, source.Downloads);
            Assert.Equal(Revision, GameTextSettings.Load(settings).Sha);
            Assert.Equal("перевод", File.ReadAllText(installed));

            await Button(second, "Проверить версию").ClickAsync();
            await Expect(first.GetByRole(AriaRole.Status)).ToContainTextAsync("Сохранённая ревизия перевода совпадает с GitHub.");
            await Expect(second.GetByRole(AriaRole.Status)).ToContainTextAsync("Сохранённая ревизия перевода совпадает с GitHub.");
            Assert.True(await second.Locator("body").EvaluateAsync<bool>("e => e.scrollWidth <= e.clientWidth + 1"));
            await Button(second, "Переустановить перевод").ClickAsync();
            await Expect(Button(first, "Подтвердить переустановку")).ToBeEnabledAsync();
            Assert.Equal(2, source.Downloads);
            await Button(first, "Отмена").ClickAsync();
            await Expect(Button(second, "Подтвердить переустановку")).ToHaveCountAsync(0);
            source.CheckFails = true;
            await Button(first, "Проверить версию").ClickAsync();
            await Expect(second.GetByRole(AriaRole.Alert)).ToContainTextAsync("Не удалось проверить версию на GitHub.");
            await Button(second, "Удалить перевод").ClickAsync();
            await Expect(first.GetByRole(AriaRole.List, new() { Name = "Модули игры" })).ToHaveTextAsync("Core");
            await Button(first, "Подтвердить удаление").ClickAsync();
            await Expect(second.GetByRole(AriaRole.Status)).ToContainTextAsync("Перевод удалён.");
            Assert.False(File.Exists(installed));
            Assert.Equal("English", File.ReadAllText(english));
            Assert.Equal(GameTextSettings.InitialSha, GameTextSettings.Load(settings).Sha);
            await Button(second, "Сбросить настройки").ClickAsync();
            await Button(second, "Подтвердить сброс").ClickAsync();
            await Expect(first.GetByLabel("Папка RimWorld")).ToHaveValueAsync(string.Empty);
            await Expect(first.GetByLabel("Репозиторий GitHub")).ToHaveValueAsync(GameTextSettings.DefaultRepository);
        }
        finally
        {
            temp.Delete(recursive: true);
        }
    }

    private static ILocator Button(IPage page, string name) => page.GetByRole(AriaRole.Button, new() { Name = name, Exact = true });

    private sealed class TestGitHub : IGameTranslationSource
    {
        private int _downloads;
        public int Downloads => Volatile.Read(ref _downloads);
        public bool CheckFails { get; set; }
        public TaskCompletionSource? InstallGate { get; set; }

        public Task<string> GetRevisionAsync(string repository, CancellationToken cancellationToken)
        {
            Assert.Equal("owner/test-repo", repository);
            return CheckFails ? Task.FromException<string>(new HttpRequestException("GitHub недоступен.")) : Task.FromResult(Revision);
        }

        public async Task DownloadAsync(string repository, string revision, Stream destination, CancellationToken cancellationToken)
        {
            Assert.Equal("owner/test-repo", repository);
            Assert.Equal(Revision, revision);
            Interlocked.Increment(ref _downloads);
            if (InstallGate is not null)
                await InstallGate.Task.WaitAsync(cancellationToken);
            using var archive = new ZipArchive(destination, ZipArchiveMode.Create, leaveOpen: true);
            using var file = new StreamWriter(archive.CreateEntry($"owner-test-repo-{revision}/Core/Keyed/Update.xml").Open());
            file.Write("перевод");
        }
    }
}
