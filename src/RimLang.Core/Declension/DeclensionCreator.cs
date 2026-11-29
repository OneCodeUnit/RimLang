using RimLang.Core.Models.Morpher;
using RimLang.Core.Processing;
using RimLang.Core.Services;

namespace RimLang.Core.Declension;

/// <summary>
/// Слово с падежами и родом.
/// </summary>
/// <param name="Entry">Слово и тип Def.</param>
/// <param name="Gender">Род по окончанию.</param>
/// <param name="Forms">Падежи от Морфера или <c>null</c>, если сервис их не вернул.</param>
public sealed record DeclinedWord(WordEntry Entry, Gender Gender, WordForms? Forms);

/// <summary>
/// Получает падежи через Морфер. Запросы идут по одному: у сервиса дневной лимит, и параллельность ему не нужна.
/// </summary>
public sealed class DeclensionCreator(IMorpherService morpherService)
{
    /// <summary>
    /// Склоняет слова по очереди. При отмене не бросает исключение, а возвращает уже полученное:
    /// запросы из дневного лимита потрачены, и результат стоит сохранить.
    /// </summary>
    public async Task<IReadOnlyList<DeclinedWord>> DeclineAsync(
        IReadOnlyList<WordEntry> words,
        IProgress<BatchProgress>? progress,
        CancellationToken cancellationToken,
        Action<DeclinedWord>? received = null)
    {
        var declined = new List<DeclinedWord>(words.Count);

        foreach (WordEntry entry in words)
        {
            if (cancellationToken.IsCancellationRequested)
                break;

            WordForms? forms;
            try
            {
                forms = await morpherService.GetWordFormsAsync(entry.Word, cancellationToken);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                break;
            }

            var word = new DeclinedWord(entry, GenderGuesser.Guess(entry.Word), forms);
            declined.Add(word);
            received?.Invoke(word);
            progress?.Report(new BatchProgress(declined.Count, words.Count));
        }

        return declined;
    }
}
