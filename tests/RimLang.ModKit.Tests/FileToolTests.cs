using RimLang.Core.ModFiles;
using RimLang.Core.Processing;
using RimLang.Core.Processors;
using RimLang.ModKit.Logic;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace RimLang.ModKit.Tests;

public class FileToolTests
{
    private const string ValidXml = "<?xml version=\"1.0\" encoding=\"utf-8\"?>\r\n<LanguageData>\r\n  <Key>Text</Key>\r\n</LanguageData>\r\n";

    private static readonly IReadOnlyDictionary<string, bool> NoOptions = new Dictionary<string, bool>();

    [Fact]
    public void All_EveryToolIsInCatalog()
    {
        Assert.All(FileTools.All, tool => Assert.Contains(ToolCatalog.All, info => info.Id == tool.Id));
    }

    [Fact]
    public void Find_UnknownId_ReturnsNull()
    {
        Assert.Null(FileTools.Find("cases"));
        Assert.IsType<RenameTool>(FileTools.Find("rename"));
    }

    [Fact]
    public async Task RenameTool_Preview_DoesNotTouchFiles()
    {
        using var temp = new TempDirectory();
        string file = temp.WriteFile(Path.Combine("Common", "Languages", "Russian", "Keyed", "Misc.xml"), ValidXml);
        IReadOnlyList<TranslationFileInfo> files = ModFolderScanner.Scan(temp.Path, "Russian");

        IReadOnlyList<FileResult> results =
            await new RenameTool().RunAsync(files, NoOptions, previewOnly: true, null, CancellationToken.None);

        FileResult result = Assert.Single(results);
        Assert.Equal(FileStatus.Changed, result.Status);
        Assert.Equal("Станет Misc_Common.xml", result.Message);
        Assert.True(File.Exists(file));
    }

    [Fact]
    public async Task RenameTool_Run_RenamesModuleFilesAndSkipsRoot()
    {
        using var temp = new TempDirectory();
        string moduleFile = temp.WriteFile(Path.Combine("1.6", "Languages", "Russian", "Keyed", "Misc.xml"), ValidXml);
        string rootFile = temp.WriteFile(Path.Combine("Languages", "Russian", "Keyed", "Root.xml"), ValidXml);
        IReadOnlyList<TranslationFileInfo> files = ModFolderScanner.Scan(temp.Path, "Russian");

        IReadOnlyList<FileResult> results =
            await new RenameTool().RunAsync(files, NoOptions, previewOnly: false, null, CancellationToken.None);

        Assert.Equal(2, results.Count);
        Assert.Equal(FileStatus.Unchanged, results.Single(result => result.FilePath == rootFile).Status);
        Assert.Equal(FileStatus.Changed, results.Single(result => result.FilePath == moduleFile).Status);
        Assert.True(File.Exists(rootFile));
        Assert.False(File.Exists(moduleFile));
        Assert.True(File.Exists(Path.Combine(Path.GetDirectoryName(moduleFile)!, "Misc_1.6.xml")));
    }

    [Fact]
    public async Task StructureTool_ReportsBrokenXml()
    {
        using var temp = new TempDirectory();
        temp.WriteFile(Path.Combine("Common", "Languages", "Russian", "Keyed", "A.xml"), ValidXml);
        temp.WriteFile(Path.Combine("Common", "Languages", "Russian", "Keyed", "B.xml"), "<LanguageData><Key>Text</LanguageData>");
        IReadOnlyList<TranslationFileInfo> files = ModFolderScanner.Scan(temp.Path, "Russian");
        var tool = new StructureTool();

        IReadOnlyList<FileResult> results =
            await tool.RunAsync(files, NoOptions, previewOnly: false, null, CancellationToken.None);

        Assert.Equal([FileStatus.Unchanged, FileStatus.Failed], results.Select(result => result.Status));
        Assert.Equal("Ошибок нет", tool.StatusText(results[0].Status, previewOnly: false));
    }

    [Fact]
    public void RenameTool_Describe_Conflict()
    {
        var file = new TranslationFileInfo(Path.Combine("x", "Misc.xml"), "Common", "Keyed", null, Path.Combine("Keyed", "Misc.xml"));
        var item = new RenamePlanItem(file, Path.Combine("x", "Misc_Common.xml"), RenameAction.Conflict);

        FileResult result = RenameTool.Describe(item);

        Assert.Equal(FileStatus.Failed, result.Status);
        Assert.Equal("Файл Misc_Common.xml уже существует", result.Message);
    }
}
