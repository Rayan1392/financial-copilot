using System.Text;
using FinancialCopilot.Application.AI.Orchestration;
using FinancialCopilot.Application.Telegram;

namespace FinancialCopilot.UnitTests;

/// <summary>Change «messenger-suggestion-buttons»: callback data and the number reply rule.</summary>
public sealed class MessengerSuggestionButtonsTests
{
    [Fact]
    public void Callback_data_round_trips_and_fits_telegram_limit()
    {
        var conversationId = Guid.NewGuid();
        var messageId = Guid.NewGuid();

        var data = SuggestionCallbacks.For(conversationId, messageId, 11);

        Assert.True(Encoding.UTF8.GetByteCount(data) <= SuggestionCallbacks.MaximumCallbackDataBytes);
        Assert.True(SuggestionCallbacks.IsSuggestionAction(data));
        Assert.True(SuggestionCallbacks.TryParse(data, out var parsedConversation, out var parsedMessage, out var index));
        Assert.Equal(conversationId, parsedConversation);
        Assert.Equal(messageId, parsedMessage);
        Assert.Equal(11, index);
    }

    [Theory]
    [InlineData("sg1:")]
    [InlineData("sg1:a:b:1")]
    [InlineData("sg1:AAAAAAAAAAAAAAAAAAAAAA:AAAAAAAAAAAAAAAAAAAAAA:0")]
    [InlineData("ask.q.v1:x")]
    public void Malformed_callback_data_is_rejected(string data) =>
        Assert.False(SuggestionCallbacks.TryParse(data, out _, out _, out _));

    [Theory]
    [InlineData("2", 2)]
    [InlineData(" ۳ ", 3)]
    [InlineData("٤", 4)]
    [InlineData("1.", 1)]
    [InlineData("5)", 5)]
    public void Number_reply_reads_latin_persian_and_arabic_digits(string text, int expected)
    {
        Assert.True(MessengerSuggestions.TryParseNumberReply(text, out var number));
        Assert.Equal(expected, number);
    }

    [Theory]
    [InlineData("0")]
    [InlineData("10")]
    [InlineData("۲ تا")]
    [InlineData("فولاد")]
    [InlineData("")]
    public void Other_messages_are_not_number_replies(string text) =>
        Assert.False(MessengerSuggestions.TryParseNumberReply(text, out _));

    [Fact]
    public void Presented_drops_the_catalog_action_and_caps_the_count()
    {
        var actions = Enumerable.Range(1, 10)
            .Select(index => new SuggestedAction($"id{index}", index == 1 ? SuggestedActionKind.OpenQuestionCatalog : SuggestedActionKind.RunRelatedCapability,
                $"label{index}", $"message{index}", "code", new Dictionary<string, string>(), "test", 1))
            .ToArray();

        var presented = MessengerSuggestions.Presented(actions, isSymbolSnapshot: false, isSymbolComparison: false);

        Assert.Equal(FollowUpSuggestionPipeline.MaximumPresentedActionsWithImePrices, presented.Count);
        Assert.Equal("id2", presented[0].Id);
    }
}
