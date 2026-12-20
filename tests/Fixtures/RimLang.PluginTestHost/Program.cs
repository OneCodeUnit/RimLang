using System.Text.Json;
using RimLang.ModKit.Logic;

using var workspace = new ModKitWorkspace(args[0]);
workspace.RefreshPlugins(workspace.Snapshot.Version);

if (args is [_, var input])
{
    workspace.SetPluginEnabled(workspace.Snapshot.Version, "missing-dependency", enabled: true);
    workspace.SetPluginEnabled(workspace.Snapshot.Version, "dependent", enabled: true);
    workspace.TryRunPluginOperation(workspace.Snapshot.Version, "dependent", new Dictionary<string, string>
    {
        ["source"] = input,
        ["label"] = "Проверка зависимости"
    });
    await workspace.PrepareExitAsync(stopOperation: false);
}

Console.WriteLine(JsonSerializer.Serialize(workspace.Snapshot.PluginOperations));
