using RimLang.Core.Checks;
using RimLang.Core.Tests.Helpers;

namespace RimLang.Core.Tests.Checks;

public class XmlErrorCheckerTests
{
    [Fact]
    public void CheckXml_ValidFile_ReturnsSuccess()
    {
        using var dir = new TempDirectory();
        string file = dir.WriteFile("ok.xml", "<LanguageData><A.label>текст</A.label></LanguageData>");

        var result = XmlErrorChecker.CheckXml(file);

        Assert.True(result.IsSuccess);
    }

    [Fact]
    public void CheckXml_BrokenXml_ReturnsFailure()
    {
        using var dir = new TempDirectory();
        string file = dir.WriteFile("broken.xml", "<LanguageData><A.label>текст</LanguageData>");

        var result = XmlErrorChecker.CheckXml(file);

        Assert.False(result.IsSuccess);
        Assert.Contains("Не удалось загрузить файл", result.Message);
    }

    [Fact]
    public void CheckXml_MissingFile_ReturnsFailure()
    {
        using var dir = new TempDirectory();

        var result = XmlErrorChecker.CheckXml(System.IO.Path.Combine(dir.Path, "missing.xml"));

        Assert.False(result.IsSuccess);
    }

    [Fact]
    public void CheckXml_WrongRoot_ReturnsFailure()
    {
        using var dir = new TempDirectory();
        string file = dir.WriteFile("root.xml", "<Defs><A.label>текст</A.label></Defs>");

        var result = XmlErrorChecker.CheckXml(file);

        Assert.False(result.IsSuccess);
        Assert.Contains("LanguageData", result.Message);
    }

    [Fact]
    public void CheckXml_EmptyRoot_ReturnsFailure()
    {
        using var dir = new TempDirectory();
        string file = dir.WriteFile("empty.xml", "<LanguageData></LanguageData>");

        var result = XmlErrorChecker.CheckXml(file);

        Assert.False(result.IsSuccess);
        Assert.Contains("не содержит дочерних элементов", result.Message);
    }
}
