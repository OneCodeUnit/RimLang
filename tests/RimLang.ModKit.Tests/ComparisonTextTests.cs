using RimLang.Core.Comparison;
using RimLang.ModKit.Logic;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace RimLang.ModKit.Tests;

public class ComparisonTextTests
{
    private static readonly FileCommentChanges Items = new("1.6\\Items.xml", "Items.xml",
    [
        new CommentChange("A.label", "grav engine", "gravship engine", CommentChangeKind.Changed),
        new CommentChange("B.label", "hull plate", null, CommentChangeKind.Removed),
        new CommentChange("D.label", null, "astrofire\n  launcher", CommentChangeKind.Added)
    ]);

    private static readonly FileCommentChanges OnlyAdded = new("Keyed.xml", "Keyed.xml",
        [new CommentChange("K", null, "new", CommentChangeKind.Added)]);

    [Fact]
    public void Filter_HidesKindsAndEmptyFiles()
    {
        IReadOnlyList<FileCommentChanges> result = ComparisonText.Filter([Items, OnlyAdded], showAdded: false, showRemoved: true);

        FileCommentChanges file = Assert.Single(result);
        Assert.Equal([CommentChangeKind.Changed, CommentChangeKind.Removed], file.Changes.Select(change => change.Kind));
    }

    [Fact]
    public void Summarize_CountsKinds()
    {
        Assert.Equal("Файлов с изменениями: 2 · изменено 1 · новых 2 · удалено 1", ComparisonText.Summarize([Items, OnlyAdded]));
    }

    [Fact]
    public void Rows_ShowKindAndCollapseWhitespace()
    {
        IReadOnlyList<CommentChangeRow> rows = ComparisonText.Rows(Items);

        Assert.Equal(["изменён", "удалён", "новый"], rows.Select(row => row.KindText));
        Assert.Equal("astrofire launcher", rows[2].NewText);
        Assert.Equal(string.Empty, rows[2].OldText);
    }

    [Fact]
    public void WriteCommentReport_GroupsByFile()
    {
        using var temp = new TempDirectory();
        string path = Path.Combine(temp.Path, "report.txt");

        ComparisonText.WriteCommentReport(path, "Заголовок", [Items]);

        string[] lines = File.ReadAllLines(path);
        Assert.Equal(["Заголовок", "", "1.6\\Items.xml", "Ключ\tБыло\tСтало\tТип", "A.label\tgrav engine\tgravship engine\tизменён"],
            lines.Take(5));
    }

    [Fact]
    public void SameText_DescribesAmbiguousPathsAndIncludesThemInReport()
    {
        using var temp = new TempDirectory();
        string path = Path.Combine(temp.Path, "report.txt");
        var pair = Assert.Single(FolderTextComparer.Compare(
            [new("first.xml", "1.5", "Keyed", null, "Keyed/A.xml"),
             new("second.xml", "1.5", "Keyed", null, "Keyed/a.xml")], []));

        string description = ComparisonText.Describe(pair, "1.5", "1.6");
        ComparisonText.WriteTextReport(path, "Заголовок", [pair], "1.5", "1.6");
        string report = File.ReadAllText(path);
        foreach (string name in new[] { "Keyed/A.xml", "Keyed/a.xml" })
        {
            Assert.Contains(name, description);
            Assert.Contains(name, report);
        }
    }

    [Fact]
    public void SameText_SummarizeDescribeAndReport()
    {
        FilePairComparison[] pairs =
        [
            new("Damages.xml", FilePairState.Different, 2, [new TextEntry("A", "а\nб", "a")], []),
            new("Same.xml", FilePairState.Same, 5, [], []),
            new("New.xml", FilePairState.OnlyNew, 0, [], [])
        ];

        Assert.Equal("Совпадают полностью: 1 · есть различия: 1 · только в 1.5: 0 · только в 1.6: 1",
            ComparisonText.Summarize(pairs, "1.5", "1.6"));
        Assert.Equal("Damages.xml: общих записей 2, только в 1.5: 1, только в 1.6: 0",
            ComparisonText.Describe(pairs[0], "1.5", "1.6"));

        using var temp = new TempDirectory();
        string path = Path.Combine(temp.Path, "report.txt");
        ComparisonText.WriteTextReport(path, "Заголовок", pairs, "1.5", "1.6");

        string text = File.ReadAllText(path);
        Assert.Contains("Совпадают полностью (1)\r\nSame.xml".Replace("\r\n", System.Environment.NewLine), text);
        Assert.Contains("1.5\tA\tа | б\ta", text);
    }
}
