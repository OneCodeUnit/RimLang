using RimLang.Core.ModFiles;
using System.Text;

namespace RimLang.Core.Declension;

public sealed class WordInfoRollbackException(string message, Exception innerException) : IOException(message, innerException);

/// <summary>
/// Файлы папки <c>Languages\{Язык}\WordInfo</c>: Case.txt, Plural.txt и Gender\*.txt.
/// Новые слова дописываются в конец, по блокам «// ТипDef».
/// </summary>
public static class WordInfoWriter
{
    public const string CaseFileName = "Case.txt";
    public const string PluralFileName = "Plural.txt";
    public const string GenderFolderName = "Gender";

    private const string Separator = "; ";

    private sealed record OpenFile(string Path, string Text, FileStream Stream, bool Created, long OriginalLength);

    /// <summary>
    /// Папка WordInfo, куда пишутся файлы: в модуле Common, если он есть, иначе в Languages в корне мода.
    /// </summary>
    public static string FindFolder(string modPath, string language)
    {
        string common = Path.Combine(modPath, "Common");
        string baseFolder = Directory.Exists(common) ? common : modPath;
        return Path.Combine(baseFolder, "Languages", language, "WordInfo");
    }

    /// <summary>
    /// Слова, которые уже есть в Case.txt (первое поле строки).
    /// </summary>
    public static IReadOnlySet<string> ReadDeclinedWords(string wordInfoPath)
    {
        var words = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        string casePath = Path.Combine(wordInfoPath, CaseFileName);
        if (!File.Exists(casePath))
            return words;

        foreach (string line in File.ReadLines(casePath))
        {
            string trimmed = line.Trim();
            if (trimmed.Length == 0 || trimmed.StartsWith("//", StringComparison.Ordinal))
                continue;

            string word = trimmed.Split(';')[0].Trim();
            if (word.Length > 0)
                words.Add(word);
        }

        return words;
    }

    /// <summary>
    /// Строка Case.txt: именительный и пять косвенных падежей.
    /// </summary>
    public static string FormatCaseLine(DeclinedWord word)
    {
        var forms = word.Forms!;
        return string.Join(Separator,
            word.Entry.Word, forms.Genitive, forms.Dative, forms.Accusative, forms.Instrumental, forms.Prepositional);
    }

    /// <summary>
    /// Дописывает слова в файлы. Слова без падежей (Морфер их не вернул) не пишутся никуда,
    /// чтобы при следующем запуске они попали в список снова.
    /// </summary>
    /// <returns>Сколько слов записано.</returns>
    public static int Append(string wordInfoPath, IReadOnlyList<DeclinedWord> words, Action<string>? validateFile = null)
    {
        List<DeclinedWord> declined = words.Where(word => word.Forms is not null).ToList();
        if (declined.Count == 0)
            return 0;

        var groups = declined.GroupBy(word => word.Entry.DefType).ToList();

        var blocks = new List<(string Path, string Text)>();
        void AddBlocks(string path, Func<DeclinedWord, bool> include, Func<DeclinedWord, string> format)
        {
            string text = FormatBlocks(groups, include, format);
            if (text.Length > 0)
                blocks.Add((path, text));
        }

        AddBlocks(Path.Combine(wordInfoPath, CaseFileName), _ => true, FormatCaseLine);

        AddBlocks(Path.Combine(wordInfoPath, PluralFileName),
            word => !string.IsNullOrEmpty(word.Forms!.Plural?.Nominative),
            word => word.Entry.Word + Separator + word.Forms!.Plural!.Nominative);

        foreach (Gender gender in Enum.GetValues<Gender>())
        {
            AddBlocks(Path.Combine(wordInfoPath, GenderFolderName, gender + ".txt"),
                word => word.Gender == gender, word => word.Entry.Word);
        }

        AppendAll(blocks, validateFile);
        return declined.Count;
    }

    private static string FormatBlocks(
        IEnumerable<IGrouping<string, DeclinedWord>> groups,
        Func<DeclinedWord, bool> include,
        Func<DeclinedWord, string> format)
    {
        var text = new StringBuilder();

        foreach (IGrouping<string, DeclinedWord> group in groups)
        {
            List<string> lines = group.Where(include).Select(format).ToList();
            if (lines.Count == 0)
                continue;

            text.Append("// ").Append(group.Key).Append("\r\n");
            foreach (string line in lines)
                text.Append(line).Append("\r\n");
            text.Append("\r\n");
        }

        return text.ToString();
    }

    private static void AppendAll(IReadOnlyList<(string Path, string Text)> blocks, Action<string>? validateFile)
    {
        var files = new List<OpenFile>(blocks.Count);
        try
        {
            // Сначала открываем весь набор для записи, удерживая дескрипторы до завершения или отката.
            foreach ((string path, string text) in blocks)
            {
                validateFile?.Invoke(path);
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                validateFile?.Invoke(path);
                bool created = !File.Exists(path);
                var stream = new FileStream(path, created ? FileMode.CreateNew : FileMode.Open,
                    FileAccess.ReadWrite, FileShare.None, bufferSize: 1);
                try
                {
                    files.Add(new OpenFile(path, text, stream, created, stream.Length));
                }
                catch
                {
                    stream.Dispose();
                    throw;
                }
            }

            foreach (OpenFile file in files)
            {
                validateFile?.Invoke(file.Path);
                FileStream stream = file.Stream;
                Encoding encoding = TranslationFileWriter.Utf8WithBom;
                bool needsNewLine = false;
                if (file.OriginalLength > 0)
                {
                    // Определяем кодировку по BOM и проверяем последний символ, а не последний байт.
                    using var reader = new StreamReader(stream, new UTF8Encoding(false, true),
                        detectEncodingFromByteOrderMarks: true, leaveOpen: true);
                    char[] buffer = new char[4096];
                    try
                    {
                        int count;
                        while ((count = reader.Read(buffer)) > 0)
                            needsNewLine = buffer[count - 1] != '\n';
                    }
                    catch (DecoderFallbackException error)
                    {
                        throw new IOException($"Не удалось определить кодировку файла WordInfo: {file.Path}", error);
                    }
                    encoding = reader.CurrentEncoding;
                }
                using (var writer = new StreamWriter(stream, encoding, leaveOpen: true))
                {
                    if (needsNewLine)
                        writer.Write("\r\n");
                    writer.Write(file.Text);
                }
                stream.Flush(flushToDisk: true);
            }
        }
        catch (Exception error)
        {
            var unrecovered = new List<string>();
            foreach (OpenFile file in Enumerable.Reverse(files))
            {
                try
                {
                    if (file.Stream.Length > file.OriginalLength)
                    {
                        file.Stream.SetLength(file.OriginalLength);
                        file.Stream.Flush(flushToDisk: true);
                    }
                    if (file.Created)
                    {
                        file.Stream.Dispose();
                        validateFile?.Invoke(file.Path);
                        File.Delete(file.Path);
                    }
                }
                catch (Exception rollbackError) when (rollbackError is IOException or UnauthorizedAccessException)
                {
                    unrecovered.Add(file.Path);
                }
            }
            if (unrecovered.Count > 0)
                throw new WordInfoRollbackException($"Не удалось восстановить исходное состояние WordInfo. Проверьте файлы: {string.Join(", ", unrecovered)}.", error);
            throw;
        }
        finally
        {
            foreach (OpenFile file in files)
                file.Stream.Dispose();
        }
    }
}
