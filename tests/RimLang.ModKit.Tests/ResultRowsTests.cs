using RimLang.Core.ModFiles;
using RimLang.Core.Processing;
using RimLang.ModKit.Logic;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace RimLang.ModKit.Tests;

public class ResultRowsTests
{
    private static readonly TranslationFileInfo RootFile =
        new(Path.Combine("mod", "a.xml"), null, "Keyed", null, Path.Combine("Keyed", "a.xml"));

    private static readonly TranslationFileInfo ModuleFile =
        new(Path.Combine("mod", "b.xml"), "1.6", "Keyed", null, Path.Combine("Keyed", "b.xml"));

    private static IReadOnlyList<ResultRow> BuildSample() => ResultRows.Build(
        [RootFile, ModuleFile],
        [FileResult.Unchanged(RootFile.FullPath, "Без изменений"), FileResult.Failed(ModuleFile.FullPath, "Битый XML")],
        new EncodingTool(),
        previewOnly: false);

    [Fact]
    public void Build_UsesRootNameAndToolStatusText()
    {
        IReadOnlyList<ResultRow> rows = BuildSample();

        Assert.Equal(ResultRows.RootModuleName, rows[0].Module);
        Assert.Equal("1.6", rows[1].Module);
        Assert.Equal("Ошибка", rows[1].StatusText);
        Assert.Equal(ModuleFile.FullPath, rows[1].FullPath);
    }

    [Fact]
    public void Build_CountMismatch_Throws()
    {
        Assert.Throws<ArgumentException>(() =>
            ResultRows.Build([RootFile], [], new EncodingTool(), previewOnly: false));
    }

    [Fact]
    public void Filter_And_Summarize()
    {
        IReadOnlyList<ResultRow> rows = BuildSample();

        Assert.Single(ResultRows.Filter(rows, ResultFilter.Failed));
        Assert.Empty(ResultRows.Filter(rows, ResultFilter.Changed));
        Assert.Equal(2, ResultRows.Filter(rows, ResultFilter.All).Count());
        Assert.Equal("Файлов: 2, изменено: 0, без изменений: 1, ошибок: 1", ResultRows.Summarize(rows));
    }

    [Fact]
    public void WriteReport_WritesTabSeparatedLines()
    {
        using var temp = new TempDirectory();
        string reportPath = Path.Combine(temp.Path, "report.txt");

        ResultRows.WriteReport(reportPath, "Заголовок", BuildSample());

        string[] lines = File.ReadAllLines(reportPath);
        Assert.Equal("Заголовок", lines[0]);
        Assert.Equal($"Ошибка\t1.6\t{ModuleFile.RelativePath}\tБитый XML", lines[3]);
        Assert.Equal([0xEF, 0xBB, 0xBF], File.ReadAllBytes(reportPath).Take(3));
    }
}
