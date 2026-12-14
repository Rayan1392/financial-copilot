using System.Text.Json;
using System.Text.Json.Serialization;
using FinancialCopilot.Domain.Financial.MarketPrices.Technical.Engine;

namespace FinancialCopilot.Application.FinancialData.Technical.Engine;

/// <summary>
/// Feature 199 phase 1: the JSON stored with each snapshot row. This type is the one owner of its shape: the store
/// writes it and the overview reads it. A change of shape needs a new <see cref="TechnicalSnapshotBuilder.AlgorithmVersion"/>.
/// </summary>
public sealed record TechnicalSnapshotPayload(
    TechnicalRating Rating,
    EngineIndicatorSet Indicators,
    IReadOnlyList<PivotLevels> Pivots,
    IReadOnlyDictionary<string, double?> MaDistancePercent,
    IReadOnlyList<HistoryJoin> Joined)
{
    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        NumberHandling = JsonNumberHandling.AllowNamedFloatingPointLiterals,
        Converters = { new JsonStringEnumConverter() }
    };

    public static TechnicalSnapshotPayload From(TechnicalSnapshot snapshot)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        return new(snapshot.Rating, snapshot.Indicators, snapshot.Pivots, snapshot.MaDistancePercent, snapshot.Joined);
    }

    public string ToJson() => JsonSerializer.Serialize(this, Json);

    /// <summary>Null when the stored JSON cannot be read (an older shape); the caller treats the row as missing.</summary>
    public static TechnicalSnapshotPayload? TryParse(string json)
    {
        try
        {
            return JsonSerializer.Deserialize<TechnicalSnapshotPayload>(json, Json);
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
