namespace FinancialCopilot.API.Contracts;

public sealed record MonthlyActivityAlertModeEstimateResponse(string Mode, decimal MessagesPerMonth, decimal CreditsPerMonth);

public sealed record MonthlyActivityAlertSettingsResponse(
    bool Enabled,
    string Scope,
    string Mode,
    int MonthlyCreditCap,
    int Version,
    int FollowedCompanies,
    int CreditsPerMessage,
    int CreditsUsedThisMonth,
    bool TelegramLinked,
    int EstimateMonths,
    IReadOnlyList<MonthlyActivityAlertModeEstimateResponse> Estimates,
    bool InAppDelivery = false);

public sealed record UpdateMonthlyActivityAlertSettingsRequest(
    bool Enabled,
    string Scope,
    string Mode,
    int? MonthlyCreditCap,
    int Version);
