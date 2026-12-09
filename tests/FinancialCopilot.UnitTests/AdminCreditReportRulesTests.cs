using FinancialCopilot.Application.Administration;

namespace FinancialCopilot.UnitTests;

public sealed class AdminCreditReportRulesTests
{
    private static readonly DateTimeOffset AsOf = new(2026, 12, 9, 12, 0, 0, TimeSpan.Zero);

    [Theory]
    [InlineData(false, -5, AdminCreditReportRules.BucketZero)]
    [InlineData(false, 0, AdminCreditReportRules.BucketZero)]
    [InlineData(false, 0.5, AdminCreditReportRules.BucketLow)]
    [InlineData(false, 20, AdminCreditReportRules.BucketLow)]
    [InlineData(false, 20.01, AdminCreditReportRules.BucketMedium)]
    [InlineData(false, 100, AdminCreditReportRules.BucketMedium)]
    [InlineData(false, 100.5, AdminCreditReportRules.BucketHigh)]
    [InlineData(true, 0, AdminCreditReportRules.BucketUnlimited)]
    public void Bucket_boundaries_are_inclusive_upper_bounds(bool unlimited, double credits, string expected) =>
        Assert.Equal(expected, AdminCreditReportRules.ResolveBucket(unlimited, (decimal)credits));

    [Fact]
    public void Median_handles_empty_odd_and_even_counts()
    {
        Assert.Null(AdminCreditReportRules.Median([]));
        Assert.Equal(5m, AdminCreditReportRules.Median([1m, 5m, 9m]));
        Assert.Equal(3m, AdminCreditReportRules.Median([1m, 2m, 4m, 10m]));
    }

    [Fact]
    public void Unlimited_users_count_as_users_but_not_in_credit_figures()
    {
        var report = AdminCreditReportRules.Build(
            [
                Fact("Max", AdminPlanSources.TahlilApp, unlimited: true, remaining: 0m, login: AsOf.AddDays(-1)),
                Fact("Free", AdminPlanSources.Manual, remaining: 0m, login: null),
                Fact("Free", AdminPlanSources.TahlilApp, remaining: 30m, expiring: 30m, login: AsOf.AddDays(-30)),
                Fact(AdminUserAnalytics.NoPlan, null, remaining: 0m, login: AsOf.AddDays(-31)),
            ],
            new Dictionary<string, string> { ["Max"] = "Max", ["Free"] = "Free" },
            ["Max"],
            AsOf);

        Assert.Equal(new[] { "Max", "Free", AdminUserAnalytics.NoPlan }, report.Plans.Select(row => row.PlanCode));
        var max = report.Plans.First();
        Assert.True(max.IsUnlimited);
        Assert.Equal(1, max.Users);
        Assert.Null(max.AverageCredits);
        Assert.Null(max.MedianCredits);
        Assert.Equal(0, max.UsersWithoutCredit);
        Assert.Equal(new AdminCreditBuckets(0, 0, 0, 0), max.Buckets);

        Assert.Equal(4, report.Totals.Users);
        Assert.Equal(1, report.Totals.UnlimitedUsers);
        Assert.Equal(30m, report.Totals.RemainingCredits);
        Assert.Equal(10m, report.Totals.AverageCredits);
        Assert.Equal(0m, report.Totals.MedianCredits);
        Assert.Equal(2, report.Totals.UsersWithoutCredit);
        Assert.Equal(30m, report.Totals.ExpiringWithin7Days);
        // Exactly 30 days ago still counts as recent; 31 days does not; never logged in does not.
        Assert.Equal(2, report.Totals.LoggedInWithin30Days);
        Assert.Equal(new AdminCreditBuckets(2, 0, 1, 0), report.Totals.Buckets);
        Assert.Equal(AdminUserAnalytics.NoPlan, report.Plans.Last().PlanName);
    }

    private static AdminCreditFact Fact(
        string plan, string? source, decimal remaining, DateTimeOffset? login, bool unlimited = false, decimal expiring = 0m) =>
        new(plan, source, unlimited, remaining, expiring, login);
}
