using RimLang.Core.ModFiles;
using RimLang.Core.Processing;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace RimLang.ModKit.Logic;

/// <summary>
/// Строка таблицы результатов.
/// </summary>
/// <param name="Module">Модуль ("Common", "1.6") или <see cref="ResultRows.RootModuleName"/>.</param>
/// <param name="RelativePath">Путь внутри папки языка, например "DefInjected\DamageDef\Damages.xml".</param>
/// <param name="Status">Итог обработки.</param>
/// <param name="StatusText">Итог словами, как его называет инструмент.</param>
/// <param name="Message">Подробности.</param>
/// <param name="FullPath">Полный путь: для открытия файла и показа в папке.</param>
public sealed record ResultRow(
    string Module,
    string RelativePath,
    FileStatus Status,
    string StatusText,
    string Message,
    string FullPath);

/// <summary>
/// Какие строки показывать в таблице.
/// </summary>
public enum ResultFilter
{
    All,
    Failed,
    Changed
}

/// <summary>
/// Сборка строк таблицы, итоговая строка и текстовый отчёт.
/// </summary>
public static class ResultRows
{
    /// <summary>Название, под которым показывается папка Languages в корне мода.</summary>
    public const string RootModuleName = "корень";

    /// <summary>
    /// Соединяет файлы с результатами. Результаты должны идти в том же порядке, что и файлы.
    /// </summary>
    public static IReadOnlyList<ResultRow> Build(
        IReadOnlyList<TranslationFileInfo> files,
        IReadOnlyList<FileResult> results,
        FileTool tool,
        bool previewOnly)
    {
        if (files.Count != results.Count)
            throw new ArgumentException("Число результатов не совпадает с числом файлов.", nameof(results));

        return files
            .Zip(results, (file, result) => new ResultRow(
                file.Module ?? RootModuleName,
                file.RelativePath,
                result.Status,
                tool.StatusText(result.Status, previewOnly),
                result.Message,
                file.FullPath))
            .ToList();
    }

    /// <summary>Оставляет строки, подходящие под фильтр.</summary>
    public static IEnumerable<ResultRow> Filter(IEnumerable<ResultRow> rows, ResultFilter filter) => filter switch
    {
        ResultFilter.Failed => rows.Where(row => row.Status == FileStatus.Failed),
        ResultFilter.Changed => rows.Where(row => row.Status == FileStatus.Changed),
        _ => rows
    };

    /// <summary>Итог для строки над таблицей и журнала, например «Файлов: 248, изменено: 231, без изменений: 15, ошибок: 2».</summary>
    public static string Summarize(IReadOnlyCollection<ResultRow> rows)
    {
        int changed = rows.Count(row => row.Status == FileStatus.Changed);
        int unchanged = rows.Count(row => row.Status == FileStatus.Unchanged);
        int failed = rows.Count(row => row.Status == FileStatus.Failed);

        return $"Файлов: {rows.Count}, изменено: {changed}, без изменений: {unchanged}, ошибок: {failed}";
    }

    /// <summary>
    /// Записывает отчёт: по строке на файл, поля через табуляцию (удобно открыть в Excel).
    /// </summary>
    public static void WriteReport(string reportPath, string title, IEnumerable<ResultRow> rows)
    {
        using var writer = new StreamWriter(reportPath, append: false, new UTF8Encoding(encoderShouldEmitUTF8Identifier: true));
        WriteReport(writer, title, rows);
    }

    public static void WriteReport(TextWriter writer, string title, IEnumerable<ResultRow> rows)
    {
        writer.WriteLine(title);
        writer.WriteLine("Результат\tМодуль\tФайл\tПодробности");
        foreach (ResultRow row in rows)
            writer.WriteLine($"{row.StatusText}\t{row.Module}\t{row.RelativePath}\t{row.Message}");
    }
}
