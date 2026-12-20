using RimLang.Core.Models.Morpher;
using System.Globalization;
using System.Text.Json;

namespace RimLang.Core.Services;

/// <summary>
/// Реализация IMorpherService через HTTP-запросы к API ws3.morpher.ru.
/// </summary>
public class MorpherService : IMorpherService
{
    private const int NumeralNotSupported = 495;
    private const int NoRussianWords = 496;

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
            if ((int)response.StatusCode is NumeralNotSupported or NoRussianWords)
                return null;

            response.EnsureSuccessStatusCode();
            string text = await response.Content.ReadAsStringAsync(cancellationToken);
            return JsonSerializer.Deserialize<WordForms>(text);
        }
        catch (HttpRequestException error)
        {
            string message = (int?)error.StatusCode switch
            {
                402 or 429 => "Морфер отклонил запрос из-за ограничения числа запросов.",
                int status => $"Морфер вернул ошибку HTTP {status}.",
                _ => "Не удалось связаться с Морфером."
            };
            throw new HttpRequestException(message, error, error.StatusCode);
        }
        catch (OperationCanceledException error) when (!cancellationToken.IsCancellationRequested)
        {
            throw new TimeoutException("Морфер не ответил вовремя.", error);
        }
        catch (JsonException error)
        {
            throw new InvalidDataException("Морфер вернул ответ в неожиданном формате.", error);
        }
    }
}
