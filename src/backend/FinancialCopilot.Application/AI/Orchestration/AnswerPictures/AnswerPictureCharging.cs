using System.Security.Cryptography;
using System.Text;

namespace FinancialCopilot.Application.AI.Orchestration.AnswerPictures;

/// <summary>
/// Owner, 2026-12-16 (card «هر بار ۱ اعتبار»): every picture a person makes from an answer on the web (copy or share of
/// the answer picture, the chart «دانلود تصویر») costs one credit, also a second picture of the same answer. The web
/// sends one key per tap, so only a retry of the same tap replays the first charge. Pictures the Telegram and Bale bots
/// send as the answer itself are free. Change «card-v2» (owner, 2026-12-16 21:34 UTC): a picture of a comparison card
/// costs one credit per symbol in it (two or three); the server reads the count from the stored answer.
/// </summary>
public static class AnswerPictureBillingPolicy
{
    public const decimal CreditsPerPicture = 1m;

    /// <summary>Billing status of one made picture; settles at <see cref="CreditsPerPicture"/>.</summary>
    public const string ChargedStatus = "AnswerPictureCreated";

    /// <summary>The scanner operation, settled at the picture's fixed price (as Feature 210 pages are).</summary>
    public const string OperationCode = "AiQuery.Scanner";

    /// <summary>The longest picture key the web sends (answer id, picture kind, variant and tap id).</summary>
    public const int MaxPictureKeyLength = 200;

    /// <summary>The most symbols one picture is charged for (the comparison card's column limit).</summary>
    public const int MaxSymbolsPerPicture = 3;

    /// <summary>One credit per symbol the picture shows; anything outside 2..3 is an ordinary one-credit picture.</summary>
    public static int SymbolsCharged(int? symbols) => symbols is >= 2 and <= MaxSymbolsPerPicture ? symbols.Value : 1;

    public static decimal Credits(int symbolsCharged) => SymbolsCharged(symbolsCharged) * CreditsPerPicture;

    /// <summary>«AnswerPictureCreated» for one credit (as before), «AnswerPictureCreated.N» for a picture of N symbols.</summary>
    public static string ChargedStatusFor(int symbolsCharged) => SymbolsCharged(symbolsCharged) == 1
        ? ChargedStatus
        : ChargedStatus + "." + SymbolsCharged(symbolsCharged).ToString(System.Globalization.CultureInfo.InvariantCulture);

    public static decimal? FixedCredits(string? completionStatus)
    {
        if (completionStatus is null) return null;
        if (string.Equals(completionStatus, ChargedStatus, StringComparison.OrdinalIgnoreCase)) return CreditsPerPicture;
        var prefix = ChargedStatus + ".";
        return completionStatus.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) &&
               int.TryParse(completionStatus.AsSpan(prefix.Length), System.Globalization.NumberStyles.None,
                   System.Globalization.CultureInfo.InvariantCulture, out var symbols) &&
               symbols is >= 2 and <= MaxSymbolsPerPicture
            ? symbols * CreditsPerPicture
            : null;
    }

    /// <summary>One billing operation per person and tap key, so a retry of the same tap replays the first charge.</summary>
    public static Guid OperationId(Guid actorId, string pictureKey)
    {
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes($"answer-picture\n{actorId:N}\n{pictureKey}"));
        return new Guid(hash.AsSpan(0, 16));
    }

    public static bool IsValidKey(string? pictureKey) =>
        !string.IsNullOrWhiteSpace(pictureKey) && pictureKey.Length <= MaxPictureKeyLength &&
        pictureKey.All(character => !char.IsControl(character));
}

/// <summary>The person asking for a picture, as the API resolved them.</summary>
public sealed record AnswerPictureCaller(Guid TenantId, Guid ActorId, Guid? UserId, Guid? ApiClientId, string CorrelationId);

/// <summary>
/// Change «card-v2»: how many symbols the picture of a stored answer shows, read from the answer the server stored (never
/// from the web). Null when the message is not the caller's, is not a comparison card, or has no column with data.
/// </summary>
public interface IAnswerPictureSourceReader
{
    Task<int?> CountComparisonSymbolsAsync(Guid tenantId, Guid actorId, Guid messageId, CancellationToken cancellationToken);
}

/// <summary>
/// Charges one answer picture before the web draws it. An insufficient balance throws the billing denial, which the API
/// turns into its insufficient-credit problem; the web then makes no picture.
/// </summary>
public sealed class AnswerPictureCharging(IBillingFacadeHook billing, IAnswerPictureSourceReader? sources = null)
{
    /// <summary>Returns the credits this picture costs (charged now, or by the first try of the same tap).</summary>
    public async Task<decimal> ChargeAsync(
        AnswerPictureCaller caller, string pictureKey, Guid? messageId, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(caller);
        if (!AnswerPictureBillingPolicy.IsValidKey(pictureKey))
            throw new ArgumentException("The picture key is empty, too long or has control characters.", nameof(pictureKey));

        var symbols = AnswerPictureBillingPolicy.SymbolsCharged(
            messageId is { } id && sources is not null
                ? await sources.CountComparisonSymbolsAsync(caller.TenantId, caller.ActorId, id, cancellationToken)
                : null);
        var credits = AnswerPictureBillingPolicy.Credits(symbols);
        var operationId = AnswerPictureBillingPolicy.OperationId(caller.ActorId, pictureKey);
        var handle = await billing.TryReserveAsync(
            new BillingReservationRequest(
                caller.CorrelationId,
                caller.TenantId,
                caller.ActorId,
                AnswerPictureBillingPolicy.OperationCode,
                caller.UserId,
                caller.ApiClientId,
                BillingOperationId: operationId,
                RequestFingerprint: $"answer-picture:{operationId:N}"),
            cancellationToken);
        if (handle is null)
            return credits;
        try
        {
            handle = await billing.EnsureReservedCapacityAsync(handle, credits, cancellationToken);
        }
        catch
        {
            await billing.ReleaseAsync(handle, CancellationToken.None);
            throw;
        }

        await billing.FinalizeAsync(
            handle,
            new BillingFinalizationRequest(AnswerPictureBillingPolicy.ChargedStatusFor(symbols), ExecutionRoute: "answer_picture"),
            CancellationToken.None);
        return credits;
    }
}
