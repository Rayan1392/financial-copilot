namespace FinancialCopilot.Application.FinancialData.FundPortfolio.MonthlyImport;

public sealed record FundAdminDetail(FundAdminSummary Summary, IReadOnlyList<FundAdminReport> Reports);

public sealed record FundIdentityUpdate(Guid FundId, Guid? TradingInstrumentId, string? OfficialName, IReadOnlyList<string> Aliases);

public sealed record FundIdentityUpdateResult(FundIdentity? Fund, FundImportFailure Failure, string? Message = null);

/// <summary>Feature 179: what the admin pages read and change about funds (not the import itself).</summary>
public interface IFundAdminUseCases
{
    Task<IReadOnlyList<FundAdminSummary>> ListFundsAsync(CancellationToken cancellationToken);
    Task<FundAdminDetail?> GetFundAsync(Guid fundId, CancellationToken cancellationToken);
    Task<FundIdentityUpdateResult> UpdateIdentityAsync(FundIdentityUpdate update, CancellationToken cancellationToken);
    Task<IReadOnlyList<FundInstrumentRef>> SearchInstrumentsAsync(string query, FundInstrumentSearchKind kind, int limit, CancellationToken cancellationToken);

    /// <summary>Change delete-report: deletes one stored report of the fund; null when there is no such report.</summary>
    Task<FundDeletedReport?> DeleteReportAsync(Guid fundId, Guid reportId, string actorId, string correlationId, CancellationToken cancellationToken);
}

public sealed class FundAdminUseCases(
    IFundPortfolioImportStore store,
    IFundSecurityCatalog catalog,
    IFundPortfolioChangeNotifier notifier,
    TimeProvider clock) : IFundAdminUseCases
{
    public const int MaxSearchResults = 20;

    public Task<IReadOnlyList<FundAdminSummary>> ListFundsAsync(CancellationToken cancellationToken) =>
        store.ListFundSummariesAsync(cancellationToken);

    public async Task<FundAdminDetail?> GetFundAsync(Guid fundId, CancellationToken cancellationToken)
    {
        var summary = (await store.ListFundSummariesAsync(cancellationToken)).FirstOrDefault(item => item.Fund.FundId == fundId);
        return summary is null ? null : new FundAdminDetail(summary, await store.ListReportsAsync(fundId, cancellationToken));
    }

    public async Task<FundIdentityUpdateResult> UpdateIdentityAsync(FundIdentityUpdate update, CancellationToken cancellationToken)
    {
        var funds = await store.GetFundsAsync(cancellationToken);
        var fund = funds.FirstOrDefault(item => item.FundId == update.FundId);
        if (fund is null) return new(null, FundImportFailure.FundNotFound, "صندوق پیدا نشد.");

        var symbol = fund.Symbol;
        var instrumentId = fund.TradingInstrumentId;
        if (update.TradingInstrumentId is { } id && id != fund.TradingInstrumentId)
        {
            var found = await catalog.GetManyAsync([id], cancellationToken);
            if (!found.TryGetValue(id, out var instrument)) return new(null, FundImportFailure.InstrumentNotFound, "نماد پیدا نشد.");
            if (funds.Any(item => item.FundId != fund.FundId && (item.TradingInstrumentId == id || item.Symbol == instrument.Symbol)))
                return new(null, FundImportFailure.SymbolTaken, $"نماد {instrument.Symbol} به صندوق دیگری وصل است.");
            symbol = instrument.Symbol;
            instrumentId = id;
        }

        var aliasCheck = FundMatching.ValidateAliases(update.Aliases.Append(symbol), funds, fund.FundId);
        if (aliasCheck.Failure != FundImportFailure.None) return new(null, aliasCheck.Failure, aliasCheck.Message);

        var updated = fund with
        {
            Symbol = symbol,
            TradingInstrumentId = instrumentId,
            OfficialName = string.IsNullOrWhiteSpace(update.OfficialName) ? fund.OfficialName : update.OfficialName.Trim(),
            Aliases = aliasCheck.Aliases
        };
        await store.UpdateFundIdentityAsync(updated, clock.GetUtcNow(), cancellationToken);
        notifier.FundsChanged();
        return new(updated, FundImportFailure.None);
    }

    public async Task<FundDeletedReport?> DeleteReportAsync(Guid fundId, Guid reportId, string actorId, string correlationId, CancellationToken cancellationToken)
    {
        var deleted = await store.DeleteReportAsync(fundId, reportId, actorId, correlationId, clock.GetUtcNow(), cancellationToken);
        if (deleted is not null) notifier.FundsChanged();
        return deleted;
    }

    public Task<IReadOnlyList<FundInstrumentRef>> SearchInstrumentsAsync(string query, FundInstrumentSearchKind kind, int limit, CancellationToken cancellationToken) =>
        string.IsNullOrWhiteSpace(query)
            ? Task.FromResult<IReadOnlyList<FundInstrumentRef>>([])
            : catalog.SearchAsync(query.Trim(), kind, Math.Clamp(limit, 1, MaxSearchResults), cancellationToken);
}
