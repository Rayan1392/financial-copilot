using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using FinancialCopilot.Domain.Financial.Ime;

namespace FinancialCopilot.Application.FinancialData.Ime;

/// <summary>Why a source row was not stored.</summary>
public enum ImeRowRejection
{
    None,
    MissingSymbol,
    BadTradeDate,
    OutsideRequestedRange,
    NegativeValue
}

/// <summary>Pure rules for IME rows: validation, the source-only fingerprint and the price × quantity check.</summary>
public static class ImeTradeRules
{
    /// <summary>Validates one row against the requested range; on success returns its market date.</summary>
    public static ImeRowRejection Validate(ImeTradeObservation row, ImeDateRange requested, out DateOnly tradeDate)
    {
        ArgumentNullException.ThrowIfNull(row);
        tradeDate = default;
        if (string.IsNullOrWhiteSpace(row.Symbol)) return ImeRowRejection.MissingSymbol;
        if (!ImeShamsiDate.TryParse(row.Date, out tradeDate)) return ImeRowRejection.BadTradeDate;
        if (!requested.Contains(tradeDate)) return ImeRowRejection.OutsideRequestedRange;
        if (row.Quantity < 0 || row.TotalPrice < 0 || row.Price < 0 || row.Arze < 0 || row.Taghaza < 0)
            return ImeRowRejection.NegativeValue;
        return ImeRowRejection.None;
    }

    /// <summary>
    /// True when a sold row's <c>TotalPrice</c> differs from <c>Price × Quantity</c> (scaled for export rial rows,
    /// see <see cref="ImeTradeValue.ExpectedTotalFactor"/>) by more than 1%. Seen on gold and saffron rows whose price
    /// is per a smaller unit; such rows are stored and flagged, not rejected.
    /// </summary>
    public static bool HasPriceTotalMismatch(ImeTradeObservation row, ImeMarket market = ImeMarket.Physical) =>
        row.Quantity is > 0 && row.Price is > 0 && row.TotalPrice is { } total &&
        Math.Abs(row.Price.Value * row.Quantity.Value * ImeTradeValue.ExpectedTotalFactor(market, row.Currency) - total) > 0.01m * Math.Max(total, 1m);

    /// <summary>
    /// SHA-256 over the 34 source fields in <c>source-fields.json</c> order, plus the row's occurrence number among
    /// identical rows of the same response, so two identical trades are both kept. No derived or mapping value takes
    /// part, so mapping changes never change a row's identity (Feature 140 §7).
    /// </summary>
    public static string Fingerprint(ImeTradeObservation row, int occurrence, ImeMarket market = ImeMarket.Physical)
    {
        ArgumentNullException.ThrowIfNull(row);
        var canonical = Canonical(row, market) + "\u001e#" + occurrence.ToString(CultureInfo.InvariantCulture);
        return Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(canonical)));
    }

    /// <summary>Fingerprints for one response, numbering identical rows 0, 1, 2… in response order.</summary>
    public static IReadOnlyList<string> Fingerprints(IReadOnlyList<ImeTradeObservation> rows, ImeMarket market = ImeMarket.Physical)
    {
        var seen = new Dictionary<string, int>(StringComparer.Ordinal);
        var result = new string[rows.Count];
        for (var index = 0; index < rows.Count; index++)
        {
            var canonical = Canonical(rows[index], market);
            seen.TryGetValue(canonical, out var occurrence);
            seen[canonical] = occurrence + 1;
            result[index] = Fingerprint(rows[index], occurrence, market);
        }

        return result;
    }

    /// <summary>
    /// Physical rows: the 34 source fields, unchanged since Slice A so stored fingerprints stay valid. Export rows:
    /// a market prefix, the same fields, then the source row id and the settlement rate.
    /// </summary>
    private static string Canonical(ImeTradeObservation row, ImeMarket market)
    {
        var physical = Canonical(row);
        return market == ImeMarket.Physical
            ? physical
            : "export\u001f" + physical + Format(row.SourceId) + '\u001f' + Format(row.ExchangeRate) + '\u001f';
    }

    private static string Format(object? field) => field switch
    {
        null => "␀",
        decimal number => number.ToString("0.############################", CultureInfo.InvariantCulture),
        long number => number.ToString(CultureInfo.InvariantCulture),
        string text => text,
        _ => Convert.ToString(field, CultureInfo.InvariantCulture) ?? string.Empty
    };

    private static string Canonical(ImeTradeObservation row)
    {
        object?[] fields =
        [
            row.GoodsName, row.Symbol, row.ProducerName, row.ContractType, row.MinPrice, row.Price, row.MaxPrice, row.Arze,
            row.ArzeBasePrice, row.ArzeMinPrice, row.Taghaza, row.TaghazaVoroudi, row.TaghazaMaxPrice, row.Quantity,
            row.TotalPrice, row.Date, row.DeliveryDate, row.Warehouse, row.ArzehKonandeh, row.SettlementDate, row.Category,
            row.XTalarReportPk, row.BArzehRadifTarSarresid, row.CBrokerSpcName, row.ModeDescription, row.MethodDescription,
            row.MinPrice1, row.Price1, row.Currency, row.Unit, row.ArzehPk, row.Talar, row.PacketName, row.Tasvieh
        ];

        var builder = new StringBuilder(512);
        foreach (var field in fields)
        {
            builder.Append(field switch
            {
                null => "␀",
                decimal number => number.ToString("0.############################", CultureInfo.InvariantCulture),
                long number => number.ToString(CultureInfo.InvariantCulture),
                string text => text,
                _ => Convert.ToString(field, CultureInfo.InvariantCulture)
            });
            builder.Append('\u001f');
        }

        return builder.ToString();
    }
}
