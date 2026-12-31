using System.Diagnostics;
using RimLang.Application.Files;
using RimLang.Core.Common;
using RimLang.Core.Processing;
using RimLang.ModKit.Logic;

namespace RimLang.Web.Tests;

public class ModKitWorkspaceTests
{
    private static readonly byte[] Original = "<LanguageData>\n\t<T>тест</T>\n</LanguageData>"u8.ToArray();
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(15);

    [Fact]
    public void FileValidation_RejectsUnixPipeEvenForSave()
    {
        if (OperatingSystem.IsWindows())
            return;

        DirectoryInfo temp = Directory.CreateTempSubdirectory("RimLang-pipe-");
        try
        {
            string root = LocalPathPicker.ResolveDirectory(temp.FullName);
            string pipe = Path.Combine(root, "Blocked.xml");
            using var process = Process.Start(new ProcessStartInfo("mkfifo") { ArgumentList = { pipe } })!;
            process.WaitForExit();
            Assert.Equal(0, process.ExitCode);
            Assert.Throws<IOException>(() => LocalPathPicker.RequireFileWithin(root, pipe));
            Assert.Throws<IOException>(() => LocalPathPicker.SelectFile(pipe, PathPickerMode.SaveFile));
        }
        finally
        {
            temp.Delete(recursive: true);
        }
    }

    [Fact]
    public async Task Encoding_SkipsLinkedSubtreesAndKeepsOtherLanguages()
    {
        DirectoryInfo temp = Directory.CreateTempSubdirectory("RimLang-links-");
        string root = LocalPathPicker.ResolveDirectory(temp.FullName);
        string mod = Path.Combine(root, "Mod");
        string language = Directory.CreateDirectory(Path.Combine(mod, "Languages", "Russian")).FullName;
        string external = Directory.CreateDirectory(Path.Combine(root, "Outside")).FullName;
        string link = Path.Combine(language, "Linked");
        bool linked = false;
        try
        {
            string localFile = Path.Combine(language, "Local.xml");
            string externalFile = Path.Combine(external, "Outside.xml");
            string englishFolder = Directory.CreateDirectory(Path.Combine(mod, "Languages", "English")).FullName;
            string englishFile = Path.Combine(englishFolder, "English.xml");
            File.WriteAllBytes(localFile, Original);
            File.WriteAllBytes(externalFile, Original);
            File.WriteAllBytes(englishFile, Original);
            CreateDirectoryLink(link, external);
            linked = true;

            var workspace = new ModKitWorkspace(Path.Combine(root, "modkit.json"));
            Assert.True(workspace.SelectTool("encoding", workspace.Snapshot.Version));
            Assert.Null(workspace.SelectModFolder(mod, workspace.Snapshot.Version));
            Assert.True(workspace.TryStart(workspace.Snapshot.Version, previewOnly: false));
            await workspace.PrepareExitAsync(stopOperation: false).WaitAsync(Timeout);

            FileToolRun result = Assert.IsType<FileToolRun>(workspace.Snapshot.Run);
            ResultRow row = Assert.Single(result.Rows);
            Assert.Equal(FileStatus.Changed, row.Status);
            Assert.Equal(localFile, row.FullPath);
            Assert.Equal(Original, File.ReadAllBytes(externalFile));
            Assert.Equal(Original, File.ReadAllBytes(englishFile));
            Assert.Throws<IOException>(() => LocalPathPicker.RequireFileWithin(mod, Path.Combine(link, "Outside.xml")));
            Assert.Throws<IOException>(() => LocalPathPicker.RequireFileWithin(mod, externalFile));
            Assert.Equal(external, LocalPathPicker.ResolveDirectory(link));
        }
        finally
        {
            if (linked)
                Directory.Delete(link);
            temp.Delete(recursive: true);
        }
    }

    [Fact]
    public void Picker_AcceptsAbsoluteFilesAndSeparatesFileAndFolderModes()
    {
        DirectoryInfo temp = Directory.CreateTempSubdirectory("RimLang-picker-");
        try
        {
            string root = LocalPathPicker.ResolveDirectory(temp.FullName);
            string child = Directory.CreateDirectory(Path.Combine(root, "Папка")).FullName;
            string input = Path.Combine(root, "Вход.xml");
            string output = Path.Combine(root, "Отчёт.txt");
            File.WriteAllBytes(input, Original);

            Assert.Single(LocalPathPicker.Browse(root, PathPickerMode.Directory).Entries);
            Assert.Equal(root, LocalPathPicker.Browse(child, PathPickerMode.OpenFile).Parent);
            Assert.Contains(LocalPathPicker.Browse(root, PathPickerMode.OpenFile).Entries,
                entry => entry.FullPath == input && !entry.IsDirectory);
            Assert.Equal(input, LocalPathPicker.SelectFile(input, PathPickerMode.OpenFile));
            Assert.Equal(output, LocalPathPicker.SelectFile(output, PathPickerMode.SaveFile));
            Assert.ThrowsAny<IOException>(() => LocalPathPicker.SelectFile(output, PathPickerMode.OpenFile));
            Assert.Throws<IOException>(() => LocalPathPicker.Browse("relative", PathPickerMode.Directory));
        }
        finally
        {
            temp.Delete(recursive: true);
        }
    }

    [Fact]
    public void AtomicReplacement_LeavesOriginalAndRemovesTemporaryFileWhenWriteFails()
    {
        DirectoryInfo temp = Directory.CreateTempSubdirectory("RimLang-replace-");
        try
        {
            string root = LocalPathPicker.ResolveDirectory(temp.FullName);
            string path = Path.Combine(root, "Original.xml");
            File.WriteAllBytes(path, Original);

            Assert.Throws<IOException>(() => AtomicTextFile.Write(path, replace: true,
                candidate => LocalPathPicker.RequireFileWithin(root, candidate), writer =>
                {
                    writer.Write("Неполный результат");
                    throw new IOException("Ошибка записи");
                }));
            Assert.Equal(Original, File.ReadAllBytes(path));
            Assert.Equal(path, Assert.Single(Directory.EnumerateFiles(root)));
        }
        finally
        {
            temp.Delete(recursive: true);
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Exit_WaitsForCurrentFileAndOnlyCancelsRemainingFilesWhenRequested(bool stopOperation)
    {
        DirectoryInfo temp = Directory.CreateTempSubdirectory("RimLang-exit-");
        using var entered = new ManualResetEventSlim();
        using var release = new ManualResetEventSlim();
        Task? exit = null;
        ModKitWorkspace? workspace = null;
        try
        {
            string root = LocalPathPicker.ResolveDirectory(temp.FullName);
            string mod = Path.Combine(root, "Mod");
            string language = Directory.CreateDirectory(Path.Combine(mod, "Languages", "Russian")).FullName;
            string first = Path.Combine(language, "A.xml");
            string second = Path.Combine(language, "B.xml");
            File.WriteAllBytes(first, Original);
            File.WriteAllBytes(second, Original);

            workspace = new ModKitWorkspace(Path.Combine(root, "modkit.json"), (fixer, path, validate) =>
            {
                if (path == first)
                {
                    entered.Set();
                    if (!release.Wait(Timeout))
                        throw new TimeoutException();
                }
                return fixer.Process(path, validate);
            });
            Assert.True(workspace.SelectTool("encoding", workspace.Snapshot.Version));
            Assert.Null(workspace.SelectModFolder(mod, workspace.Snapshot.Version));
            long version = workspace.Snapshot.Version;
            Assert.True(workspace.TryStart(version, previewOnly: false));
            Assert.True(entered.Wait(Timeout));
            Assert.False(workspace.TryStart(version, previewOnly: false));

            exit = workspace.PrepareExitAsync(stopOperation);
            Assert.True(workspace.Snapshot.IsExiting);
            Assert.False(exit.IsCompleted);
            release.Set();
            await exit.WaitAsync(Timeout);

            Assert.False(Original.SequenceEqual(File.ReadAllBytes(first)));
            Assert.Equal(stopOperation, Original.SequenceEqual(File.ReadAllBytes(second)));
            Assert.Equal(stopOperation, workspace.Snapshot.Run?.Cancelled);
            Assert.Equal(stopOperation ? 1 : 2, workspace.Snapshot.Run?.Rows.Count);
            Assert.False(workspace.TryStart(workspace.Snapshot.Version, previewOnly: false));
        }
        finally
        {
            release.Set();
            if (workspace is not null)
                await (exit ?? workspace.PrepareExitAsync(stopOperation: true)).WaitAsync(Timeout);
            temp.Delete(recursive: true);
        }
    }

    private static void CreateDirectoryLink(string link, string target)
    {
        if (!OperatingSystem.IsWindows())
        {
            Directory.CreateSymbolicLink(link, target);
            return;
        }

        // Junctions also carry the reparse attribute and need no Windows developer-mode privilege.
        using Process process = Process.Start(new ProcessStartInfo("cmd.exe")
        {
            ArgumentList = { "/d", "/c", "mklink", "/j", link, target },
            UseShellExecute = false,
            CreateNoWindow = true
        })!;
        Assert.True(process.WaitForExit((int)Timeout.TotalMilliseconds));
        Assert.Equal(0, process.ExitCode);
    }
}
