namespace FinancialCopilot.Application.OptionPractice;

/// <summary>Counts for the operator (OQ-251): no single account, no reason text.</summary>
public sealed class GetPracticeAdminSummaryUseCase(
    IPracticeRunLog runs, IPracticeMarketReader market, OptionPracticeOptions options) : IGetPracticeAdminSummaryUseCase
{
    public const int RecentRuns = 20;

    public async Task<PracticeAdminSummary> ExecuteAsync(CancellationToken cancellationToken)
    {
        var recent = await runs.ListAsync(RecentRuns, cancellationToken);
        var processed = await runs.FindNewestProcessedDateAsync(cancellationToken);
        var newest = await market.FindNewestSnapshotDateAsync(cancellationToken);
        return new PracticeAdminSummary(
            await runs.CountAsync(cancellationToken), processed, newest,
            newest is { } date && (processed is null || processed < date), options, recent);
    }
}
