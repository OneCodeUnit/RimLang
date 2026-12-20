using Microsoft.Extensions.DependencyInjection;
using OpenQA.Selenium;
using OpenQA.Selenium.Safari;
using RimLang.Application;
using RimLang.Application.Files;
using RimLang.Web;

namespace RimLang.Browser.Tests;

public class SafariBrowserTests
{
    private sealed class SafariFactAttribute : FactAttribute
    {
        public SafariFactAttribute()
        {
            if (Environment.GetEnvironmentVariable("RIMLANG_BROWSER") != "safari")
                Skip = "Для запуска на macOS задайте RIMLANG_BROWSER=safari.";
        }
    }

    [SafariFact]
    public async Task Encoding_PreviewsAndConvertsXmlInSafari()
    {
        DirectoryInfo temporary = Directory.CreateTempSubdirectory("RimLang-safari-");
        try
        {
            string root = LocalPathPicker.ResolveDirectory(temporary.FullName);
            string mod = Path.Combine(root, "Mod");
            string folder = Directory.CreateDirectory(Path.Combine(mod, "Languages", "Russian", "Keyed")).FullName;
            string file = Path.Combine(folder, "Example.xml");
            string fixtures = Path.Combine(AppContext.BaseDirectory, "Fixtures");
            byte[] original = await File.ReadAllBytesAsync(Path.Combine(fixtures, "windows-1251.xml"));
            await File.WriteAllBytesAsync(file, original);

            using var certificate = LoopbackCertificate.Create();
            await using LocalWebHost host = await LocalWebHost.StartAsync(configureServices: services =>
                services.AddSingleton(_ => new ApplicationComposition(Path.Combine(root, "settings"))), loopbackCertificate: certificate);
            using var driver = new SafariDriver(new SafariOptions { AcceptInsecureCertificates = true });
            try
            {
                driver.Navigate().GoToUrl(host.CreateLaunchUri().AbsoluteUri);
            }
            catch (WebDriverException)
            {
                throw new InvalidOperationException("Safari не открыл локальную страницу входа.");
            }

            async Task<IWebElement> WaitFor(string xpath)
            {
                using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(20));
                while (!timeout.IsCancellationRequested)
                {
                    try
                    {
                        foreach (var element in driver.FindElements(By.XPath(xpath)))
                            if (element.Displayed && element.Enabled)
                                return element;
                    }
                    catch (StaleElementReferenceException)
                    {
                        // Blazor обновил элемент во время проверки.
                    }
                    await Task.Delay(150);
                }
                string stage = driver.FindElements(By.Id("launch-status")).Count > 0 ? "страница входа"
                    : driver.FindElements(By.CssSelector(".rimlang-app")).Count > 0 ? "интерфейс RimLang"
                    : "интерфейс не загружен";
                throw new TimeoutException($"Safari не дождался элемента {xpath}. Этап — {stage}.");
            }

            async Task Click(string label) =>
                (await WaitFor($"//button[normalize-space(.)='{label}']")).Click();

            await Click("Исправление кодировки");
            await WaitFor("//h1[normalize-space(.)='Исправление кодировки']");
            await Click("Выбрать папку");
            var input = await WaitFor("//input[@id='picker-path']");
            input.Clear();
            input.SendKeys(mod);
            await Click("Выбрать");
            await WaitFor("//select[@id='mod-language']");
            await Click("Предпросмотр");
            await WaitFor("//td/span[normalize-space(.)='Изменится']");
            Assert.Equal(original, await File.ReadAllBytesAsync(file));
            await Click("Исправить");
            await WaitFor("//td/span[normalize-space(.)='Изменён']");
            Assert.Equal(await File.ReadAllBytesAsync(Path.Combine(fixtures, "normalized.xml")),
                await File.ReadAllBytesAsync(file));
        }
        finally
        {
            temporary.Delete(recursive: true);
        }
    }
}
