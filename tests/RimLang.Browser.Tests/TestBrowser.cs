using Microsoft.Playwright;

namespace RimLang.Browser.Tests;

internal static class TestBrowser
{
    public static Task<IBrowser> LaunchAsync(IPlaywright playwright) =>
        Environment.GetEnvironmentVariable("RIMLANG_BROWSER") switch
        {
            null or "" or "chromium" => playwright.Chromium.LaunchAsync(new()
            {
                Channel = Environment.GetEnvironmentVariable("RIMLANG_CHROMIUM_CHANNEL"),
                Args = ["--disable-background-networking", "--no-proxy-server"]
            }),
            "firefox" => playwright.Firefox.LaunchAsync(),
            "webkit" => playwright.Webkit.LaunchAsync(),
            _ => throw new InvalidOperationException("Для Playwright задайте RIMLANG_BROWSER=chromium, firefox или webkit.")
        };

    public static async Task FillAsync(ILocator input, string value)
    {
        await input.ClickAsync();
        await input.FillAsync(value);
        await Assertions.Expect(input).ToHaveValueAsync(value);
    }
}
