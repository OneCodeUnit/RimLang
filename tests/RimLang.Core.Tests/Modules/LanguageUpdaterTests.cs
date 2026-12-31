using RimLang.Core.Models.GitHub;
using RimLang.Core.Modules.GameLocalization;
using RimLang.Core.Services;
using RimLang.Core.Tests.Helpers;
using System;
using System.IO;
using System.IO.Compression;
using System.Threading.Tasks;

namespace RimLang.Core.Tests.Modules;

[Collection("Language updater")]
public class LanguageUpdaterTests
{
    private const string Repo = "Owner/Repo";

    /// <summary>GitHub-заглушка: отдаёт заданный коммит и архив из памяти.</summary>
    private sealed class FakeGitHubService : IGitHubService
    {
        public Root? LatestCommit { get; set; }
        public byte[]? Archive { get; set; }

        public Task<Root?> GetLatestReleaseAsync() => Task.FromResult<Root?>(null);

        public Task<Root?> GetLatestCommitAsync(string repo) => Task.FromResult(LatestCommit);

        public Task<Stream?> GetArchiveAsync(string repo, string branch = "master") =>
            Task.FromResult<Stream?>(Archive is null ? null : new MemoryStream(Archive));
    }

    /// <summary>Архив в формате GitHub: одна корневая папка, внутри папки модулей.</summary>
    private static byte[] CreateArchive(params string[] modules)
    {
        using var memory = new MemoryStream();
        using (var zip = new ZipArchive(memory, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach (string module in modules)
            {
                var entry = zip.CreateEntry($"Repo-master/{module}/Keyed/Strings.xml");
                using var writer = new StreamWriter(entry.Open());
                writer.Write("<LanguageData><A>1</A></LanguageData>");
            }
        }
        return memory.ToArray();
    }

    /// <summary>Папка игры с указанными модулями в Data (с уже существующей папкой Languages).</summary>
    private static string CreateGame(TempDirectory dir, params string[] modules)
    {
        foreach (string module in modules)
            Directory.CreateDirectory(Path.Combine(dir.Path, "Data", module, "Languages"));
        return dir.Path;
    }

    [Fact]
    public async Task Download_RejectsExcessiveExpandedSizeAndClearsPreviousDownload()
    {
        using var dir = new TempDirectory();
        string game = CreateGame(dir, "Core");
        var github = new FakeGitHubService { Archive = CreateArchive("Core") };
        var sut = new LanguageUpdater(github);
        Assert.True((await sut.DownloadUpdateAsync(Repo)).IsSuccess);

        // Изменяем только заявленный размер записи, без распаковки больших данных.
        byte[] archive = github.Archive!;
        int header = archive.AsSpan().IndexOf("PK\x01\x02"u8);
        System.Buffers.Binary.BinaryPrimitives.WriteUInt32LittleEndian(archive.AsSpan(header + 24), 1073741825);
        var result = await sut.DownloadUpdateAsync(Repo);
        Assert.False(result.IsSuccess);
        Assert.Contains("1 ГиБ", result.Message);
        Assert.False((await sut.ApplyUpdateAsync(game, "Russian")).IsSuccess);
        Assert.Empty(Directory.GetDirectories(Path.GetTempPath(), "RimLang-translation-*"));
    }

    [Fact]
    public async Task Downloads_AreIsolatedAndLeaveExistingTempFolderAlone()
    {
        using var dir = new TempDirectory();
        string game = CreateGame(dir, "Core", "Royalty");
        string legacy = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "RimLangKit.GameText")).FullName;
        string marker = Path.Combine(legacy, "marker");
        File.WriteAllText(marker, "keep");
        var first = new LanguageUpdater(new FakeGitHubService { Archive = CreateArchive("Core") });
        var second = new LanguageUpdater(new FakeGitHubService { Archive = CreateArchive("Royalty") });
        await first.DownloadUpdateAsync(Repo);
        await second.DownloadUpdateAsync(Repo);

        Assert.Equal("keep", File.ReadAllText(marker));
        Assert.Contains("Core", (await first.ApplyUpdateAsync(game, "Russian")).Message);
        Assert.Contains("Royalty", (await second.ApplyUpdateAsync(game, "Russian")).Message);
        Assert.Empty(Directory.GetDirectories(Path.GetTempPath(), "RimLang-translation-*"));
    }

    [Fact]
    public async Task CheckVersionAsync_NoAnswerFromGitHub_Fails()
    {
        var sut = new LanguageUpdater(new FakeGitHubService());

        var result = await sut.CheckVersionAsync("abcdef123", Repo);

        Assert.False(result.IsSuccess);
        Assert.Contains("GitHub", result.Message);
    }

    [Fact]
    public async Task CheckVersionAsync_SameSha_ReportsNoUpdateNeeded()
    {
        var github = new FakeGitHubService { LatestCommit = new Root { Sha = "abcdef123" } };
        var sut = new LanguageUpdater(github);

        var result = await sut.CheckVersionAsync("abcdef123", Repo);

        Assert.False(result.IsSuccess);
        Assert.Contains("Обновление не требуется", result.Message);
        Assert.Equal(string.Empty, sut.GetSha());
    }

    [Fact]
    public async Task CheckVersionAsync_NewSha_RemembersItAndReportsUpdate()
    {
        var github = new FakeGitHubService { LatestCommit = new Root { Sha = "fedcba987" } };
        var sut = new LanguageUpdater(github);

        var result = await sut.CheckVersionAsync("abcdef123", Repo);

        Assert.True(result.IsSuccess);
        Assert.Contains("fedcba", result.Message);
        Assert.Equal("fedcba987", sut.GetSha());
    }

    [Fact]
    public async Task CheckVersionAsync_ShortInstalledSha_DoesNotThrow()
    {
        var github = new FakeGitHubService { LatestCommit = new Root { Sha = "fedcba987" } };
        var sut = new LanguageUpdater(github);

        var result = await sut.CheckVersionAsync("0", Repo);

        Assert.True(result.IsSuccess);
    }

    [Fact]
    public async Task CheckVersionAsync_CommitWithoutSha_Fails()
    {
        var github = new FakeGitHubService { LatestCommit = new Root { Sha = null } };
        var sut = new LanguageUpdater(github);

        var result = await sut.CheckVersionAsync("abcdef123", Repo);

        Assert.False(result.IsSuccess);
    }

    [Fact]
    public async Task DownloadUpdateAsync_NoArchive_Fails()
    {
        var sut = new LanguageUpdater(new FakeGitHubService());

        var result = await sut.DownloadUpdateAsync(Repo);

        Assert.False(result.IsSuccess);
    }

    [Fact]
    public async Task ApplyUpdateAsync_BeforeDownload_Fails()
    {
        using var dir = new TempDirectory();
        string game = CreateGame(dir, "Core");
        var sut = new LanguageUpdater(new FakeGitHubService());

        var result = await sut.ApplyUpdateAsync(game, "Russian");

        Assert.False(result.IsSuccess);
        Assert.Contains("не загружен", result.Message);
    }

    [Fact]
    public async Task ApplyUpdateAsync_GameWithoutModules_Fails()
    {
        using var dir = new TempDirectory();
        Directory.CreateDirectory(Path.Combine(dir.Path, "Data"));
        var sut = new LanguageUpdater(new FakeGitHubService());

        var result = await sut.ApplyUpdateAsync(dir.Path, "Russian");

        Assert.False(result.IsSuccess);
        Assert.Contains("не обнаружены модули", result.Message);
    }

    [Fact]
    public async Task ApplyUpdateAsync_CopiesTranslationIntoGameModules()
    {
        using var dir = new TempDirectory();
        string game = CreateGame(dir, "Core", "Royalty");
        var github = new FakeGitHubService { Archive = CreateArchive("Core", "Royalty") };
        var sut = new LanguageUpdater(github);
        await sut.DownloadUpdateAsync(Repo);

        var result = await sut.ApplyUpdateAsync(game, "Russian");

        Assert.True(result.IsSuccess);
        Assert.True(File.Exists(Path.Combine(game, "Data", "Core", "Languages", "Russian", "Keyed", "Strings.xml")));
        Assert.True(File.Exists(Path.Combine(game, "Data", "Royalty", "Languages", "Russian", "Keyed", "Strings.xml")));
        Assert.Contains("Обновление завершено", result.Message);
    }

    [Fact]
    public async Task ApplyUpdateAsync_ReplacesOldTranslationOfSameLanguage()
    {
        using var dir = new TempDirectory();
        string game = CreateGame(dir, "Core");
        string oldFile = dir.WriteFile("Data/Core/Languages/Russian/Old.xml", "<old/>");
        var github = new FakeGitHubService { Archive = CreateArchive("Core") };
        var sut = new LanguageUpdater(github);
        await sut.DownloadUpdateAsync(Repo);

        await sut.ApplyUpdateAsync(game, "Russian");

        Assert.False(File.Exists(oldFile));
    }

    [Fact]
    public async Task ApplyUpdateAsync_DryRun_DoesNotChangeGameFiles()
    {
        using var dir = new TempDirectory();
        string game = CreateGame(dir, "Core");
        var github = new FakeGitHubService { Archive = CreateArchive("Core") };
        var sut = new LanguageUpdater(github);
        await sut.DownloadUpdateAsync(Repo);

        var result = await sut.ApplyUpdateAsync(game, "Russian", dryRun: true);

        Assert.True(result.IsSuccess);
        Assert.Contains("будет обновлён", result.Message);
        Assert.False(Directory.Exists(Path.Combine(game, "Data", "Core", "Languages", "Russian")));
    }

    [Fact]
    public async Task ApplyUpdateAsync_ModuleMissingInGame_IsReported()
    {
        using var dir = new TempDirectory();
        string game = CreateGame(dir, "Core");
        var github = new FakeGitHubService { Archive = CreateArchive("Core", "Biotech", "Hardcore") };
        var sut = new LanguageUpdater(github);
        await sut.DownloadUpdateAsync(Repo);

        var result = await sut.ApplyUpdateAsync(game, "Russian");

        Assert.True(result.IsSuccess);
        Assert.Contains("Не найден модуль \"Biotech\"", result.Message);
        Assert.Contains("Не найден модуль \"Hardcore\"", result.Message);
    }
}
