using RimLang.Core.Checks;
using RimLang.Core.Common;
using RimLang.Core.Models;
using RimLang.Core.Repositories;
using System.Xml.Linq;

namespace RimLang.Core.Parsers;

/// <summary>
/// Разбирает XML-файлы перевода и работает с базой данных тегов.
/// </summary>
public static class TranslationParser
{
    public static OperationResult ParseAndSaveToDatabase(string currentFile, TranslationRepository repository, string collectionName, bool rewrite)
    {
        string? tagType = Path.GetFileName(Path.GetDirectoryName(currentFile));
        if (string.IsNullOrEmpty(tagType))
            tagType = "Unknown";

        var tags = ParseXmlFile(currentFile, tagType);
        if (tags.Count == 0)
            return OperationResult.Fail("не найдено тегов или XML файл содержит ошибки");

        repository.SaveTags(tags, collectionName, rewrite);
        return OperationResult.Ok($"{tags.Count} тегов сохранено в базу данных.");
    }

    public static OperationResult ParseAndTranslateTags(string currentFile, TranslationRepository repository, string collectionName)
    {
        string? tagType = Path.GetFileName(Path.GetDirectoryName(currentFile));
        if (string.IsNullOrEmpty(tagType))
            tagType = "Unknown";

        OperationResult check = XmlErrorChecker.CheckXml(currentFile);
        if (!check.IsSuccess)
            return check;

        XDocument doc = XDocument.Load(currentFile);
        var nodes = doc.Root?.Nodes().ToList();
        if (nodes is null)
            return OperationResult.Fail("Файл пустой или содержит ошибки");

        int counter = 0;
        foreach (var node in nodes)
        {
            if (node is XElement element && !string.IsNullOrWhiteSpace(element.Value))
            {
                RimTag tag = new(element.Name.LocalName, element.Value, tagType);
                string result = repository.GetTag(tag, collectionName);
                if (!string.IsNullOrEmpty(result))
                {
                    element.Value = result;
                    counter++;
                }
            }
        }

        doc.Save(currentFile);
        return OperationResult.Ok($"Автоматически переведено {counter} тегов");
    }

    private static List<RimTag> ParseXmlFile(string currentFile, string tagType)
    {
        var rimTags = new List<RimTag>();

        OperationResult check = XmlErrorChecker.CheckXml(currentFile);
        if (!check.IsSuccess)
            return rimTags;

        XDocument doc = XDocument.Load(currentFile);
        string previousComment = string.Empty;

        var nodes = doc.Root?.Nodes().ToList();
        if (nodes is null) return rimTags;

        foreach (var node in nodes)
        {
            if (node is XComment comment)
            {
                previousComment = comment.ToString();
            }
            else if (node is XElement element && !string.IsNullOrWhiteSpace(element.Value))
            {
                if (previousComment.Length > 13) // минимальная длина "<!-- EN: x -->"
                {
                    string tagComment = previousComment[9..^4].Trim();
                    rimTags.Add(new RimTag(element.Name.LocalName, element.Value, tagComment, tagType));
                }
                previousComment = string.Empty;
            }
        }

        return rimTags;
    }
}
