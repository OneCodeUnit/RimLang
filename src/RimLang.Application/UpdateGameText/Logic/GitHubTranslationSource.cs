using System.Net.Http.Json;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace RimLang.UpdateGameText.Logic;

public interface IGameTranslationSource
{
    Task<string> GetRevisionAsync(string repository, CancellationToken cancellationToken);
    Task DownloadAsync(string repository, string revision, Stream destination, CancellationToken cancellationToken);
}

public sealed class GitHubTranslationSource(HttpClient client) : IGameTranslationSource
{
    private const long MaxDownloadBytes = 512L * 1024 * 1024;

    internal static bool IsRepositoryName(string repository) =>
        Regex.IsMatch(repository, @"\A[A-Za-z0-9-]{1,39}/[A-Za-z0-9_.-]{1,100}\z") &&
        !repository.EndsWith("/.", StringComparison.Ordinal) && !repository.EndsWith("/..", StringComparison.Ordinal);

    internal static bool IsRevision(string? revision) =>
        revision is { Length: 40 } && revision.All(Uri.IsHexDigit);

    public async Task<string> GetRevisionAsync(string repository, CancellationToken cancellationToken)
    {
        using JsonDocument commits = await client.GetFromJsonAsync<JsonDocument>(
            $"{RepositoryUrl(repository)}/commits?per_page=1", cancellationToken)
            ?? throw new InvalidDataException("GitHub вернул пустой ответ.");
        JsonElement root = commits.RootElement;
        if (root.ValueKind == JsonValueKind.Array && root.GetArrayLength() > 0 &&
            root[0].ValueKind == JsonValueKind.Object && root[0].TryGetProperty("sha", out JsonElement sha) &&
            sha.ValueKind == JsonValueKind.String && sha.GetString() is { } revision && IsRevision(revision))
            return revision;

        throw new InvalidDataException("GitHub не вернул SHA последней ревизии.");
    }

    public async Task DownloadAsync(string repository, string revision, Stream destination, CancellationToken cancellationToken)
    {
        if (!IsRevision(revision))
            throw new ArgumentException("Некорректный SHA ревизии.", nameof(revision));

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(client.Timeout);
        using HttpResponseMessage response = await client.GetAsync($"{RepositoryUrl(repository)}/zipball/{revision}",
            HttpCompletionOption.ResponseHeadersRead, timeout.Token);
        response.EnsureSuccessStatusCode();
        await using Stream source = await response.Content.ReadAsStreamAsync(timeout.Token);
        byte[] buffer = new byte[81920];
        long totalBytes = 0;
        int read;
        while ((read = await source.ReadAsync(buffer, timeout.Token)) > 0)
        {
            totalBytes += read;
            if (totalBytes > MaxDownloadBytes)
                throw new InvalidDataException("Архив перевода превышает 512 МиБ.");
            await destination.WriteAsync(buffer.AsMemory(0, read), timeout.Token);
        }
    }

    private static string RepositoryUrl(string repository) => IsRepositoryName(repository)
        ? $"https://api.github.com/repos/{repository}"
        : throw new ArgumentException("Укажите репозиторий в формате владелец/репозиторий.", nameof(repository));
}
