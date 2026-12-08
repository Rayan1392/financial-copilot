namespace FinancialCopilot.Infrastructure.Financial.Providers.NadpcoApi;

public interface INadpcoApiTokenProvider
{
    /// <summary>Returns the shared cached token, requesting a new vendor token only when none is cached.</summary>
    Task<string> GetTokenAsync(CancellationToken cancellationToken);

    /// <summary>
    /// Returns a replacement for <paramref name="rejectedToken"/> after the vendor refused it: the token
    /// another process stored meanwhile when there is one, otherwise a new vendor token (within the
    /// daily budget and the refresh cooldown).
    /// </summary>
    Task<string> GetTokenAfterRejectionAsync(string rejectedToken, CancellationToken cancellationToken);
}
