using System.Globalization;
using System.Text;

namespace FinancialCopilot.Infrastructure.Financial.Codal;

/// <summary>
/// Feature 216: the one builder of Codal's letter-list query (<c>api/search/v2/q</c>). The parameter set is the one the
/// fund portfolio list (LetterType 8, verified 2026-12-04) and the monthly-report catch-up (58, 2026-12-08) already send;
/// a publish-date window adds the owner's verified window parameters (<c>FromDate</c>, <c>ToDate</c>, <c>Length</c>,
/// <c>TracingNo</c>, <c>search</c>; LetterType 20, 2026-12-17). Use <c>LetterType</c>, never <c>LetterCode</c>: with
/// LetterCode Codal answers Total and Page 0.
/// </summary>
public sealed record CodalListQuery(int LetterType, int Page, string? FromDateJalali = null, string? ToDateJalali = null, string? Symbol = null)
{
    public string ToRelativeUrl()
    {
        if (Page < 1) throw new ArgumentOutOfRangeException(nameof(Page));
        var windowed = FromDateJalali is not null || ToDateJalali is not null;
        // Alphabetical, as Codal's own page sends them.
        var parameters = new SortedDictionary<string, string>(StringComparer.Ordinal)
        {
            ["Audited"] = "true",
            ["AuditorRef"] = "-1",
            ["Category"] = "-1",
            ["Childs"] = "true",
            ["CompanyState"] = "-1",
            ["CompanyType"] = "-1",
            ["Consolidatable"] = "true",
            ["IsNotAudited"] = "false",
            ["LetterType"] = LetterType.ToString(CultureInfo.InvariantCulture),
            ["Mains"] = "true",
            ["NotAudited"] = "true",
            ["NotConsolidatable"] = "true",
            ["PageNumber"] = Page.ToString(CultureInfo.InvariantCulture),
            ["Publisher"] = "false",
            ["ReportingType"] = "-1"
        };
        if (windowed)
        {
            if (FromDateJalali is not null) parameters["FromDate"] = FromDateJalali;
            if (ToDateJalali is not null) parameters["ToDate"] = ToDateJalali;
            parameters["Length"] = "-1";
            parameters["TracingNo"] = "-1";
            parameters["search"] = "true";
        }

        if (!string.IsNullOrWhiteSpace(Symbol)) parameters["Symbol"] = Symbol.Trim();

        var builder = new StringBuilder("api/search/v2/q?");
        var first = true;
        foreach (var (key, value) in parameters)
        {
            if (!first) builder.Append('&');
            first = false;
            builder.Append(key).Append('=').Append(Uri.EscapeDataString(value));
        }

        return builder.ToString();
    }
}
