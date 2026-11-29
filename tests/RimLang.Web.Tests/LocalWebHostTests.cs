using System.Net;
using System.Net.Sockets;
using System.Text.RegularExpressions;
using Microsoft.Extensions.DependencyInjection;
using RimLang.ModKit.Logic;
using RimLang.Web;

namespace RimLang.Web.Tests;

public class LocalWebHostTests
{
    [Fact]
    public async Task Session_RequiresOneTimeTicketAndAntiforgeryAndProtectsInteractiveEndpoint()
    {
        await using LocalWebHost host = await StartHostAsync();
        using HttpClient client = CreateClient(host.Address);

        using HttpResponseMessage anonymous = await client.GetAsync("/");
        Assert.Equal(HttpStatusCode.Unauthorized, anonymous.StatusCode);
        using HttpResponseMessage anonymousCircuit = await SendAsync(client, HttpMethod.Post,
            "/_blazor/negotiate?negotiateVersion=1");
        Assert.Equal(HttpStatusCode.Unauthorized, anonymousCircuit.StatusCode);

        Uri launch = host.CreateLaunchUri();
        Uri anotherLaunch = host.CreateLaunchUri();
        Assert.Empty(launch.Query);
        string ticket = launch.Fragment[1..];
        using HttpResponseMessage page = await client.GetAsync(launch.PathAndQuery);
        page.EnsureSuccessStatusCode();
        string html = await page.Content.ReadAsStringAsync();
        Assert.DoesNotContain(ticket, html);
        string token = Regex.Match(html, "name=\"__RequestVerificationToken\" value=\"([^\"]+)\"")
            .Groups[1].Value;
        Assert.NotEmpty(token);
        string antiforgery = ReadCookie(page, ".antiforgery=");

        using HttpResponseMessage missingAntiforgery = await OpenSessionAsync(client, ticket, antiforgery);
        Assert.Equal(HttpStatusCode.BadRequest, missingAntiforgery.StatusCode);
        using HttpResponseMessage foreignOrigin =
            await OpenSessionAsync(client, ticket, antiforgery, token, "https://example.invalid");
        Assert.Equal(HttpStatusCode.Forbidden, foreignOrigin.StatusCode);

        using HttpResponseMessage session = await OpenSessionAsync(client, ticket, antiforgery, token);
        Assert.Equal(HttpStatusCode.NoContent, session.StatusCode);
        string cookie = ReadCookie(session, ".session=", secure: true);
        using HttpResponseMessage replay = await OpenSessionAsync(client, ticket, antiforgery, token);
        Assert.Equal(HttpStatusCode.Forbidden, replay.StatusCode);
        using HttpResponseMessage second =
            await OpenSessionAsync(client, anotherLaunch.Fragment[1..], antiforgery, token);
        Assert.Equal(HttpStatusCode.NoContent, second.StatusCode);

        using HttpResponseMessage home = await SendAsync(client, HttpMethod.Get, "/", cookie);
        home.EnsureSuccessStatusCode();
        Assert.Contains("Исправление кодировки", WebUtility.HtmlDecode(await home.Content.ReadAsStringAsync()));
        Assert.Contains("frame-ancestors 'none'", home.Headers.GetValues("Content-Security-Policy").Single());
        Assert.True(home.Headers.CacheControl?.NoStore);

        using HttpResponseMessage circuit = await SendAsync(client, HttpMethod.Post,
            "/_blazor/negotiate?negotiateVersion=1", cookie);
        circuit.EnsureSuccessStatusCode();
    }

    [Fact]
    public async Task Host_RejectsUnexpectedAuthorityAndServesLocalAssets()
    {
        await using LocalWebHost host = await StartHostAsync();
        using HttpClient client = CreateClient(host.Address);
        using var wrongHost = new HttpRequestMessage(HttpMethod.Get, "/launch");
        wrongHost.Headers.Host = $"127.0.0.1:{host.Address.Port}";
        using HttpResponseMessage denied = await client.SendAsync(wrongHost);
        Assert.Equal(HttpStatusCode.BadRequest, denied.StatusCode);

        using HttpResponseMessage css = await client.GetAsync("/_content/MudBlazor/MudBlazor.min.css");
        css.EnsureSuccessStatusCode();
        Assert.Equal("text/css", css.Content.Headers.ContentType?.MediaType);
        using HttpResponseMessage font = await client.GetAsync("/fonts/roboto-cyrillic.woff2");
        font.EnsureSuccessStatusCode();
        Assert.Equal("wOF2"u8.ToArray(), (await font.Content.ReadAsByteArrayAsync())[..4]);
    }

    private static Task<LocalWebHost> StartHostAsync()
    {
        string settings = Path.Combine(Path.GetTempPath(), $"RimLang-auth-{Guid.NewGuid():N}", "modkit.json");
        return LocalWebHost.StartAsync(configureServices: services => services.AddSingleton(new EncodingWorkspace(settings)));
    }

    private static HttpClient CreateClient(Uri address) => new(new SocketsHttpHandler
    {
        UseCookies = false,
        UseProxy = false,
        AllowAutoRedirect = false,
        ConnectCallback = async (context, cancellationToken) =>
        {
            var socket = new Socket(SocketType.Stream, ProtocolType.Tcp);
            try
            {
                await socket.ConnectAsync(IPAddress.Loopback, context.DnsEndPoint.Port, cancellationToken);
                return new NetworkStream(socket, ownsSocket: true);
            }
            catch
            {
                socket.Dispose();
                throw;
            }
        }
    })
    {
        BaseAddress = address
    };

    private static async Task<HttpResponseMessage> SendAsync(HttpClient client, HttpMethod method, string path,
        string? cookie = null, HttpContent? content = null, string? origin = null)
    {
        using var request = new HttpRequestMessage(method, path) { Content = content };
        if (method == HttpMethod.Post)
            request.Headers.TryAddWithoutValidation("Origin", origin ?? client.BaseAddress!.GetLeftPart(UriPartial.Authority));
        if (cookie is not null)
            request.Headers.TryAddWithoutValidation("Cookie", cookie);
        return await client.SendAsync(request);
    }

    private static Task<HttpResponseMessage> OpenSessionAsync(HttpClient client, string ticket,
        string cookie, string? token = null, string? origin = null)
    {
        var fields = new Dictionary<string, string> { ["ticket"] = ticket };
        if (token is not null)
            fields.Add("__RequestVerificationToken", token);
        return SendAsync(client, HttpMethod.Post, "/session", cookie, new FormUrlEncodedContent(fields), origin);
    }

    private static string ReadCookie(HttpResponseMessage response, string nameEnd, bool secure = false)
    {
        string header = Assert.Single(response.Headers.GetValues("Set-Cookie"), value => value.Contains(nameEnd));
        if (secure)
            Assert.Contains("secure", header, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("httponly", header, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("samesite=strict", header, StringComparison.OrdinalIgnoreCase);
        return header.Split(';', 2)[0];
    }
}
