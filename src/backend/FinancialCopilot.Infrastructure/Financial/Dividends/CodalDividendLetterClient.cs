using System.Text;
using FinancialCopilot.Application.FinancialData.Dividends;
using FinancialCopilot.Application.FinancialData.FundPortfolio.CodalFetch;
using FinancialCopilot.Domain.Financial.FundPortfolio;
using FinancialCopilot.Infrastructure.Financial.Codal;
using FinancialCopilot.Infrastructure.Financial.FundPortfolio.Codal;

namespace FinancialCopilot.Infrastructure.Financial.Dividends;

/// <summary>
/// Feature 216: Codal's ن-۵۲ list (LetterType 20) and letter pages through the shared <see cref="CodalGateway"/>, at
/// <see cref="CodalRequestPriority.Low"/> so the fund portfolio fetch and the monthly-report catch-up always go first.
/// </summary>
public sealed class CodalDividendLetterClient(CodalGateway gateway) : ICodalDividendLetterSource
{
    public const int LetterType = 20;

    public Task<CodalDividendLetterPage> ListAsync(CodalPublishWindow window, int page, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(window);
        return ListAsync(new CodalListQuery(LetterType, page, window.FromJalali, window.ToJalali), cancellationToken);
    }

    public Task<CodalDividendLetterPage> ListBySymbolAsync(string codalSymbol, int page, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(codalSymbol);
        return ListAsync(new CodalListQuery(LetterType, page, Symbol: codalSymbol), cancellationToken);
    }

    public async Task<CodalAssemblyDecisionRead> ReadAsync(CodalDividendLetter letter, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(letter);
        if (!Uri.TryCreate(letter.LetterUrl, UriKind.Absolute, out var url) || !CodalGateway.IsCodalHost(url))
            throw new CodalSourceException(CodalSourceFailure.UnexpectedResponse, "letter address outside codal.ir");
        return await gateway.WithThrottleCooldownAsync(url, async () =>
        {
            var html = Encoding.UTF8.GetString(await gateway.GetAsync(url, "text/html", CodalRequestPriority.Low, cancellationToken));
            return new CodalAssemblyDecisionRead(CodalAssemblyDecisionParser.Parse(html), html);
        }, cancellationToken);
    }

    private async Task<CodalDividendLetterPage> ListAsync(CodalListQuery query, CancellationToken cancellationToken)
    {
        var body = await gateway.GetAsync(gateway.SearchUrl(query.ToRelativeUrl()), "application/json", CodalRequestPriority.Low, cancellationToken);
        var result = CodalSearchParser.Parse(Encoding.UTF8.GetString(body));
        var letters = new List<CodalDividendLetter>(result.Letters.Count);
        var skipped = 0;
        foreach (var letter in result.Letters)
        {
            if (!CodalAssemblyTitle.TryParse(letter.Title, out var fiscalYearEnd, out var months, out var correction)
                || string.IsNullOrWhiteSpace(letter.Symbol))
            {
                skipped++;
                continue;
            }

            if (letter.TracingNo <= 0) throw new CodalSourceException(CodalSourceFailure.UnexpectedResponse, "letter without TracingNo");
            var key = CodalJalali.PublishKey(letter.PublishDateTime)
                      ?? throw new CodalSourceException(CodalSourceFailure.UnexpectedResponse, $"publish date «{letter.PublishDateTime}» is not a Jalali date");
            if (gateway.Absolute(letter.Url) is not { } address || !CodalGateway.IsCodalHost(new Uri(address)))
            {
                skipped++;
                continue;
            }

            letters.Add(new CodalDividendLetter(letter.TracingNo, FundSecurityName.Normalize(letter.Symbol).Trim(),
                FundSecurityName.Normalize(letter.CompanyName).Trim(), letter.Title!.Trim(), fiscalYearEnd, months, correction, key, address));
        }

        return new CodalDividendLetterPage(letters, result.Total, result.PageCount, skipped);
    }
}
