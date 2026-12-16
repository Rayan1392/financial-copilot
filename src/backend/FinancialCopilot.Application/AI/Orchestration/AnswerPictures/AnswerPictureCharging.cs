using System.Security.Cryptography;
using System.Text;

namespace FinancialCopilot.Application.AI.Orchestration.AnswerPictures;

/// <summary>
/// Owner, 2026-12-16 (card «هر بار ۱ اعتبار»): every picture a person makes from an answer on the web (copy or share of
/// the answer picture, the chart «دانلود تصویر») costs one credit, also a second picture of the same answer. The web
/// sends one key per tap, so only a retry of the same tap replays the first charge. Pictures the Telegram and Bale bots
/// send as the answer itself are free.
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

    public static decimal? FixedCredits(string? completionStatus) =>
        string.Equals(completionStatus, ChargedStatus, StringComparison.OrdinalIgnoreCase) ? CreditsPerPicture : null;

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
/// Charges one answer picture before the web draws it. An insufficient balance throws the billing denial, which the API
/// turns into its insufficient-credit problem; the web then makes no picture.
/// </summary>
public sealed class AnswerPictureCharging(IBillingFacadeHook billing)
{
    public async Task ChargeAsync(AnswerPictureCaller caller, string pictureKey, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(caller);
        if (!AnswerPictureBillingPolicy.IsValidKey(pictureKey))
            throw new ArgumentException("The picture key is empty, too long or has control characters.", nameof(pictureKey));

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
            return;
        try
        {
            handle = await billing.EnsureReservedCapacityAsync(handle, AnswerPictureBillingPolicy.CreditsPerPicture, cancellationToken);
        }
        catch
        {
            await billing.ReleaseAsync(handle, CancellationToken.None);
            throw;
        }

        await billing.FinalizeAsync(
            handle,
            new BillingFinalizationRequest(AnswerPictureBillingPolicy.ChargedStatus, ExecutionRoute: "answer_picture"),
            CancellationToken.None);
    }
}
