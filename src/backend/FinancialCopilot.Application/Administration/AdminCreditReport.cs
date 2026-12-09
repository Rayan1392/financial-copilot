namespace FinancialCopilot.Application.Administration;

/// <summary>
/// Remaining credit per subscription plan for the admin «آمار کاربران» page. Unlimited plans (quota mode
/// <c>Unlimited</c>, today Max) are counted as users but left out of every credit figure.
/// </summary>
public sealed record AdminCreditReport(
    DateTimeOffset AsOfUtc,
    string ReportingTimeZone,
    AdminCreditReportTotals Totals,
    IReadOnlyCollection<AdminCreditPlanRow> Plans,
    IReadOnlyCollection<string> UnlimitedPlanCodes);

public sealed record AdminCreditReportTotals(
    int Users,
    int UnlimitedUsers,
    decimal RemainingCredits,
    decimal? AverageCredits,
    decimal? MedianCredits,
    int UsersWithoutCredit,
    decimal ExpiringWithin7Days,
    int LoggedInWithin30Days,
    int TahlilAppUsers,
    int ManualUsers,
    AdminCreditBuckets Buckets);

/// <param name="PlanCode">A plan code, or <see cref="AdminUserAnalytics.NoPlan"/> for users with no active plan.</param>
/// <param name="AverageCredits">Null for an unlimited plan or a plan with no finite user.</param>
public sealed record AdminCreditPlanRow(
    string PlanCode,
    string PlanName,
    bool IsUnlimited,
    int Users,
    int TahlilAppUsers,
    int ManualUsers,
    decimal RemainingCredits,
    decimal? AverageCredits,
    decimal? MedianCredits,
    int UsersWithoutCredit,
    decimal ExpiringWithin7Days,
    int LoggedInWithin30Days,
    AdminCreditBuckets Buckets);

/// <summary>Finite users per credit bucket (see <see cref="AdminCreditReportRules"/>).</summary>
public sealed record AdminCreditBuckets(int Zero, int Low, int Medium, int High);

public sealed record AdminCreditUsersQuery(
    int PageSize = 20,
    string? Cursor = null,
    string? Plan = null,
    string? Source = null,
    string? CreditBucket = null,
    string? LastLogin = null,
    string? Search = null,
    string Sort = AdminCreditReportRules.SortCreditAscending);

public sealed record AdminCreditUsersPage(
    IReadOnlyCollection<AdminCreditUserItem> Items,
    string? NextCursor,
    bool HasMore,
    int TotalMatches,
    DateTimeOffset AsOfUtc);

/// <param name="IsTruncated">True when more rows matched than the export cap.</param>
public sealed record AdminCreditUsersExport(
    IReadOnlyCollection<AdminCreditUserItem> Items,
    int TotalMatches,
    bool IsTruncated,
    DateTimeOffset AsOfUtc);

/// <param name="RemainingCredits">Spendable now; null when the user is on an unlimited plan or has no wallet.</param>
/// <param name="PlanCredits">Credit left in active subscription credit periods.</param>
/// <param name="TopUpCredits">Credit left in active purchased top-ups.</param>
public sealed record AdminCreditUserItem(
    Guid UserId,
    Guid? CustomerAccountId,
    string? Email,
    string? DisplayName,
    string Status,
    string PlanCode,
    string? PlanSource,
    bool IsUnlimited,
    bool HasWallet,
    decimal? RemainingCredits,
    decimal PlanCredits,
    decimal TopUpCredits,
    DateTimeOffset? NextExpiryUtc,
    DateTimeOffset? LastSuccessfulLoginAtUtc,
    string? LastLoginProviderCode,
    DateTimeOffset? LastQuestionAtUtc,
    DateTimeOffset? PlanEffectiveFromUtc,
    DateTimeOffset? LastExternalSyncAtUtc);

/// <summary>One account's figures, as the report reads them from Billing and Identity (never leaves the server).</summary>
public sealed record AdminCreditFact(
    string PlanCode,
    string? PlanSource,
    bool IsUnlimited,
    decimal RemainingCredits,
    decimal ExpiringWithin7Days,
    DateTimeOffset? LastSuccessfulLoginAtUtc);

/// <summary>The one owner of the credit report's classification rules (buckets, unlimited, median, sort and filter codes).</summary>
public static class AdminCreditReportRules
{
    public const string BucketZero = "zero";
    public const string BucketLow = "low";
    public const string BucketMedium = "medium";
    public const string BucketHigh = "high";
    public const string BucketUnlimited = "unlimited";

    /// <summary>Upper bound (inclusive) of the «۱ تا ۲۰» bucket.</summary>
    public const decimal LowUpperBound = 20m;

    /// <summary>Upper bound (inclusive) of the «۲۱ تا ۱۰۰» bucket.</summary>
    public const decimal MediumUpperBound = 100m;

    public const int ExpiringWindowDays = 7;
    public const int RecentLoginDays = 30;

    public const string SortCreditAscending = "credit-asc";
    public const string SortCreditDescending = "credit-desc";
    public const string SortLastLoginDescending = "lastLogin-desc";
    public const string SortLastLoginAscending = "lastLogin-asc";
    public const string SortLastQuestionDescending = "lastQuestion-desc";
    public const string SortLastQuestionAscending = "lastQuestion-asc";
    public const string SortActivationDescending = "activation-desc";

    public static readonly IReadOnlyCollection<string> Sorts =
    [
        SortCreditAscending, SortCreditDescending, SortLastLoginDescending, SortLastLoginAscending,
        SortLastQuestionDescending, SortLastQuestionAscending, SortActivationDescending
    ];

    public static readonly IReadOnlyCollection<string> Buckets =
        [BucketZero, BucketLow, BucketMedium, BucketHigh, BucketUnlimited];

    public static readonly IReadOnlyCollection<string> LastLoginBuckets =
    [
        AdminUserAnalytics.ActiveLast7Days, AdminUserAnalytics.ActiveLast30Days, AdminUserAnalytics.ActiveLast90Days,
        AdminUserAnalytics.Dormant, AdminUserAnalytics.NeverLoggedIn
    ];

    public static string ResolveBucket(bool isUnlimited, decimal remainingCredits) =>
        isUnlimited ? BucketUnlimited
        : remainingCredits <= 0m ? BucketZero
        : remainingCredits <= LowUpperBound ? BucketLow
        : remainingCredits <= MediumUpperBound ? BucketMedium
        : BucketHigh;

    public static bool LoggedInRecently(DateTimeOffset? lastLoginUtc, DateTimeOffset asOfUtc) =>
        lastLoginUtc is { } login && asOfUtc - login <= TimeSpan.FromDays(RecentLoginDays);

    public static decimal? Median(IReadOnlyList<decimal> sortedValues)
    {
        if (sortedValues.Count == 0)
        {
            return null;
        }

        var middle = sortedValues.Count / 2;
        return sortedValues.Count % 2 == 1
            ? sortedValues[middle]
            : (sortedValues[middle - 1] + sortedValues[middle]) / 2m;
    }

    /// <summary>Plans in the page order: Max, Pro, Plus, other plans, Free, then users with no plan.</summary>
    public static int DisplayRank(string planCode) => planCode switch
    {
        "Max" => 0,
        "Pro" => 1,
        "Plus" => 2,
        "Free" => 4,
        AdminUserAnalytics.NoPlan => 5,
        _ => 3
    };

    public static AdminCreditReport Build(
        IEnumerable<AdminCreditFact> facts,
        IReadOnlyDictionary<string, string> planNames,
        IReadOnlyCollection<string> unlimitedPlanCodes,
        DateTimeOffset asOfUtc)
    {
        var all = facts as IReadOnlyCollection<AdminCreditFact> ?? facts.ToArray();
        var rows = all
            .GroupBy(fact => fact.PlanCode, StringComparer.Ordinal)
            .Select(group =>
            {
                var summary = Summarize(group.ToArray(), asOfUtc);
                return new AdminCreditPlanRow(
                    group.Key,
                    planNames.GetValueOrDefault(group.Key) ?? group.Key,
                    unlimitedPlanCodes.Contains(group.Key),
                    summary.Users,
                    summary.TahlilAppUsers,
                    summary.ManualUsers,
                    summary.RemainingCredits,
                    summary.AverageCredits,
                    summary.MedianCredits,
                    summary.UsersWithoutCredit,
                    summary.ExpiringWithin7Days,
                    summary.LoggedInWithin30Days,
                    summary.Buckets);
            })
            .OrderBy(row => DisplayRank(row.PlanCode))
            .ThenBy(row => row.PlanCode, StringComparer.Ordinal)
            .ToArray();

        return new AdminCreditReport(
            asOfUtc,
            AdminUserAnalytics.ReportingTimeZoneId,
            Summarize(all.ToArray(), asOfUtc),
            rows,
            unlimitedPlanCodes.OrderBy(code => code, StringComparer.Ordinal).ToArray());
    }

    private static AdminCreditReportTotals Summarize(IReadOnlyCollection<AdminCreditFact> facts, DateTimeOffset asOfUtc)
    {
        var finite = facts.Where(fact => !fact.IsUnlimited).ToArray();
        var sorted = finite.Select(fact => fact.RemainingCredits).Order().ToArray();
        var buckets = finite
            .Select(fact => ResolveBucket(false, fact.RemainingCredits))
            .ToLookup(bucket => bucket, StringComparer.Ordinal);
        return new AdminCreditReportTotals(
            facts.Count,
            facts.Count - finite.Length,
            sorted.Sum(),
            sorted.Length == 0 ? null : Math.Round(sorted.Sum() / sorted.Length, 2),
            Median(sorted),
            buckets[BucketZero].Count(),
            finite.Sum(fact => fact.ExpiringWithin7Days),
            facts.Count(fact => LoggedInRecently(fact.LastSuccessfulLoginAtUtc, asOfUtc)),
            facts.Count(fact => fact.PlanSource == AdminPlanSources.TahlilApp),
            facts.Count(fact => fact.PlanSource == AdminPlanSources.Manual),
            new AdminCreditBuckets(
                buckets[BucketZero].Count(),
                buckets[BucketLow].Count(),
                buckets[BucketMedium].Count(),
                buckets[BucketHigh].Count()));
    }
}
