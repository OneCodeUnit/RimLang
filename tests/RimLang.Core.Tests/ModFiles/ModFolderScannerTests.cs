using RimLang.Core.ModFiles;
using RimLang.Core.Tests.Helpers;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace RimLang.Core.Tests.ModFiles;

public class ModFolderScannerTests
{
    private const string Xml = "<LanguageData />";

    [Fact]
    public void FindLanguages_CollectsLanguagesFromRootAndModules()
    {
        using var mod = new TempDirectory();
        mod.WriteFile(Path.Combine("Languages", "Russian", "Keyed", "A.xml"), Xml);
        mod.WriteFile(Path.Combine("1.6", "Languages", "Russian", "Keyed", "A.xml"), Xml);
        mod.WriteFile(Path.Combine("1.6", "Languages", "German", "Keyed", "A.xml"), Xml);

        IReadOnlyList<string> languages = ModFolderScanner.FindLanguages(mod.Path);

        Assert.Equal(["German", "Russian"], languages);
    }

    [Fact]
    public void FindLanguages_MissingFolder_ReturnsEmpty()
    {
        using var dir = new TempDirectory();

        Assert.Empty(ModFolderScanner.FindLanguages(Path.Combine(dir.Path, "missing")));
    }

    [Fact]
    public void Scan_ReturnsOnlyXmlOfSelectedLanguageFromEveryModule()
    {
        using var mod = new TempDirectory();
        mod.WriteFile(Path.Combine("Common", "Languages", "Russian", "DefInjected", "DamageDef", "Damages.xml"), Xml);
        mod.WriteFile(Path.Combine("1.6", "Languages", "Russian", "Keyed", "Keys.xml"), Xml);
        mod.WriteFile(Path.Combine("1.6", "Languages", "Russian", "readme.txt"), "not xml");
        mod.WriteFile(Path.Combine("1.6", "Languages", "German", "Keyed", "Keys.xml"), Xml);
        mod.WriteFile(Path.Combine("Defs", "Things.xml"), "<Defs />");

        IReadOnlyList<TranslationFileInfo> files = ModFolderScanner.Scan(mod.Path, "Russian");

        Assert.Equal(2, files.Count);
        Assert.Equal(["1.6", "Common"], files.Select(file => file.Module));
    }

    [Fact]
    public void Scan_DefInjectedFile_IsDescribedWithCategoryAndDefType()
    {
        using var mod = new TempDirectory();
        string path = mod.WriteFile(
            Path.Combine("Common", "Languages", "Russian", "DefInjected", "DamageDef", "Damages.xml"), Xml);

        TranslationFileInfo file = Assert.Single(ModFolderScanner.Scan(mod.Path, "Russian"));

        Assert.Equal(path, file.FullPath);
        Assert.Equal("Common", file.Module);
        Assert.Equal("DefInjected", file.Category);
        Assert.Equal("DamageDef", file.DefType);
        Assert.Equal(Path.Combine("DefInjected", "DamageDef", "Damages.xml"), file.RelativePath);
        Assert.Equal(Path.Combine("DefInjected", "DamageDef"), file.KeyScope);
        Assert.False(file.IsInModRoot);
    }

    [Fact]
    public void Scan_KeyedFile_HasNoDefType()
    {
        using var mod = new TempDirectory();
        mod.WriteFile(Path.Combine("1.6", "Languages", "Russian", "Keyed", "Keys.xml"), Xml);

        TranslationFileInfo file = Assert.Single(ModFolderScanner.Scan(mod.Path, "Russian"));

        Assert.Equal("Keyed", file.Category);
        Assert.Null(file.DefType);
        Assert.Equal("Keyed", file.KeyScope);
    }

    [Fact]
    public void Scan_LanguagesInModRoot_HasNoModule()
    {
        using var mod = new TempDirectory();
        mod.WriteFile(Path.Combine("Languages", "Russian", "Keyed", "Keys.xml"), Xml);

        TranslationFileInfo file = Assert.Single(ModFolderScanner.Scan(mod.Path, "Russian"));

        Assert.Null(file.Module);
        Assert.True(file.IsInModRoot);
    }

    [Fact]
    public void Scan_FileDirectlyInLanguageFolder_HasEmptyCategory()
    {
        using var mod = new TempDirectory();
        mod.WriteFile(Path.Combine("1.6", "Languages", "Russian", "LanguageInfo.xml"), Xml);

        TranslationFileInfo file = Assert.Single(ModFolderScanner.Scan(mod.Path, "Russian"));

        Assert.Equal(string.Empty, file.Category);
        Assert.Null(file.DefType);
    }
}
