using System.Globalization;
using System.Text.Json;
using FinancialCopilot.Application.FinancialData.CodalAlerts;
using FinancialCopilot.Application.Notifications;

namespace FinancialCopilot.Infrastructure.Financial.CodalAlerts;

/// <summary>
/// Telegram text of <c>CodalAnnouncementMatched</c> (BUG-121): reads the stored payload and hands the facts to
/// <see cref="CodalAnnouncementAlertText"/>. Payloads queued before BUG-121 carry no period type, audit flag or
/// publication date; they still render, from <c>sourcePeriod</c>, without those lines.
/// </summary>
public sealed class CodalAnnouncementTextRenderer : INotificationTextRenderer
{
    public const string EventType = "CodalAnnouncementMatched";

    public bool CanRender(string eventType) => string.Equals(eventType, EventType, StringComparison.Ordinal);

    public string? Render(string eventType, string entityKey, string payloadJson)
    {
        try
        {
            using var document = JsonDocument.Parse(payloadJson);
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
            {
                return null;
            }

            var facts = new CodalAnnouncementAlertFacts(
                String(root, "symbol") ?? string.Empty,
                String(root, "announcementType") ?? string.Empty,
                Date(root, "periodEnd") ?? Date(root, "sourcePeriod"),
                String(root, "periodType"),
                root.TryGetProperty("isAudited", out var audited) && audited.ValueKind is JsonValueKind.True or JsonValueKind.False
                    ? audited.GetBoolean()
                    : null,
                Date(root, "publishedOn"));
            return CodalAnnouncementAlertText.Compose(facts);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static string? String(JsonElement root, string name) =>
        root.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    private static DateOnly? Date(JsonElement root, string name) =>
        DateOnly.TryParseExact(String(root, name), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date)
            ? date
            : null;
}
