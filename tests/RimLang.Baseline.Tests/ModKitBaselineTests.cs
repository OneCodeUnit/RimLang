using RimLang.Application.Files;
using RimLang.Core.Comparison;
using RimLang.Core.ModFiles;
using RimLang.Core.Processing;
using RimLang.ModKit.Logic;

namespace RimLang.Baseline.Tests;

public class ModKitBaselineTests
{
    [Theory]
    [InlineData("windows-1251.xml", "Windows-1251")]
    [InlineData("utf-8.xml", "UTF-8 без BOM")]
    [InlineData("utf-16le.xml", "UTF-16")]
    [InlineData("utf-16be.xml", "UTF-16 BE")]
    public async Task Encoding_PreviewApplyAndRepeat_MatchExpectedBytes(string fixture, string encoding)
    {
        using var mod = new TemporaryDirectory();
        string fixtures = Path.Combine(AppContext.BaseDirectory, "Fixtures", "Encoding");
        byte[] original = File.ReadAllBytes(Path.Combine(fixtures, fixture));
        byte[] expected = File.ReadAllBytes(Path.Combine(fixtures, "normalized.xml"));
        string path = WriteKeyedFile(mod.Path, fixture, original);
        IReadOnlyList<TranslationFileInfo> files = ModFolderScanner.Scan(mod.Path, "Russian");
        Assert.Single(files);

        var tool = new EncodingTool();
        var options = new Dictionary<string, bool>();
        FileResult preview = Assert.Single(await tool.RunAsync(files, options, true, null, default));
        Assert.Equal(FileStatus.Changed, preview.Status);
        Assert.Contains($"{encoding} → UTF-8 BOM", preview.Message);
        Assert.Contains("переносы строк → CRLF", preview.Message);
        Assert.Contains("табуляция в строках: 1", preview.Message);
        Assert.Equal(original, File.ReadAllBytes(path));

        FileResult applied = Assert.Single(await tool.RunAsync(files, options, false, null, default));
        Assert.Equal(preview, applied);
        Assert.Equal(expected, File.ReadAllBytes(path));

        FileResult repeated = Assert.Single(await tool.RunAsync(files, options, false, null, default));
        Assert.Equal(FileStatus.Unchanged, repeated.Status);
        Assert.Equal(expected, File.ReadAllBytes(path));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Structure_ChecksMixedBatchWithoutChangingBytes(bool checkDeclaration)
    {
        using var temp = new TemporaryDirectory();
        string root = LocalPathPicker.ResolveDirectory(temp.Path);
        string mod = Path.Combine(root, "Mod");
        string languageFolder = Path.Combine("Languages", "Russian", "DefInjected", "IncidentDef");
        string fixtures = Path.Combine(AppContext.BaseDirectory, "Fixtures", "Structure", languageFolder);
        string destination = Directory.CreateDirectory(Path.Combine(mod, languageFolder)).FullName;
        foreach (string source in Directory.EnumerateFiles(fixtures, "*.xml"))
            File.Copy(source, Path.Combine(destination, Path.GetFileName(source)));

        var workspace = new ModKitWorkspace(Path.Combine(root, "settings", "modkit.json"));
        Assert.Null(workspace.SelectModFolder(mod, workspace.Snapshot.Version));
        Assert.Equal("Russian", workspace.Snapshot.Language);
        Assert.True(workspace.SelectTool("structure", workspace.Snapshot.Version));
        Assert.True(workspace.Snapshot.CheckDeclaration);
        if (!checkDeclaration)
            Assert.True(workspace.SetCheckDeclaration(workspace.Snapshot.Version, false));
        Assert.True(workspace.TryStart(workspace.Snapshot.Version, previewOnly: false));
        await workspace.PrepareExitAsync(stopOperation: false).WaitAsync(TimeSpan.FromSeconds(15));

        Assert.Null(workspace.Snapshot.Error);
        FileToolRun run = Assert.IsType<FileToolRun>(workspace.Snapshot.Run);
        var results = run.Rows.ToDictionary(row => row.FullPath);
        var valid = (FileStatus.Unchanged, "Ошибок нет");
        var expected = new Dictionary<string, (FileStatus Status, string MessagePrefix)>
        {
            ["Incidents.xml"] = valid,
            ["Incidents_BrokenXml.xml"] = (FileStatus.Failed, "Битый XML, строка 4:"),
            ["Incidents_WrongRoot.xml"] = (FileStatus.Failed, "Не удалось найти корневой элемент 'LanguageData'"),
            ["Incidents_EmptyLanguageData.xml"] = (FileStatus.Failed, "Корневой элемент 'LanguageData' не содержит дочерних элементов"),
            ["Incidents_NoDeclaration.xml"] = checkDeclaration ? (FileStatus.Failed, "Нет декларации") : valid,
            ["Incidents_WrongDeclaration.xml"] = checkDeclaration ? (FileStatus.Failed, "Неверная декларация: version=\"1.0\" encoding=\"utf-16\"") : valid
        };
        Assert.Equal(expected.Count, results.Count);
        foreach (var (fileName, (status, messagePrefix)) in expected)
        {
            string path = Path.Combine(destination, fileName);
            Assert.Equal(status, results[path].Status);
            Assert.StartsWith(messagePrefix, results[path].Message);
            Assert.Equal(File.ReadAllBytes(Path.Combine(fixtures, fileName)), File.ReadAllBytes(path));
        }
    }

    [Fact]
    public void CommentChanges_KeyMovesAndEnglishChanges_ReportsOneChangeUnderOriginalFile()
    {
        using var current = new TemporaryDirectory();
        using var updated = new TemporaryDirectory();
        string relativeFolder = Path.Combine("1.6", "Languages", "Russian", "DefInjected", "ThingDef");
        string oldFolder = Directory.CreateDirectory(Path.Combine(current.Path, relativeFolder)).FullName;
        string newFolder = Directory.CreateDirectory(Path.Combine(updated.Path, relativeFolder)).FullName;
        string originalFile = Path.Combine(oldFolder, "Items.xml");
        File.WriteAllText(originalFile, "<LanguageData><!-- EN: engine --><A.label>двигатель</A.label></LanguageData>");
        File.WriteAllText(Path.Combine(newFolder, "Engines.xml"),
            "<LanguageData><!-- EN: grav engine --><A.label>двигатель</A.label></LanguageData>");

        CommentComparison result = CommentChangeFinder.CompareFolders(
            TranslationFolder.Scan(current.Path, "Russian"), TranslationFolder.Scan(updated.Path, "Russian"));

        Assert.Empty(result.BrokenFiles);
        FileCommentChanges file = Assert.Single(result.Files);
        Assert.Equal(originalFile, file.FullPath);
        Assert.Equal(new CommentChange("A.label", "engine", "grav engine", CommentChangeKind.Changed),
            Assert.Single(file.Changes));
    }

    private static string WriteKeyedFile(string mod, string name, byte[] bytes)
    {
        string keyed = Directory.CreateDirectory(Path.Combine(mod, "Languages", "Russian", "Keyed")).FullName;
        string path = Path.Combine(keyed, name);
        File.WriteAllBytes(path, bytes);
        return path;
    }
}
