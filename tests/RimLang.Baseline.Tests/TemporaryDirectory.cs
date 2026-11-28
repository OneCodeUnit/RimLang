namespace RimLang.Baseline.Tests;

internal sealed class TemporaryDirectory : IDisposable
{
    private readonly DirectoryInfo _directory = Directory.CreateTempSubdirectory("RimLang-baseline-");

    public string Path => _directory.FullName;

    public void Dispose() => _directory.Delete(recursive: true);
}
