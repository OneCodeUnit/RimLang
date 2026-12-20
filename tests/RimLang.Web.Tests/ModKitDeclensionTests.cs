using RimLang.Application.Files;
using RimLang.Core.Models.Morpher;
using RimLang.Core.Services;
using RimLang.ModKit.Logic;
using System.Net;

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

    [Fact]
    public async Task FailedWordInfoWriteCanBeRetriedWithoutAnotherMorpherRequest()
    {
        DirectoryInfo temp = Directory.CreateTempSubdirectory("RimLang-wordinfo-");
        string root = LocalPathPicker.ResolveDirectory(temp.FullName);
        var morpher = new ControlledMorpher(waitForCancellation: false);
        using var workspace = new ModKitWorkspace(Path.Combine(root, "settings.json"), morpher: morpher);
        try
        {
            string mod = Path.Combine(root, "Mod");
            string language = Path.Combine(mod, "Common", "Languages", "Russian");
            string def = Directory.CreateDirectory(Path.Combine(language, "DefInjected", "ThingDef")).FullName;
            File.WriteAllText(Path.Combine(def, "Names.xml"), "<LanguageData><First.label>лапа</First.label></LanguageData>");
            string info = Path.Combine(language, "WordInfo");
            string gender = Path.Combine(Directory.CreateDirectory(Path.Combine(info, "Gender")).FullName, "Female.txt");
            string cases = Path.Combine(info, "Case.txt");
            File.WriteAllText(cases, "старое; а; б; в; г; д");
            File.WriteAllText(gender, "старое\r\n");
            byte[] originalCases = File.ReadAllBytes(cases);
            byte[] originalGender = File.ReadAllBytes(gender);
            Assert.Null(workspace.SelectModFolder(mod, workspace.Snapshot.Version));
            Assert.True(workspace.TryCollectWords(workspace.Snapshot.Version));
            await WaitForIdleAsync(workspace);
            using (File.Open(gender, FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                Assert.True(workspace.TryDecline(workspace.Snapshot.Version, confirmed: false));
                await WaitForIdleAsync(workspace);
                Assert.Contains("Не удалось записать WordInfo", workspace.Snapshot.Error);
                Assert.Equal(info, workspace.Snapshot.Declension.PendingWriteFolder);
                Assert.Equal(0, workspace.Snapshot.Declension.Written);
                Assert.Equal(originalCases, File.ReadAllBytes(cases));
                Assert.Equal(originalGender, File.ReadAllBytes(gender));
                Assert.False(File.Exists(Path.Combine(info, "Plural.txt")));
            }

            Assert.True(workspace.TryRetryWordInfo(workspace.Snapshot.Version));
            await WaitForIdleAsync(workspace);
            var completed = workspace.Snapshot;
            Assert.Equal(1, completed.Declension.Written);
            Assert.Null(completed.Error);
            Assert.Null(completed.Declension.PendingWriteFolder);
            Assert.False(workspace.TryRetryWordInfo(completed.Version));
            Assert.Equal(1, morpher.QuotaRequests);
            Assert.Equal(1, morpher.FormRequests);
            Assert.Single(File.ReadLines(cases), line => line.StartsWith("лапа;", StringComparison.Ordinal));
            Assert.Single(File.ReadLines(Path.Combine(info, "Plural.txt")), line => line == "лапа; лапы");
            Assert.Single(File.ReadLines(gender), line => line == "лапа");
        }
        finally
        {
            await workspace.PrepareExitAsync(stopOperation: true).WaitAsync(TimeSpan.FromSeconds(10));
            temp.Delete(recursive: true);
        }
    }

    [Theory]
    [InlineData(503, false)]
    [InlineData(402, false)]
    [InlineData(495, true)]
    [InlineData(496, true)]
    public async Task MorpherHttpResponseStopsBatchOnlyForServiceErrors(int status, bool continues)
    {
        DirectoryInfo temp = Directory.CreateTempSubdirectory("RimLang-morpher-http-");
        string root = LocalPathPicker.ResolveDirectory(temp.FullName);
        var handler = new MorpherHandler((HttpStatusCode)status);
        using var client = new HttpClient(handler);
        using var workspace = new ModKitWorkspace(Path.Combine(root, "settings.json"), morpher: new MorpherService(client));
        try
        {
            string mod = Path.Combine(root, "Mod");
            string language = Path.Combine(mod, "Common", "Languages", "Russian");
            string def = Directory.CreateDirectory(Path.Combine(language, "DefInjected", "ThingDef")).FullName;
            File.WriteAllText(Path.Combine(def, "Names.xml"),
                "<LanguageData><First.label>лапа</First.label><Second.label>нога</Second.label><Third.label>лиса</Third.label></LanguageData>");
            Assert.Null(workspace.SelectModFolder(mod, workspace.Snapshot.Version));
            Assert.True(workspace.TryCollectWords(workspace.Snapshot.Version));
            await WaitForIdleAsync(workspace);
            Assert.True(workspace.TryDecline(workspace.Snapshot.Version, confirmed: false));
            await WaitForIdleAsync(workspace);

            var completed = workspace.Snapshot;
            Assert.Equal(continues ? 3 : 2, handler.FormRequests);
            Assert.Equal(continues ? 2 : 1, completed.Declension.Written);
            Assert.Equal(continues, completed.Error is null);
            if (!continues)
                Assert.Contains("Морфер", completed.Error);
            string cases = File.ReadAllText(Path.Combine(language, "WordInfo", "Case.txt"));
            Assert.Contains("лапа; лапы;", cases);
            Assert.DoesNotContain("нога;", cases);
            Assert.Equal(continues, cases.Contains("лиса;", StringComparison.Ordinal));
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

    private sealed class MorpherHandler(HttpStatusCode secondStatus) : HttpMessageHandler
    {
        public int FormRequests { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            if (request.RequestUri!.AbsolutePath == "/get-queries-left")
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("10") });

            FormRequests++;
            return Task.FromResult(FormRequests == 2 ? new HttpResponseMessage(secondStatus)
                : new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("""{"Р":"лапы"}""") });
        }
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
                return new WordForms { Genitive = "лапы", Plural = new PluralForms { Nominative = "лапы" } };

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
