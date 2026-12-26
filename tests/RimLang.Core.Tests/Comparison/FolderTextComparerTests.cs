using RimLang.Core.Comparison;
using RimLang.Core.ModFiles;
using RimLang.Core.Tests.Helpers;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace RimLang.Core.Tests.Comparison;

public class FolderTextComparerTests
{
    private static string Keyed(string module, string file) =>
        Path.Combine(module, "Languages", "Russian", "Keyed", file);

    private static IReadOnlyList<TranslationFileInfo> Module(TempDirectory dir, string module) =>
        ModFolderScanner.Scan(dir.Path, "Russian").Where(file => file.Module == module).ToList();

    [Fact]
    public void Compare_PairsFilesByPathAndSortsThemOut()
    {
        using var dir = new TempDirectory();
        dir.WriteFile(Keyed("1.5", "Same.xml"), "<LanguageData><!-- EN: a --><A>а</A></LanguageData>");
        dir.WriteFile(Keyed("1.6", "same.xml"), "<LanguageData>\n  <!-- EN: a -->\n  <A>а</A>\n</LanguageData>");
        dir.WriteFile(Keyed("1.5", "Diff.xml"), "<LanguageData><A>а</A><B>б</B><!-- EN: c --><C>в</C></LanguageData>");
        dir.WriteFile(Keyed("1.6", "Diff.xml"), "<LanguageData><A>а</A><B>бэ</B><!-- EN: c2 --><C>в</C><D>г</D></LanguageData>");
        dir.WriteFile(Keyed("1.5", "Old.xml"), "<LanguageData />");
        dir.WriteFile(Keyed("1.6", "New.xml"), "<LanguageData />");

        IReadOnlyList<FilePairComparison> result = FolderTextComparer.Compare(Module(dir, "1.5"), Module(dir, "1.6"));

        Assert.Equal(
            [FilePairState.Different, FilePairState.OnlyNew, FilePairState.OnlyOld, FilePairState.Same],
            result.Select(pair => pair.State));

        FilePairComparison diff = result[0];
        Assert.Equal(1, diff.CommonCount);
        Assert.Equal([new TextEntry("B", "б", null), new TextEntry("C", "в", "c")], diff.OnlyOld);
        Assert.Equal([new TextEntry("B", "бэ", null), new TextEntry("C", "в", "c2"), new TextEntry("D", "г", null)], diff.OnlyNew);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Compare_ReportsAmbiguousPathsRegardlessOfOrder(bool oldSide)
    {
        using var dir = new TempDirectory();
        string first = dir.WriteFile("first.xml", "<LanguageData><A>1</A></LanguageData>");
        string second = dir.WriteFile("second.xml", "<LanguageData><A>2</A></LanguageData>");
        var upper = new TranslationFileInfo(first, "M", "Keyed", null, "Keyed/A.xml");
        var lower = upper with { FullPath = second, RelativePath = "Keyed/a.xml" };

        FilePairComparison Compare(TranslationFileInfo[] files) => Assert.Single(oldSide
            ? FolderTextComparer.Compare(files, [upper])
            : FolderTextComparer.Compare([upper], files));

        var result = Compare([upper, lower]);
        var reversed = Compare([lower, upper]);
        Assert.Equal(FilePairState.Failed, result.State);
        Assert.Equal(FilePairState.Failed, reversed.State);
        Assert.Equal(result.RelativePath, reversed.RelativePath);
        Assert.Equal(result.Error, reversed.Error);
        Assert.Contains(upper.RelativePath, result.Error);
        Assert.Contains(lower.RelativePath, result.Error);
    }

    [Theory]
    [InlineData(2, 1, 1, 1, 0)]
    [InlineData(1, 3, 1, 0, 2)]
    [InlineData(2, 2, 2, 0, 0)]
    public void ComparePair_DuplicateEntriesNeedPairs(int oldCopies, int newCopies, int common, int onlyOld, int onlyNew)
    {
        using var dir = new TempDirectory();
        static string Xml(int copies) => $"<LanguageData>{string.Concat(Enumerable.Repeat("<A>а</A>", copies))}</LanguageData>";
        string old = dir.WriteFile("old.xml", Xml(oldCopies));
        string updated = dir.WriteFile("new.xml", Xml(newCopies));

        FilePairComparison result = FolderTextComparer.ComparePair("x.xml", old, updated);

        Assert.Equal(oldCopies == newCopies ? FilePairState.Same : FilePairState.Different, result.State);
        Assert.Equal(common, result.CommonCount);
        Assert.Equal(Enumerable.Repeat(new TextEntry("A", "а", null), onlyOld), result.OnlyOld);
        Assert.Equal(Enumerable.Repeat(new TextEntry("A", "а", null), onlyNew), result.OnlyNew);
    }

    [Fact]
    public void ComparePair_BrokenFile_IsFailed()
    {
        using var dir = new TempDirectory();
        string old = dir.WriteFile("old.xml", "<LanguageData><A>");
        string updated = dir.WriteFile("new.xml", "<LanguageData />");

        FilePairComparison result = FolderTextComparer.ComparePair("x.xml", old, updated);

        Assert.Equal(FilePairState.Failed, result.State);
        Assert.NotNull(result.Error);
    }
}
