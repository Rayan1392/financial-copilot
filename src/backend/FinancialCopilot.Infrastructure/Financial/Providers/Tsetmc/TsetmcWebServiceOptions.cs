namespace FinancialCopilot.Infrastructure.Financial.Providers.Tsetmc;

public sealed class TsetmcWebServiceOptions
{
    public const string SectionName = "TsetmcWebService";

    public string ProviderName { get; init; } = "TsetmcWebService";

    public string ServiceUrl { get; init; } = "http://service.tsetmc.com/WebService/TsePublicV2.asmx";

    public string UserName { get; init; } = string.Empty;

    public string Password { get; init; } = string.Empty;

    public int TimeoutSeconds { get; init; } = 60;

    public int RetryCount { get; init; } = 3;

    /// <summary>Flows to request for TradeLastDay (intraday trades). Valid values: 0–5.</summary>
    public byte[] IntradayTradeFlows { get; init; } = [];

    /// <summary>Flows to request for Instrument dimension. Valid values: 5–7 (equity/ETF/rights).</summary>
    public byte[] InstrumentFlows { get; init; } = [];

    /// <summary>
    /// Instrument flows that hold derivative contracts (3 = TSE/IFB derivatives market). For these
    /// flows only currently valid listed option contracts are read, with their Persian trading symbol.
    /// </summary>
    public byte[] DerivativeInstrumentFlows { get; init; } = [3];

    /// <summary>Flow requested from BestLimitsAllIns for the option order book.</summary>
    public byte OptionOrderBookFlow { get; init; } = 3;

    /// <summary>
    /// Feature 169: flows requested from AdjPrice (price-adjustment history). This method numbers
    /// its flows differently from Instrument: 1 TSE, 2 IFB, 3 futures, 4 IFB base market.
    /// Empty means <see cref="DefaultAdjPriceFlows"/>; the default is not put in the property because
    /// the configuration binder appends configured array items to an initial value.
    /// </summary>
    public byte[] AdjPriceFlows { get; init; } = [];

    public static readonly IReadOnlyList<byte> DefaultAdjPriceFlows = [1, 2, 4];

    /// <summary>Flow numbers AdjPrice accepts.</summary>
    public static readonly IReadOnlySet<byte> ValidAdjPriceFlows = new HashSet<byte> { 1, 2, 3, 4 };

    public IReadOnlyList<byte> EffectiveAdjPriceFlows =>
        AdjPriceFlows.Length == 0 ? DefaultAdjPriceFlows : AdjPriceFlows;

    /// <summary>
    /// Feature 169: flows requested from StaticThresholds and InstrumentsState. Empty means
    /// <see cref="DefaultInstrumentStateFlows"/> (equities, IFB, derivatives, IFB base market).
    /// </summary>
    public byte[] InstrumentStateFlows { get; init; } = [];

    public static readonly IReadOnlyList<byte> DefaultInstrumentStateFlows = [1, 2, 3, 4];

    public IReadOnlyList<byte> EffectiveInstrumentStateFlows =>
        InstrumentStateFlows.Length == 0 ? DefaultInstrumentStateFlows : InstrumentStateFlows;

    public bool HasValidInstrumentStateFlows =>
        InstrumentStateFlows.All(flow => flow <= 7) &&
        InstrumentStateFlows.Distinct().Count() == InstrumentStateFlows.Length;

    public bool HasValidAdjPriceFlows =>
        AdjPriceFlows.All(ValidAdjPriceFlows.Contains) &&
        AdjPriceFlows.Distinct().Count() == AdjPriceFlows.Length;

    /// <summary>Start date for daily trade backfill (yyyyMMdd format, e.g. "20200101").</summary>
    public string DailyTradeFromDate { get; init; } = "20200101";

    /// <summary>End date for daily trade backfill (yyyyMMdd format). Null means today.</summary>
    public string? DailyTradeToDate { get; init; }

    /// <summary>Start date for daily index backfill (yyyyMMdd format, e.g. "20200101").</summary>
    public string DailyIndexFromDate { get; init; } = "20200101";

    /// <summary>End date for daily index backfill (yyyyMMdd format). Null means today.</summary>
    public string? DailyIndexToDate { get; init; }

    /// <summary>
    /// BUG-058: how many of the latest stored trading dates the daily trades and daily index syncs
    /// request again, so a day stored from an incomplete answer is completed by the next run.
    /// 0 starts at the day after the newest stored date.
    /// </summary>
    public int DailyRefetchTradingDays { get; init; } = 3;

    public const int MaxDailyRefetchTradingDays = 30;

    public int EffectiveDailyRefetchTradingDays =>
        Math.Clamp(DailyRefetchTradingDays, 0, MaxDailyRefetchTradingDays);

    public bool Enabled { get; init; } = false;
}
