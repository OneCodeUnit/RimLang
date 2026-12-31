using RimLang.Core.Models.GitHub;
using System.Text.Json;

namespace RimLang.Core.Services;

/// <summary>
/// Реализация IGitHubService через HttpClient.
/// </summary>
public class GitHubService : IGitHubService
{
    private readonly HttpClient _httpClient;

    public GitHubService(HttpClient httpClient)
    {
        _httpClient = httpClient;
    }

    public async Task<Root?> GetLatestReleaseAsync()
    {
        try
        {
            var response = await _httpClient.GetAsync("https://api.github.com/repos/OneCodeUnit/RimLangKit/releases/latest");
            response.EnsureSuccessStatusCode();
            string text = await response.Content.ReadAsStringAsync();
            return JsonSerializer.Deserialize<Root>(text);
        }
        catch
        {
            return null;
        }
    }

    public async Task<Root?> GetLatestCommitAsync(string repo)
    {
        try
        {
            var response = await _httpClient.GetAsync($"https://api.github.com/repos/{repo}/commits/master");
            response.EnsureSuccessStatusCode();
            string text = await response.Content.ReadAsStringAsync();
            return JsonSerializer.Deserialize<Root>(text);
        }
        catch
        {
            return null;
        }
    }

    public async Task<Stream?> GetArchiveAsync(string repo, string branch = "master")
    {
        try
        {
            return await _httpClient.GetStreamAsync($"https://github.com/{repo}/archive/refs/heads/{branch}.zip");
        }
        catch
        {
            return null;
        }
    }
}