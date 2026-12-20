using RimLang.PluginSdk;
using RimLang.XmlOverview;

namespace RimLang.DependentPlugin;

public sealed class DependentOperation : IRimLangOperation
{
    private readonly XmlOverviewOperation _overview = new();

    public OperationDescription Description => _overview.Description;

    public IReadOnlyList<string> Validate(OperationInput input) => _overview.Validate(input);

    public Task<OperationResult> ExecuteAsync(OperationInput input, IProgress<OperationProgress> progress,
        CancellationToken cancellationToken) => _overview.ExecuteAsync(input, progress, cancellationToken);
}
