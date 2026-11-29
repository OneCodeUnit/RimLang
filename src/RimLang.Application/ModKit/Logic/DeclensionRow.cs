using RimLang.Core.Declension;
using RimLang.Core.Models.Morpher;
using System.Collections.Generic;
using System.Linq;

namespace RimLang.ModKit.Logic;

/// <summary>
/// Строка таблицы склонений.
/// </summary>
/// <param name="Word">Слово или словосочетание.</param>
/// <param name="DefType">Тип Def.</param>
/// <param name="GenderText">Род словами.</param>
/// <param name="FormsText">Косвенные падежи через «; » или пояснение, почему их нет.</param>
/// <param name="Failed">Морфер не вернул падежи.</param>
public sealed record DeclensionRow(string Word, string DefType, string GenderText, string FormsText, bool Failed);

/// <summary>
/// Строки таблицы склонений до и после запроса к Морферу.
/// </summary>
public static class DeclensionRows
{
    public const string NotRequestedText = "будут получены при создании";
    public const string FailedText = "Морфер не вернул падежи: слово не записано";

    public static string GenderText(Gender gender) => gender switch
    {
        Gender.Male => "мужской",
        Gender.Female => "женский",
        Gender.Neuter => "средний",
        Gender.Plural => "множественное",
        _ => "не определён"
    };

    /// <summary>Собранные слова: род уже известен, падежей ещё нет.</summary>
    public static IReadOnlyList<DeclensionRow> FromCollected(IEnumerable<WordEntry> words) => words
        .Select(word => new DeclensionRow(
            word.Word, word.DefType, GenderText(GenderGuesser.Guess(word.Word)), NotRequestedText, Failed: false))
        .ToList();

    /// <summary>Слова после запроса к Морферу.</summary>
    public static IReadOnlyList<DeclensionRow> FromDeclined(IEnumerable<DeclinedWord> words) => words
        .Select(word => new DeclensionRow(
            word.Entry.Word,
            word.Entry.DefType,
            GenderText(word.Gender),
            word.Forms is null ? FailedText : FormsText(word.Forms),
            Failed: word.Forms is null))
        .ToList();

    private static string FormsText(WordForms forms) =>
        string.Join("; ", forms.Genitive, forms.Dative, forms.Accusative, forms.Instrumental, forms.Prepositional);
}
