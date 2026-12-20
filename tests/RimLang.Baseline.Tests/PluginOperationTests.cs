using System.Diagnostics;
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

        PluginOperationsSnapshot active = await RunHostAsync(settings, input);
        PluginInfo broken = Assert.Single(active.Plugins, plugin => plugin.Folder == missing);
        Assert.False(broken.Enabled);
        Assert.Contains("RimLang.XmlOverview", broken.Error);
        Assert.Contains(active.Operations, operation => operation.Id == "builtin:structure");
        Assert.Contains(active.Operations, operation => operation.Id == healthy);
        Assert.DoesNotContain(active.Operations, operation => operation.Id == missing);
        var run = Assert.IsType<PluginRun>(active.Run);
        Assert.Null(run.Error);
        Assert.Equal("Проверка зависимости", run.Result?.Summary);
        Assert.Contains(new OperationRow("Корневой элемент", "LanguageData"), run.Result!.Rows);

        PluginOperationsSnapshot restarted = await RunHostAsync(settings);
        Assert.Contains(restarted.Plugins, plugin => plugin.Folder == healthy && !plugin.Enabled);
        Assert.Equal("builtin:structure", Assert.Single(restarted.Operations).Id);
    }

    private static async Task<PluginOperationsSnapshot> RunHostAsync(string settings, string? input = null)
    {
        // A separate process releases mapped DLLs before the test deletes its plugin copies.
        var start = new ProcessStartInfo(Environment.GetEnvironmentVariable("DOTNET_HOST_PATH") ?? "dotnet")
        {
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true
        };
        start.ArgumentList.Add(Path.Combine(AppContext.BaseDirectory, "RimLang.PluginTestHost.dll"));
        start.ArgumentList.Add(settings);
        if (input is not null)
            start.ArgumentList.Add(input);

        using Process process = Process.Start(start) ?? throw new InvalidOperationException("Не удалось запустить тестовый хост.");
        Task<string> output = process.StandardOutput.ReadToEndAsync();
        Task<string> errors = process.StandardError.ReadToEndAsync();
        try
        {
            await process.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(20));
        }
        finally
        {
            if (!process.HasExited)
            {
                process.Kill(entireProcessTree: true);
                await process.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(10));
            }
        }

        Assert.True(process.ExitCode == 0, await errors);
        return Assert.IsType<PluginOperationsSnapshot>(JsonSerializer.Deserialize<PluginOperationsSnapshot>(await output));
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
