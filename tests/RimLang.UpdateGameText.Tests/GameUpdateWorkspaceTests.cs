using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using RimLang.Application.Files;
using RimLang.UpdateGameText;
using RimLang.UpdateGameText.Logic;
using RimLang.Core.Modules.GameLocalization;

namespace RimLang.UpdateGameText.Tests;

public sealed class GameUpdateWorkspaceTests : IDisposable
{
    private const string OldSha = "0123456789abcdef0123456789abcdef01234567";
    private const string NewSha = "abcdef0123456789abcdef0123456789abcdef01";
    private readonly DirectoryInfo _temp = Directory.CreateTempSubdirectory("RimLang-game-tests-");
    private readonly string _game;
    private readonly string _settings;
    private readonly string _oldCore;
    private readonly string _oldRoyalty;
    private readonly string _english;

    public GameUpdateWorkspaceTests()
    {
        string root = LocalPathPicker.ResolveDirectory(_temp.FullName);
        _game = Path.Combine(root, "Моя игра");
        _settings = Path.Combine(root, "settings", "game-text.json");
        _oldCore = Write(_game, "Data/Core/Languages/Russian (GitHub)/Old.xml", "старый Core");
        _oldRoyalty = Write(_game, "Data/Royalty/Languages/Russian (GitHub)/Old.xml", "старый Royalty");
        _english = Write(_game, "Data/Core/Languages/English/English.xml", "English");
        Directory.CreateDirectory(Path.Combine(_game, "Data", "Odyssey"));
        new GameTextSettings { GamePath = _game, Sha = OldSha }.Save(_settings);
    }

    [Fact]
    public async Task CheckDistinguishesCurrentFromFailureAndConfirmationIsRequired()
    {
        var source = new TestSource { Revision = OldSha };
        var workspace = new GameUpdateWorkspace(_settings, source);
        Assert.True(workspace.Check(workspace.Snapshot.Version));
        Assert.Equal(GameUpdateStatus.Current, (await FinishedAsync(workspace)).Status);

        source.CheckError = new HttpRequestException();
        Assert.True(workspace.Check(workspace.Snapshot.Version));
        var failed = await FinishedAsync(workspace);
        Assert.Equal(GameUpdateStatus.Failed, failed.Status);
        Assert.Contains("Не удалось проверить версию", failed.Message);
        Assert.Null(failed.CheckedRevision);

        source.CheckError = null;
        source.Revision = NewSha;
        Assert.True(workspace.Check(workspace.Snapshot.Version));
        var available = await FinishedAsync(workspace);
        Assert.Equal(GameUpdateStatus.UpdateAvailable, available.Status);
        Assert.True(workspace.Decline(available.Version));
        Assert.False(workspace.Install(available.Version));
        Assert.Empty(source.Downloads);
        AssertOriginal();
    }

    [Theory]
    [InlineData(65536, false)]
    [InlineData(100001, false)]
    [InlineData(100001, true)]
    public void ZipDirectory_CountsActualHeadersBeforeOpeningZip64(int count, bool understate)
    {
        using var stream = new MemoryStream();
        using (var zip = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
            for (int i = 0; i < count; i++)
                zip.CreateEntry("repo/a");

        if (understate)
        {
            // В обеих графах числа записей ZIP64 указываем одну запись.
            stream.Position = stream.Length - 22 - 20 - 56 + 24;
            using var writer = new BinaryWriter(stream, System.Text.Encoding.UTF8, leaveOpen: true);
            writer.Write(1L);
            writer.Write(1L);
        }

        if (count <= 100000)
            ZipDirectory.Validate(stream, CancellationToken.None);
        else
            Assert.Contains("слишком много", Assert.Throws<InvalidDataException>(() =>
                ZipDirectory.Validate(stream, CancellationToken.None)).Message);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task CheckedInstalledRevisionCanBeReinstalledAfterConfirmation(bool dryRun)
    {
        var source = new TestSource { Revision = OldSha };
        var workspace = new GameUpdateWorkspace(_settings, source);
        Assert.True(workspace.SaveOptions(workspace.Snapshot.Version, workspace.Snapshot.Options with { DryRun = dryRun }));
        Assert.True(workspace.Check(workspace.Snapshot.Version));
        var current = await FinishedAsync(workspace);
        Assert.Equal(GameUpdateStatus.Current, current.Status);
        Assert.False(workspace.Install(current.Version));
        Assert.True(workspace.PreviewReinstall(current.Version));
        var firstConfirmation = workspace.Snapshot;
        Assert.True(workspace.Decline(firstConfirmation.Version));
        Assert.False(workspace.Install(firstConfirmation.Version));
        Assert.Empty(source.Downloads);
        AssertOriginal();

        Assert.True(workspace.Check(workspace.Snapshot.Version));
        Assert.True(workspace.PreviewReinstall((await FinishedAsync(workspace)).Version));
        Assert.True(workspace.Install(workspace.Snapshot.Version));
        var completed = await FinishedAsync(workspace);
        Assert.Equal(dryRun ? GameUpdateStatus.DryRun : GameUpdateStatus.Installed, completed.Status);
        Assert.Contains("Odyssey", completed.Modules);
        Assert.Equal((GameTextSettings.DefaultRepository, OldSha), Assert.Single(source.Downloads));
        Assert.Equal(OldSha, GameTextSettings.Load(_settings).Sha);
        Assert.Equal("English", File.ReadAllText(_english));
        string restored = Path.Combine(_game, "Data", "Odyssey", "Languages", GameTextSettings.DefaultLanguage, "Keyed", "New.xml");
        if (dryRun)
        {
            Assert.False(File.Exists(restored));
            Assert.False(File.Exists(Path.Combine(_game, "Data", ".rimlang.lock")));
            AssertOriginal();
        }
        else
            Assert.Equal("новый Odyssey", File.ReadAllText(restored));
    }

    [Theory]
    [InlineData("repo/../../extracted-other/file.xml")]
    [InlineData("repo/../../extracted-other/")]
    [InlineData(@"repo/..\..\extracted-other\file.xml")]
    public async Task ArchiveRejectsPathsOutsideDestinationBeforeCreatingFilesOrDirectories(string entry)
    {
        string archivePath = Path.Combine(_temp.FullName, "translation.zip");
        using (var archive = ZipFile.Open(archivePath, ZipArchiveMode.Create))
            archive.CreateEntry(entry);

        string destination = Path.Combine(_temp.FullName, "extracted");
        await Assert.ThrowsAsync<InvalidDataException>(() =>
            TranslationArchive.ExtractAsync(archivePath, destination, CancellationToken.None));
        Assert.False(Directory.Exists(Path.Combine(_temp.FullName, "extracted-other")));
    }

    [Fact]
    public async Task PinnedArchiveAndDryRunLeaveOldFilesAndShaOnDownloadFailure()
    {
        var source = new TestSource { DownloadError = new HttpRequestException() };
        var workspace = new GameUpdateWorkspace(_settings, source);
        Assert.True(workspace.Check(workspace.Snapshot.Version));
        var available = await FinishedAsync(workspace);
        source.Revision = OldSha;
        Assert.True(workspace.Install(available.Version));
        var failed = await FinishedAsync(workspace);
        Assert.Equal(GameUpdateStatus.Failed, failed.Status);
        Assert.Contains("Не удалось загрузить архив", failed.Message);
        Assert.Equal((GameTextSettings.DefaultRepository, NewSha), Assert.Single(source.Downloads));
        AssertOriginal();

        source.Revision = NewSha;
        source.DownloadError = null;
        Assert.True(workspace.SaveOptions(failed.Version, failed.Options with { DryRun = true }));
        byte[] savedBeforeDryRun = File.ReadAllBytes(_settings);
        Assert.True(workspace.Check(workspace.Snapshot.Version));
        Assert.True(workspace.Install((await FinishedAsync(workspace)).Version));
        var preview = await FinishedAsync(workspace);
        Assert.Equal(GameUpdateStatus.DryRun, preview.Status);
        Assert.Equal(new[] { "Core", "Odyssey", "Royalty" }, preview.Modules);
        Assert.False(Directory.Exists(Path.Combine(_game, "Data", "Odyssey", "Languages")));
        Assert.Equal(savedBeforeDryRun, File.ReadAllBytes(_settings));
        Assert.True(workspace.PreviewDelete(preview.Version));
        Assert.Equal(GameUpdateStatus.Ready, workspace.Snapshot.Status);
        Assert.False(workspace.Delete(workspace.Snapshot.Version));
        AssertOriginal();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task UnusableArchiveLeavesGameAndSettingsIntactAndRemovesDownload(bool emptyZip)
    {
        string? download = null;
        var source = new TestSource
        {
            WriteArchive = destination =>
            {
                download = Assert.IsType<FileStream>(destination).Name;
                if (emptyZip)
                {
                    using var archive = new ZipArchive(destination, ZipArchiveMode.Create, leaveOpen: true);
                }
                else
                    destination.Write("incomplete download"u8);
            }
        };
        var workspace = new GameUpdateWorkspace(_settings, source);
        byte[] settings = File.ReadAllBytes(_settings);
        Assert.True(workspace.Check(workspace.Snapshot.Version));
        Assert.True(workspace.Install((await FinishedAsync(workspace)).Version));

        var failed = await FinishedAsync(workspace);
        Assert.Equal(GameUpdateStatus.Failed, failed.Status);
        Assert.False(string.IsNullOrWhiteSpace(failed.Message));
        Assert.Equal((GameTextSettings.DefaultRepository, NewSha), Assert.Single(source.Downloads));
        Assert.Equal(settings, File.ReadAllBytes(_settings));
        AssertOriginal();
        Assert.False(File.Exists(Path.Combine(_game, "Data", ".rimlang.lock")));
        Assert.NotNull(download);
        Assert.False(Directory.Exists(Path.GetDirectoryName(download)));
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public async Task ModuleWithoutTranslationIsSkipped(bool dryRun, bool includeRoyalty)
    {
        var source = new TestSource
        {
            WriteArchive = destination =>
            {
                using var zip = new ZipArchive(destination, ZipArchiveMode.Create, leaveOpen: true);
                using (var file = zip.CreateEntry("repo/Core/README.md").Open())
                    file.Write("notes"u8);
                zip.CreateEntry("repo/Core/Keyed/Empty.xml");
                if (includeRoyalty)
                {
                    using var file = zip.CreateEntry("repo/Royalty/Strings/Names.txt").Open();
                    file.Write("name"u8);
                }
            }
        };
        var workspace = new GameUpdateWorkspace(_settings, source);
        Assert.True(workspace.SaveOptions(workspace.Snapshot.Version, workspace.Snapshot.Options with { DryRun = dryRun }));
        Assert.True(workspace.Check(workspace.Snapshot.Version));
        Assert.True(workspace.Install((await FinishedAsync(workspace)).Version));
        var result = await FinishedAsync(workspace);

        Assert.Equal("старый Core", File.ReadAllText(_oldCore));
        Assert.Equal("English", File.ReadAllText(_english));
        if (includeRoyalty)
        {
            Assert.Equal(dryRun ? GameUpdateStatus.DryRun : GameUpdateStatus.Installed, result.Status);
            Assert.Equal("Royalty", Assert.Single(result.Modules));
        }
        else
            Assert.Equal(GameUpdateStatus.Failed, result.Status);

        bool installed = includeRoyalty && !dryRun;
        if (installed)
            Assert.Equal("name", File.ReadAllText(Path.Combine(Path.GetDirectoryName(_oldRoyalty)!, "Strings", "Names.txt")));
        else
            AssertOriginal();
        Assert.Equal(installed ? NewSha : OldSha, new GameUpdateWorkspace(_settings, source).Snapshot.InstalledRevision);
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public async Task ModuleSuffixDoesNotMatchAnotherModule(bool dryRun, bool includeRoyalty)
    {
        var source = new TestSource
        {
            WriteArchive = destination =>
            {
                using var zip = new ZipArchive(destination, ZipArchiveMode.Create, leaveOpen: true);
                using (var file = zip.CreateEntry("repo/Hardcore/Keyed/New.xml").Open())
                    file.Write("<wrong/>"u8);
                if (includeRoyalty)
                {
                    using var file = zip.CreateEntry("repo/royalty/Keyed/New.xml").Open();
                    file.Write("<royalty/>"u8);
                }
            }
        };
        byte[] core = File.ReadAllBytes(_oldCore);
        byte[] english = File.ReadAllBytes(_english);
        var workspace = new GameUpdateWorkspace(_settings, source);
        var state = workspace.Snapshot;
        Assert.True(workspace.SaveOptions(state.Version, state.Options with { DryRun = dryRun }));
        Assert.True(workspace.Check(workspace.Snapshot.Version));
        Assert.True(workspace.Install((await FinishedAsync(workspace)).Version));
        var result = await FinishedAsync(workspace);

        if (includeRoyalty)
        {
            Assert.Equal(dryRun ? GameUpdateStatus.DryRun : GameUpdateStatus.Installed, result.Status);
            Assert.Equal("Royalty", Assert.Single(result.Modules));
        }
        else
            Assert.Equal(GameUpdateStatus.Failed, result.Status);

        Assert.Equal(core, File.ReadAllBytes(_oldCore));
        Assert.Equal(english, File.ReadAllBytes(_english));
        Assert.False(File.Exists(InstalledFile(_oldCore)));
        bool installed = includeRoyalty && !dryRun;
        if (installed)
            Assert.Equal("<royalty/>", File.ReadAllText(InstalledFile(_oldRoyalty)));
        else
            AssertOriginal();
        Assert.Equal(installed ? NewSha : OldSha, new GameUpdateWorkspace(_settings, source).Snapshot.InstalledRevision);
    }

    [Fact]
    public async Task FailureAfterFirstModuleRollsBackAndRetryInstallsThenDeletes()
    {
        var source = new TestSource();
        bool fail = true;
        var moves = new List<string>();
        var workspace = new GameUpdateWorkspace(_settings, source, module =>
        {
            moves.Add(module);
            if (fail)
            {
                Assert.False(File.Exists(_oldCore));
                Assert.True(File.Exists(_oldRoyalty));
                throw new IOException("Сбой после первого модуля.");
            }
        });

        Assert.True(workspace.Check(workspace.Snapshot.Version));
        Assert.True(workspace.Install((await FinishedAsync(workspace)).Version));
        Assert.Equal(GameUpdateStatus.Failed, (await FinishedAsync(workspace)).Status);
        Assert.Equal("Core", Assert.Single(moves));
        AssertOriginal();
        Assert.False(Directory.Exists(Path.Combine(_game, "Data", "Odyssey", "Languages")));

        fail = false;
        source.DownloadGate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        Assert.True(workspace.Check(workspace.Snapshot.Version));
        var available = await FinishedAsync(workspace);
        Assert.True(workspace.Install(available.Version));
        Assert.False(workspace.Install(available.Version));
        Assert.False(workspace.PreviewDelete(workspace.Snapshot.Version));
        source.DownloadGate.SetResult();
        var installed = await FinishedAsync(workspace);
        Assert.Equal(GameUpdateStatus.Installed, installed.Status);
        Assert.Equal(NewSha, new GameUpdateWorkspace(_settings, source).Snapshot.InstalledRevision);
        Assert.Equal("новый Core", File.ReadAllText(InstalledFile(_oldCore)));
        Assert.Equal("новый Royalty", File.ReadAllText(InstalledFile(_oldRoyalty)));
        Assert.Equal("English", File.ReadAllText(_english));
        Assert.False(File.Exists(_oldCore));

        Assert.True(workspace.PreviewDelete(installed.Version));
        var deletion = workspace.Snapshot;
        Assert.Equal(new[] { "Core", "Odyssey", "Royalty" }, deletion.Modules);
        Assert.True(workspace.Decline(deletion.Version));
        Assert.False(workspace.Delete(deletion.Version));
        Assert.True(File.Exists(InstalledFile(_oldCore)));
        Assert.True(workspace.PreviewDelete(workspace.Snapshot.Version));
        deletion = workspace.Snapshot;
        Assert.True(workspace.Delete(deletion.Version));
        Assert.False(workspace.Delete(deletion.Version));
        Assert.Equal(GameUpdateStatus.Deleted, (await FinishedAsync(workspace)).Status);
        Assert.False(Directory.Exists(Path.GetDirectoryName(_oldCore)));
        Assert.False(Directory.Exists(Path.GetDirectoryName(_oldRoyalty)));
        Assert.Equal(GameTextSettings.InitialSha, GameTextSettings.Load(_settings).Sha);
        Assert.Equal("English", File.ReadAllText(_english));
        AssertNoWorkDirectories();
    }

    [Fact]
    public async Task FailedRollbackKeepsTheOriginalTranslationAvailableForRecovery()
    {
        string? retained = null;
        byte[] originalCore = File.ReadAllBytes(_oldCore);
        byte[] settings = File.ReadAllBytes(_settings);
        var workspace = new GameUpdateWorkspace(_settings, new TestSource(), module =>
        {
            Assert.Equal("Core", module);
            string languages = Path.Combine(_game, "Data", module, "Languages");
            retained = Assert.Single(Directory.GetDirectories(languages, ".rimlang-*"));
            Directory.CreateDirectory(Path.Combine(retained, "new"));
            throw new IOException("Сбой после замены Core.");
        });

        Assert.True(workspace.Check(workspace.Snapshot.Version));
        Assert.True(workspace.Install((await FinishedAsync(workspace)).Version));
        var failed = await FinishedAsync(workspace);

        Assert.Equal(GameUpdateStatus.Failed, failed.Status);
        Assert.NotNull(retained);
        Assert.Contains("Не удалось полностью восстановить перевод", failed.Message);
        Assert.Contains(retained, failed.Message);
        Assert.Equal(retained, Assert.Single(Directory.GetDirectories(_game, ".rimlang-*", SearchOption.AllDirectories)));
        Assert.Equal(originalCore, File.ReadAllBytes(Path.Combine(retained, "previous", Path.GetFileName(_oldCore))));
        Assert.Equal("старый Royalty", File.ReadAllText(_oldRoyalty));
        Assert.Equal("English", File.ReadAllText(_english));
        Assert.Equal(settings, File.ReadAllBytes(_settings));
        Assert.Equal(OldSha, new GameUpdateWorkspace(_settings, new TestSource()).Snapshot.InstalledRevision);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ActiveInstallBlocksWritesFromAnotherWorkspace(bool delete)
    {
        string secondSettings = Path.Combine(Path.GetDirectoryName(_settings)!, "second.json");
        new GameTextSettings { GamePath = _game, Sha = OldSha }.Save(secondSettings);
        var source = new TestSource();
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var first = new GameUpdateWorkspace(_settings, source, module =>
        {
            if (module == "Core")
            {
                entered.SetResult();
                release.Task.WaitAsync(TimeSpan.FromSeconds(15)).GetAwaiter().GetResult();
            }
        });
        var second = new GameUpdateWorkspace(secondSettings, new TestSource { Revision = new string('f', 40) });

        Assert.True(delete ? second.PreviewDelete(second.Snapshot.Version) : second.Check(second.Snapshot.Version));
        var confirmed = await FinishedAsync(second);
        Assert.True(first.Check(first.Snapshot.Version));
        Assert.True(first.Install((await FinishedAsync(first)).Version));
        try
        {
            await entered.Task.WaitAsync(TimeSpan.FromSeconds(10));
            Assert.True(delete ? second.Delete(confirmed.Version) : second.Install(confirmed.Version));
            var blocked = await FinishedAsync(second);
            Assert.Equal(GameUpdateStatus.Failed, blocked.Status);
            Assert.Contains("Не удалось заблокировать папку игры", blocked.Message);
            Assert.Equal(OldSha, GameTextSettings.Load(secondSettings).Sha);
            Assert.Equal("старый Royalty", File.ReadAllText(_oldRoyalty));
        }
        finally
        {
            release.TrySetResult();
            await FinishedAsync(first);
        }

        Assert.Equal(GameUpdateStatus.Installed, first.Snapshot.Status);
        Assert.Equal(NewSha, GameTextSettings.Load(_settings).Sha);
        Assert.Equal("новый Core", File.ReadAllText(InstalledFile(_oldCore)));
        Assert.Equal("новый Royalty", File.ReadAllText(InstalledFile(_oldRoyalty)));
        Assert.True(second.PreviewDelete(second.Snapshot.Version));
        Assert.True(second.Delete(second.Snapshot.Version));
        Assert.Equal(GameUpdateStatus.Deleted, (await FinishedAsync(second)).Status);
        Assert.Equal("English", File.ReadAllText(_english));
        AssertNoWorkDirectories();
    }

    [Fact]
    public async Task SettingsChangeInvalidatesConfirmationAndConfirmedResetPreservesGameData()
    {
        var source = new TestSource();
        var workspace = new GameUpdateWorkspace(_settings, source);
        string anotherGame = Path.Combine(Path.GetDirectoryName(_game)!, "Другая игра");
        Directory.CreateDirectory(Path.Combine(anotherGame, "Data"));
        foreach (Func<GameUpdateOptions, GameUpdateOptions> change in new Func<GameUpdateOptions, GameUpdateOptions>[]
        {
            options => options with { Repository = "owner/other" },
            options => options with { Language = "Русский" },
            options => options with { GamePath = anotherGame }
        })
        {
            Assert.True(workspace.Check(workspace.Snapshot.Version));
            var available = await FinishedAsync(workspace);
            Assert.True(workspace.SaveOptions(available.Version, change(available.Options)));
            Assert.False(workspace.Install(available.Version));
            Assert.False(workspace.Install(workspace.Snapshot.Version));
            Assert.Equal(GameTextSettings.InitialSha, workspace.Snapshot.InstalledRevision);
        }

        Assert.Empty(source.Downloads);
        Assert.True(workspace.PreviewReset(workspace.Snapshot.Version));
        var reset = workspace.Snapshot;
        Assert.True(workspace.Decline(reset.Version));
        Assert.False(workspace.Reset(reset.Version));
        Assert.True(workspace.PreviewReset(workspace.Snapshot.Version));
        Assert.True(workspace.Reset(workspace.Snapshot.Version));
        var settings = GameTextSettings.Load(_settings);
        Assert.Equal(string.Empty, settings.GamePath);
        Assert.Equal(GameTextSettings.DefaultRepository, settings.Repository);
        Assert.Equal(GameTextSettings.DefaultLanguage, settings.Language);
        Assert.True(File.Exists(_oldCore));
        Assert.True(File.Exists(_oldRoyalty));
    }

    [Fact]
    public async Task FailureSavingShaRestoresGameDataAfterReplaceAndDelete()
    {
        var workspace = new GameUpdateWorkspace(_settings, new TestSource());
        Directory.CreateDirectory(_settings + ".tmp");
        Assert.True(workspace.Check(workspace.Snapshot.Version));
        Assert.True(workspace.Install((await FinishedAsync(workspace)).Version));
        Assert.Equal(GameUpdateStatus.Failed, (await FinishedAsync(workspace)).Status);
        AssertOriginal();

        Assert.True(workspace.PreviewDelete(workspace.Snapshot.Version));
        Assert.True(workspace.Delete(workspace.Snapshot.Version));
        Assert.Equal(GameUpdateStatus.Failed, (await FinishedAsync(workspace)).Status);
        AssertOriginal();
    }

    [Fact]
    public async Task DeleteRequiresNewConfirmationIfALanguageFolderAppears()
    {
        var workspace = new GameUpdateWorkspace(_settings, new TestSource());
        Assert.True(workspace.PreviewDelete(workspace.Snapshot.Version));
        string added = Write(_game, "Data/Odyssey/Languages/Russian (GitHub)/Old.xml", "старый Odyssey");
        Assert.True(workspace.Delete(workspace.Snapshot.Version));
        var failed = await FinishedAsync(workspace);
        Assert.Equal(GameUpdateStatus.Failed, failed.Status);
        Assert.Contains("Список папок перевода изменился", failed.Message);
        Assert.Equal("старый Odyssey", File.ReadAllText(added));
        AssertOriginal();
    }

    [Fact]
    public async Task ExitCancelsDownloadAndJoinsTheOperation()
    {
        var source = new TestSource
        {
            DownloadGate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously),
            DownloadStarted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously)
        };
        var workspace = new GameUpdateWorkspace(_settings, source);
        Assert.True(workspace.Check(workspace.Snapshot.Version));
        Assert.True(workspace.Install((await FinishedAsync(workspace)).Version));
        try { await source.DownloadStarted.Task.WaitAsync(TimeSpan.FromSeconds(10)); }
        finally { await workspace.PrepareExitAsync(stopOperation: true); }

        Assert.Equal(GameUpdateStatus.Ready, workspace.Snapshot.Status);
        Assert.False(workspace.Check(workspace.Snapshot.Version));
        AssertOriginal();
    }

    [Fact]
    public async Task GitHubClientUsesDefaultBranchAndDownloadsOnlyTheRequestedRevision()
    {
        using var handler = new GitHubHandler();
        using var client = new HttpClient(handler);
        var source = new GitHubTranslationSource(client);
        string revision = await source.GetRevisionAsync("owner/repo", CancellationToken.None);
        await using var output = new MemoryStream();
        await source.DownloadAsync("owner/repo", revision, output, CancellationToken.None);
        Assert.Equal(NewSha, revision);
        Assert.Equal(new[]
        {
            "https://api.github.com/repos/owner/repo/commits?per_page=1",
            $"https://api.github.com/repos/owner/repo/zipball/{NewSha}"
        }, handler.Urls);
        Assert.Equal(new byte[] { 1, 2, 3 }, output.ToArray());
    }

    private void AssertOriginal()
    {
        Assert.Equal("старый Core", File.ReadAllText(_oldCore));
        Assert.Equal("старый Royalty", File.ReadAllText(_oldRoyalty));
        Assert.Equal("English", File.ReadAllText(_english));
        Assert.Equal(OldSha, GameTextSettings.Load(_settings).Sha);
        AssertNoWorkDirectories();
    }

    private void AssertNoWorkDirectories() => Assert.Empty(Directory.EnumerateDirectories(_game, ".rimlang-*", SearchOption.AllDirectories));

    private static string InstalledFile(string old) => Path.Combine(Path.GetDirectoryName(old)!, "Keyed", "New.xml");

    private static async Task<GameUpdateSnapshot> FinishedAsync(GameUpdateWorkspace workspace)
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        GameUpdateSnapshot snapshot;
        while ((snapshot = workspace.Snapshot).IsRunning)
            await Task.Delay(10, deadline.Token);
        return snapshot;
    }

    private static string Write(string root, string relativePath, string value)
    {
        string path = Path.Combine(root, relativePath);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, value);
        return path;
    }

    public void Dispose() => _temp.Delete(recursive: true);

    private sealed class TestSource : IGameTranslationSource
    {
        public string Revision { get; set; } = NewSha;
        public Exception? CheckError { get; set; }
        public Exception? DownloadError { get; set; }
        public TaskCompletionSource? DownloadGate { get; set; }
        public TaskCompletionSource? DownloadStarted { get; set; }
        public Action<Stream>? WriteArchive { get; init; }
        public List<(string, string)> Downloads { get; } = [];

        public Task<string> GetRevisionAsync(string repository, CancellationToken cancellationToken) =>
            CheckError is { } error ? Task.FromException<string>(error) : Task.FromResult(Revision);

        public async Task DownloadAsync(string repository, string revision, Stream destination, CancellationToken cancellationToken)
        {
            Downloads.Add((repository, revision));
            DownloadStarted?.SetResult();
            if (DownloadGate is not null)
                await DownloadGate.Task.WaitAsync(cancellationToken);
            if (DownloadError is not null)
                throw DownloadError;
            if (WriteArchive is { } writeArchive)
            {
                writeArchive(destination);
                return;
            }
            using var zip = new ZipArchive(destination, ZipArchiveMode.Create, leaveOpen: true);
            foreach (string module in new[] { "Core", "Royalty", "Odyssey", "Uninstalled", "RimWorldUniverse" })
            {
                using var writer = new StreamWriter(zip.CreateEntry($"owner-repo-{revision}/{module}/Keyed/New.xml").Open());
                writer.Write($"новый {module}");
            }
        }
    }

    private sealed class GitHubHandler : HttpMessageHandler
    {
        public List<string> Urls { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Urls.Add(request.RequestUri!.AbsoluteUri);
            HttpContent content = Urls.Count == 1 ? new StringContent($$"""[{ "sha": "{{NewSha}}" }]""") : new ByteArrayContent([1, 2, 3]);
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = content });
        }
    }
}
