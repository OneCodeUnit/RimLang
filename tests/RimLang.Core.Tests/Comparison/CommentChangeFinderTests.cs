using RimLang.Core.Comparison;
using RimLang.Core.ModFiles;
using RimLang.Core.Tests.Helpers;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace RimLang.Core.Tests.Comparison;

public class CommentChangeFinderTests
{
    private static string ThingDef(string mod, string file) =>
        Path.Combine(mod, "1.6", "Languages", "Russian", "DefInjected", "ThingDef", file);

    private static IReadOnlyList<TranslationFileInfo> Scan(TempDirectory dir, string mod) =>
        TranslationFolder.Scan(Path.Combine(dir.Path, mod), "Russian");

    private static string Xml(params (string Key, string En)[] entries) =>
        "<LanguageData>\n" +
        string.Concat(entries.Select(entry => $"  <!-- EN: {entry.En} -->\n  <{entry.Key}>перевод</{entry.Key}>\n")) +
        "</LanguageData>";

    [Fact]
    public void CompareFolders_FindsChangedAddedAndRemovedKeys()
    {
        using var dir = new TempDirectory();
        dir.WriteFile(ThingDef("current", "Items.xml"), Xml(("A.label", "grav engine"), ("B.label", "hull plate"), ("C.label", "same")));
        dir.WriteFile(ThingDef("new", "Items.xml"), Xml(("A.label", "gravship engine"), ("C.label", "same"), ("D.label", "astrofire launcher")));

        CommentComparison result = CommentChangeFinder.CompareFolders(Scan(dir, "current"), Scan(dir, "new"));

        FileCommentChanges file = Assert.Single(result.Files);
        Assert.Equal(Path.Combine("1.6", "DefInjected", "ThingDef", "Items.xml"), file.DisplayPath);
        Assert.Equal(
            [
                new CommentChange("A.label", "grav engine", "gravship engine", CommentChangeKind.Changed),
                new CommentChange("B.label", "hull plate", null, CommentChangeKind.Removed),
                new CommentChange("D.label", null, "astrofire launcher", CommentChangeKind.Added)
            ],
            file.Changes);
        Assert.Equal(1, result.Count(CommentChangeKind.Changed));
    }

    [Fact]
    public void CompareFolders_KeyMovedToAnotherFileOfSameDefType_IsNotAChange()
    {
        using var dir = new TempDirectory();
        dir.WriteFile(ThingDef("current", "Items.xml"), Xml(("A.label", "engine")));
        dir.WriteFile(ThingDef("new", "Engines.xml"), Xml(("A.label", "engine")));

        CommentComparison result = CommentChangeFinder.CompareFolders(Scan(dir, "current"), Scan(dir, "new"));

        Assert.Empty(result.Files);
    }

    [Fact]
    public void CompareFolders_IgnoresWhitespaceAndMissingComments_ReportsBrokenFiles()
    {
        using var dir = new TempDirectory();
        dir.WriteFile(ThingDef("current", "Items.xml"), "<LanguageData><!-- EN:\n  <li>a</li>\n--><A.list>x</A.list><B.label>без комментария</B.label></LanguageData>");
        dir.WriteFile(ThingDef("new", "Items.xml"), "<LanguageData><!-- EN: <li>a</li> --><A.list>x</A.list><!-- EN: new --><B.label>y</B.label></LanguageData>");
        dir.WriteFile(ThingDef("new", "Broken.xml"), "<LanguageData><A>");

        CommentComparison result = CommentChangeFinder.CompareFolders(Scan(dir, "current"), Scan(dir, "new"));

        Assert.Empty(result.Files);
        Assert.Single(result.BrokenFiles);
    }

    [Fact]
    public void CompareFiles_ComparesTwoFilesDirectly()
    {
        using var dir = new TempDirectory();
        string current = dir.WriteFile("a.xml", Xml(("A.label", "old")));
        string updated = dir.WriteFile("b.xml", Xml(("A.label", "new")));

        CommentChange change = Assert.Single(CommentChangeFinder.CompareFiles(current, updated));

        Assert.Equal(new CommentChange("A.label", "old", "new", CommentChangeKind.Changed), change);
    }

    [Fact]
    public void TranslationFolder_LanguageFolderWithoutLanguages_IsScannedDirectly()
    {
        using var dir = new TempDirectory();
        dir.WriteFile(Path.Combine("Russian", "Keyed", "Misc.xml"), "<LanguageData />");

        TranslationFileInfo file = Assert.Single(TranslationFolder.Scan(Path.Combine(dir.Path, "Russian"), "Russian"));

        Assert.Null(file.Module);
        Assert.Equal("Keyed", file.KeyScope);
    }
}
