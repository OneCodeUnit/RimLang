using RimLang.Core.Models.Morpher;

namespace RimLang.Core.Services;

/// <summary>
/// Сервис для склонения слов через API Morpher.
/// </summary>
public interface IMorpherService
{
    /// <summary>Получает количество оставшихся запросов к API.</summary>
    Task<int?> GetRequestLimitAsync();

    Task<int?> GetRequestLimitAsync(CancellationToken cancellationToken) =>
        GetRequestLimitAsync().WaitAsync(cancellationToken);

    /// <summary>
    /// Получает все словоформы (склонения) для указанного слова или <c>null</c>, если сервис их не вернул.
    /// При отмене бросает <see cref="OperationCanceledException"/>.
    /// </summary>
    Task<WordForms?> GetWordFormsAsync(string word, CancellationToken cancellationToken = default);
}
