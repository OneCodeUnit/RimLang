using RimLang.Core.Localization.Models;
using System.Xml.Linq;

namespace RimLang.Core.ModFiles;

/// <summary>
/// Читает файл перевода в список записей «ключ, текст, комментарий EN».
/// Файл не изменяется.
/// </summary>
public static class TranslationFileReader
{
    /// <summary>Префикс комментария с английским текстом: <c>&lt;!-- EN: text --&gt;</c>.</summary>
    public const string EnCommentPrefix = "EN:";

    private const string RootElementName = "LanguageData";

    /// <summary>
    /// Читает записи файла в порядке их следования.
    /// </summary>
    /// <param name="filePath">Полный путь к XML-файлу.</param>
    /// <exception cref="System.Xml.XmlException">XML в файле повреждён.</exception>
    /// <exception cref="InvalidDataException">Корневой элемент не LanguageData.</exception>
    public static LanguageFile Read(string filePath)
    {
        XDocument document = XDocument.Load(filePath);

        if (document.Root?.Name.LocalName != RootElementName)
            throw new InvalidDataException($"Корневой элемент файла должен быть {RootElementName}.");

        var file = new LanguageFile { FilePath = filePath };
        string? pendingComment = null;

        foreach (XNode node in document.Root.Nodes())
        {
            switch (node)
            {
                case XComment comment:
                    pendingComment = ExtractEnText(comment.Value);
                    break;

                case XElement element:
                    file.Entries.Add(new LanguageObject
                    {
                        Key = element.Name.LocalName,
                        Value = ReadValue(element),
                        Comment = pendingComment
                    });
                    pendingComment = null;
                    break;
            }
        }

        return file;
    }

    /// <summary>
    /// Возвращает английский текст из комментария вида " EN: text " или <c>null</c>, если это другой комментарий.
    /// </summary>
    public static string? ExtractEnText(string commentValue)
    {
        string trimmed = commentValue.Trim();

        return trimmed.StartsWith(EnCommentPrefix, StringComparison.Ordinal)
            ? trimmed[EnCommentPrefix.Length..].Trim()
            : null;
    }

    /// <summary>
    /// Текст элемента. Для списков (<c>&lt;li&gt;</c>) элементы списка соединяются переводом строки,
    /// чтобы строки не склеивались в одну.
    /// </summary>
    private static string ReadValue(XElement element) =>
        element.HasElements
            ? string.Join("\n", element.Elements().Select(child => child.Value))
            : element.Value;
}
