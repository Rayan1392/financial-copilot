using System.Globalization;
using System.Text;
using FinancialCopilot.Application.Administration;

namespace FinancialCopilot.API.Contracts;

/// <summary>
/// CSV for the admin credit report's user list: UTF-8 with a BOM so Excel reads Persian, Tehran local times, and a
/// closing note line when the export cap cut the list.
/// </summary>
public static class AdminCreditUsersCsv
{
    public const int MaximumRows = 10_000;

    private static readonly string[] Headers =
    [
        "شناسه کاربر", "نام", "ایمیل", "وضعیت حساب", "اشتراک", "منبع اشتراک", "اعتبار باقیمانده", "اعتبار اشتراک",
        "اعتبار شارژ", "نزدیک‌ترین انقضا", "آخرین ورود", "روش آخرین ورود", "آخرین پرسش", "تاریخ فعال‌سازی",
        "آخرین همگام‌سازی تحلیل‌اپ"
    ];

    private static readonly TimeZoneInfo Tehran = ResolveTehran();

    public static byte[] Write(AdminCreditUsersExport export)
    {
        var builder = new StringBuilder();
        builder.AppendLine(string.Join(',', Headers.Select(Escape)));
        foreach (var item in export.Items)
        {
            builder.AppendLine(string.Join(',', new[]
            {
                item.UserId.ToString(),
                item.DisplayName ?? string.Empty,
                item.Email ?? string.Empty,
                item.Status,
                item.PlanCode == AdminUserAnalytics.NoPlan ? "بدون اشتراک" : item.PlanCode,
                item.PlanSource ?? string.Empty,
                item.IsUnlimited ? "نامحدود" : Number(item.RemainingCredits),
                Number(item.PlanCredits),
                Number(item.TopUpCredits),
                Time(item.NextExpiryUtc),
                Time(item.LastSuccessfulLoginAtUtc),
                item.LastLoginProviderCode ?? string.Empty,
                Time(item.LastQuestionAtUtc),
                Time(item.PlanEffectiveFromUtc),
                Time(item.LastExternalSyncAtUtc)
            }.Select(Escape)));
        }

        if (export.IsTruncated)
        {
            builder.AppendLine(Escape(
                $"فقط {export.Items.Count.ToString(CultureInfo.InvariantCulture)} ردیف از {export.TotalMatches.ToString(CultureInfo.InvariantCulture)} ردیف در این فایل آمده است."));
        }

        var preamble = Encoding.UTF8.GetPreamble();
        var body = Encoding.UTF8.GetBytes(builder.ToString());
        return [.. preamble, .. body];
    }

    private static string Number(decimal? value) =>
        value is { } number ? number.ToString("0.####", CultureInfo.InvariantCulture) : string.Empty;

    private static string Time(DateTimeOffset? value) =>
        value is { } instant
            ? TimeZoneInfo.ConvertTime(instant, Tehran).ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture)
            : string.Empty;

    /// <summary>Quotes every field and neutralises spreadsheet formulas (CSV injection).</summary>
    private static string Escape(string value)
    {
        if (value.Length > 0 && (value[0] is '=' or '+' or '-' or '@') && !decimal.TryParse(value, NumberStyles.Number, CultureInfo.InvariantCulture, out _))
        {
            value = "'" + value;
        }

        return "\"" + value.Replace("\"", "\"\"", StringComparison.Ordinal) + "\"";
    }

    private static TimeZoneInfo ResolveTehran()
    {
        try
        {
            return TimeZoneInfo.FindSystemTimeZoneById(AdminUserAnalytics.ReportingTimeZoneId);
        }
        catch (TimeZoneNotFoundException)
        {
            return TimeZoneInfo.FindSystemTimeZoneById("Iran Standard Time");
        }
    }
}
