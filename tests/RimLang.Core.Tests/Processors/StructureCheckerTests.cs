using RimLang.Core.Processing;
using RimLang.Core.Processors;
using RimLang.Core.Tests.Helpers;

namespace RimLang.Core.Tests.Processors;

public class StructureCheckerTests
{
    private const string ValidXml =
        "<?xml version=\"1.0\" encoding=\"utf-8\"?><LanguageData><A.label>текст</A.label></LanguageData>";

    [Fact]
    public void Process_ValidFile_IsUnchanged()
    {
        using var dir = new TempDirectory();
        string file = dir.WriteFile("ok.xml", ValidXml);

        FileResult result = new StructureChecker().Process(file);

        Assert.Equal(FileStatus.Unchanged, result.Status);
    }

    [Fact]
    public void Process_BrokenXml_ReportsLineNumber()
    {
        using var dir = new TempDirectory();
        string file = dir.WriteFile("broken.xml", "<LanguageData>\n  <A>text\n</LanguageData>");

        FileResult result = new StructureChecker().Process(file);

        Assert.Equal(FileStatus.Failed, result.Status);
        Assert.StartsWith("Битый XML, строка 3", result.Message);
    }

    [Fact]
    public void Process_WrongRoot_Fails()
    {
        using var dir = new TempDirectory();
        string file = dir.WriteFile("defs.xml", "<?xml version=\"1.0\" encoding=\"utf-8\"?><Defs><A /></Defs>");

        FileResult result = new StructureChecker().Process(file);

        Assert.Equal(FileStatus.Failed, result.Status);
        Assert.Contains("LanguageData", result.Message);
    }

    [Fact]
    public void Process_EmptyLanguageData_Fails()
    {
        using var dir = new TempDirectory();
        string file = dir.WriteFile("empty.xml", "<?xml version=\"1.0\" encoding=\"utf-8\"?><LanguageData />");

        FileResult result = new StructureChecker().Process(file);

        Assert.Equal(FileStatus.Failed, result.Status);
    }

    [Fact]
    public void Process_MissingDeclaration_Fails()
    {
        using var dir = new TempDirectory();
        string file = dir.WriteFile("nodecl.xml", "<LanguageData><A.label>текст</A.label></LanguageData>");

        FileResult result = new StructureChecker().Process(file);

        Assert.Equal(FileStatus.Failed, result.Status);
        Assert.StartsWith("Нет декларации", result.Message);
    }

    [Fact]
    public void Process_MissingDeclaration_PassesWhenCheckIsOff()
    {
        using var dir = new TempDirectory();
        string file = dir.WriteFile("nodecl.xml", "<LanguageData><A.label>текст</A.label></LanguageData>");

        FileResult result = new StructureChecker { CheckDeclaration = false }.Process(file);

        Assert.Equal(FileStatus.Unchanged, result.Status);
    }

    [Fact]
    public void Process_WrongEncodingInDeclaration_Fails()
    {
        using var dir = new TempDirectory();
        string file = dir.WriteFile(
            "enc.xml",
            "<?xml version=\"1.0\" encoding=\"us-ascii\"?><LanguageData><A>1</A></LanguageData>");

        FileResult result = new StructureChecker().Process(file);

        Assert.Equal(FileStatus.Failed, result.Status);
        Assert.Contains("us-ascii", result.Message);
    }

    [Fact]
    public void Process_MissingFile_Fails()
    {
        using var dir = new TempDirectory();

        FileResult result = new StructureChecker().Process(System.IO.Path.Combine(dir.Path, "missing.xml"));

        Assert.Equal(FileStatus.Failed, result.Status);
    }
}
