using System.Text;
using Microsoft.Extensions.Caching.Distributed;

namespace FinancialCopilot.Infrastructure.Financial.Providers.NadpcoApi;

/// <summary>
/// Persists the NADPCO bearer token in <see cref="IDistributedCache"/> (Redis when configured,
/// in-memory otherwise) until the end of the current Tehran business day. This prevents API and
/// Worker processes from consuming more than one vendor token per day unless the remote API
/// explicitly rejects the cached token.
/// </summary>
public sealed class NadpcoApiTokenCache(IDistributedCache distributedCache)
{
    private const string CacheKey = "nadpco:auth:token";
    private const string ExpiryKey = "nadpco:auth:token:expiry";
    private const string LoginCountKeyPrefix = "nadpco:auth:token-requests:";

    // In-process fallback: used when Redis is unavailable or the distributed cache returns stale
    // expiry metadata. Guards concurrent token-fetch attempts within a single process.
    private readonly object _gate = new();
    private string? _localToken;
    private DateTimeOffset _localExpiresAt;
    private string? _localLoginDay;
    private int _localLoginCount;

    public bool TryGetToken(DateTimeOffset now, out string token)
    {
        // Fast path: in-process cache (no network hop).
        lock (_gate)
        {
            if (!string.IsNullOrWhiteSpace(_localToken) && _localExpiresAt > now)
            {
                token = _localToken;
                return true;
            }
        }

        // Slow path: distributed cache (survives restarts).
        try
        {
            var cachedToken = distributedCache.GetString(CacheKey);
            var cachedExpiry = distributedCache.GetString(ExpiryKey);
            if (!string.IsNullOrWhiteSpace(cachedToken) &&
                DateTimeOffset.TryParse(cachedExpiry, null, System.Globalization.DateTimeStyles.RoundtripKind, out var expiresAt) &&
                expiresAt > now)
            {
                lock (_gate)
                {
                    _localToken = cachedToken;
                    _localExpiresAt = expiresAt;
                }
                token = cachedToken;
                return true;
            }
        }
        catch
        {
            // Distributed cache unavailable — fall through to a fresh token fetch.
        }

        token = string.Empty;
        return false;
    }

    public void SetToken(string token, DateTimeOffset now, DateTimeOffset expiresAt)
    {
        lock (_gate)
        {
            _localToken = token;
            _localExpiresAt = expiresAt;
        }

        var ttl = expiresAt - now;
        if (ttl <= TimeSpan.Zero)
        {
            return;
        }

        var cacheOptions = new DistributedCacheEntryOptions { AbsoluteExpirationRelativeToNow = ttl };
        try
        {
            distributedCache.SetString(CacheKey, token, cacheOptions);
            distributedCache.SetString(ExpiryKey, expiresAt.ToString("O"), cacheOptions);
        }
        catch
        {
            // Redis unavailable — in-process cache still valid for this instance.
        }
    }

    /// <summary>
    /// Reads the token that another process (API or Worker) stored in the shared cache, skipping
    /// this process's local copy. Used after the vendor rejected a token: if another process has
    /// already replaced it, that replacement is reused instead of requesting a new vendor token.
    /// </summary>
    public bool TryGetSharedToken(DateTimeOffset now, out string token)
    {
        try
        {
            var cachedToken = distributedCache.GetString(CacheKey);
            var cachedExpiry = distributedCache.GetString(ExpiryKey);
            if (!string.IsNullOrWhiteSpace(cachedToken) &&
                DateTimeOffset.TryParse(cachedExpiry, null, System.Globalization.DateTimeStyles.RoundtripKind, out var expiresAt) &&
                expiresAt > now)
            {
                lock (_gate)
                {
                    _localToken = cachedToken;
                    _localExpiresAt = expiresAt;
                }
                token = cachedToken;
                return true;
            }
        }
        catch
        {
            // Distributed cache unavailable.
        }

        token = string.Empty;
        return false;
    }

    /// <summary>
    /// Forgets <paramref name="rejectedToken"/> locally and in the shared cache. A different token
    /// in the shared cache (stored meanwhile by another process) is left in place.
    /// </summary>
    public void InvalidateIfCurrent(string rejectedToken)
    {
        lock (_gate)
        {
            if (string.Equals(_localToken, rejectedToken, StringComparison.Ordinal))
            {
                _localToken = null;
                _localExpiresAt = DateTimeOffset.MinValue;
            }
        }

        try
        {
            if (string.Equals(distributedCache.GetString(CacheKey), rejectedToken, StringComparison.Ordinal))
            {
                distributedCache.Remove(CacheKey);
                distributedCache.Remove(ExpiryKey);
            }
        }
        catch
        {
            // Best-effort Redis eviction.
        }
    }

    /// <summary>
    /// Counts a vendor token request for <paramref name="dayKey"/> (a Tehran calendar day) and
    /// returns the count including this one. The vendor allows only a few new tokens per day, so
    /// the count is shared between processes and survives restarts when Redis is configured.
    /// Concurrent API and Worker requests may race; the count is a guard, not an exact ledger.
    /// </summary>
    public int RecordTokenRequest(string dayKey, TimeSpan keepFor)
    {
        var key = LoginCountKeyPrefix + dayKey;
        lock (_gate)
        {
            var count = (_localLoginDay == dayKey ? _localLoginCount : 0) + 1;
            try
            {
                if (int.TryParse(distributedCache.GetString(key), out var shared) && shared + 1 > count)
                {
                    count = shared + 1;
                }

                distributedCache.SetString(
                    key,
                    count.ToString(System.Globalization.CultureInfo.InvariantCulture),
                    new DistributedCacheEntryOptions { AbsoluteExpirationRelativeToNow = keepFor });
            }
            catch
            {
                // Redis unavailable: fall back to this process's own count.
            }

            _localLoginDay = dayKey;
            _localLoginCount = count;
            return count;
        }
    }

    /// <summary>Records that no token request is left for <paramref name="dayKey"/>.</summary>
    public void MarkTokenBudgetUsed(string dayKey, int budget, TimeSpan keepFor)
    {
        lock (_gate)
        {
            _localLoginDay = dayKey;
            _localLoginCount = Math.Max(_localLoginCount, budget);
            try
            {
                distributedCache.SetString(
                    LoginCountKeyPrefix + dayKey,
                    _localLoginCount.ToString(System.Globalization.CultureInfo.InvariantCulture),
                    new DistributedCacheEntryOptions { AbsoluteExpirationRelativeToNow = keepFor });
            }
            catch
            {
                // Redis unavailable: this process still stops.
            }
        }
    }

    /// <summary>Token requests already counted for <paramref name="dayKey"/>.</summary>
    public int GetTokenRequestCount(string dayKey)
    {
        lock (_gate)
        {
            var count = _localLoginDay == dayKey ? _localLoginCount : 0;
            try
            {
                if (int.TryParse(distributedCache.GetString(LoginCountKeyPrefix + dayKey), out var shared) && shared > count)
                {
                    count = shared;
                }
            }
            catch
            {
                // Redis unavailable: use this process's own count.
            }

            return count;
        }
    }
}
