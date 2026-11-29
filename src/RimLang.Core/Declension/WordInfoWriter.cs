using RimLang.Core.ModFiles;
using System.Text;

namespace RimLang.Core.Declension;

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

        AppendBlocks(Path.Combine(wordInfoPath, CaseFileName), groups, _ => true, FormatCaseLine, validateFile);

        AppendBlocks(Path.Combine(wordInfoPath, PluralFileName), groups,
            word => !string.IsNullOrEmpty(word.Forms!.Plural?.Nominative),
            word => word.Entry.Word + Separator + word.Forms!.Plural!.Nominative, validateFile);

        foreach (Gender gender in Enum.GetValues<Gender>())
        {
            AppendBlocks(Path.Combine(wordInfoPath, GenderFolderName, gender + ".txt"), groups,
                word => word.Gender == gender,
                word => word.Entry.Word, validateFile);
        }

        return declined.Count;
    }

    private static void AppendBlocks(
        string filePath,
        IEnumerable<IGrouping<string, DeclinedWord>> groups,
        Func<DeclinedWord, bool> include,
        Func<DeclinedWord, string> format,
        Action<string>? validateFile)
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

        if (text.Length == 0)
            return;

        validateFile?.Invoke(filePath);
        Directory.CreateDirectory(Path.GetDirectoryName(filePath)!);
        validateFile?.Invoke(filePath);

        // Если файл кончается не переводом строки, новый блок начнётся с новой строки.
        if (File.Exists(filePath) && new FileInfo(filePath).Length > 0 && !EndsWithNewLine(filePath))
            text.Insert(0, "\r\n");

        // Преамбула (BOM) пишется только в новый файл: к существующему дописывается текст без неё.
        File.AppendAllText(filePath, text.ToString(), TranslationFileWriter.Utf8WithBom);
    }

    private static bool EndsWithNewLine(string filePath)
    {
        using FileStream stream = File.OpenRead(filePath);
        stream.Seek(-1, SeekOrigin.End);
        return stream.ReadByte() == '\n';
    }
}
