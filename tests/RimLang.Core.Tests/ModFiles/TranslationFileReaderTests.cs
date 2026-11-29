using RimLang.Core.Localization.Models;
using RimLang.Core.ModFiles;
using RimLang.Core.Tests.Helpers;
using System.IO;
using System.Xml;

namespace RimLang.Core.Tests.ModFiles;

public class TranslationFileReaderTests
{
    [Fact]
    public void Read_ReturnsEntriesWithEnComments()
    {
        using var dir = new TempDirectory();
        string path = dir.WriteFile("Damages.xml", """
            <?xml version="1.0" encoding="utf-8"?>
            <LanguageData>
              <!-- EN: sealant popper -->
              <VGE_SealantPopper.label>хлопушка с герметиком</VGE_SealantPopper.label>
              <VGE_SealantPopper.deathMessage>{0} {0_gender ? убит : убита}</VGE_SealantPopper.deathMessage>
            </LanguageData>
            """);

        LanguageFile file = TranslationFileReader.Read(path);

        Assert.Equal(path, file.FilePath);
        Assert.Collection(file.Entries,
            entry =>
            {
                Assert.Equal("VGE_SealantPopper.label", entry.Key);
                Assert.Equal("хлопушка с герметиком", entry.Value);
                Assert.Equal("sealant popper", entry.Comment);
            },
            entry =>
            {
                Assert.Equal("VGE_SealantPopper.deathMessage", entry.Key);
                Assert.Null(entry.Comment);
            });
    }

    [Fact]
    public void Read_OtherComment_IsNotTreatedAsEnText()
    {
        using var dir = new TempDirectory();
        string path = dir.WriteFile("Keys.xml", """
            <LanguageData>
              <!-- Раздел про корабли -->
              <VGE_Ship>корабль</VGE_Ship>
            </LanguageData>
            """);

        LanguageObject entry = Assert.Single(TranslationFileReader.Read(path).Entries);

        Assert.Null(entry.Comment);
    }

    [Fact]
    public void Read_ListElement_JoinsItemsWithNewLine()
    {
        using var dir = new TempDirectory();
        string path = dir.WriteFile("Rules.xml", """
            <LanguageData>
              <VGE_Names.rulesStrings>
                <li>name->Альфа</li>
                <li>name->Бета</li>
              </VGE_Names.rulesStrings>
            </LanguageData>
            """);

        LanguageObject entry = Assert.Single(TranslationFileReader.Read(path).Entries);

        Assert.Equal("name->Альфа\nname->Бета", entry.Value);
    }

    [Fact]
    public void Read_WrongRoot_Throws()
    {
        using var dir = new TempDirectory();
        string path = dir.WriteFile("Defs.xml", "<Defs><ThingDef /></Defs>");

        Assert.Throws<InvalidDataException>(() => TranslationFileReader.Read(path));
    }

    [Fact]
    public void Read_BrokenXml_Throws()
    {
        using var dir = new TempDirectory();
        string path = dir.WriteFile("Broken.xml", "<LanguageData><A>text</LanguageData>");

        Assert.Throws<XmlException>(() => TranslationFileReader.Read(path));
    }

    [Theory]
    [InlineData(" EN: astrofire ", "astrofire")]
    [InlineData("EN:{0} has burned to death.", "{0} has burned to death.")]
    [InlineData(" EN: ", "")]
    public void ExtractEnText_EnComment_ReturnsText(string comment, string expected)
    {
        Assert.Equal(expected, TranslationFileReader.ExtractEnText(comment));
    }

    [Theory]
    [InlineData(" just a note ")]
    [InlineData(" en: lower case ")]
    public void ExtractEnText_OtherComment_ReturnsNull(string comment)
    {
        Assert.Null(TranslationFileReader.ExtractEnText(comment));
    }
}
