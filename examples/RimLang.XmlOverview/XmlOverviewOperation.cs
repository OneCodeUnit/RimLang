using System.Xml.Linq;
using RimLang.PluginSdk;

namespace RimLang.XmlOverview;

public sealed class XmlOverviewOperation : IRimLangOperation
{
    public OperationDescription Description { get; } = new("Сводка XML",
    [
        new("source", "Документ XML", OperationFieldType.File, Required: true),
        new("folder", "Папка переводов", OperationFieldType.Directory),
        new("label", "Заголовок отчёта", OperationFieldType.Text, Required: true, DefaultValue: "Сводка"),
        new("show-root", "Показать корневой элемент", OperationFieldType.Boolean, DefaultValue: "true")
    ]);

    public IReadOnlyList<string> Validate(OperationInput input) =>
        Path.GetExtension(input["source"]).Equals(".xml", StringComparison.OrdinalIgnoreCase)
            ? [] : ["Выберите документ с расширением .xml."];

    public async Task<OperationResult> ExecuteAsync(OperationInput input, IProgress<OperationProgress> progress,
        CancellationToken cancellationToken)
    {
        progress.Report(new OperationProgress(0, 2, "Чтение XML"));
        await using var file = File.OpenRead(input["source"]);
        XDocument document = await XDocument.LoadAsync(file, LoadOptions.None, cancellationToken);
        XElement root = document.Root!;
        var rows = new List<OperationRow>();
        if (input.GetBoolean("show-root"))
            rows.Add(new OperationRow("Корневой элемент", root.Name.ToString()));
        rows.Add(new OperationRow("Элементы верхнего уровня", root.Elements().Count().ToString()));
        progress.Report(new OperationProgress(1, 2, "Подсчёт файлов XML"));
        if (input["folder"].Length > 0)
        {
            int count = 0;
            foreach (string path in Directory.EnumerateFiles(input["folder"]))
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (Path.GetExtension(path).Equals(".xml", StringComparison.OrdinalIgnoreCase))
                    count++;
            }
            rows.Add(new OperationRow("Файлы XML в папке", count.ToString()));
        }
        progress.Report(new OperationProgress(2, 2));
        return new OperationResult(input["label"], rows);
    }
}
