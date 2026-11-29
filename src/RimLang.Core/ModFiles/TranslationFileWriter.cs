using RimLang.Core.Common;
using System.Text;
using System.Xml.Linq;

namespace RimLang.Core.ModFiles;

/// <summary>
/// Сохраняет XML-файл перевода в едином формате: UTF-8 с BOM, переносы строк CRLF,
/// декларация <c>&lt;?xml version="1.0" encoding="utf-8"?&gt;</c>.
/// Отступы и пустые строки внутри файла не меняются.
/// </summary>
public static class TranslationFileWriter
{
    /// <summary>Кодировка файлов перевода: UTF-8 с BOM.</summary>
    public static readonly UTF8Encoding Utf8WithBom = new(encoderShouldEmitUTF8Identifier: true);

    private const string Declaration = """<?xml version="1.0" encoding="utf-8"?>""";

    /// <summary>
    /// Записывает документ в файл. Документ нужно загружать с <see cref="LoadOptions.PreserveWhitespace"/>,
    /// иначе исчезнут отступы.
    /// </summary>
    public static void Save(XDocument document, string filePath, Action<string>? validateFile = null)
    {
        // Узлы верхнего уровня (корень и редкие комментарии вне него) — каждый с новой строки.
        // Пробелы между ними пропускаем, чтобы не копились пустые строки.
        // DisableFormatting сохраняет пробелы и переносы внутри корня такими, какими они были в файле.
        IEnumerable<string> nodes = document.Nodes()
            .Where(node => node is not XText)
            .Select(node => node.ToString(SaveOptions.DisableFormatting));
        string text = Declaration + "\n" + string.Join("\n", nodes) + "\n";

        string normalized = NormalizeLineEndings(text);
        if (validateFile is null)
            File.WriteAllText(filePath, normalized, Utf8WithBom);
        else
            AtomicTextFile.Write(filePath, replace: true, validateFile, writer => writer.Write(normalized));
    }

    /// <summary>Приводит все переносы строк (CRLF, CR, LF) к CRLF.</summary>
    public static string NormalizeLineEndings(string text) =>
        text.Replace("\r\n", "\n").Replace("\r", "\n").Replace("\n", "\r\n");
}
