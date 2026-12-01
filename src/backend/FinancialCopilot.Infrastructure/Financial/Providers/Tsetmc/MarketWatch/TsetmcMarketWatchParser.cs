using System.Globalization;
using FinancialCopilot.Application.FinancialData.Ingestion;

namespace FinancialCopilot.Infrastructure.Financial.Providers.Tsetmc.MarketWatch;

/// <summary>
/// Feature 177: turns the text of the TSETMC market watch into records. Sections are split by '@', rows by ';',
/// fields by ','. Sections: 0 message counters, 1 market summary, 2 prices, 3 order-book levels, 4 refid.
///
/// An answer is refused as a whole when its shape is wrong, because a cut or changed answer must not be half
/// trusted. A single unreadable or implausible row is skipped and counted.
/// </summary>
public static class TsetmcMarketWatchParser
{
    private const int SectionCount = 5;
    private const int DeltaPriceFields = 10;
    private const int FullPriceFields = 26;
    private const int BookLevelFields = 8;

    /// <summary>More unreadable rows than this share of all rows refuses the answer.</summary>
    private const int MaximumUnreadablePercent = 1;

    public static MarketWatchParseResult Parse(string? text, MarketWatchReadKind kind, int minimumFullReadInstruments)
    {
        if (string.IsNullOrWhiteSpace(text))
            return MarketWatchParseResult.Refuse("empty answer");

        var sections = text.Split('@');
        if (sections.Length != SectionCount)
            return MarketWatchParseResult.Refuse($"{sections.Length} sections instead of {SectionCount}");
        if (!long.TryParse(sections[4].Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var refId))
            return MarketWatchParseResult.Refuse("refid is not a number");

        var instruments = new List<MarketWatchInstrumentRow>();
        var changes = new List<MarketWatchPriceRow>();
        var levels = new List<MarketWatchBookLevel>();
        int rows = 0, unreadable = 0, implausible = 0;

        foreach (var row in sections[2].Split(';', StringSplitOptions.RemoveEmptyEntries))
        {
            rows++;
            var fields = row.Split(',');
            if (fields.Length == DeltaPriceFields)
            {
                if (TryPrice(fields, 0, 1, out var price))
                    Keep(changes, price, IsPlausible(price, null, null), ref implausible);
                else
                    unreadable++;
            }
            else if (fields.Length >= FullPriceFields && TryInstrument(fields, out var instrument))
            {
                Keep(instruments, instrument,
                    IsPlausible(instrument.Price, instrument.LowerLimit, instrument.UpperLimit), ref implausible);
            }
            else
            {
                unreadable++;
            }
        }

        foreach (var row in sections[3].Split(';', StringSplitOptions.RemoveEmptyEntries))
        {
            rows++;
            if (TryLevel(row.Split(','), out var level))
                levels.Add(level);
            else
                unreadable++;
        }

        if (unreadable * 100 > rows * MaximumUnreadablePercent)
            return MarketWatchParseResult.Refuse($"{unreadable} of {rows} rows unreadable");
        if (kind == MarketWatchReadKind.Full && instruments.Count < minimumFullReadInstruments)
            return MarketWatchParseResult.Refuse(
                $"full read with {instruments.Count} instruments, fewer than {minimumFullReadInstruments}");

        return new MarketWatchParseResult(
            new MarketWatchAnswer(instruments, changes, levels, refId, unreadable + implausible), null);
    }

    /// <summary>
    /// The answer of <c>MarketWatchPlus.aspx?i=InsCode</c>: instrument fields with the date (yyyyMMdd) before the time.
    /// </summary>
    public static MarketWatchInstrumentDate? ParseInstrumentDate(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        var fields = text.Split('@')[0].Split(',');
        if (fields.Length < 6 ||
            !TryLong(fields[0], out var insCode) || insCode <= 0 ||
            !DateOnly.TryParseExact(fields[4].Trim(), "yyyyMMdd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date) ||
            !TryTime(fields[5], out var time))
            return null;
        return new MarketWatchInstrumentDate(insCode, date, time);
    }

    private static void Keep<T>(List<T> target, T item, bool plausible, ref int implausible)
    {
        if (plausible) target.Add(item);
        else implausible++;
    }

    /// <summary>Rules a traded row must meet; a row that breaks them is not trusted.</summary>
    private static bool IsPlausible(MarketWatchPriceRow price, decimal? lowerLimit, decimal? upperLimit)
    {
        if (!price.TradedToday) return true;
        if (price.Min > price.Max || price.Last <= 0 || price.Closing <= 0) return false;
        if (lowerLimit is > 0 && upperLimit is > 0 && upperLimit >= lowerLimit)
            return price.Min >= lowerLimit && price.Max <= upperLimit;
        return true;
    }

    /// <param name="fields">Row fields.</param>
    /// <param name="codeIndex">Index of the instrument code.</param>
    /// <param name="timeIndex">Index of heven; the eight figures follow it.</param>
    /// <param name="price">The parsed row.</param>
    private static bool TryPrice(string[] fields, int codeIndex, int timeIndex, out MarketWatchPriceRow price)
    {
        price = null!;
        if (!TryLong(fields[codeIndex], out var insCode) || insCode <= 0 ||
            !TryTime(fields[timeIndex], out var time) ||
            !TryAmount(fields[timeIndex + 1], out var first) ||
            !TryAmount(fields[timeIndex + 2], out var closing) ||
            !TryAmount(fields[timeIndex + 3], out var last) ||
            !TryLong(fields[timeIndex + 4], out var count) || count < 0 ||
            !TryAmount(fields[timeIndex + 5], out var volume) ||
            !TryAmount(fields[timeIndex + 6], out var value) ||
            !TryAmount(fields[timeIndex + 7], out var min) ||
            !TryAmount(fields[timeIndex + 8], out var max))
            return false;
        price = new MarketWatchPriceRow(insCode, time, first, closing, last, count, volume, value, min, max);
        return true;
    }

    // inscode, iid, l18, l30, heven, pf, pc, pl, tno, tvol, tval, pmin, pmax, py, eps, bvol, visitcount,
    // flow, cs, tmax, tmin, z, yval, predtran, buyop, cgrvalcot
    private static bool TryInstrument(string[] fields, out MarketWatchInstrumentRow instrument)
    {
        instrument = null!;
        if (!TryPrice(fields, 0, 4, out var price) ||
            !TryAmount(fields[13], out var yesterday) ||
            !int.TryParse(fields[17].Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var flow) ||
            !int.TryParse(fields[22].Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var typeCode))
            return false;
        var isin = fields[1].Trim().ToUpperInvariant();
        if (isin.Length == 0) return false;
        instrument = new MarketWatchInstrumentRow(
            price.InsCode, isin, PersianLetters(fields[2]), PersianLetters(fields[3]), yesterday, flow,
            OptionalAmount(fields[19]), OptionalAmount(fields[20]), OptionalAmount(fields[21]), typeCode, price);
        return true;
    }

    // inscode, level, zo, zd, pd, po, qd, qo
    private static bool TryLevel(string[] fields, out MarketWatchBookLevel level)
    {
        level = null!;
        if (fields.Length != BookLevelFields ||
            !TryLong(fields[0], out var insCode) || insCode <= 0 ||
            !int.TryParse(fields[1].Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var number) || number is < 1 or > 5 ||
            !TryLong(fields[2], out var askOrders) || askOrders is < 0 or > int.MaxValue ||
            !TryLong(fields[3], out var bidOrders) || bidOrders is < 0 or > int.MaxValue ||
            !TryAmount(fields[4], out var bidPrice) ||
            !TryAmount(fields[5], out var askPrice) ||
            !TryWholeAmount(fields[6], out var bidVolume) ||
            !TryWholeAmount(fields[7], out var askVolume))
            return false;
        level = new MarketWatchBookLevel(insCode, number, (int)askOrders, (int)bidOrders, bidPrice, askPrice, bidVolume, askVolume);
        return true;
    }

    private static bool TryLong(string field, out long value) =>
        long.TryParse(field.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out value);

    private static bool TryAmount(string field, out decimal value) =>
        decimal.TryParse(field.Trim(), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out value);

    private static bool TryWholeAmount(string field, out long value)
    {
        value = 0;
        if (!TryAmount(field, out var amount) || amount != decimal.Truncate(amount) || amount > long.MaxValue) return false;
        value = (long)amount;
        return true;
    }

    private static decimal? OptionalAmount(string field) => TryAmount(field, out var value) ? value : null;

    /// <summary>heven is HHmmss without leading zeros, e.g. 61526 for 06:15:26.</summary>
    private static bool TryTime(string field, out TimeOnly time)
    {
        time = default;
        if (!int.TryParse(field.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var number)) return false;
        int hour = number / 10000, minute = number / 100 % 100, second = number % 100;
        if (hour > 23 || minute > 59 || second > 59) return false;
        time = new TimeOnly(hour, minute, second);
        return true;
    }

    /// <summary>The provider writes Persian text with the Arabic Ye and Kaf.</summary>
    private static string PersianLetters(string text) => text.Trim().Replace('ي', 'ی').Replace('ك', 'ک');
}

/// <summary>
/// Feature 177: market watch rows in the shape the sync services persist, so the same mapping is compared in
/// shadow and written later.
/// </summary>
public static class MarketWatchTranslation
{
    public static TsetmcIntradayTradeRecord ToIntradayTrade(MarketWatchPriceRow price, decimal yesterday, DateOnly tradingDate) =>
        new(price.InsCode, tradingDate, price.Time,
            TotalTransactions: price.TradeCount,
            Volume: price.Volume,
            TotalCapital: price.Value,
            ClosingPrice: price.Closing,
            LastTradedPrice: price.Last,
            PriceChange: price.Last - yesterday,
            PriceMin: price.Min,
            PriceMax: price.Max,
            PriceFirst: price.First,
            PriceYesterday: yesterday);

    public static TsetmcBestLimitRecord ToBestLimit(MarketWatchBookLevel level, TimeOnly readTime) =>
        new(level.InsCode, level.Level, level.BidVolume, level.BidOrderCount, level.BidPrice,
            level.AskPrice, level.AskOrderCount, level.AskVolume, readTime);

    public static TsetmcPriceBandRecord ToPriceBand(MarketWatchInstrumentRow instrument, DateOnly tradingDate) =>
        new(instrument.InsCode, tradingDate, instrument.Price.Time, instrument.UpperLimit, instrument.LowerLimit);
}
