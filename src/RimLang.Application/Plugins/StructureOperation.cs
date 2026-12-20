using RimLang.Application.Files;
using RimLang.Core.ModFiles;
using RimLang.Core.Processing;
using RimLang.Core.Processors;
using RimLang.ModKit.Logic;
using RimLang.PluginSdk;

namespace RimLang.Application.Plugins;

internal sealed class StructureOperation : IRimLangOperation
{
    public OperationDescription Description { get; } = new("Проверка структуры XML",
    [
        new("mod", "Папка мода", OperationFieldType.Directory, Required: true),
        new("language", "Язык", OperationFieldType.Text, Required: true, DefaultValue: ModKitSettings.DefaultLanguage),
        new("declaration", "Проверять декларацию XML", OperationFieldType.Boolean, DefaultValue: "true")
    ]);

    public IReadOnlyList<string> Validate(OperationInput input) =>
        ModFolderScanner.FindLanguages(input["mod"], skipLinks: true).Contains(input["language"], StringComparer.Ordinal)
            ? [] : ["В папке мода не найден выбранный язык."];

    public Task<OperationResult> ExecuteAsync(OperationInput input, IProgress<OperationProgress> progress, CancellationToken cancellationToken)
    {
        string root = input["mod"];
        IReadOnlyList<TranslationFileInfo> files = ModFolderScanner.Scan(root, input["language"], skipLinks: true);
        var checker = new StructureChecker { CheckDeclaration = input.GetBoolean("declaration") };
        var results = new List<OperationRow>(files.Count);
        foreach (TranslationFileInfo file in files)
        {
            cancellationToken.ThrowIfCancellationRequested();
            LocalPathPicker.RequireFileWithin(root, file.FullPath);
            FileResult result = checker.Process(file.FullPath);
            results.Add(new OperationRow(file.RelativePath, result.Status == FileStatus.Failed ? "Ошибка" : "Ошибок нет", result.Message));
            progress.Report(new OperationProgress(results.Count, files.Count));
        }
        return Task.FromResult(new OperationResult($"Проверено файлов: {results.Count}", results));
    }
}
