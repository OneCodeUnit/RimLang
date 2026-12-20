using RimLang.Application.Files;
using RimLang.Application.Plugins;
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

    private sealed class InlineProgress(Action<OperationProgress> report) : IProgress<OperationProgress>
    {
        public void Report(OperationProgress value) => report(value);
    }
}
