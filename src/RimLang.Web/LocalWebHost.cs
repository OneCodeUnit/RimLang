using System.ComponentModel;
using System.Diagnostics;
using System.Net;
using System.Reflection;
using System.Security.Claims;
using System.Security.Cryptography.X509Certificates;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Mvc;
using MudBlazor.Services;
using RimLang.Application;
using RimLang.ModKit.Logic;
using RimLang.UpdateGameText.Logic;
using RimLang.Web.Components;

namespace RimLang.Web;

public sealed class LocalWebHost : IAsyncDisposable
{
    private readonly WebApplication _app;
    private readonly LaunchTickets _tickets;

    private LocalWebHost(WebApplication app, LaunchTickets tickets, Uri address)
    {
        _app = app;
        _tickets = tickets;
        Address = address;
    }

    public Uri Address { get; }

    public static async Task<LocalWebHost> StartAsync(
        Assembly? assetAssembly = null, CancellationToken cancellationToken = default,
        Action<IServiceCollection>? configureServices = null, X509Certificate2? loopbackCertificate = null)
    {
        // Chromium treats *.localhost as loopback. Each instance gets its own cookie host.
        string name = $"rimlang-{Guid.NewGuid():N}";
        string host = loopbackCertificate is null ? $"{name}.localhost" : IPAddress.Loopback.ToString();
        var tickets = new LaunchTickets();
        Assembly webAssembly = typeof(LocalWebHost).Assembly;
        string assets = (assetAssembly ?? webAssembly).GetName().Name!;
        string endpointsManifest = Path.Combine(AppContext.BaseDirectory, $"{assets}.staticwebassets.endpoints.json");
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions
        {
            ApplicationName = webAssembly.GetName().Name,
            ContentRootPath = AppContext.BaseDirectory
        });

        builder.WebHost.UseSetting(WebHostDefaults.StaticWebAssetsKey,
            Path.Combine(AppContext.BaseDirectory, $"{assets}.staticwebassets.runtime.json"));
        builder.WebHost.UseStaticWebAssets();
        builder.WebHost.ConfigureKestrel(options =>
        {
            // Use only the loopback listener, including when URL settings are inherited from the shell.
            options.Configure(new ConfigurationBuilder().Build());
            options.Listen(IPAddress.Loopback, 0, listener =>
            {
                if (loopbackCertificate is not null)
                    listener.UseHttps(loopbackCertificate);
            });
        });

        builder.Services.AddSingleton(_ => new ApplicationComposition(
            Environment.GetEnvironmentVariable("RIMLANG_SETTINGS_DIRECTORY") is { Length: > 0 } directory ? directory : null));
        builder.Services.AddSingleton(services => services.GetRequiredService<ApplicationComposition>().CreateGameUpdateWorkspace());
        builder.Services.AddSingleton(services =>
        {
            var composition = services.GetRequiredService<ApplicationComposition>();
            return new ModKitWorkspace(composition.ModKitSettingsPath, morpher: composition.Morpher);
        });
        builder.Services.AddSingleton<LocalApplicationExit>();
        builder.Services.AddHostedService(services => services.GetRequiredService<LocalApplicationExit>());
        // Limit the network drain. LocalApplicationExit still joins the file worker before disposal.
        builder.Services.Configure<HostOptions>(options => options.ShutdownTimeout = TimeSpan.FromSeconds(5));
        builder.Services.AddSingleton(tickets);
        builder.Services.AddRazorComponents().AddInteractiveServerComponents();
        builder.Services.AddMudServices();
        builder.Services.AddDataProtection().UseEphemeralDataProtectionProvider();
        builder.Services.AddAntiforgery(options => ConfigureCookie(options.Cookie, $"{name}.antiforgery"));
        builder.Services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme)
            .AddCookie(options =>
            {
                ConfigureCookie(options.Cookie, $"{name}.session");
                options.Cookie.SecurePolicy = CookieSecurePolicy.Always;
                options.ExpireTimeSpan = TimeSpan.FromHours(24);
                options.Events.OnRedirectToLogin = context =>
                {
                    context.Response.StatusCode = StatusCodes.Status401Unauthorized;
                    return Task.CompletedTask;
                };
            });
        builder.Services.AddAuthorizationBuilder()
            .SetFallbackPolicy(new AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build());
        configureServices?.Invoke(builder.Services);

        WebApplication app = builder.Build();
        app.Use((context, next) => LocalRequest.InvokeAsync(context, next, host));
        // Antiforgery отклоняет HTTP при SecurePolicy.Always. Ставим Secure при отправке обеих cookie.
        app.UseCookiePolicy(new CookiePolicyOptions { Secure = CookieSecurePolicy.Always });
        app.UseAuthentication();
        app.UseAuthorization();
        app.UseAntiforgery();

        app.MapStaticAssets(endpointsManifest).AllowAnonymous();
        app.MapPost("/session", OpenSessionAsync).AllowAnonymous();
        app.MapRazorComponents<App>()
            .AddInteractiveServerRenderMode(options => options.DisableWebSocketCompression = true)
            .WithStaticAssets(endpointsManifest)
            .RequireAuthorization();

        try
        {
            await app.StartAsync(cancellationToken);
            IServer server = app.Services.GetRequiredService<IServer>();
            string boundAddress = server.Features.Get<IServerAddressesFeature>()!.Addresses.Single();
            return new LocalWebHost(app, tickets, new UriBuilder(boundAddress) { Host = host }.Uri);
        }
        catch
        {
            await app.DisposeAsync();
            throw;
        }
    }

    public Uri CreateLaunchUri() => _tickets.Issue(Address, browserFile: false);

    public Uri CreateBrowserFileUri() => _tickets.Issue(Address, browserFile: true);

    public bool TryOpenBrowser()
    {
        try
        {
            using var browser = Process.Start(new ProcessStartInfo(CreateBrowserFileUri().LocalPath)
            {
                UseShellExecute = true
            });
            return true;
        }
        catch (Exception exception) when (exception is Win32Exception or InvalidOperationException or NotSupportedException
            or IOException or UnauthorizedAccessException)
        {
            // The shell exception can contain the launch URI. Keep it out of logs and dialogs.
            return false;
        }
    }

    public Task WaitForShutdownAsync() => _app.WaitForShutdownAsync();

    public CancellationToken ApplicationStopping => _app.Lifetime.ApplicationStopping;

    public LocalApplicationExit Exit => _app.Services.GetRequiredService<LocalApplicationExit>();

    public async ValueTask DisposeAsync()
    {
        try
        {
            await _app.StopAsync();
        }
        finally
        {
            _tickets.Dispose();
            await _app.DisposeAsync();
        }
    }

    private static void ConfigureCookie(CookieBuilder cookie, string name)
    {
        cookie.Name = name;
        cookie.HttpOnly = true;
        cookie.SameSite = SameSiteMode.Strict;
    }

    private static async Task<IResult> OpenSessionAsync(HttpContext context, LaunchTickets tickets, [FromForm] string ticket)
    {
        if (!tickets.TryConsume(ticket))
            return Results.StatusCode(StatusCodes.Status403Forbidden);

        var identity = new ClaimsIdentity(
            [new Claim(ClaimTypes.NameIdentifier, "local-user")],
            CookieAuthenticationDefaults.AuthenticationScheme);
        await context.SignInAsync(new ClaimsPrincipal(identity));
        return Results.NoContent();
    }
}
