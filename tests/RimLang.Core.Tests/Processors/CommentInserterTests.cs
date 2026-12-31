using RimLang.Core.Processing;
using RimLang.Core.Processors;
using RimLang.Core.Tests.Helpers;
using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Xml.Linq;

namespace RimLang.Core.Tests.Processors;

public class CommentInserterTests
{
    [Fact]
    public void Process_ManyAdjacentTags_InsertsOnce()
    {
        using var dir = new TempDirectory();
        string file = dir.WriteFile("many.xml", "<LanguageData>" +
            string.Concat(Enumerable.Repeat("<A>x</A><!-- EN: y -->  <B>y</B>", 20000)) + "</LanguageData>");
        var sut = new CommentInserter();
        Assert.Equal("Добавлено комментариев: 20000", sut.Process(file).Message);
        Assert.Equal(FileStatus.Unchanged, sut.Process(file).Status);
    }

    [Fact]
    public void Process_AddsEnCommentWithSameIndentation()
    {
        using var dir = new TempDirectory();
        string file = dir.WriteFile("a.xml", """
            <?xml version="1.0" encoding="utf-8"?>
            <LanguageData>
              <VGE_AstrofireDamage.label>astrofire</VGE_AstrofireDamage.label>
              <VGE_AstrofireDamage.deathMessage>{0} has burned to death.</VGE_AstrofireDamage.deathMessage>
            </LanguageData>
            """);

        FileResult result = new CommentInserter().Process(file);

        Assert.Equal(FileStatus.Changed, result.Status);
        Assert.Equal("Добавлено комментариев: 2", result.Message);
        Assert.Equal(
            "<?xml version=\"1.0\" encoding=\"utf-8\"?>\r\n" +
            "<LanguageData>\r\n" +
            "  <!-- EN: astrofire -->\r\n" +
            "  <VGE_AstrofireDamage.label>astrofire</VGE_AstrofireDamage.label>\r\n" +
            "  <!-- EN: {0} has burned to death. -->\r\n" +
            "  <VGE_AstrofireDamage.deathMessage>{0} has burned to death.</VGE_AstrofireDamage.deathMessage>\r\n" +
            "</LanguageData>\r\n",
            File.ReadAllText(file));
    }

    [Fact]
    public void Process_SavesUtf8WithBom()
    {
        using var dir = new TempDirectory();
        string file = dir.WriteFile("a.xml", "<LanguageData><A.label>shovel</A.label></LanguageData>");

        new CommentInserter().Process(file);

        Assert.Equal(Encoding.UTF8.Preamble.ToArray(), File.ReadAllBytes(file).Take(3).ToArray());
    }

    [Fact]
    public void Process_KeepsBlankLineAboveComment()
    {
        using var dir = new TempDirectory();
        string file = dir.WriteFile("a.xml", "<LanguageData>\n  <A>one</A>\n\n  <B>two</B>\n</LanguageData>");

        new CommentInserter().Process(file);

        Assert.Contains("<A>one</A>\r\n\r\n  <!-- EN: two -->\r\n  <B>two</B>", File.ReadAllText(file));
    }

    [Fact]
    public void Process_IgnoresForeignComments_AndAddsEnComment()
    {
        using var dir = new TempDirectory();
        string file = dir.WriteFile("a.xml", """
            <LanguageData>
              <!-- Исследования -->
              <VWE_Quickdraw.label>quickdraw weapons</VWE_Quickdraw.label>
            </LanguageData>
            """);

        new CommentInserter().Process(file);

        string text = File.ReadAllText(file);
        Assert.Contains("<!-- Исследования -->", text);
        Assert.True(HasEnCommentBefore(LoadElement(file, "VWE_Quickdraw.label")));
    }

    [Fact]
    public void Process_ExistingEnComment_IsNotDuplicated()
    {
        using var dir = new TempDirectory();
        string file = dir.WriteFile("a.xml", """
            <LanguageData>
              <!-- EN: shovel -->
              <VWE_MeleeWeapon_Shovel.label>shovel</VWE_MeleeWeapon_Shovel.label>
            </LanguageData>
            """);
        string before = File.ReadAllText(file);

        FileResult result = new CommentInserter().Process(file);

        Assert.Equal(FileStatus.Unchanged, result.Status);
        Assert.Equal(before, File.ReadAllText(file));
    }

    [Fact]
    public void Process_RunTwice_AddsCommentsOnlyOnce()
    {
        using var dir = new TempDirectory();
        string file = dir.WriteFile("a.xml", "<LanguageData>\n  <A>one</A>\n  <B>two</B>\n</LanguageData>");
        var sut = new CommentInserter();

        sut.Process(file);
        FileResult second = sut.Process(file);

        Assert.Equal(FileStatus.Unchanged, second.Status);
        Assert.Equal(2, CountSubstring(File.ReadAllText(file), "<!-- EN:"));
    }

    [Fact]
    public void Process_CyrillicText_IsSkipped()
    {
        using var dir = new TempDirectory();
        string file = dir.WriteFile("a.xml", """
            <LanguageData>
              <VGE_AstrofireDamage.label>космоогонь</VGE_AstrofireDamage.label>
              <VGE_Extinguish.label>extinguish</VGE_Extinguish.label>
            </LanguageData>
            """);

        FileResult result = new CommentInserter().Process(file);

        Assert.Equal(FileStatus.Changed, result.Status);
        Assert.Equal("Добавлено комментариев: 1, пропущено тегов с русским текстом: 1", result.Message);
        Assert.False(HasEnCommentBefore(LoadElement(file, "VGE_AstrofireDamage.label")));
        Assert.True(HasEnCommentBefore(LoadElement(file, "VGE_Extinguish.label")));
    }

    [Fact]
    public void Process_DoubleHyphen_IsMadeSafeForComment()
    {
        using var dir = new TempDirectory();
        string file = dir.WriteFile("a.xml", "<LanguageData>\n  <A>wait -- what-</A>\n</LanguageData>");

        new CommentInserter().Process(file);

        // Файл должен остаться корректным XML.
        Assert.Contains("<!-- EN: wait - - what-  -->", File.ReadAllText(file));
        Assert.True(HasEnCommentBefore(LoadElement(file, "A")));
    }

    [Fact]
    public void Process_ListElement_PutsEveryItemOnItsOwnLine()
    {
        using var dir = new TempDirectory();
        string file = dir.WriteFile("a.xml",
            "<LanguageData>\n  <Names.rulesStrings>\n    <li>name->Alpha</li>\n    <li>name->Beta</li>\n  </Names.rulesStrings>\n</LanguageData>");

        new CommentInserter().Process(file);

        Assert.Contains(
            "  <!-- EN:\r\n    <li>name-&gt;Alpha</li>\r\n    <li>name-&gt;Beta</li>\r\n  -->\r\n  <Names.rulesStrings>",
            File.ReadAllText(file));
    }

    [Fact]
    public void Process_InvalidXml_Fails()
    {
        using var dir = new TempDirectory();
        string file = dir.WriteFile("a.xml", "<LanguageData>\n  <Tag>text\n</LanguageData>");

        FileResult result = new CommentInserter().Process(file);

        Assert.Equal(FileStatus.Failed, result.Status);
        Assert.NotEmpty(result.Message);
    }

    // Файлы в TestData уже переведены на русский. По правилу «русского текста в комментарии быть не должно»
    // новые комментарии в них не добавляются, а файлы остаются без изменений.
    [Theory]
    [InlineData("Valid_NoComments.xml", FileStatus.Unchanged)]
    [InlineData("Valid_WithForeignComments.xml", FileStatus.Unchanged)]
    [InlineData("Valid_WithExistingEnComments.xml", FileStatus.Unchanged)]
    [InlineData("Valid_MixedComments.xml", FileStatus.Unchanged)]
    [InlineData("Invalid_WrongRoot.xml", FileStatus.Failed)]
    [InlineData("Invalid_BrokenXml.xml", FileStatus.Failed)]
    public void Process_FixtureFiles(string fileName, FileStatus expected)
    {
        string workFile = CopyFixtureToTemp(fileName);
        string before = File.ReadAllText(workFile);

        FileResult result = new CommentInserter().Process(workFile);

        Assert.Equal(expected, result.Status);
        Assert.Equal(before, File.ReadAllText(workFile));
        File.Delete(workFile);
    }

    [Fact]
    public void Process_TranslatedFileWithoutComments_ReportsSkippedTags()
    {
        string workFile = CopyFixtureToTemp("Valid_NoComments.xml");

        FileResult result = new CommentInserter().Process(workFile);

        Assert.StartsWith("Пропущено тегов с русским текстом:", result.Message);
        File.Delete(workFile);
    }

    private static XElement LoadElement(string file, string name) =>
        XDocument.Load(file, LoadOptions.PreserveWhitespace).Root!.Element(name)!;

    private static bool HasEnCommentBefore(XElement node)
    {
        XNode? previous = node.PreviousNode;

        while (previous is XText text && string.IsNullOrWhiteSpace(text.Value))
            previous = text.PreviousNode;

        return previous is XComment comment &&
               comment.Value.TrimStart().StartsWith("EN:", StringComparison.Ordinal);
    }

    private static int CountSubstring(string source, string value)
    {
        int count = 0;
        int index = 0;

        while ((index = source.IndexOf(value, index, StringComparison.Ordinal)) >= 0)
        {
            count++;
            index += value.Length;
        }

        return count;
    }

    private static string CopyFixtureToTemp(string fileName)
    {
        string source = Path.Combine(AppContext.BaseDirectory, "TestData", "CommentInserter", fileName);
        string temp = Path.Combine(Path.GetTempPath(), $"{Guid.NewGuid():N}.xml");
        File.Copy(source, temp, overwrite: true);
        return temp;
    }
}
