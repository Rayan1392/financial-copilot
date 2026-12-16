using System.Buffers.Text;
using System.Globalization;
using FinancialCopilot.Application.AI.Orchestration;

namespace FinancialCopilot.Application.Telegram;

/// <summary>
/// Change «messenger-suggestion-buttons» (owner, 2026-12-16): the suggestions a Telegram or Bale answer offers as
/// buttons. One rule decides which suggestions are shown, so a button and a number reply pick the same suggestion
/// the answer showed.
/// </summary>
public static class MessengerSuggestions
{
    /// <summary>How long a bare number reply still picks a suggestion of the latest answer (OQ-603).</summary>
    public static readonly TimeSpan NumberReplyWindow = TimeSpan.FromHours(24);

    /// <summary>The highest number a bare number reply can pick (OQ-603).</summary>
    public const int MaximumNumberReply = 9;

    /// <summary>
    /// The suggestions shown under an answer, in order: opening the web question catalog is not a message, so it is
    /// left out; the count is capped by the answer's card type.
    /// </summary>
    public static IReadOnlyList<SuggestedAction> Presented(
        IReadOnlyCollection<SuggestedAction>? actions,
        bool isSymbolSnapshot,
        bool isSymbolComparison) =>
        (actions ?? [])
        .Where(action => action.Kind != SuggestedActionKind.OpenQuestionCatalog &&
                         !string.IsNullOrWhiteSpace(action.Message))
        .Take(isSymbolSnapshot
            ? FollowUpSuggestionPipeline.MaximumSymbolSnapshotActions
            : isSymbolComparison
                ? FollowUpSuggestionPipeline.MaximumSymbolComparisonActions
                : FollowUpSuggestionPipeline.MaximumPresentedActionsWithImePrices)
        .ToArray();

    public static IReadOnlyList<SuggestedAction> Presented(AiQueryResponse response) =>
        Presented(response.SuggestedActions, response.SymbolSnapshotResult is not null, response.SymbolComparisonCard is not null);

    /// <summary>The line an answer started from a suggestion begins with (OQ-601).</summary>
    public static string QuestionLine(string question) => $"❓ {question.Trim()}";

    /// <summary>
    /// A message that is only a number 1–9 (Latin, Persian or Arabic digits, optionally followed by «.» or «)»),
    /// as users answer a numbered list.
    /// </summary>
    public static bool TryParseNumberReply(string? text, out int number)
    {
        number = 0;
        var value = text?.Trim().TrimEnd('.', ')', '-', '٫', '،').Trim();
        if (value is not { Length: 1 }) return false;
        var digit = CharUnicodeInfo.GetDecimalDigitValue(value[0]);
        if (digit is < 1 or > MaximumNumberReply) return false;
        number = digit;
        return true;
    }
}

/// <summary>
/// The callback data of a suggestion button: <c>sg1:{conversation}:{assistant message}:{index}</c>, the two ids as
/// 22-character base64url, at most 52 bytes (Telegram allows 64). The question itself is read back from the stored
/// assistant message, so a button keeps working after a restart and days later.
/// </summary>
public static class SuggestionCallbacks
{
    public const string Prefix = "sg1:";
    public const int MaximumCallbackDataBytes = 64;

    public static string For(Guid conversationId, Guid assistantMessageId, int index) =>
        $"{Prefix}{Encode(conversationId)}:{Encode(assistantMessageId)}:{index.ToString(CultureInfo.InvariantCulture)}";

    /// <summary>A suggestion button runs a full answer, so the gateway acknowledges it before the primary call.</summary>
    public static bool IsSuggestionAction(string? data) =>
        data is not null && data.StartsWith(Prefix, StringComparison.Ordinal);

    public static bool TryParse(string? data, out Guid conversationId, out Guid assistantMessageId, out int index)
    {
        conversationId = Guid.Empty;
        assistantMessageId = Guid.Empty;
        index = -1;
        if (!IsSuggestionAction(data)) return false;
        var parts = data!.Trim()[Prefix.Length..].Split(':');
        return parts.Length == 3 &&
               TryDecode(parts[0], out conversationId) &&
               TryDecode(parts[1], out assistantMessageId) &&
               int.TryParse(parts[2], NumberStyles.None, CultureInfo.InvariantCulture, out index) &&
               index is >= 0 and < 100;
    }

    private static string Encode(Guid value) => Base64Url.EncodeToString(value.ToByteArray());

    private static bool TryDecode(string value, out Guid result)
    {
        result = Guid.Empty;
        if (value.Length != 22) return false;
        Span<byte> bytes = stackalloc byte[16];
        if (!Base64Url.TryDecodeFromChars(value, bytes, out var written) || written != 16) return false;
        result = new Guid(bytes);
        return result != Guid.Empty;
    }
}
