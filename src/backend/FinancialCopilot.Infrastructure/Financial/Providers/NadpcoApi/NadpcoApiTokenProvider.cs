using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using FinancialCopilot.Application.FinancialData.Providers;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace FinancialCopilot.Infrastructure.Financial.Providers.NadpcoApi;

public sealed class NadpcoApiTokenProvider(
    HttpClient httpClient,
    NadpcoApiTokenCache tokenCache,
    IOptions<NadpcoApiProviderOptions> options,
    TimeProvider timeProvider,
    ILogger<NadpcoApiTokenProvider> logger) : INadpcoApiTokenProvider
{
    private readonly SemaphoreSlim _loginGate = new(1, 1);
    private readonly NadpcoApiProviderOptions _settings = options.Value;
    private bool _staticTokenRejected;
    private DateTimeOffset? _lastTokenRequestAt;

    public async Task<string> GetTokenAsync(CancellationToken cancellationToken)
    {
        if (tokenCache.TryGetToken(timeProvider.GetUtcNow(), out var cachedToken))
        {
            return cachedToken;
        }

        await _loginGate.WaitAsync(cancellationToken);
        try
        {
            var now = timeProvider.GetUtcNow();
            if (tokenCache.TryGetToken(now, out cachedToken))
            {
                return cachedToken;
            }

            if (TryUseStaticToken(now, out var staticToken))
            {
                return staticToken;
            }

            return await RequestNewTokenAsync(cancellationToken);
        }
        finally
        {
            _loginGate.Release();
        }
    }

    public async Task<string> GetTokenAfterRejectionAsync(string rejectedToken, CancellationToken cancellationToken)
    {
        await _loginGate.WaitAsync(cancellationToken);
        try
        {
            var now = timeProvider.GetUtcNow();
            if (string.Equals(rejectedToken, _settings.StaticToken?.Trim(), StringComparison.Ordinal))
            {
                _staticTokenRejected = true;
                logger.LogWarning("NADPCO rejected the configured static token; falling back to a token request.");
            }

            // Another process (or an earlier request of this one) may already have replaced the token.
            if (tokenCache.TryGetSharedToken(now, out var sharedToken) &&
                !string.Equals(sharedToken, rejectedToken, StringComparison.Ordinal))
            {
                return sharedToken;
            }

            tokenCache.InvalidateIfCurrent(rejectedToken);

            if (_lastTokenRequestAt is { } lastRequest &&
                now - lastRequest < TimeSpan.FromMinutes(Math.Max(0, _settings.TokenRefreshCooldownMinutes)))
            {
                // A token issued minutes ago being refused is not expiry (often a permission answer);
                // requesting another one would only spend the vendor's small daily token allowance.
                throw new FinancialProviderException(
                    FinancialProviderErrorCode.Unauthorized,
                    "NADPCO refused a token issued less than " +
                    $"{_settings.TokenRefreshCooldownMinutes} minutes ago; no new token was requested.");
            }

            return await RequestNewTokenAsync(cancellationToken);
        }
        finally
        {
            _loginGate.Release();
        }
    }

    private bool TryUseStaticToken(DateTimeOffset now, out string token)
    {
        token = _settings.StaticToken?.Trim() ?? string.Empty;
        if (token.Length == 0 || _staticTokenRejected)
        {
            return false;
        }

        // The static token seeds the shared cache so API and Worker use it without a token request.
        tokenCache.SetToken(token, now, GetTehranDayEndUtc(now));
        logger.LogInformation("Using the configured static NADPCO token.");
        return true;
    }

    private async Task<string> RequestNewTokenAsync(CancellationToken cancellationToken)
    {
        ValidateCredentials();

        var now = timeProvider.GetUtcNow();
        var dayKey = GetTehranDayKey(now);
        var budget = Math.Max(1, _settings.MaxTokenRequestsPerDay);
        var alreadyRequested = tokenCache.GetTokenRequestCount(dayKey);
        if (alreadyRequested >= budget)
        {
            logger.LogError(
                "NADPCO daily token budget used up ({Count}/{Budget}); no token request was sent.",
                alreadyRequested,
                budget);
            throw new FinancialProviderException(
                FinancialProviderErrorCode.RemoteUnavailable,
                $"NADPCO daily token budget used up ({alreadyRequested}/{budget}); no token request was sent until the Tehran day ends.");
        }

        var count = tokenCache.RecordTokenRequest(dayKey, TimeSpan.FromDays(2));
        _lastTokenRequestAt = now;
        logger.LogWarning(
            "Requesting a new NADPCO token ({Count}/{Budget} today, Tehran day {Day}).",
            count,
            budget,
            dayKey);

        using var request = new HttpRequestMessage(HttpMethod.Post, "api/v2/Token");
        request.Headers.Authorization = new AuthenticationHeaderValue(
            "Basic",
            Convert.ToBase64String(Encoding.UTF8.GetBytes($"{_settings.UserName}:{_settings.Password}")));

        using var response = await httpClient.SendAsync(request, cancellationToken);
        if (!response.IsSuccessStatusCode)
        {
            var code = response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden
                ? FinancialProviderErrorCode.Unauthorized
                : FinancialProviderErrorCode.RemoteUnavailable;
            logger.LogWarning(
                "NADPCO token request failed with status {StatusCode}.",
                response.StatusCode);
            throw new FinancialProviderException(code, $"NADPCO token request failed with status {response.StatusCode}.");
        }

        var tokenResponse = await response.Content.ReadFromJsonAsync<NadpcoApiTokenResponse>(
            JsonOptions,
            cancellationToken) ??
            throw new FinancialProviderException(
                FinancialProviderErrorCode.InvalidResponse,
                "NADPCO token response was empty.");

        var token = tokenResponse.GetToken();
        if (string.IsNullOrWhiteSpace(token))
        {
            var vendorMessage = tokenResponse.DescribeWithoutSecrets();
            if (vendorMessage.Contains("Allowance Exceeded", StringComparison.OrdinalIgnoreCase))
            {
                // The vendor says today's tokens are used up: stop asking until the Tehran day ends.
                tokenCache.MarkTokenBudgetUsed(dayKey, budget, TimeSpan.FromDays(2));
            }

            logger.LogError(
                "NADPCO token response had no token ({Count}/{Budget} today). Vendor answer: {VendorMessage}",
                count,
                budget,
                vendorMessage);
            throw new FinancialProviderException(
                FinancialProviderErrorCode.InvalidResponse,
                $"NADPCO token response did not include an access token. Vendor answer: {vendorMessage}");
        }

        var expiresAt = tokenResponse.GetExpiresAt(
            now,
            TimeSpan.FromMinutes(Math.Max(1, _settings.DefaultTokenLifetimeMinutes)));
        if (expiresAt <= now)
        {
            throw new FinancialProviderException(
                FinancialProviderErrorCode.InvalidResponse,
                "NADPCO token response included an expired token.");
        }

        var dayEnd = GetTehranDayEndUtc(now);
        tokenCache.SetToken(token, now, dayEnd);
        return token;
    }

    private static string GetTehranDayKey(DateTimeOffset now) =>
        TimeZoneInfo.ConvertTime(now, GetTehranTimeZone()).ToString("yyyyMMdd", System.Globalization.CultureInfo.InvariantCulture);

    private void ValidateCredentials()
    {
        if (string.IsNullOrWhiteSpace(_settings.UserName) ||
            string.IsNullOrWhiteSpace(_settings.Password))
        {
            throw new FinancialProviderException(
                FinancialProviderErrorCode.ConfigurationMissing,
                "NADPCO API credentials are not configured.");
        }
    }

    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    private static DateTimeOffset GetTehranDayEndUtc(DateTimeOffset now)
    {
        var tehranTimeZone = GetTehranTimeZone();
        var tehranNow = TimeZoneInfo.ConvertTime(now, tehranTimeZone);
        var tehranDayEnd = new DateTimeOffset(
            tehranNow.Date.AddDays(1).AddSeconds(-1),
            tehranNow.Offset);

        return tehranDayEnd.ToUniversalTime();
    }

    private static TimeZoneInfo GetTehranTimeZone()
    {
        if (TimeZoneInfo.TryFindSystemTimeZoneById("Asia/Tehran", out var tehranTimeZone))
        {
            return tehranTimeZone;
        }

        if (TimeZoneInfo.TryFindSystemTimeZoneById("Iran Standard Time", out tehranTimeZone))
        {
            return tehranTimeZone;
        }

        // Minimal runtime images may omit both IANA and Windows timezone databases. Iran has
        // observed UTC+03:30 year-round since 2022, so retain the daily-cache contract even when
        // tzdata is unavailable in the container.
        return TimeZoneInfo.CreateCustomTimeZone(
            "Asia/Tehran",
            TimeSpan.FromMinutes(210),
            "Tehran Standard Time",
            "Tehran Standard Time");
    }
}
