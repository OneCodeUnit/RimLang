using RimLang.Core.ModFiles;
using RimLang.Core.Processing;
using RimLang.Core.Processors;
using RimLang.Core.Tests.Helpers;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace RimLang.Core.Tests.Processors;

public class FileRenamerTests
{
    private const string Xml = "<LanguageData />";

    [Fact]
    public void Plan_DefInjectedFile_AppendsModuleName()
    {
        using var mod = new TempDirectory();
        mod.WriteFile(Path.Combine("Common", "Languages", "Russian", "DefInjected", "DamageDef", "Damages.xml"), Xml);

        RenamePlanItem item = Assert.Single(PlanFor(mod));

        Assert.Equal(RenameAction.Rename, item.Action);
        Assert.Equal("Damages_Common.xml", item.NewName);
    }

    [Fact]
    public void Plan_KeyedFile_AppendsModuleName()
    {
        // Раньше Keyed не проходил проверку: у него нет подпапки типа Def.
        using var mod = new TempDirectory();
        mod.WriteFile(Path.Combine("1.6", "Languages", "Russian", "Keyed", "Keys.xml"), Xml);

        RenamePlanItem item = Assert.Single(PlanFor(mod));

        Assert.Equal(RenameAction.Rename, item.Action);
        Assert.Equal("Keys_1.6.xml", item.NewName);
    }

    [Fact]
    public void Plan_AlreadyRenamedFile_IsNotRenamedAgain()
    {
        using var mod = new TempDirectory();
        mod.WriteFile(Path.Combine("Common", "Languages", "Russian", "Keyed", "Keys_Common.xml"), Xml);

        RenamePlanItem item = Assert.Single(PlanFor(mod));

        Assert.Equal(RenameAction.AlreadyRenamed, item.Action);
        Assert.Null(item.NewPath);
    }

    [Fact]
    public void Plan_LanguagesInModRoot_IsSkipped()
    {
        using var mod = new TempDirectory();
        mod.WriteFile(Path.Combine("Languages", "Russian", "Keyed", "Keys.xml"), Xml);

        RenamePlanItem item = Assert.Single(PlanFor(mod));

        Assert.Equal(RenameAction.InModRoot, item.Action);
    }

    [Fact]
    public void Plan_TargetAlreadyExists_IsConflict()
    {
        using var mod = new TempDirectory();
        string folder = Path.Combine("1.5", "Languages", "Russian", "DefInjected", "ThingDef");
        mod.WriteFile(Path.Combine(folder, "Weapons.xml"), Xml);
        mod.WriteFile(Path.Combine(folder, "Weapons_1.5.xml"), Xml);

        IReadOnlyList<RenamePlanItem> plan = PlanFor(mod);

        RenamePlanItem conflict = Assert.Single(plan, item => item.File.FullPath.EndsWith("Weapons.xml"));
        Assert.Equal(RenameAction.Conflict, conflict.Action);
    }

    [Fact]
    public void Plan_DoesNotTouchFiles()
    {
        using var mod = new TempDirectory();
        string file = mod.WriteFile(Path.Combine("Common", "Languages", "Russian", "Keyed", "Keys.xml"), Xml);

        PlanFor(mod);

        Assert.True(File.Exists(file));
    }

    [Fact]
    public void Apply_RenamesFile()
    {
        using var mod = new TempDirectory();
        string file = mod.WriteFile(Path.Combine("Common", "Languages", "Russian", "Keyed", "Keys.xml"), Xml);
        RenamePlanItem item = Assert.Single(PlanFor(mod));

        FileResult result = FileRenamer.Apply(item);

        Assert.Equal(FileStatus.Changed, result.Status);
        Assert.False(File.Exists(file));
        Assert.True(File.Exists(item.NewPath));
    }

    [Fact]
    public void Apply_RunTwice_RenamesOnlyOnce()
    {
        using var mod = new TempDirectory();
        mod.WriteFile(Path.Combine("Common", "Languages", "Russian", "Keyed", "Keys.xml"), Xml);

        foreach (RenamePlanItem item in PlanFor(mod))
            FileRenamer.Apply(item);
        IReadOnlyList<FileResult> second = PlanFor(mod).Select(FileRenamer.Apply).ToList();

        Assert.Equal(FileStatus.Unchanged, Assert.Single(second).Status);
        string name = Path.GetFileName(Assert.Single(Directory.GetFiles(mod.Path, "*.xml", SearchOption.AllDirectories)));
        Assert.Equal("Keys_Common.xml", name);
    }

    [Fact]
    public void Apply_Conflict_KeepsBothFiles()
    {
        using var mod = new TempDirectory();
        string folder = Path.Combine("1.5", "Languages", "Russian", "Keyed");
        string original = mod.WriteFile(Path.Combine(folder, "Keys.xml"), "original");
        string existing = mod.WriteFile(Path.Combine(folder, "Keys_1.5.xml"), "existing");
        RenamePlanItem conflict = Assert.Single(PlanFor(mod), item => item.File.FullPath == original);

        FileResult result = FileRenamer.Apply(conflict);

        Assert.Equal(FileStatus.Failed, result.Status);
        Assert.Equal("original", File.ReadAllText(original));
        Assert.Equal("existing", File.ReadAllText(existing));
    }

    private static IReadOnlyList<RenamePlanItem> PlanFor(TempDirectory mod) =>
        FileRenamer.Plan(ModFolderScanner.Scan(mod.Path, "Russian"));
}
