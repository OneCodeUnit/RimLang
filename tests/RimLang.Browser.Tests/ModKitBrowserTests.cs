using Microsoft.Extensions.DependencyInjection;
using Microsoft.Playwright;
using RimLang.Application;
using RimLang.Application.Files;
using RimLang.Core.Models.Morpher;
using RimLang.Core.Services;
using RimLang.ModKit.Logic;
using RimLang.Web;
using static Microsoft.Playwright.Assertions;

namespace RimLang.Browser.Tests;

public class ModKitBrowserTests
{
    [Fact]
    public async Task LocalTools_MatchModKitAndPaginateLongPathsInDarkTheme()
    {
        DirectoryInfo temp = Directory.CreateTempSubdirectory("RimLang-modkit-");
        string root = LocalPathPicker.ResolveDirectory(temp.FullName);
        string mod = Path.Combine(root, "Проверка мода");
        string rootXml = Write(mod, "Languages/Russian/Keyed/Root.xml", Xml("<Root>корень</Root>"));
        byte[] original = File.ReadAllBytes(rootXml);
        string fuel = Write(mod, "Common/Languages/Russian/Keyed/Fuel.xml",
            Xml("<!-- keep --><Fuel>ship fuel</Fuel><Translated>уже переведено</Translated>", declare: true));
        Write(mod, "Common/Languages/Russian/Keyed/Broken.xml", "<LanguageData><Broken>");
        Write(mod, "Common/Languages/Russian/Keyed/Conflict.xml", Xml("<A>текст</A>", declare: true));
        string existing = Write(mod, "Common/Languages/Russian/Keyed/Conflict_Common.xml", Xml("<A>другой</A>", declare: true));
        byte[] existingBytes = File.ReadAllBytes(existing);

        string oldMod = Path.Combine(root, "Old");
        string newMod = Path.Combine(root, "New");
        string oldEn = Write(oldMod, "Shared/Languages/Russian/DefInjected/ThingDef/Old.xml",
            Xml("<!-- EN: old text --><Moved.label>текст</Moved.label><!-- EN: removed --><Gone.label>удалён</Gone.label>"));
        string newEn = Write(newMod, "Shared/Languages/Russian/DefInjected/ThingDef/New.xml",
            Xml("<!-- EN: new text --><Moved.label>текст</Moved.label><!-- EN: added --><Added.label>новый</Added.label>"));
        string unreadableEn = Write(newMod, "Shared/Languages/Russian/DefInjected/ThingDef/Unreadable.xml",
            "<LanguageData><Gone.label>");

        string versions = Path.Combine(root, "Versions");
        Write(versions, "1.5/Languages/Russian/Keyed/Same.xml", Xml("<Same>same</Same>"));
        Write(versions, "1.6/Languages/Russian/Keyed/Same.xml", Xml("<Same>same</Same>"));
        Write(versions, "1.5/Languages/Russian/Keyed/Diff.xml", Xml("<Same>same</Same><Only>old side</Only>"));
        Write(versions, "1.6/Languages/Russian/Keyed/Diff.xml", Xml("<Same>same</Same><Only>new side</Only>"));
        Write(versions, "1.5/Languages/Russian/Keyed/OldOnly.xml", Xml("<A>текст</A>"));
        Write(versions, "1.6/Languages/Russian/Keyed/NewOnly.xml", Xml("<A>текст</A>"));

        var workspace = new ModKitWorkspace(Path.Combine(root, "settings", "modkit.json"));
        try
        {
            await RunBrowserAsync(workspace, root, async page =>
            {
                await ChooseFolder(page, mod);
                await Button(page, "Проверить").ClickAsync();
                await Expect(FileRow(page, "Root.xml")).ToContainTextAsync("Нет декларации");
                await Expect(FileRow(page, "Broken.xml")).ToContainTextAsync("Битый XML");
                await page.GetByLabel("Проверять декларацию XML").UncheckAsync();
                await Button(page, "Проверить").ClickAsync();
                ILocator rootRow = FileRow(page, "Root.xml");
                await Expect(rootRow.Locator("td").Nth(0)).ToHaveTextAsync("Корень");
                await Expect(FileRow(page, "Fuel.xml").Locator("td").Nth(0)).ToHaveTextAsync("Common");
                await Expect(rootRow.Locator(".file-status")).ToHaveTextAsync("Правильно");
                await Expect(rootRow.Locator(".file-status")).ToHaveCSSAsync("background-color", "rgb(220, 239, 230)");
                await Expect(FileRow(page, "Broken.xml").Locator(".file-status")).ToHaveTextAsync("Ошибка");
                Assert.True((await rootRow.Locator("td").First.BoundingBoxAsync())!.Width >= 96);
                ILocator errorsOnly = Button(page, "Только ошибки");
                await Expect(page.GetByLabel("Фильтр", new() { Exact = true })).ToHaveCountAsync(0);
                await Expect(errorsOnly).ToHaveAttributeAsync("aria-pressed", "false");
                await errorsOnly.ClickAsync();
                await Expect(errorsOnly).ToHaveAttributeAsync("aria-pressed", "true");
                await Expect(rootRow).ToHaveCountAsync(0);
                await Expect(FileRow(page, "Broken.xml")).ToBeVisibleAsync();
                string structureReport = Path.Combine(root, "Structure.txt");
                await SaveReport(page, structureReport);
                Assert.Contains("Правильно\tКорень\t", File.ReadAllText(structureReport));
                await errorsOnly.ClickAsync();
                await Expect(errorsOnly).ToHaveAttributeAsync("aria-pressed", "false");
                await Expect(rootRow).ToBeVisibleAsync();
                Assert.Equal(original, File.ReadAllBytes(rootXml));

                await ChooseTool(page, "Переименование файлов");
                await Button(page, "Предпросмотр").ClickAsync();
                await Expect(page.GetByLabel("Фильтр", new() { Exact = true })).ToBeVisibleAsync();
                await Expect(FileRow(page, "Fuel.xml")).ToContainTextAsync("Fuel_Common.xml");
                await Expect(FileRow(page, "Conflict.xml")).ToContainTextAsync("Конфликт");
                Assert.True(File.Exists(fuel));
                await Button(page, "Переименовать").ClickAsync();
                await Expect(FileRow(page, "Root.xml")).ToContainTextAsync("Languages в корне мода");
                await Expect(FileRow(page, "Fuel.xml")).ToContainTextAsync("Переименован в Fuel_Common.xml");
                string renamed = Path.Combine(Path.GetDirectoryName(fuel)!, "Fuel_Common.xml");
                Assert.True(File.Exists(renamed));
                Assert.Equal(existingBytes, File.ReadAllBytes(existing));

                await ChooseTool(page, "Комментарии EN");
                await Button(page, "Запустить").ClickAsync();
                await Expect(FileRow(page, "Fuel_Common.xml")).ToContainTextAsync("Добавлено комментариев: 1");
                await Expect(FileRow(page, "Broken_Common.xml")).ToContainTextAsync("Ошибка");
                string updated = File.ReadAllText(renamed);
                Assert.Contains("<!-- keep -->", updated);
                Assert.Contains("<!-- EN: ship fuel -->", updated);
                Assert.DoesNotContain("<!-- EN: уже переведено -->", updated);

                await ChooseTool(page, "Изменения в комментариях");
                await page.GetByLabel("Два файла").CheckAsync();
                await ChooseComparisonPath(page, "Обзор текущего", oldEn, file: true);
                await ChooseComparisonPath(page, "Обзор новой", newEn, file: true);
                await Button(page, "Сравнить").ClickAsync();
                await Expect(FileRow(page, "Moved.label")).ToContainTextAsync("old text");
                await Expect(FileRow(page, "Moved.label")).ToContainTextAsync("new text");
                await page.GetByLabel("Две папки").CheckAsync();
                await ChooseComparisonPath(page, "Обзор текущего", oldMod, file: false);
                await ChooseComparisonPath(page, "Обзор новой", newMod, file: false);
                await Button(page, "Сравнить").ClickAsync();
                await Expect(FileRow(page, "Moved.label")).ToContainTextAsync("Old.xml");
                await Expect(FileRow(page, "Added.label")).ToBeVisibleAsync();
                await Expect(FileRow(page, "Gone.label")).ToContainTextAsync("не определено");
                await Expect(page.GetByText("Ошибки чтения (1)")).ToBeVisibleAsync();
                await page.GetByLabel("Новые ключи").UncheckAsync();
                await Expect(FileRow(page, "Added.label")).ToHaveCountAsync(0);
                string commentReport = Path.Combine(root, "EN.txt");
                await SaveReport(page, commentReport);
                string report = File.ReadAllText(commentReport);
                Assert.Contains("Moved.label", report);
                Assert.DoesNotContain("Added.label", report);
                Assert.Contains("Gone.label\tremoved\t\tне определено", report);
                Assert.Contains("Ошибки чтения (1)", report);
                Assert.Contains(unreadableEn, report);

                await ChooseFolder(page, versions);
                await ChooseTool(page, "Одинаковый текст");
                await Expect(page.GetByLabel("Старая папка")).ToHaveValueAsync("1.5");
                await Expect(page.GetByLabel("Новая папка")).ToHaveValueAsync("1.6");
                await Button(page, "Сравнить").ClickAsync();
                await Expect(FileRow(page, "Same.xml")).ToContainTextAsync("Совпадают полностью");
                await Expect(FileRow(page, "OldOnly.xml")).ToContainTextAsync("Только в старой");
                await Expect(FileRow(page, "NewOnly.xml")).ToContainTextAsync("Только в новой");
                await Button(page, Path.Combine("Keyed", "Diff.xml")).ClickAsync();
                await Expect(page.GetByText("old side", new() { Exact = true })).ToBeVisibleAsync();
                await Expect(page.GetByText("new side", new() { Exact = true })).ToBeVisibleAsync();
                string sameReport = Path.Combine(root, "Comparison.txt");
                await SaveReport(page, sameReport);
                Assert.Contains("Совпадают полностью", File.ReadAllText(sameReport));
                Assert.Contains("new side", File.ReadAllText(sameReport));

                string large = Path.Combine(root, "Большой мод");
                string longFolder = "A " + new string('д', 110);
                for (int index = 0; index < 120; index++)
                    Write(large, $"Languages/Russian/Keyed/{index:D3}.xml", Xml("<A>текст</A>", declare: true));
                Write(large, $"Languages/Russian/{longFolder}/Long.xml", Xml("<A>текст</A>", declare: true));
                await ChooseFolder(page, large);
                await ChooseTool(page, "Проверка структуры");
                await Button(page, "Тёмная тема").ClickAsync();
                await Expect(page.Locator(".rimlang-app")).ToHaveAttributeAsync("data-theme", "dark");
                await Expect(page.Locator(".rimlang-app")).ToHaveCSSAsync("background-color", "rgb(32, 32, 34)");
                await Expect(page.Locator(".tool-navigation")).ToHaveCSSAsync("background-color", "rgb(36, 36, 38)");
                await Button(page, "Проверить").ClickAsync();
                await Expect(FileRow(page, "Long.xml")).ToContainTextAsync(longFolder);
                await Expect(FileRow(page, "Long.xml").Locator(".file-status"))
                    .ToHaveCSSAsync("background-color", "rgb(52, 68, 58)");
                await Button(page, "Только ошибки").ClickAsync();
                await Expect(page.GetByText("По выбранному фильтру результатов нет.")).ToBeVisibleAsync();
                await Button(page, "Только ошибки").ClickAsync();
                await Expect(FileRow(page, "Long.xml")).ToBeVisibleAsync();
                await Expect(page.Locator("tbody tr")).ToHaveCountAsync(50);
                Assert.True(await page.Locator(".result-table").EvaluateAsync<bool>("e => e.scrollWidth <= e.clientWidth + 1"));
                await Button(page, "Далее").ClickAsync();
                await Expect(FileRow(page, "050.xml")).ToBeVisibleAsync();
                await page.ReloadAsync();
                await Expect(page.Locator(".rimlang-app")).ToHaveAttributeAsync("data-theme", "dark");
                await Expect(FileRow(page, "Long.xml")).ToBeVisibleAsync();
                await Button(page, "Светлая тема").ClickAsync();
                await Expect(page.Locator(".rimlang-app")).ToHaveAttributeAsync("data-theme", "light");
                await Expect(page.Locator(".rimlang-app")).ToHaveCSSAsync("background-color", "rgb(244, 245, 241)");
                await page.SetViewportSizeAsync(390, 844);
                await Expect(page.GetByLabel("Инструмент", new() { Exact = true })).ToBeVisibleAsync();
                await page.GetByLabel("Инструмент", new() { Exact = true }).SelectOptionAsync("encoding");
                await Expect(page.GetByRole(AriaRole.Heading, new() { Name = "Исправление кодировки" })).ToBeVisibleAsync();
                await Expect(page.Locator(".tool-navigation")).ToBeHiddenAsync();
                Assert.True(await page.Locator("body").EvaluateAsync<bool>("e => e.scrollWidth <= e.clientWidth + 1"));
            });
        }
        finally
        {
            temp.Delete(recursive: true);
        }
    }

    [Fact]
    public async Task Declensions_ConfirmQuotaAndRestoreFormsWithoutRepeatingRequests()
    {
        DirectoryInfo temp = Directory.CreateTempSubdirectory("RimLang-morpher-browser-");
        string root = LocalPathPicker.ResolveDirectory(temp.FullName);
        var morpher = new LimitedMorpher();
        var workspace = new ModKitWorkspace(Path.Combine(root, "settings.json"), morpher: morpher);
        string mod = Path.Combine(root, "Mod");
        string prefix = "Common/Languages/Russian/";
        Write(mod, prefix + "DefInjected/ThingDef/Names.xml",
            Xml("<A.label>лапа</A.label><B.label>нога</B.label><C.label>рука</C.label>"));
        string wordInfo = Write(mod, prefix + "WordInfo/Case.txt", "рука; руки\r\n");
        string gender = Write(mod, prefix + "WordInfo/Gender/Female.txt", "рука\r\n");
        try
        {
            await RunBrowserAsync(workspace, root, async page =>
            {
                await ChooseFolder(page, mod);
                await ChooseTool(page, "Склонения и роды");
                await Button(page, "Собрать слова").ClickAsync();
                await Expect(page.GetByText("в Case.txt: 1", new() { Exact = false })).ToBeVisibleAsync();
                await Expect(page.GetByLabel("ThingDef (2)")).ToBeCheckedAsync();
                await Button(page, "Создать файлы").ClickAsync();
                await Expect(page.GetByText("Запросов осталось: 1")).ToBeVisibleAsync();
                await Expect(Button(page, "Обработать первые 1")).ToBeVisibleAsync();
                Assert.Empty(morpher.Words);
                await page.ReloadAsync();
                using (File.Open(gender, FileMode.Open, FileAccess.Read, FileShare.Read))
                {
                    await Button(page, "Обработать первые 1").ClickAsync();
                    await Expect(Button(page, "Повторить запись WordInfo")).ToBeEnabledAsync();
                    Assert.DoesNotContain("лапа;", File.ReadAllText(wordInfo));
                }
                await page.ReloadAsync();
                await Button(page, "Повторить запись WordInfo").ClickAsync();
                await Expect(page.GetByText("Записано: 1", new() { Exact = false })).ToBeVisibleAsync();
                await page.ReloadAsync();
                await Expect(FileRow(page, "лапа")).ToContainTextAsync("лапы");
                await Expect(Button(page, "Создать файлы")).ToBeDisabledAsync();
                Assert.Equal(["лапа"], morpher.Words);
                Assert.Equal(1, morpher.QuotaRequests);
                Assert.Contains("лапа; лапы;", File.ReadAllText(wordInfo));
                Assert.DoesNotContain("нога;", File.ReadAllText(wordInfo));
                Assert.Contains("лапа", File.ReadAllText(gender));
            });
        }
        finally
        {
            temp.Delete(recursive: true);
        }
    }

    private static async Task RunBrowserAsync(ModKitWorkspace workspace, string settingsDirectory, Func<IPage, Task> test)
    {
        using var certificate = TestBrowser.CreateCertificate();
        await using LocalWebHost host = await LocalWebHost.StartAsync(loopbackCertificate: certificate, configureServices: services =>
        {
            services.AddSingleton(_ => new ApplicationComposition(settingsDirectory));
            services.AddSingleton(workspace);
        });
        using IPlaywright playwright = await Playwright.CreateAsync();
        await using IBrowser browser = await TestBrowser.LaunchAsync(playwright);
        await using IBrowserContext context = await browser.NewContextAsync(new() { IgnoreHTTPSErrors = certificate is not null, ServiceWorkers = ServiceWorkerPolicy.Block });
        string origin = host.Address.GetLeftPart(UriPartial.Authority);
        await context.RouteAsync("**/*", route => new Uri(route.Request.Url).GetLeftPart(UriPartial.Authority) == origin
            ? route.ContinueAsync() : route.AbortAsync());
        IPage page = await context.NewPageAsync();
        try
        {
            await page.GotoAsync(host.CreateLaunchUri().AbsoluteUri);
        }
        catch (PlaywrightException)
        {
            throw new InvalidOperationException("Браузер не открыл локальную страницу входа.");
        }
        await test(page);
    }

    private static async Task ChooseTool(IPage page, string title)
    {
        await Button(page, title).ClickAsync();
        await Expect(page.GetByRole(AriaRole.Heading, new() { Name = title, Exact = true })).ToBeVisibleAsync();
    }

    private static async Task ChooseFolder(IPage page, string path)
    {
        await Button(page, "Выбрать папку").ClickAsync();
        ILocator dialog = page.GetByRole(AriaRole.Dialog);
        await TestBrowser.FillAsync(dialog.GetByLabel("Абсолютный путь"), path);
        await dialog.GetByRole(AriaRole.Button, new() { Name = "Выбрать", Exact = true }).ClickAsync();
        await Expect(page.GetByLabel("Папка мода")).ToHaveValueAsync(path);
    }

    private static async Task ChooseComparisonPath(IPage page, string button, string path, bool file)
    {
        await Button(page, button).ClickAsync();
        ILocator dialog = page.GetByRole(AriaRole.Dialog);
        await TestBrowser.FillAsync(dialog.GetByLabel("Абсолютный путь"), path);
        await dialog.GetByRole(AriaRole.Button, new() { Name = file ? "Выбрать файл" : "Выбрать", Exact = true }).ClickAsync();
        await Expect(dialog).ToHaveCountAsync(0);
    }

    private static async Task SaveReport(IPage page, string path)
    {
        await Button(page, "Сохранить отчёт").ClickAsync();
        ILocator dialog = page.GetByRole(AriaRole.Dialog);
        await TestBrowser.FillAsync(dialog.GetByLabel("Абсолютный путь"), path);
        await dialog.GetByRole(AriaRole.Button, new() { Name = "Сохранить", Exact = true }).ClickAsync();
        await Expect(page.GetByText(path, new() { Exact = false })).ToBeVisibleAsync();
    }

    private static ILocator Button(IPage page, string name) =>
        page.GetByRole(AriaRole.Button, new() { Name = name, Exact = true });

    private static ILocator FileRow(IPage page, string text) => page.GetByRole(AriaRole.Row).Filter(new() { HasText = text });

    private static string Xml(string body, bool declare = false) =>
        (declare ? "<?xml version=\"1.0\" encoding=\"utf-8\"?>\n" : "") + $"<LanguageData>{body}</LanguageData>";

    private static string Write(string root, string relativePath, string text)
    {
        string path = Path.Combine(root, relativePath.Replace('/', Path.DirectorySeparatorChar));
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, text);
        return path;
    }

    private sealed class LimitedMorpher : IMorpherService
    {
        public List<string> Words { get; } = [];
        public int QuotaRequests { get; private set; }

        public Task<int?> GetRequestLimitAsync()
        {
            QuotaRequests++;
            return Task.FromResult<int?>(1);
        }

        public Task<WordForms?> GetWordFormsAsync(string word, CancellationToken cancellationToken = default)
        {
            Words.Add(word);
            return Task.FromResult<WordForms?>(new WordForms { Genitive = "лапы" });
        }
    }
}
