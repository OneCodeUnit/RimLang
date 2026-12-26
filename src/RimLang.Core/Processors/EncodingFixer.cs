using RimLang.Core.Common;
using RimLang.Core.ModFiles;
using RimLang.Core.Processing;
using System.Text;
using System.Text.RegularExpressions;

namespace RimLang.Core.Processors;

/// <summary>
/// Приводит файл к единому виду: UTF-8 с BOM, переносы строк CRLF, табуляция заменена двумя пробелами,
/// в декларации XML указано encoding="utf-8".
/// Кодировка без BOM определяется так: если байты читаются как UTF-8 — это UTF-8, иначе Windows-1251.
/// </summary>
public partial class EncodingFixer : IFileProcessor
{
    private static readonly Encoding StrictUtf8 = new UTF8Encoding(
        encoderShouldEmitUTF8Identifier: false,
        throwOnInvalidBytes: true);

    private static readonly Encoding StrictUtf16 = new UnicodeEncoding(false, true, throwOnInvalidBytes: true);
    private static readonly Encoding StrictUtf16Be = new UnicodeEncoding(true, true, throwOnInvalidBytes: true);
    private static readonly Encoding Windows1251 = GetWindows1251();

    /// <summary>
    /// true — только показать, что изменится, ничего не записывая.
    /// </summary>
    public bool PreviewOnly { get; init; }

    public FileResult Process(string filePath) => Process(filePath, validateFile: null);

    public FileResult Process(string filePath, Action<string>? validateFile)
    {
        byte[] bytes;
        try
        {
            if (validateFile is null)
            {
                bytes = File.ReadAllBytes(filePath);
            }
            else
            {
                validateFile(filePath);
                using var source = File.OpenRead(filePath);
                validateFile(filePath);
                using var buffer = new MemoryStream();
                source.CopyTo(buffer);
                bytes = buffer.ToArray();
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return FileResult.Failed(filePath, $"Не удалось прочитать файл: {exception.Message}");
        }

        // BOM UTF-32 LE начинается с тех же двух байтов, что и BOM UTF-16 LE.
        if (bytes.AsSpan().StartsWith(Encoding.UTF32.Preamble) || bytes is [0x00, 0x00, 0xFE, 0xFF, ..])
            return FileResult.Failed(filePath, "Кодировка UTF-32 не поддерживается. Файл оставлен без изменений.");

        string text, encodingName;
        try
        {
            (text, encodingName) = Decode(bytes);
        }
        catch (DecoderFallbackException)
        {
            return FileResult.Failed(filePath, "Содержимое файла не соответствует кодировке, указанной в BOM.");
        }
        var changes = new List<string>();

        if (encodingName != "UTF-8 BOM")
            changes.Add($"{encodingName} → UTF-8 BOM");

        string fixedText = TranslationFileWriter.NormalizeLineEndings(text);
        if (fixedText != text)
            changes.Add("переносы строк → CRLF");

        int linesWithTabs = fixedText.Split("\r\n").Count(line => line.Contains('\t'));
        if (linesWithTabs > 0)
        {
            fixedText = fixedText.Replace("\t", "  ");
            changes.Add($"табуляция в строках: {linesWithTabs}");
        }

        string withDeclaration = FixDeclarationEncoding(fixedText);
        if (withDeclaration != fixedText)
        {
            fixedText = withDeclaration;
            changes.Add("encoding в декларации → utf-8");
        }

        if (changes.Count == 0)
            return FileResult.Unchanged(filePath, "Без изменений");

        string message = string.Join("; ", changes);
        if (encodingName == "Windows-1251")
            message += ". Проверьте русский текст: кодировка определена по догадке";

        if (PreviewOnly)
            return FileResult.Changed(filePath, message);

        try
        {
            if (validateFile is null)
            {
                File.WriteAllText(filePath, fixedText, TranslationFileWriter.Utf8WithBom);
            }
            else
            {
                AtomicTextFile.Write(filePath, replace: true, validateFile, writer => writer.Write(fixedText));
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return FileResult.Failed(filePath, $"Не удалось сохранить файл: {exception.Message}");
        }

        return FileResult.Changed(filePath, message);
    }

    /// <summary>
    /// Определяет кодировку и возвращает текст без BOM вместе с понятным названием кодировки.
    /// </summary>
    private static (string Text, string EncodingName) Decode(byte[] bytes)
    {
        if (bytes.AsSpan().StartsWith(Encoding.UTF8.Preamble))
            return (StrictUtf8.GetString(bytes, 3, bytes.Length - 3), "UTF-8 BOM");

        if (bytes.AsSpan().StartsWith(Encoding.Unicode.Preamble))
            return (StrictUtf16.GetString(bytes, 2, bytes.Length - 2), "UTF-16");

        if (bytes.AsSpan().StartsWith(Encoding.BigEndianUnicode.Preamble))
            return (StrictUtf16Be.GetString(bytes, 2, bytes.Length - 2), "UTF-16 BE");

        try
        {
            return (StrictUtf8.GetString(bytes), "UTF-8 без BOM");
        }
        catch (DecoderFallbackException)
        {
            // Не UTF-8. Для русских переводов почти всегда это Windows-1251.
            return (Windows1251.GetString(bytes), "Windows-1251");
        }
    }

    /// <summary>
    /// Меняет значение encoding в декларации XML на utf-8. Если декларации нет, текст не меняется.
    /// </summary>
    private static string FixDeclarationEncoding(string text) =>
        DeclarationEncodingRegex().Replace(text, "${start}utf-8${end}", count: 1);

    private static Encoding GetWindows1251()
    {
        // В .NET кодовые страницы Windows доступны только после регистрации провайдера.
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        return Encoding.GetEncoding(1251);
    }

    // encoding="..." внутри <?xml ... ?> в начале файла; значение utf-8 в любом регистре не трогаем.
    [GeneratedRegex("""^(?<start>\s*<\?xml[^>]*?encoding\s*=\s*["'])(?!utf-8["'])[^"']*(?<end>["'])""",
        RegexOptions.IgnoreCase)]
    private static partial Regex DeclarationEncodingRegex();
}
