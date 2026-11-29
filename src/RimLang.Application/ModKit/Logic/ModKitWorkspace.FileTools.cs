using RimLang.Application.Files;
using RimLang.Core.ModFiles;
using RimLang.Core.Processing;
using RimLang.Core.Processors;

namespace RimLang.ModKit.Logic;

public sealed partial class ModKitWorkspace
{
    public bool SetCheckDeclaration(long version, bool enabled)
    {
        lock (_sync)
        {
            if (!CanChange(version))
                return false;
            Edit(_snapshot with { CheckDeclaration = enabled });
            return true;
        }
    }

    public bool TryStart(long version, bool previewOnly)
    {
        lock (_sync)
        {
            if (!CanChange(version) || _snapshot.Language.Length == 0 ||
                FileTools.Find(_snapshot.ToolId) is not { } tool || (previewOnly && !tool.SupportsPreview))
                return false;

            ModKitSnapshot input = _snapshot;
            ToolInfo info = ToolCatalog.FindOrDefault(tool.Id);
            bool cancellable = !previewOnly || tool is not RenameTool;
            Start(previewOnly ? $"{info.Title}. Предпросмотр" : info.Title, cancellable, token =>
            {
                ProcessFiles(input, tool, previewOnly, token);
                return Task.CompletedTask;
            });
            return true;
        }
    }

    private void ProcessFiles(ModKitSnapshot input, FileTool tool, bool previewOnly, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        LocalPathPicker.RequireDirectoryWithoutLinks(input.ModFolder);
        IReadOnlyList<TranslationFileInfo> files = ModFolderScanner.Scan(input.ModFolder, input.Language, skipLinks: true);
        var results = new List<FileResult>(files.Count);

        void Validate(string path) => LocalPathPicker.RequireFileWithin(input.ModFolder, path);
        FileResult Rename(RenamePlanItem item)
        {
            Validate(item.File.FullPath);
            if (item.Action == RenameAction.Rename)
                LocalPathPicker.RequireFileWithin(input.ModFolder, item.NewPath!, allowMissing: true);
            return previewOnly ? RenameTool.Describe(item) : FileRenamer.Apply(item);
        }

        Func<int, FileResult> process;
        switch (tool)
        {
            case EncodingTool:
                var fixer = new EncodingFixer { PreviewOnly = previewOnly };
                process = index => _processEncoding(fixer, files[index].FullPath, Validate);
                break;
            case StructureTool:
                var checker = new StructureChecker { CheckDeclaration = input.CheckDeclaration };
                process = index =>
                {
                    Validate(files[index].FullPath);
                    return checker.Process(files[index].FullPath);
                };
                break;
            case CommentsTool:
                var inserter = new CommentInserter();
                process = index => inserter.Process(files[index].FullPath, Validate);
                break;
            default:
                IReadOnlyList<RenamePlanItem> plan = FileRenamer.Plan(files);
                process = index => Rename(plan[index]);
                break;
        }

        SetProgress(0, files.Count);
        for (int index = 0; index < files.Count && !token.IsCancellationRequested; index++)
        {
            FileResult result;
            try
            {
                result = process(index);
            }
            catch (Exception exception) when (IsPathError(exception))
            {
                result = FileResult.Failed(files[index].FullPath, exception.Message);
            }
            results.Add(result);
            SetProgress(results.Count, files.Count);
        }

        IReadOnlyList<ResultRow> rows = ResultRows.Build(files.Take(results.Count).ToArray(), results, tool, previewOnly);
        Publish(state => state with
        {
            FileRuns = new Dictionary<string, FileToolRun>(state.FileRuns)
            {
                [tool.Id] = new FileToolRun(previewOnly, results.Count < files.Count, rows)
            }
        });
    }
}
