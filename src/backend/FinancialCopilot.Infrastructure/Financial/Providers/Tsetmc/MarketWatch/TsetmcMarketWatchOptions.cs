namespace FinancialCopilot.Infrastructure.Financial.Providers.Tsetmc.MarketWatch;

/// <summary>
/// Feature 177: the public TSETMC market watch (MarketWatchInit / MarketWatchPlus). Unofficial and without
/// credentials; everything is off by default.
/// </summary>
public sealed class TsetmcMarketWatchOptions
{
    public const string SectionName = "TsetmcMarketWatch";
    public const int MinimumIntervalSeconds = 10;

    /// <summary>Master switch. Off: no request is made.</summary>
    public bool Enabled { get; init; }

    /// <summary>Compare the market watch with what the web service stored. Writes only the comparison table.</summary>
    public bool ShadowEnabled { get; init; }

    /// <summary>Store the share count of instruments from every full read.</summary>
    public bool TotalSharesEnabled { get; init; }

    public string BaseUrl { get; init; } = "https://old.tsetmc.com/tsev2/data/";

    public int PollIntervalSeconds { get; init; } = 10;

    /// <summary>A full read at least this often; only a full read knows new instruments, bands and removed levels.</summary>
    public int FullReadIntervalSeconds { get; init; } = 600;

    /// <summary>A full read when the last accepted read is older than this.</summary>
    public int ReinitAfterSeconds { get; init; } = 120;

    public int ShadowCompareIntervalSeconds { get; init; } = 60;

    /// <summary>A full read with fewer instruments is refused as truncated.</summary>
    public int MinimumFullReadInstruments { get; init; } = 2000;

    public int MaxResponseBytes { get; init; } = 8 * 1024 * 1024;

    public int FullReadTimeoutSeconds { get; init; } = 30;

    public int DeltaReadTimeoutSeconds { get; init; } = 10;

    public int ShadowRetentionDays { get; init; } = 30;

    public bool HasValidIntervals =>
        PollIntervalSeconds >= MinimumIntervalSeconds &&
        ShadowCompareIntervalSeconds >= MinimumIntervalSeconds &&
        FullReadIntervalSeconds >= PollIntervalSeconds &&
        ReinitAfterSeconds >= PollIntervalSeconds &&
        FullReadTimeoutSeconds > 0 && DeltaReadTimeoutSeconds > 0 &&
        MinimumFullReadInstruments > 0 && MaxResponseBytes > 0 && ShadowRetentionDays > 0;

    public bool HasValidBaseUrl =>
        Uri.TryCreate(BaseUrl, UriKind.Absolute, out var uri) &&
        uri.Scheme == Uri.UriSchemeHttps &&
        BaseUrl.EndsWith('/');

    public bool HasConsistentSwitches => Enabled || (!ShadowEnabled && !TotalSharesEnabled);
}
