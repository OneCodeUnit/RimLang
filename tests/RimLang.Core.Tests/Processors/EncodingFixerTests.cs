using RimLang.Core.Processing;
using RimLang.Core.Processors;
using RimLang.Core.Tests.Helpers;
using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace RimLang.Core.Tests.Processors;

public class EncodingFixerTests
{
    private static readonly byte[] Utf8Bom = [0xEF, 0xBB, 0xBF];

    [Fact]
    public void Process_SavesFileAsUtf8WithBom()
    {
        using var dir = new TempDirectory();
        string file = dir.WriteFile("a.xml", "<LanguageData>текст</LanguageData>");

        FileResult result = new EncodingFixer().Process(file);

        Assert.Equal(FileStatus.Changed, result.Status);
        Assert.Contains("UTF-8 без BOM → UTF-8 BOM", result.Message);
        byte[] bytes = File.ReadAllBytes(file);
        Assert.Equal(Utf8Bom, bytes.Take(3).ToArray());
        Assert.Contains("текст", Encoding.UTF8.GetString(bytes));
    }

    [Fact]
    public void Process_ReplacesTabsWithTwoSpaces()
    {
        using var dir = new TempDirectory();
        string file = dir.WriteFile("a.xml", "<LanguageData>\r\n\t<A>1</A>\r\n</LanguageData>");

        FileResult result = new EncodingFixer().Process(file);

        Assert.Contains("табуляция в строках: 1", result.Message);
        Assert.DoesNotContain('\t', File.ReadAllText(file));
        Assert.Contains("\r\n  <A>", File.ReadAllText(file));
    }

    [Theory]
    [InlineData("a\nb")]
    [InlineData("a\rb")]
    [InlineData("a\r\nb")]
    public void Process_NormalizesAllLineEndingsToCrlf(string source)
    {
        using var dir = new TempDirectory();
        string file = dir.WriteFile("a.txt", source);

        new EncodingFixer().Process(file);

        Assert.Equal("a\r\nb", File.ReadAllText(file));
    }

    [Fact]
    public void Process_Windows1251WithoutBom_IsConvertedWithoutLosingText()
    {
        // Раньше такой файл читался как UTF-8, и русские буквы превращались в «�».
        using var dir = new TempDirectory();
        string file = Path.Combine(dir.Path, "cp1251.xml");
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        File.WriteAllBytes(file, Encoding.GetEncoding(1251).GetBytes("<LanguageData><A>космоогонь</A></LanguageData>"));

        FileResult result = new EncodingFixer().Process(file);

        Assert.Equal(FileStatus.Changed, result.Status);
        Assert.Contains("Windows-1251", result.Message);
        Assert.Contains("космоогонь", File.ReadAllText(file, Encoding.UTF8));
    }

    [Fact]
    public void Process_FixesEncodingInDeclaration()
    {
        using var dir = new TempDirectory();
        string file = dir.WriteFile("a.xml", "<?xml version=\"1.0\" encoding=\"windows-1251\"?>\r\n<LanguageData />");

        new EncodingFixer().Process(file);

        Assert.StartsWith("<?xml version=\"1.0\" encoding=\"utf-8\"?>", File.ReadAllText(file));
    }

    [Fact]
    public void Process_AlreadyNormalizedFile_IsUnchangedAndNotRewritten()
    {
        using var dir = new TempDirectory();
        string file = Path.Combine(dir.Path, "ok.xml");
        byte[] content = [.. Utf8Bom, .. Encoding.UTF8.GetBytes("<?xml version=\"1.0\" encoding=\"UTF-8\"?>\r\n<LanguageData />")];
        File.WriteAllBytes(file, content);

        FileResult result = new EncodingFixer().Process(file);

        Assert.Equal(FileStatus.Unchanged, result.Status);
        Assert.Equal(content, File.ReadAllBytes(file));
    }

    [Fact]
    public void Process_PreviewOnly_ReportsChangesButDoesNotWrite()
    {
        using var dir = new TempDirectory();
        string file = dir.WriteFile("a.xml", "<LanguageData>\n\t<A>1</A>\n</LanguageData>");
        byte[] before = File.ReadAllBytes(file);

        FileResult result = new EncodingFixer { PreviewOnly = true }.Process(file);

        Assert.Equal(FileStatus.Changed, result.Status);
        Assert.Contains("CRLF", result.Message);
        Assert.Equal(before, File.ReadAllBytes(file));
    }

    [Theory]
    [InlineData("FFFE00003C000000780000002F0000003E000000")]
    [InlineData("0000FEFF0000003C000000780000002F0000003E")]
    [InlineData("EFBBBF3C783EFF3C2F783E0A")]
    [InlineData("EFBBBFFF")]
    [InlineData("FFFE3C0078")]
    [InlineData("FEFF003C00")]
    public void Process_UnsupportedOrDamagedBomFile_FailsWithoutWriting(string hex)
    {
        using var dir = new TempDirectory();
        string file = Path.Combine(dir.Path, "bad.xml");
        byte[] bytes = Convert.FromHexString(hex);
        File.WriteAllBytes(file, bytes);

        foreach (bool preview in new[] { true, false })
        {
            var fixer = new EncodingFixer { PreviewOnly = preview };
            FileResult result = fixer.Process(file, _ => { });
            Assert.Equal(FileStatus.Failed, result.Status);
            Assert.Equal(bytes, File.ReadAllBytes(file));
        }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Process_ContinuesWithValidUtf16AfterDamagedFile(bool bigEndian)
    {
        using var dir = new TempDirectory();
        string bad = Path.Combine(dir.Path, "bad.xml");
        File.WriteAllBytes(bad, [.. Utf8Bom, 0xFF]);
        string good = Path.Combine(dir.Path, "good.xml");
        File.WriteAllText(good, "<x>Я\n🌍</x>", bigEndian ? Encoding.BigEndianUnicode : Encoding.Unicode);
        var fixer = new EncodingFixer();
        var runner = new FileBatchRunner { MaxDegreeOfParallelism = 1 };

        var results = await runner.RunAsync([bad, good], fixer.Process);

        Assert.Equal(FileStatus.Failed, results[0].Status);
        Assert.Equal(FileStatus.Changed, results[1].Status);
        byte[] expected = [.. Utf8Bom, .. Encoding.UTF8.GetBytes("<x>Я\r\n🌍</x>")];
        Assert.Equal(expected, File.ReadAllBytes(good));
        Assert.Equal(FileStatus.Unchanged, fixer.Process(good).Status);
    }

    [Fact]
    public void Process_MissingFile_ReturnsFailure()
    {
        using var dir = new TempDirectory();

        FileResult result = new EncodingFixer().Process(Path.Combine(dir.Path, "missing.xml"));

        Assert.Equal(FileStatus.Failed, result.Status);
        Assert.Contains("Не удалось прочитать файл", result.Message);
    }
}
