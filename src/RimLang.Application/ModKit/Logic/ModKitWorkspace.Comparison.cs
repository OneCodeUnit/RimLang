using RimLang.Application.Files;
using RimLang.Core.Comparison;
using RimLang.Core.ModFiles;

namespace RimLang.ModKit.Logic;

public sealed record CommentComparisonInput
{
    public bool CompareFiles { get; init; }
    public string CurrentPath { get; init; } = string.Empty;
    public string NewPath { get; init; } = string.Empty;
    public bool ShowAdded { get; init; } = true;
    public bool ShowRemoved { get; init; } = true;
    public CommentComparison? Result { get; init; }
}

public sealed record TextComparisonInput
{
    public IReadOnlyList<string> Modules { get; init; } = [];
    public string OldModule { get; init; } = string.Empty;
    public string NewModule { get; init; } = string.Empty;
    public IReadOnlyList<FilePairComparison>? Result { get; init; }
}

public sealed partial class ModKitWorkspace
{
    public bool EditCommentComparison(long version, Func<CommentComparisonInput, CommentComparisonInput> edit)
    {
        lock (_sync)
        {
            if (!CanChange(version))
                return false;

            Edit(_snapshot with { Comments = edit(_snapshot.Comments), Error = null });
            return true;
        }
    }

    public bool EditComparedModule(long version, string module, bool old)
    {
        lock (_sync)
        {
            TextComparisonInput comparison = _snapshot.SameText;
            if (!CanChange(version) || !comparison.Modules.Contains(module, StringComparer.Ordinal))
                return false;
            Edit(_snapshot with
            {
                SameText = old
                    ? comparison with { OldModule = module, Result = null }
                    : comparison with { NewModule = module, Result = null },
                Error = null
            });
            return true;
        }
    }

    public bool TryCompareComments(long version)
    {
        lock (_sync)
        {
            ModKitSnapshot input = _snapshot;
            CommentComparisonInput comparison = input.Comments;
            if (!CanChange(version) || comparison.CurrentPath.Length == 0 || comparison.NewPath.Length == 0)
                return false;

            string language = input.Language.Length > 0 ? input.Language : _settings.Language ?? ModKitSettings.DefaultLanguage;
            Start("Сравнение комментариев EN", cancellable: false, _ =>
            {
                CommentComparison result = comparison.CompareFiles
                    ? CompareCommentFiles(comparison)
                    : CompareCommentFolders(comparison, language);
                Publish(state => state with { Comments = comparison with { Result = result } });
                return Task.CompletedTask;
            });
            return true;
        }
    }

    public bool TryCompareText(long version)
    {
        lock (_sync)
        {
            ModKitSnapshot input = _snapshot;
            TextComparisonInput comparison = input.SameText;
            if (!CanChange(version) || comparison.Modules.Count < 2 ||
                comparison.OldModule.Equals(comparison.NewModule, StringComparison.OrdinalIgnoreCase))
                return false;

            Start("Сравнение текста", cancellable: false, _ =>
            {
                LocalPathPicker.RequireDirectoryWithoutLinks(input.ModFolder);
                var files = ModFolderScanner.Scan(input.ModFolder, input.Language, skipLinks: true);
                var oldFiles = files.Where(file => ModuleName(file) == comparison.OldModule).ToArray();
                var newFiles = files.Where(file => ModuleName(file) == comparison.NewModule).ToArray();
                var pairs = FolderTextComparer.Compare(oldFiles, newFiles,
                    path => LocalPathPicker.RequireFileWithin(input.ModFolder, path));
                Publish(state => state with { SameText = comparison with { Result = pairs } });
                return Task.CompletedTask;
            });
            return true;
        }
    }

    private void LoadModules()
    {
        if (_snapshot.Language.Length == 0)
            return;
        try
        {
            LocalPathPicker.RequireDirectoryWithoutLinks(_snapshot.ModFolder);
            string[] modules = ModFolderScanner.Scan(_snapshot.ModFolder, _snapshot.Language, skipLinks: true)
                .Select(ModuleName).Distinct(StringComparer.OrdinalIgnoreCase).Order(StringComparer.OrdinalIgnoreCase).ToArray();
            _snapshot = _snapshot with
            {
                SameText = new TextComparisonInput
                {
                    Modules = modules,
                    OldModule = modules.FirstOrDefault() ?? string.Empty,
                    NewModule = modules.Skip(1).FirstOrDefault() ?? string.Empty
                }
            };
        }
        catch (Exception exception) when (IsPathError(exception))
        {
            _snapshot = _snapshot with { Error = $"Не удалось прочитать модули. {exception.Message}" };
        }
    }

    private static CommentComparison CompareCommentFiles(CommentComparisonInput comparison)
    {
        string current = comparison.CurrentPath;
        string updated = comparison.NewPath;
        LocalPathPicker.RequireFileWithin(Path.GetDirectoryName(current)!, current);
        LocalPathPicker.RequireFileWithin(Path.GetDirectoryName(updated)!, updated);
        var changes = CommentChangeFinder.CompareFiles(current, updated);
        return new CommentComparison(changes.Count == 0 ? [] : [new(Path.GetFileName(current), current, changes)], []);
    }

    private static CommentComparison CompareCommentFolders(CommentComparisonInput comparison, string language)
    {
        LocalPathPicker.RequireDirectoryWithoutLinks(comparison.CurrentPath);
        LocalPathPicker.RequireDirectoryWithoutLinks(comparison.NewPath);
        var current = TranslationFolder.Scan(comparison.CurrentPath, language, skipLinks: true);
        var updated = TranslationFolder.Scan(comparison.NewPath, language, skipLinks: true);
        var roots = current.ToDictionary(file => file.FullPath, _ => comparison.CurrentPath);
        foreach (TranslationFileInfo file in updated)
            roots.TryAdd(file.FullPath, comparison.NewPath);
        return CommentChangeFinder.CompareFolders(current, updated,
            path => LocalPathPicker.RequireFileWithin(roots[path], path));
    }

    private static string ModuleName(TranslationFileInfo file) => file.Module ?? ResultRows.RootModuleName;

    public static IReadOnlyList<FileCommentChanges> VisibleCommentChanges(CommentComparisonInput comparison) =>
        comparison.Result is { } result ? ComparisonText.Filter(result.Files, comparison.ShowAdded, comparison.ShowRemoved) : [];

    private static Action<TextWriter>? ReportWriter(ModKitSnapshot state)
    {
        string title = ToolCatalog.FindOrDefault(state.ToolId).Title;
        if (state.Run is { Rows.Count: > 0 } run)
        {
            if (run.PreviewOnly)
                title += ". Предпросмотр";
            return writer => ResultRows.WriteReport(writer, $"{title}. {ResultRows.Summarize(run.Rows)}", run.Rows);
        }
        if (state.ToolId == "comment-changes" && state.Comments.Result is { } comments)
        {
            var visible = VisibleCommentChanges(state.Comments);
            if (visible.Count > 0 || comments.BrokenFiles.Count > 0)
                return writer => ComparisonText.WriteCommentReport(writer,
                    $"{title}. {state.Comments.CurrentPath} → {state.Comments.NewPath}. {ComparisonText.Summarize(visible)}",
                    visible, comments.BrokenFiles);
        }
        if (state.ToolId == "same-text" && state.SameText.Result is { Count: > 0 } pairs)
        {
            string oldModule = state.SameText.OldModule;
            string newModule = state.SameText.NewModule;
            return writer => ComparisonText.WriteTextReport(writer,
                $"{title}. {oldModule} и {newModule}. {ComparisonText.Summarize(pairs, oldModule, newModule)}",
                pairs, oldModule, newModule);
        }
        return null;
    }
}
