using System.Text.Json.Nodes;
using Microsoft.Playwright;
using RimLang.Application.Files;
using RimLang.ModKit.Logic;
using static Microsoft.Playwright.Assertions;

namespace RimLang.Browser.Tests;

public partial class ModKitBrowserTests
{
    [Fact]
    public async Task Plugins_RequireEnablementAndRunBuiltInAndExternalOperations()
    {
        DirectoryInfo temp = Directory.CreateTempSubdirectory("RimLang-plugins-");
        try
        {
            string root = LocalPathPicker.ResolveDirectory(temp.FullName);
            string plugins = Path.Combine(root, "plugins");
            string fixture = Path.Combine(AppContext.BaseDirectory, "Fixtures", "XmlOverview");
            InstallPlugin(fixture, plugins, "xml-overview");
            InstallPlugin(fixture, plugins, "incompatible", sdk: 99);
            InstallPlugin(fixture, plugins, "broken", replaceDll: true);
            Write(plugins, "invalid/plugin.json", "{ invalid");

            string mod = Path.Combine(root, "Мод с переводом");
            string xml = Write(mod, "Languages/Russian/Keyed/Text.xml", Xml("<Hello>текст</Hello>", declare: true));
            string invalidFile = Write(root, "wrong.txt", "text");
            using var workspace = new ModKitWorkspace(Path.Combine(root, "modkit.json"));
            await RunBrowserAsync(workspace, root, async page =>
            {
                page.SetDefaultTimeout(10000);
                await ChooseTool(page, "Расширения");
                await Expect(page.GetByText("Требуется SDK 99.", new() { Exact = false })).ToBeVisibleAsync();
                await Expect(page.GetByText("Некорректный JSON в plugin.json.")).ToBeVisibleAsync();
                ILocator operations = page.GetByLabel("Операция", new() { Exact = true });
                await Expect(operations.Locator("option[value=xml-overview]")).ToHaveCountAsync(0);
                await Button(page, "Включить broken").ClickAsync();
                await Expect(page.GetByText("Файл сборки повреждён", new() { Exact = false })).ToBeVisibleAsync();

                await Button(page, "Включить Сводка XML").ClickAsync();
                await Expect(Button(page, "Отключить Сводка XML")).ToBeEnabledAsync();
                await operations.SelectOptionAsync("xml-overview");
                await Button(page, "Выполнить операцию").ClickAsync();
                await Expect(page.GetByText("Заполните поле «Документ XML».")).ToBeVisibleAsync();
                await ChoosePluginPathAsync(page, "Документ XML", invalidFile, file: true);
                await Button(page, "Выполнить операцию").ClickAsync();
                await Expect(page.GetByText("Выберите документ с расширением .xml.")).ToBeVisibleAsync();

                await ChoosePluginPathAsync(page, "Документ XML", xml, file: true);
                await ChoosePluginPathAsync(page, "Папка переводов", Path.GetDirectoryName(xml)!, file: false);
                await TestBrowser.FillAsync(page.GetByLabel("Заголовок отчёта"), "Отчёт по переводу");
                await page.GetByLabel("Показать корневой элемент").UncheckAsync();
                await Button(page, "Выполнить операцию").ClickAsync();
                await Expect(page.GetByRole(AriaRole.Status)).ToHaveTextAsync("Отчёт по переводу");
                await Expect(FileRow(page, "Файлы XML в папке")).ToContainTextAsync("1");
                await Expect(FileRow(page, "Корневой элемент")).ToHaveCountAsync(0);

                await Button(page, "Отключить Сводка XML").ClickAsync();
                await Expect(operations.Locator("option[value=xml-overview]")).ToHaveCountAsync(0);
                await Expect(Button(page, "Включить Сводка XML")).ToBeEnabledAsync();
                await ChoosePluginPathAsync(page, "Папка мода", mod, file: false);
                await Button(page, "Выполнить операцию").ClickAsync();
                await Expect(FileRow(page, "Text.xml")).ToContainTextAsync("Ошибок нет");
            });
        }
        finally
        {
            // Windows retains mapped assemblies until the collectible load context is collected.
            GC.Collect();
            GC.WaitForPendingFinalizers();
            GC.Collect();
            temp.Delete(recursive: true);
        }
    }

    private static void InstallPlugin(string fixture, string plugins, string id, int sdk = 1, bool replaceDll = false)
    {
        string destination = Path.Combine(plugins, id);
        Directory.CreateDirectory(destination);
        foreach (string source in Directory.EnumerateFiles(fixture))
            File.Copy(source, Path.Combine(destination, Path.GetFileName(source)));
        string manifest = Path.Combine(destination, "plugin.json");
        if (id != "xml-overview")
        {
            JsonNode model = JsonNode.Parse(File.ReadAllText(manifest))!;
            model["id"] = id;
            model["name"] = id;
            model["sdkVersion"] = sdk;
            File.WriteAllText(manifest, model.ToJsonString());
        }
        if (replaceDll)
            File.WriteAllText(Path.Combine(destination, "RimLang.XmlOverview.dll"), "not an assembly");
    }

    private static async Task ChoosePluginPathAsync(IPage page, string label, string path, bool file)
    {
        await page.GetByLabel(label, new() { Exact = true }).Locator("xpath=..").GetByRole(AriaRole.Button, new() { Name = "Выбрать", Exact = true }).ClickAsync();
        ILocator dialog = page.GetByRole(AriaRole.Dialog);
        await TestBrowser.FillAsync(dialog.GetByLabel("Абсолютный путь"), path);
        await dialog.GetByRole(AriaRole.Button, new() { Name = file ? "Выбрать файл" : "Выбрать", Exact = true }).ClickAsync();
        await Expect(dialog).ToHaveCountAsync(0);
    }
}
