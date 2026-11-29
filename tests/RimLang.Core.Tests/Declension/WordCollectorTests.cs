using RimLang.Core.Declension;
using RimLang.Core.ModFiles;
using RimLang.Core.Tests.Helpers;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace RimLang.Core.Tests.Declension;

public class WordCollectorTests
{
    private static readonly HashSet<string> NoExisting = [];

    private static IReadOnlyList<TranslationFileInfo> Scan(TempDirectory dir) => ModFolderScanner.Scan(dir.Path, "Russian");

    private static string DefInjected(string module, string defType, string file) =>
        Path.Combine(module, "Languages", "Russian", "DefInjected", defType, file);

    [Fact]
    public void Collect_TakesNamesFromListedDefTypes()
    {
        using var dir = new TempDirectory();
        dir.WriteFile(DefInjected("Common", "ThingDef", "a.xml"), """
<LanguageData>
  <A.label>винтовка</A.label>
  <A.description>описание</A.description>
  <A.chargeNoun>заряд</A.chargeNoun>
  <B.stages.0.label>стадия</B.stages.0.label>
  <C.verbs.0.label>удар</C.verbs.0.label>
</LanguageData>
""");
        dir.WriteFile(DefInjected("Common", "TerrainDef", "b.xml"), "<LanguageData><T.label>пол</T.label></LanguageData>");

        WordCollection result = WordCollector.Collect(Scan(dir), DeclensionDefTypes.All, NoExisting);

        Assert.Equal([new WordEntry("винтовка", "ThingDef"), new WordEntry("заряд", "ThingDef")], result.Words);
    }

    [Fact]
    public void Collect_RepeatedWord_KeepsFirstDefTypeInOrder()
    {
        using var dir = new TempDirectory();
        dir.WriteFile(DefInjected("1.5", "ThingDef", "a.xml"), "<LanguageData><A.label>ракета</A.label></LanguageData>");
        dir.WriteFile(DefInjected("1.6", "ThingDef", "a.xml"), "<LanguageData><A.label>Ракета</A.label></LanguageData>");
        dir.WriteFile(DefInjected("1.6", "AbilityDef", "b.xml"), "<LanguageData><B.label>ракета</B.label></LanguageData>");

        WordCollection result = WordCollector.Collect(Scan(dir), DeclensionDefTypes.All, NoExisting);

        Assert.Equal([new WordEntry("ракета", "AbilityDef")], result.Words);
    }

    [Fact]
    public void Collect_SkipsExistingAndUntranslatedAndReportsBrokenFiles()
    {
        using var dir = new TempDirectory();
        dir.WriteFile(DefInjected("Common", "ThingDef", "a.xml"), """
<LanguageData>
  <A.label>винтовка</A.label>
  <B.label>rifle</B.label>
  <C.label>граната</C.label>
  <D.label></D.label>
</LanguageData>
""");
        string broken = dir.WriteFile(DefInjected("Common", "ThingDef", "b.xml"), "<LanguageData><A.label>x</LanguageData>");

        WordCollection result = WordCollector.Collect(
            Scan(dir), DeclensionDefTypes.All, new HashSet<string>(["Винтовка"], StringComparer.OrdinalIgnoreCase));

        Assert.Equal(["граната"], result.Words.Select(word => word.Word));
        Assert.Equal(1, result.AlreadyDeclined);
        Assert.Equal(1, result.NotRussian);
        Assert.Equal(broken, Assert.Single(result.BrokenFiles).FilePath);
    }

    [Theory]
    [InlineData("Gun.label", true)]
    [InlineData("Gun.chargeNoun", true)]
    [InlineData("Gun.description", false)]
    [InlineData("Hediff.stages.0.label", false)]
    [InlineData("Gun.verbs.0.label", false)]
    public void IsNameKey(string key, bool expected)
    {
        Assert.Equal(expected, WordCollector.IsNameKey(key));
    }
}
