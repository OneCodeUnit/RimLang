using RimLang.Core.Checks;
using RimLang.Core.Common;
using RimLang.Core.ModFiles;
using RimLang.Core.Processing;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;

namespace RimLang.Core.Processors;

/// <summary>
/// Вставляет перед каждым тегом комментарий <c>&lt;!-- EN: текст --&gt;</c> с текстом самого тега.
/// Запускается на ещё не переведённых файлах, чтобы английский оригинал остался рядом с переводом.
/// Пропускает теги, у которых EN-комментарий уже есть, и теги с кириллицей: русского текста в комментарии быть не должно.
/// Прочие комментарии не затрагиваются.
/// </summary>
public partial class CommentInserter : IFileProcessor
{
    public FileResult Process(string filePath) => Process(filePath, validateFile: null);

    public FileResult Process(string filePath, Action<string>? validateFile)
    {
        XDocument document;
        try
        {
            validateFile?.Invoke(filePath);
            document = XDocument.Load(filePath, LoadOptions.PreserveWhitespace);
        }
        catch (Exception exception) when (exception is XmlException or IOException or UnauthorizedAccessException)
        {
            return FileResult.Failed(filePath, $"Не удалось загрузить файл: {exception.Message}");
        }

        OperationResult structure = XmlErrorChecker.Check(document);
        if (!structure.IsSuccess)
            return FileResult.Failed(filePath, structure.Message);

        int added = 0;
        int skippedRussian = 0;

        foreach (XElement element in document.Root!.Elements().ToList())
        {
            if (HasEnComment(element))
                continue;

            if (ContainsCyrillic(element.Value))
            {
                skippedRussian++;
                continue;
            }

            InsertComment(element);
            added++;
        }

        if (added == 0)
        {
            string reason = skippedRussian > 0
                ? $"Пропущено тегов с русским текстом: {skippedRussian}"
                : "Комментарии уже есть у всех тегов";
            return FileResult.Unchanged(filePath, reason);
        }

        try
        {
            TranslationFileWriter.Save(document, filePath, validateFile);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return FileResult.Failed(filePath, $"Не удалось сохранить файл: {exception.Message}");
        }

        string message = $"Добавлено комментариев: {added}";
        if (skippedRussian > 0)
            message += $", пропущено тегов с русским текстом: {skippedRussian}";

        return FileResult.Changed(filePath, message);
    }

    /// <summary>
    /// Проверяет, есть ли перед элементом EN-комментарий (пробелы и переносы между ними не считаются).
    /// </summary>
    private static bool HasEnComment(XElement element)
    {
        XNode? previous = element.PreviousNode;

        while (previous is XText text && string.IsNullOrWhiteSpace(text.Value))
            previous = previous.PreviousNode;

        return previous is XComment comment && TranslationFileReader.ExtractEnText(comment.Value) is not null;
    }

    private static bool ContainsCyrillic(string text) => CyrillicRegex().IsMatch(text);

    /// <summary>
    /// Вставляет комментарий над элементом с тем же отступом, что у самого элемента.
    /// </summary>
    private static void InsertComment(XElement element)
    {
        // Пробельный текст перед элементом, например "\n  " или "\n\n  " (с пустой строкой).
        // Пустые строки остаются над комментарием, а между комментарием и элементом — только перенос и отступ.
        string whitespaceBefore = element.PreviousNode is XText text && string.IsNullOrWhiteSpace(text.Value)
            ? text.Value
            : string.Empty;
        string lineBreak = GetLineBreakWithIndent(whitespaceBefore);

        element.AddBeforeSelf(new XComment(BuildCommentText(element, lineBreak)));
        if (lineBreak.Length > 0)
            element.AddBeforeSelf(new XText(lineBreak));
    }

    /// <summary>
    /// Оставляет от пробельного текста последний перенос строки и отступ: "\n\n    " → "\n    ".
    /// Если переноса нет, возвращает текст как есть.
    /// </summary>
    private static string GetLineBreakWithIndent(string whitespace)
    {
        int lastLineBreak = whitespace.LastIndexOf('\n');
        return lastLineBreak < 0 ? whitespace : whitespace[lastLineBreak..];
    }

    /// <summary>
    /// Текст комментария. Обычный тег: " EN: текст ". Список: каждый &lt;li&gt; на своей строке,
    /// как в официальных переводах RimWorld.
    /// </summary>
    private static string BuildCommentText(XElement element, string lineBreak)
    {
        if (!element.HasElements)
            return $" {TranslationFileReader.EnCommentPrefix} {MakeCommentSafe(element.Value)} ";

        string lineStart = lineBreak.Length > 0 ? lineBreak : "\n";
        IEnumerable<string> items = element.Elements()
            .Select(item => lineStart + "  " + MakeCommentSafe(item.ToString(SaveOptions.DisableFormatting)));

        return $" {TranslationFileReader.EnCommentPrefix}{string.Concat(items)}{lineStart}";
    }

    /// <summary>
    /// XML запрещает "--" внутри комментария и "-" в его конце. Разделяем дефисы пробелом.
    /// </summary>
    private static string MakeCommentSafe(string text)
    {
        string safe = text;
        while (safe.Contains("--", StringComparison.Ordinal))
            safe = safe.Replace("--", "- -", StringComparison.Ordinal);

        return safe.EndsWith('-') ? safe + " " : safe;
    }

    [GeneratedRegex(@"\p{IsCyrillic}")]
    private static partial Regex CyrillicRegex();
}
