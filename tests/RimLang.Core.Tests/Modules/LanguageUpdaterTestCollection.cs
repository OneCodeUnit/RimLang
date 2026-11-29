using System;
using System.IO;
using System.Linq;

namespace RimLang.Core.Tests.Modules;

[CollectionDefinition("Language updater", DisableParallelization = true)]
public class LanguageUpdaterTestCollection : ICollectionFixture<LanguageUpdaterTempDirectory>;

public sealed class LanguageUpdaterTempDirectory : IDisposable
{
    private readonly DirectoryInfo _directory = Directory.CreateTempSubdirectory("RimLang-Core-Tests-");
    private readonly string[] _variables = OperatingSystem.IsWindows() ? ["TEMP", "TMP"] : ["TMPDIR"];
    private readonly string?[] _originalValues;

    public LanguageUpdaterTempDirectory()
    {
        // The original updater derives a shared extraction path from the process temp directory.
        _originalValues = _variables.Select(Environment.GetEnvironmentVariable).ToArray();
        try
        {
            foreach (string variable in _variables)
                Environment.SetEnvironmentVariable(variable, _directory.FullName);

            Assert.Equal(_directory.FullName, Path.TrimEndingDirectorySeparator(Path.GetTempPath()));
        }
        catch
        {
            Dispose();
            throw;
        }
    }

    public void Dispose()
    {
        for (int index = 0; index < _variables.Length; index++)
            Environment.SetEnvironmentVariable(_variables[index], _originalValues[index]);

        _directory.Delete(recursive: true);
    }
}
