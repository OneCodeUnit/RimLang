using RimLang.Application.Files;
using RimLang.Core.Declension;
using RimLang.Core.ModFiles;

namespace RimLang.ModKit.Logic;

public sealed record DeclensionInput
{
    public bool SkipExisting { get; init; } = true;
    public WordCollection? Collection { get; init; }
    public IReadOnlySet<string> SelectedTypes { get; init; } = new HashSet<string>(StringComparer.Ordinal);
    public IReadOnlyList<WordEntry> PendingWords { get; init; } = [];
    public int? Quota { get; init; }
    public bool QuotaChecked { get; init; }
    public IReadOnlyList<DeclinedWord>? Forms { get; init; }
    public string? PendingWriteFolder { get; init; }
    public int Written { get; init; }
    public int Requested { get; init; }
    public bool WasCancelled { get; init; }
}

public sealed partial class ModKitWorkspace
{
    public bool EditDeclension(long version, Func<DeclensionInput, DeclensionInput> edit)
    {
        lock (_sync)
        {
            if (!CanChange(version))
                return false;
            Edit(_snapshot with { Declension = edit(_snapshot.Declension), Error = null });
            return true;
        }
    }

    public bool TryCollectWords(long version)
    {
        lock (_sync)
        {
            ModKitSnapshot input = _snapshot;
            if (!CanChange(version) || input.Language.Length == 0)
                return false;

            Start("Сбор слов", cancellable: false, token =>
            {
                LocalPathPicker.RequireDirectoryWithoutLinks(input.ModFolder);
                string wordInfo = WordInfoWriter.FindFolder(input.ModFolder, input.Language);
                IReadOnlySet<string> existing = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                if (input.Declension.SkipExisting)
                {
                    RequireWordInfoFile(input.ModFolder, Path.Combine(wordInfo, WordInfoWriter.CaseFileName));
                    existing = WordInfoWriter.ReadDeclinedWords(wordInfo);
                }

                var files = ModFolderScanner.Scan(input.ModFolder, input.Language, skipLinks: true);
                WordCollection collection = WordCollector.Collect(files, DeclensionDefTypes.All, existing,
                    path => LocalPathPicker.RequireFileWithin(input.ModFolder, path), token);
                Publish(state => state with
                {
                    Declension = input.Declension with
                    {
                        Collection = collection,
                        SelectedTypes = collection.Words.Select(word => word.DefType).ToHashSet(StringComparer.Ordinal),
                        PendingWords = [],
                        Forms = null,
                        PendingWriteFolder = null
                    }
                });
                return Task.CompletedTask;
            });
            return true;
        }
    }

    public bool TryRefreshQuota(long version)
    {
        lock (_sync)
        {
            if (!CanChange(version))
                return false;
            Start("Проверка квоты Морфера", cancellable: true, async token => { await RefreshQuotaAsync(token); });
            return true;
        }
    }

    public bool TryDecline(long version, bool confirmed)
    {
        lock (_sync)
        {
            ModKitSnapshot input = _snapshot;
            DeclensionInput declension = input.Declension;
            var words = confirmed
                ? declension.PendingWords
                : declension.Collection?.Words.Where(word => declension.SelectedTypes.Contains(word.DefType)).ToArray() ?? [];
            if (!CanChange(version) || input.Language.Length == 0 || words.Count == 0 || _morpher is null)
                return false;

            Start(confirmed ? "Получение падежей" : "Проверка квоты и получение падежей", cancellable: true, async token =>
            {
                if (!confirmed)
                {
                    int? quota = await RefreshQuotaAsync(token);
                    if (quota is null or <= 0)
                        return;
                    if (quota < words.Count)
                    {
                        UpdateDeclension(state => state with { PendingWords = words.Take(quota.Value).ToArray() });
                        return;
                    }
                }

                UpdateDeclension(state => state with
                {
                    PendingWords = [], Collection = null, Forms = [], PendingWriteFolder = null,
                    Requested = words.Count, Written = 0, WasCancelled = false
                });
                await DeclineAsync(input, words, token);
            });
            return true;
        }
    }

    public bool TryRetryWordInfo(long version)
    {
        lock (_sync)
        {
            ModKitSnapshot input = _snapshot;
            if (!CanChange(version) || input.Declension.PendingWriteFolder is not { } wordInfo ||
                input.Declension.Forms is not { } forms)
                return false;

            Start("Повторная запись WordInfo", cancellable: false, _ =>
            {
                WriteWordInfo(input.ModFolder, wordInfo, forms);
                return Task.CompletedTask;
            });
            return true;
        }
    }

    private async Task<int?> RefreshQuotaAsync(CancellationToken token)
    {
        int? quota = null;
        try
        {
            if (_morpher is not null)
                quota = await _morpher.GetRequestLimitAsync(token);
        }
        finally
        {
            UpdateDeclension(state => state with { Quota = quota, QuotaChecked = true, PendingWords = [] });
        }
        return quota;
    }

    private async Task DeclineAsync(ModKitSnapshot input, IReadOnlyList<WordEntry> words, CancellationToken token)
    {
        string wordInfo = WordInfoWriter.FindFolder(input.ModFolder, input.Language);
        var forms = new List<DeclinedWord>(words.Count);
        SetProgress(0, words.Count);
        try
        {
            try
            {
                await new DeclensionCreator(_morpher!).DeclineAsync(words, null, token, form =>
                {
                    forms.Add(form);
                    UpdateDeclension(state => state with { Forms = forms.ToArray() });
                    SetProgress(forms.Count, words.Count);
                });
            }
            finally
            {
                WriteWordInfo(input.ModFolder, wordInfo, forms);
            }
        }
        finally
        {
            UpdateDeclension(state => state with
            {
                Forms = forms,
                Requested = words.Count,
                WasCancelled = token.IsCancellationRequested,
                Quota = state.Quota is { } left ? Math.Max(0, left - forms.Count) : null
            });
        }
    }

    private void WriteWordInfo(string modFolder, string wordInfo, IReadOnlyList<DeclinedWord> forms)
    {
        try
        {
            int written = WordInfoWriter.Append(wordInfo, forms, path => RequireWordInfoFile(modFolder, path));
            UpdateDeclension(state => state with { Written = written, PendingWriteFolder = null });
        }
        catch (Exception error) when (IsPathError(error))
        {
            UpdateDeclension(state => state with
            {
                PendingWriteFolder = error is WordInfoRollbackException ? null : wordInfo
            });
            throw new IOException($"Не удалось записать WordInfo. {error.Message}", error);
        }
    }

    private static void RequireWordInfoFile(string root, string path) =>
        LocalPathPicker.RequireFileWithin(root, path, allowMissing: true, allowMissingDirectories: true);

    private void UpdateDeclension(Func<DeclensionInput, DeclensionInput> update) =>
        Publish(state => state with { Declension = update(state.Declension) });
}
