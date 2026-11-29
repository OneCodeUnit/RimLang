using RimLang.Core.Checks;
using RimLang.Core.Common;
using RimLang.Core.Processing;
using System.Xml;
using System.Xml.Linq;

namespace RimLang.Core.Processors;

/// <summary>
/// Проверяет, что игра сможет прочитать файл перевода: XML не повреждён, корень — LanguageData с записями,
/// декларация XML на месте. Файл не изменяется.
/// Результат: <see cref="FileStatus.Unchanged"/> — файл в порядке, <see cref="FileStatus.Failed"/> — найдена проблема.
/// </summary>
public class StructureChecker : IFileProcessor
{
    /// <summary>
    /// Проверять ли наличие декларации <c>&lt;?xml version="1.0" encoding="utf-8"?&gt;</c>. По умолчанию да.
    /// </summary>
    public bool CheckDeclaration { get; init; } = true;

    public FileResult Process(string filePath)
    {
        XDocument document;
        try
        {
            document = XDocument.Load(filePath, LoadOptions.PreserveWhitespace | LoadOptions.SetLineInfo);
        }
        catch (XmlException exception)
        {
            return FileResult.Failed(filePath, $"Битый XML, строка {exception.LineNumber}: {exception.Message}");
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return FileResult.Failed(filePath, $"Не удалось прочитать файл: {exception.Message}");
        }

        OperationResult structure = XmlErrorChecker.Check(document);
        if (!structure.IsSuccess)
            return FileResult.Failed(filePath, structure.Message);

        if (CheckDeclaration)
        {
            if (document.Declaration is null)
                return FileResult.Failed(filePath, "Нет декларации <?xml version=\"1.0\" encoding=\"utf-8\"?>");

            if (!IsValidDeclaration(document.Declaration))
                return FileResult.Failed(filePath,
                    $"Неверная декларация: version=\"{document.Declaration.Version}\" encoding=\"{document.Declaration.Encoding}\"");
        }

        return FileResult.Unchanged(filePath, "Ошибок нет");
    }

    private static bool IsValidDeclaration(XDeclaration declaration) =>
        string.Equals(declaration.Version, "1.0", StringComparison.OrdinalIgnoreCase) &&
        string.Equals(declaration.Encoding, "utf-8", StringComparison.OrdinalIgnoreCase);
}
