using RimLang.Core.Models.Morpher;
using System.Globalization;
using System.Text.Json;

namespace RimLang.Core.Services;

/// <summary>
/// Реализация IMorpherService через HTTP-запросы к API ws3.morpher.ru.
/// </summary>
public class MorpherService : IMorpherService
{
    private readonly HttpClient _httpClient;

    public MorpherService(HttpClient httpClient)
    {
        _httpClient = httpClient;
    }

    public Task<int?> GetRequestLimitAsync() => GetRequestLimitAsync(CancellationToken.None);

    public async Task<int?> GetRequestLimitAsync(CancellationToken cancellationToken)
    {
        try
        {
            using var response = await _httpClient.GetAsync("https://ws3.morpher.ru/get-queries-left?format=json", cancellationToken);
            response.EnsureSuccessStatusCode();
            string limit = await response.Content.ReadAsStringAsync(cancellationToken);
            return Convert.ToInt32(limit, CultureInfo.InvariantCulture);
        }
        catch (Exception exception) when (!cancellationToken.IsCancellationRequested
            && exception is HttpRequestException or TaskCanceledException or FormatException)
        {
            return null;
        }
    }

    public async Task<WordForms?> GetWordFormsAsync(string word, CancellationToken cancellationToken = default)
    {
        try
        {
            string encodedWord = Uri.EscapeDataString(word);
            using var response = await _httpClient.GetAsync(
                $"https://ws3.morpher.ru/russian/declension?s={encodedWord}&format=json", cancellationToken);
            response.EnsureSuccessStatusCode();
            string text = await response.Content.ReadAsStringAsync(cancellationToken);
            return JsonSerializer.Deserialize<WordForms>(text);
        }
        catch (Exception exception) when (!cancellationToken.IsCancellationRequested
            && exception is HttpRequestException or TaskCanceledException or JsonException)
        {
            // Сетевая ошибка, тайм-аут или ответ не того формата: слово остаётся без падежей.
            return null;
        }
    }
}
