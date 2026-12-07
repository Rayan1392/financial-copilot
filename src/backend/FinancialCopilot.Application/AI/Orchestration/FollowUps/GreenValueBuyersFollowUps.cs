using System.Security.Cryptography;
using System.Text;

namespace FinancialCopilot.Application.AI.Orchestration;

/// <summary>
/// Feature 189 (OQ-397): «بزرگان بازار» is rewritten to the major-shareholder green-value question, so each green-value
/// card offers the other one («کدام صندوق‌ها سهام سه‌سبز خریدند؟» on the holders card and the reverse), only while that
/// answer is available. The texts are the catalog wordings; the green-value rules route them. Feature 190: the
/// all-green ranking card offers both.
/// </summary>
public sealed class GreenValueBuyersFollowUpProvider(
    IConversationalCapabilityRegistry registry,
    IGreenValueBuyersMatcher? matcher = null) : IFollowUpSuggestionProvider
{
    public const string RelevanceReason = "green_value_buyers_other_side";
    public const string FundsQuestion = "کدام صندوق‌ها سهام سه‌سبز خریدند؟";
    public const string HoldersQuestion = "کدام سهامداران عمده سهام سه‌سبز خریدند؟";

    /// <summary>Before the generic one-company providers (90–100); this answer names no company.</summary>
    public int Order => 87;

    public bool CanHandle(FollowUpSuggestionContext context) =>
        matcher is not null &&
        context.IsAnsweredOrPartial &&
        context.Intent is DetectedIntent.GreenValueFundBuyers or DetectedIntent.GreenValueMajorHolderBuyers
            or DetectedIntent.GreenValuationRanking;

    public Task<IReadOnlyCollection<SuggestedAction>> BuildAsync(FollowUpSuggestionContext context, CancellationToken cancellationToken)
    {
        // Feature 190 (OQ-414): the ranking card offers both buyer questions; buying is not part of its order.
        (string Code, string Message)[] candidates = context.Intent switch
        {
            DetectedIntent.GreenValueFundBuyers => [(GreenValueMajorHolderBuyersCapability.Code, HoldersQuestion)],
            DetectedIntent.GreenValueMajorHolderBuyers => [(GreenValueFundBuyersCapability.Code, FundsQuestion)],
            _ => [(GreenValueFundBuyersCapability.Code, FundsQuestion), (GreenValueMajorHolderBuyersCapability.Code, HoldersQuestion)]
        };
        IReadOnlyCollection<SuggestedAction> actions = candidates
            .Where(candidate => matcher!.Match(context.Request with { Message = candidate.Message, Context = null }) == candidate.Code)
            .Select(candidate => Build(candidate.Code, candidate.Message, registry.Version))
            .ToArray();
        return Task.FromResult(actions);
    }

    private static SuggestedAction Build(string capabilityCode, string message, int registryVersion)
    {
        var idInput = string.Join('\n', RelevanceReason, capabilityCode, registryVersion, message);
        var id = "related:" + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(idInput))).ToLowerInvariant()[..32];
        return new SuggestedAction(
            id,
            SuggestedActionKind.RunRelatedCapability,
            message,
            message,
            capabilityCode,
            new Dictionary<string, string>(StringComparer.Ordinal),
            RelevanceReason,
            registryVersion);
    }
}
