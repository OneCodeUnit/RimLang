using System.Text.Json;
using RimLang.Application.Files;
using RimLang.Application.Plugins;
using RimLang.ModKit.Logic;
using RimLang.PluginSdk;

namespace RimLang.Baseline.Tests;

public sealed class PluginOperationTests
{
    [Fact]
    public async Task BuiltInOperationReportsProgressAndHonorsCancellationBetweenFiles()
    {
        using var temp = new TemporaryDirectory();
        string root = LocalPathPicker.ResolveDirectory(temp.Path);
        string language = Directory.CreateDirectory(Path.Combine(root, "Languages", "Russian", "Keyed")).FullName;
        string first = Path.Combine(language, "First.xml");
        string second = Path.Combine(language, "Second.xml");
        const string xml = "<?xml version=\"1.0\" encoding=\"utf-8\"?><LanguageData><Hello>текст</Hello></LanguageData>";
        File.WriteAllText(first, xml);
        File.WriteAllText(second, xml);

        IRimLangOperation operation = new StructureOperation();
        var input = new OperationInput(new Dictionary<string, string>
        {
            ["mod"] = root,
            ["language"] = "Russian",
            ["declaration"] = "true"
        });
        Assert.Empty(operation.Validate(input));
        using var stop = new CancellationTokenSource();
        var progress = new List<OperationProgress>();
        await Assert.ThrowsAsync<OperationCanceledException>(() => operation.ExecuteAsync(input, new InlineProgress(item =>
        {
            progress.Add(item);
            stop.Cancel();
        }), stop.Token));
        Assert.Equal(new OperationProgress(1, 2), Assert.Single(progress));
        Assert.Equal(xml, File.ReadAllText(first));
        Assert.Equal(xml, File.ReadAllText(second));
    }

    [Fact]
    public async Task ExternalOperationLoadsItsOwnDependencyAndRequiresEnablementAfterRestart()
    {
        using var temp = new TemporaryDirectory();
        string root = LocalPathPicker.ResolveDirectory(temp.Path);
        string healthy = "dependent";
        string missing = "missing-dependency";
        InstallFixture(root, healthy, includeDependency: true);
        InstallFixture(root, missing, includeDependency: false);
        string settings = Path.Combine(root, "modkit.json");
        new ModKitSettings().Save(settings);
        string input = Path.Combine(root, "Translation.xml");
        File.WriteAllText(input, "<LanguageData><Hello>текст</Hello></LanguageData>");

        try
        {
            await CheckExternalOperationAsync(settings, input, healthy, missing);
            using var restarted = new ModKitWorkspace(settings);
            Assert.True(restarted.RefreshPlugins(restarted.Snapshot.Version));
            Assert.Contains(restarted.Snapshot.PluginOperations.Plugins, plugin => plugin.Folder == healthy && !plugin.Enabled);
            Assert.Equal("builtin:structure", Assert.Single(restarted.Snapshot.PluginOperations.Operations).Id);
            Assert.False(restarted.TryRunPluginOperation(restarted.Snapshot.Version, healthy, new Dictionary<string, string>()));
        }
        finally
        {
            // Windows retains mapped assemblies until the collectible load context is collected.
            GC.Collect();
            GC.WaitForPendingFinalizers();
            GC.Collect();
        }
    }

    private static async Task CheckExternalOperationAsync(string settings, string input, string healthy, string missing)
    {
        using var workspace = new ModKitWorkspace(settings);
        Assert.True(workspace.RefreshPlugins(workspace.Snapshot.Version));
        Assert.True(workspace.SetPluginEnabled(workspace.Snapshot.Version, missing, enabled: true));
        PluginInfo broken = Assert.Single(workspace.Snapshot.PluginOperations.Plugins, plugin => plugin.Folder == missing);
        Assert.False(broken.Enabled);
        Assert.Contains("RimLang.XmlOverview", broken.Error);
        Assert.Equal("builtin:structure", Assert.Single(workspace.Snapshot.PluginOperations.Operations).Id);

        Assert.True(workspace.SetPluginEnabled(workspace.Snapshot.Version, healthy, enabled: true));
        Assert.Contains(workspace.Snapshot.PluginOperations.Operations, operation => operation.Id == healthy);
        Assert.True(workspace.TryRunPluginOperation(workspace.Snapshot.Version, healthy, new Dictionary<string, string>
        {
            ["source"] = input,
            ["label"] = "Проверка зависимости"
        }));
        await workspace.PrepareExitAsync(stopOperation: false).WaitAsync(TimeSpan.FromSeconds(10));

        var run = Assert.IsType<PluginRun>(workspace.Snapshot.PluginOperations.Run);
        Assert.Null(run.Error);
        Assert.Equal("Проверка зависимости", run.Result?.Summary);
        Assert.Contains(new OperationRow("Корневой элемент", "LanguageData"), run.Result!.Rows);
    }

    private static void InstallFixture(string root, string id, bool includeDependency)
    {
        string destination = Directory.CreateDirectory(Path.Combine(root, "plugins", id)).FullName;
        string fixture = Path.Combine(AppContext.BaseDirectory, "Fixtures", "DependentPlugin");
        foreach (string file in new[] { "RimLang.DependentPlugin.dll", "RimLang.DependentPlugin.deps.json", "RimLang.XmlOverview.dll" })
        {
            if (includeDependency || file != "RimLang.XmlOverview.dll")
                File.Copy(Path.Combine(fixture, file), Path.Combine(destination, file));
        }

        var manifest = new
        {
            id,
            name = id,
            version = "1.0.0",
            sdkVersion = PluginSdkVersion.Current,
            assembly = "RimLang.DependentPlugin.dll",
            entryType = "RimLang.DependentPlugin.DependentOperation"
        };
        File.WriteAllText(Path.Combine(destination, "plugin.json"), JsonSerializer.Serialize(manifest));
    }

    private sealed class InlineProgress(Action<OperationProgress> report) : IProgress<OperationProgress>
    {
        public void Report(OperationProgress value) => report(value);
    }
}
