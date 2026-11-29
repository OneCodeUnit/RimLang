using RimLang.Core.Common;
using RimLang.Core.Modules.GameLocalization;
using RimLang.UpdateGameText.Logic;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace RimLang.UpdateGameText.Tests;

public class LanguageUpdateWorkflowTests
{
    /// <summary>Обновлятор-заглушка: результаты шагов задаются в тесте, вызовы записываются.</summary>
    private sealed class FakeLanguageUpdater : ILanguageUpdater
    {
        public OperationResult CheckResult { get; set; } = OperationResult.Ok("Требуется обновление");
        public OperationResult DownloadResult { get; set; } = OperationResult.Ok("Загружено");
        public OperationResult ApplyResult { get; set; } = OperationResult.Ok("Установлено");
        public string Sha { get; set; } = "newsha1234";

        public List<string> Calls { get; } = [];
        public bool? DryRunPassed { get; private set; }

        public Task<OperationResult> CheckVersionAsync(string sha, string repo)
        {
            Calls.Add("check");
            return Task.FromResult(CheckResult);
        }

        public Task<OperationResult> DownloadUpdateAsync(string repo)
        {
            Calls.Add("download");
            return Task.FromResult(DownloadResult);
        }

        public Task<OperationResult> ApplyUpdateAsync(string gamePath, string language, bool dryRun = false)
        {
            Calls.Add("apply");
            DryRunPassed = dryRun;
            return Task.FromResult(ApplyResult);
        }

        public string GetSha() => Sha;
    }

    private static Task<bool> RunAsync(
        FakeLanguageUpdater updater,
        GameTextSettings settings,
        bool userConfirms,
        List<string>? log = null) =>
        new LanguageUpdateWorkflow(updater).RunAsync(settings, "C:\\Game", _ => userConfirms, (log ?? []).Add);

    [Fact]
    public async Task RunAsync_Success_InstallsAndStoresNewSha()
    {
        var updater = new FakeLanguageUpdater();
        var settings = new GameTextSettings();

        bool installed = await RunAsync(updater, settings, userConfirms: true);

        Assert.True(installed);
        Assert.Equal(["check", "download", "apply"], updater.Calls);
        Assert.Equal("newsha1234", settings.Sha);
    }

    [Fact]
    public async Task RunAsync_NoUpdateNeeded_StopsAfterCheck()
    {
        var updater = new FakeLanguageUpdater { CheckResult = OperationResult.Fail("Обновление не требуется") };
        var settings = new GameTextSettings();

        bool installed = await RunAsync(updater, settings, userConfirms: true);

        Assert.False(installed);
        Assert.Equal(["check"], updater.Calls);
        Assert.Equal(GameTextSettings.InitialSha, settings.Sha);
    }

    [Fact]
    public async Task RunAsync_UserDeclines_DoesNotDownload()
    {
        var updater = new FakeLanguageUpdater();
        var log = new List<string>();

        bool installed = await RunAsync(updater, new GameTextSettings(), userConfirms: false, log);

        Assert.False(installed);
        Assert.Equal(["check"], updater.Calls);
        Assert.Contains("Установка отменена пользователем.", log);
    }

    [Fact]
    public async Task RunAsync_DownloadFails_DoesNotApplyOrStoreSha()
    {
        var updater = new FakeLanguageUpdater { DownloadResult = OperationResult.Fail("Нет сети") };
        var settings = new GameTextSettings();

        bool installed = await RunAsync(updater, settings, userConfirms: true);

        Assert.False(installed);
        Assert.Equal(["check", "download"], updater.Calls);
        Assert.Equal(GameTextSettings.InitialSha, settings.Sha);
    }

    [Fact]
    public async Task RunAsync_ApplyFails_DoesNotStoreSha()
    {
        var updater = new FakeLanguageUpdater { ApplyResult = OperationResult.Fail("Не та папка") };
        var settings = new GameTextSettings();

        bool installed = await RunAsync(updater, settings, userConfirms: true);

        Assert.False(installed);
        Assert.Equal(GameTextSettings.InitialSha, settings.Sha);
    }

    [Fact]
    public async Task RunAsync_DebugMode_RunsDryAndKeepsSha()
    {
        var updater = new FakeLanguageUpdater();
        var settings = new GameTextSettings { DebugMode = true };

        bool installed = await RunAsync(updater, settings, userConfirms: true);

        Assert.False(installed);
        Assert.True(updater.DryRunPassed);
        Assert.Equal(GameTextSettings.InitialSha, settings.Sha);
    }

    [Fact]
    public async Task RunAsync_LogsEveryStepMessage()
    {
        var updater = new FakeLanguageUpdater();
        var log = new List<string>();

        await RunAsync(updater, new GameTextSettings(), userConfirms: true, log);

        Assert.Contains("Требуется обновление", log);
        Assert.Contains("Загружено", log);
        Assert.Contains("Установлено", log);
        Assert.Contains("Локализация успешно обновлена.", log);
    }
}
