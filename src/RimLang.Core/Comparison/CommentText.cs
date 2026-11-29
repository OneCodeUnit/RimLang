using System.Text.RegularExpressions;

namespace RimLang.Core.Comparison;

/// <summary>
/// Текст комментария EN для сравнения: пробелы и переносы строк сжимаются в один пробел.
/// У списков (<c>&lt;li&gt;</c>) они зависят от отступов в файле, а не от текста.
/// </summary>
public static partial class CommentText
{
    public static string? Normalize(string? text) => text is null ? null : WhitespaceRegex().Replace(text, " ").Trim();

    [GeneratedRegex(@"\s+")]
    private static partial Regex WhitespaceRegex();
}
