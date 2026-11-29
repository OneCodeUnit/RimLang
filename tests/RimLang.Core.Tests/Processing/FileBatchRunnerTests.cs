using RimLang.Core.Processing;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace RimLang.Core.Tests.Processing;

public class FileBatchRunnerTests
{
    private static readonly string[] Files = Enumerable.Range(1, 20).Select(i => $"file{i}.xml").ToArray();

    [Fact]
    public async Task RunAsync_ReturnsResultsInInputOrder()
    {
        var runner = new FileBatchRunner { MaxDegreeOfParallelism = 4 };

        IReadOnlyList<FileResult> results = await runner.RunAsync(Files, path => FileResult.Changed(path, path));

        Assert.Equal(Files, results.Select(result => result.FilePath));
    }

    [Fact]
    public async Task RunAsync_ExceptionInOneFile_MarksItFailedAndContinues()
    {
        var runner = new FileBatchRunner();

        IReadOnlyList<FileResult> results = await runner.RunAsync(Files, path =>
            path == "file3.xml" ? throw new InvalidOperationException("сбой") : FileResult.Unchanged(path));

        FileResult failed = Assert.Single(results, result => result.Status == FileStatus.Failed);
        Assert.Equal("file3.xml", failed.FilePath);
        Assert.Equal("сбой", failed.Message);
        Assert.Equal(Files.Length - 1, results.Count(result => result.Status == FileStatus.Unchanged));
    }

    [Fact]
    public async Task RunAsync_ReportsProgressForEveryFile()
    {
        var reports = new List<BatchProgress>();
        var progress = new SynchronousProgress<BatchProgress>(report =>
        {
            lock (reports)
                reports.Add(report);
        });
        var runner = new FileBatchRunner();

        await runner.RunAsync(Files, path => FileResult.Unchanged(path), progress);

        Assert.Equal(Files.Length, reports.Count);
        Assert.Equal(Enumerable.Range(1, Files.Length), reports.Select(report => report.Processed).Order());
        Assert.All(reports, report => Assert.Equal(Files.Length, report.Total));
    }

    [Fact]
    public async Task RunAsync_SingleThread_ProcessesFilesOneByOne()
    {
        int running = 0;
        int maxRunning = 0;
        var runner = new FileBatchRunner { MaxDegreeOfParallelism = 1 };

        await runner.RunAsync(Files, path =>
        {
            int now = Interlocked.Increment(ref running);
            maxRunning = Math.Max(maxRunning, now);
            Thread.Sleep(1);
            Interlocked.Decrement(ref running);
            return FileResult.Unchanged(path);
        });

        Assert.Equal(1, maxRunning);
    }

    [Fact]
    public async Task RunAsync_Cancelled_Throws()
    {
        using var cancellation = new CancellationTokenSource();
        var runner = new FileBatchRunner { MaxDegreeOfParallelism = 1 };

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => runner.RunAsync(Files, path =>
        {
            cancellation.Cancel();
            return FileResult.Unchanged(path);
        }, cancellationToken: cancellation.Token));
    }

    [Fact]
    public async Task RunAsync_EmptyList_ReturnsEmpty()
    {
        IReadOnlyList<FileResult> results = await new FileBatchRunner().RunAsync([], path => FileResult.Unchanged(path));

        Assert.Empty(results);
    }

    /// <summary>
    /// Progress&lt;T&gt; вызывает обработчик через SynchronizationContext или пул потоков, то есть позже.
    /// Для проверки нужен отчёт сразу, поэтому здесь своя простая реализация.
    /// </summary>
    private sealed class SynchronousProgress<T>(Action<T> handler) : IProgress<T>
    {
        public void Report(T value) => handler(value);
    }
}
