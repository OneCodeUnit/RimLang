using RimLang.Application.Files;
using RimLang.Core.Models.Morpher;
using RimLang.Core.Services;
using RimLang.ModKit.Logic;

namespace RimLang.Web.Tests;

public class ModKitDeclensionTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Morphology_PreservesFirstResultWhenSecondRequestFailsOrIsCancelled(bool cancel)
    {
        DirectoryInfo temp = Directory.CreateTempSubdirectory("RimLang-morpher-");
        string root = LocalPathPicker.ResolveDirectory(temp.FullName);
        var morpher = new ControlledMorpher(cancel);
        var workspace = new ModKitWorkspace(Path.Combine(root, "settings.json"), morpher: morpher);
        try
        {
            string mod = Directory.CreateDirectory(Path.Combine(root, "Mod")).FullName;
            string def = Directory.CreateDirectory(Path.Combine(mod, "Common", "Languages", "Russian", "DefInjected", "ThingDef")).FullName;
            File.WriteAllText(Path.Combine(def, "Names.xml"),
                "<LanguageData><First.label>лапа</First.label><Second.label>нога</Second.label></LanguageData>");
            Assert.Null(workspace.SelectModFolder(mod, workspace.Snapshot.Version));
            Assert.True(workspace.SelectTool("cases", workspace.Snapshot.Version));
            Assert.True(workspace.TryCollectWords(workspace.Snapshot.Version));
            await WaitForIdleAsync(workspace);
            Assert.Equal(2, workspace.Snapshot.Declension.Collection?.Words.Count);
            Assert.True(workspace.TryDecline(workspace.Snapshot.Version, confirmed: false));
            await morpher.SecondStarted.Task.WaitAsync(TimeSpan.FromSeconds(10));
            Assert.Equal("лапа", Assert.Single(workspace.Snapshot.Declension.Forms!).Entry.Word);
            if (cancel)
                workspace.Stop(workspace.Snapshot.Version);

            await WaitForIdleAsync(workspace);
            DeclensionInput result = workspace.Snapshot.Declension;
            var received = Assert.Single(result.Forms!);
            Assert.Equal("лапа", received.Entry.Word);
            Assert.Equal("лапы", received.Forms!.Genitive);
            Assert.Equal(1, result.Written);
            Assert.Equal(cancel, result.WasCancelled);
            Assert.Equal(cancel, morpher.SecondCancelled);
            Assert.Equal(cancel, workspace.Snapshot.Error is null);
            Assert.Equal(2, morpher.FormRequests);
            Assert.False(workspace.TryDecline(workspace.Snapshot.Version, confirmed: false));
            Assert.Equal(1, morpher.QuotaRequests);
            string info = Path.Combine(mod, "Common", "Languages", "Russian", "WordInfo");
            Assert.Contains("лапа; лапы;", File.ReadAllText(Path.Combine(info, "Case.txt")));
            Assert.Contains("лапа", File.ReadAllText(Path.Combine(info, "Gender", "Female.txt")));
        }
        finally
        {
            await workspace.PrepareExitAsync(stopOperation: true).WaitAsync(TimeSpan.FromSeconds(10));
            temp.Delete(recursive: true);
        }
    }

    private static async Task WaitForIdleAsync(ModKitWorkspace workspace)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        while (workspace.Snapshot.IsRunning)
            await Task.Delay(25, timeout.Token);
    }

    private sealed class ControlledMorpher(bool waitForCancellation) : IMorpherService
    {
        public TaskCompletionSource SecondStarted { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public int FormRequests { get; private set; }
        public int QuotaRequests { get; private set; }
        public bool SecondCancelled { get; private set; }

        public Task<int?> GetRequestLimitAsync()
        {
            QuotaRequests++;
            return Task.FromResult<int?>(10);
        }

        public async Task<WordForms?> GetWordFormsAsync(string word, CancellationToken cancellationToken = default)
        {
            FormRequests++;
            if (FormRequests == 1)
                return new WordForms { Genitive = "лапы" };

            SecondStarted.TrySetResult();
            if (!waitForCancellation)
                throw new HttpRequestException("Сервис недоступен.");
            try
            {
                await Task.Delay(Timeout.Infinite, cancellationToken);
                return null;
            }
            catch (OperationCanceledException)
            {
                SecondCancelled = true;
                throw;
            }
        }
    }
}
