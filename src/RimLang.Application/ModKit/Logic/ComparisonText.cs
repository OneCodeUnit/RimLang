using RimLang.Core.Comparison;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace RimLang.ModKit.Logic;

/// <summary>
/// Строка таблицы изменений в комментариях.
/// </summary>
public sealed record CommentChangeRow(string Key, string OldText, string NewText, string KindText, CommentChangeKind Kind);

/// <summary>
/// Подписи, фильтры и отчёты для инструментов сравнения версий.
/// </summary>
public static class ComparisonText
{
    #region Comment changes

    public static string KindText(CommentChangeKind kind) => kind switch
    {
        CommentChangeKind.Changed => "изменён",
        CommentChangeKind.Added => "новый",
        CommentChangeKind.Uncertain => "не определено",
        _ => "удалён"
    };

    /// <summary>
    /// Оставляет нужные типы изменений. Файлы, в которых ничего не осталось, убираются.
    /// </summary>
    public static IReadOnlyList<FileCommentChanges> Filter(
        IEnumerable<FileCommentChanges> files, bool showAdded, bool showRemoved)
    {
        bool Show(CommentChange change) => change.Kind switch
        {
            CommentChangeKind.Added => showAdded,
            CommentChangeKind.Removed => showRemoved,
            _ => true
        };

        return files
            .Select(file => file with { Changes = file.Changes.Where(Show).ToList() })
            .Where(file => file.Changes.Count > 0)
            .ToList();
    }

    public static IReadOnlyList<CommentChangeRow> Rows(FileCommentChanges file) => file.Changes
        .Select(change => new CommentChangeRow(
            change.Key,
            CommentText.Normalize(change.OldText) ?? string.Empty,
            CommentText.Normalize(change.NewText) ?? string.Empty,
            KindText(change.Kind),
            change.Kind))
        .ToList();

    /// <summary>Итог, например «Файлов с изменениями: 3 · изменено 4 · новых 1 · удалено 1».</summary>
    public static string Summarize(IReadOnlyCollection<FileCommentChanges> files)
    {
        int Count(CommentChangeKind kind) => files.Sum(file => file.Changes.Count(change => change.Kind == kind));

        int uncertain = Count(CommentChangeKind.Uncertain);
        string fileLabel = uncertain == 0 ? "Файлов с изменениями" : "Файлов с результатами";
        string summary = $"{fileLabel}: {files.Count} · изменено {Count(CommentChangeKind.Changed)} · " +
            $"новых {Count(CommentChangeKind.Added)} · удалено {Count(CommentChangeKind.Removed)}";
        return uncertain == 0 ? summary : $"{summary} · не определено {uncertain}";
    }

    /// <summary>Отчёт: по каждому файлу заголовок и строки «ключ, было, стало, тип» через табуляцию.</summary>
    public static void WriteCommentReport(string reportPath, string title, IEnumerable<FileCommentChanges> files)
    {
        using var writer = new StreamWriter(reportPath, append: false, new UTF8Encoding(encoderShouldEmitUTF8Identifier: true));
        WriteCommentReport(writer, title, files);
    }

    public static void WriteCommentReport(TextWriter writer, string title, IEnumerable<FileCommentChanges> files) =>
        WriteCommentReport(writer, title, files, []);

    public static void WriteCommentReport(TextWriter writer, string title, IEnumerable<FileCommentChanges> files,
        IReadOnlyList<(string FilePath, string Error)> brokenFiles)
    {
        var builder = new StringBuilder();
        builder.AppendLine(title);

        foreach (FileCommentChanges file in files)
        {
            builder.AppendLine();
            builder.AppendLine(file.DisplayPath);
            builder.AppendLine("Ключ\tБыло\tСтало\tТип");
            foreach (CommentChangeRow row in Rows(file))
                builder.AppendLine($"{row.Key}\t{row.OldText}\t{row.NewText}\t{row.KindText}");
        }

        if (brokenFiles.Count > 0)
        {
            builder.AppendLine();
            builder.AppendLine($"Ошибки чтения ({brokenFiles.Count})");
            foreach (var entry in brokenFiles)
                builder.AppendLine($"{entry.FilePath}\t{OneLine(entry.Error)}");
        }

        writer.Write(builder.ToString());
    }

    #endregion

    #region Same text

    /// <summary>Итог, например «Совпадают полностью: 31 · есть различия: 6 · только в 1.5: 2 · только в 1.6: 9».</summary>
    public static string Summarize(IReadOnlyCollection<FilePairComparison> pairs, string oldName, string newName)
    {
        int Count(FilePairState state) => pairs.Count(pair => pair.State == state);

        string summary = $"Совпадают полностью: {Count(FilePairState.Same)} · есть различия: {Count(FilePairState.Different)} · " +
            $"только в {oldName}: {Count(FilePairState.OnlyOld)} · только в {newName}: {Count(FilePairState.OnlyNew)}";

        int failed = Count(FilePairState.Failed);
        return failed == 0 ? summary : $"{summary} · не прочитано: {failed}";
    }

    /// <summary>Подробности по паре, например «Damages.xml: общих записей 2, только в 1.5: 2, только в 1.6: 0».</summary>
    public static string Describe(FilePairComparison pair, string oldName, string newName) => pair.State switch
    {
        FilePairState.OnlyOld => $"{pair.RelativePath}: файл есть только в {oldName}",
        FilePairState.OnlyNew => $"{pair.RelativePath}: файл есть только в {newName}",
        FilePairState.Failed => $"{pair.RelativePath}: не удалось прочитать: {pair.Error}",
        _ => $"{pair.RelativePath}: общих записей {pair.CommonCount}, " +
            $"только в {oldName}: {pair.OnlyOld.Count}, только в {newName}: {pair.OnlyNew.Count}"
    };

    /// <summary>Отчёт: списки файлов по группам, затем записи, которые есть только в одной из папок.</summary>
    public static void WriteTextReport(
        string reportPath, string title, IReadOnlyList<FilePairComparison> pairs, string oldName, string newName)
    {
        using var writer = new StreamWriter(reportPath, append: false, new UTF8Encoding(encoderShouldEmitUTF8Identifier: true));
        WriteTextReport(writer, title, pairs, oldName, newName);
    }

    public static void WriteTextReport(
        TextWriter writer, string title, IReadOnlyList<FilePairComparison> pairs, string oldName, string newName)
    {
        var builder = new StringBuilder();
        builder.AppendLine(title);

        void Section(string header, FilePairState state, Func<FilePairComparison, string> line)
        {
            List<FilePairComparison> section = pairs.Where(pair => pair.State == state).ToList();
            if (section.Count == 0)
                return;

            builder.AppendLine();
            builder.AppendLine($"{header} ({section.Count})");
            foreach (FilePairComparison pair in section)
                builder.AppendLine(line(pair));
        }

        Section("Совпадают полностью", FilePairState.Same, pair => pair.RelativePath);
        Section($"Только в {oldName}", FilePairState.OnlyOld, pair => pair.RelativePath);
        Section($"Только в {newName}", FilePairState.OnlyNew, pair => pair.RelativePath);
        Section("Не прочитаны", FilePairState.Failed, pair => $"{pair.RelativePath}\t{pair.Error}");

        foreach (FilePairComparison pair in pairs.Where(pair => pair.State == FilePairState.Different))
        {
            builder.AppendLine();
            builder.AppendLine(Describe(pair, oldName, newName));
            builder.AppendLine("Где\tКлюч\tПеревод\tКомментарий EN");
            foreach (TextEntry entry in pair.OnlyOld)
                builder.AppendLine($"{oldName}\t{entry.Key}\t{OneLine(entry.Value)}\t{entry.Comment}");
            foreach (TextEntry entry in pair.OnlyNew)
                builder.AppendLine($"{newName}\t{entry.Key}\t{OneLine(entry.Value)}\t{entry.Comment}");
        }

        writer.Write(builder.ToString());
    }

    #endregion

    /// <summary>Многострочный текст (списки) в одну строку для таблицы и отчёта.</summary>
    public static string OneLine(string? text) =>
        text is null ? string.Empty : text.Replace("\r\n", " | ").Replace("\n", " | ");

}
