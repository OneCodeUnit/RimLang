using RimLang.Core.Common;
using System.Xml.Linq;

namespace RimLang.Core.Checks;

public static class XmlErrorChecker
{
    /// <summary>
    /// Загружает файл и проверяет XML-структуру.
    /// </summary>
    public static OperationResult CheckXml(string filePath)
    {
        XDocument xDoc;
        try
        {
            xDoc = XDocument.Load(filePath, LoadOptions.PreserveWhitespace);
        }
        catch (Exception ex)
        {
            return OperationResult.Fail($"Не удалось загрузить файл: {ex.Message}");
        }

        return Check(xDoc);
    }

    /// <summary>
    /// Проверяет структуру уже загруженного документа.
    /// Используется когда документ уже был загружен вызывающей стороной.
    /// </summary>
    public static OperationResult Check(XDocument xDoc)
    {
        XElement? root = xDoc.Element("LanguageData");
        if (root is null)
            return OperationResult.Fail("Не удалось найти корневой элемент 'LanguageData'");

        if (!root.Elements().Any())
            return OperationResult.Fail("Корневой элемент 'LanguageData' не содержит дочерних элементов.");

        return OperationResult.Ok();
    }
}