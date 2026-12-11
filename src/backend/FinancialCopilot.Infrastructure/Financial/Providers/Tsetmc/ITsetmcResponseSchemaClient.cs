namespace FinancialCopilot.Infrastructure.Financial.Providers.Tsetmc;

/// <summary>
/// Feature 199 phase 0 (A2): lists the column names a TSETMC method returns, so the owner can see whether a field
/// (for example base volume) is published before anything is built on it. Read-only; only the methods in
/// <see cref="SupportedMethods"/> and non-derivative flows are allowed (derivative instrument lists are tens of MB).
/// </summary>
public interface ITsetmcResponseSchemaClient
{
    static readonly IReadOnlySet<string> SupportedMethods =
        new HashSet<string>(StringComparer.Ordinal) { "Instrument", "InstrumentsState", "StaticThresholds" };

    Task<IReadOnlyList<string>> GetResponseColumnsAsync(string method, byte flow, CancellationToken cancellationToken);
}
