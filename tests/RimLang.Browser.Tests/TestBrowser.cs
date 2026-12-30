using Microsoft.Playwright;

namespace RimLang.Browser.Tests;

internal static class TestBrowser
{
    // WebKit requires HTTPS for the secure login cookie on loopback.
    public static System.Security.Cryptography.X509Certificates.X509Certificate2? CreateCertificate() =>
        Environment.GetEnvironmentVariable("RIMLANG_BROWSER") == "webkit" ? LoopbackCertificate.Create() : null;

    public static Task<IBrowser> LaunchAsync(IPlaywright playwright) =>
        Environment.GetEnvironmentVariable("RIMLANG_BROWSER") switch
        {
            null or "" or "chromium" => playwright.Chromium.LaunchAsync(new()
            {
                Channel = Environment.GetEnvironmentVariable("RIMLANG_CHROMIUM_CHANNEL"),
                Args = ["--disable-background-networking", "--no-proxy-server"]
            }),
            "firefox" => playwright.Firefox.LaunchAsync(new()
            {
                FirefoxUserPrefs = new Dictionary<string, object> { ["network.proxy.type"] = 0 }
            }),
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
