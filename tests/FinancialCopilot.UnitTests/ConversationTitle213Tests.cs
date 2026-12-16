using FinancialCopilot.Application.AI.Orchestration;
using FinancialCopilot.Application.Conversations;
using FinancialCopilot.Infrastructure.Conversations.Persistence;
using Microsoft.EntityFrameworkCore;

namespace FinancialCopilot.UnitTests;

/// <summary>Feature 213 slice D: conversation titles, kinds and hiding greeting-only conversations from the list.</summary>
public sealed class ConversationTitle213Tests
{
    [Theory]
    [InlineData("سلام")]
    [InlineData("چی بپرسم؟")]
    [InlineData("خودت را معرفی کن")]
    public void GreetingsAndCapabilityQuestionsAreNotSubstantive(string question)
    {
        var label = ConversationTitle.For(question, DetectedIntent.Unknown, null, null);

        Assert.False(label.IsSubstantive);
        Assert.Equal(ConversationKind.Help, label.Kind);
    }

    [Fact]
    public void TheAssistantHelpRouteIsNotSubstantiveWhateverTheWording() =>
        Assert.False(ConversationTitle.For("به چه پرسش‌هایی جواب میدی", DetectedIntent.Unknown,
            DialogueOutcomeReasonCodes.AssistantHelp, null).IsSubstantive);

    [Fact]
    public void ASymbolAnswerIsTitledByTopicAndSymbol()
    {
        var label = ConversationTitle.For("روند فروش ماهانه فولاد را نشان بده", DetectedIntent.MonthlyActivityTrend, null, "فولاد");

        Assert.Equal("فروش ماهانه · فولاد", label.Title);
        Assert.Equal(ConversationKind.Symbol, label.Kind);
        Assert.True(label.IsSubstantive);
    }

    [Fact]
    public void ASymbolAnswerWithoutAResolvedSymbolKeepsTheQuestion() =>
        Assert.Equal("تماوند", ConversationTitle.For("تماوند", DetectedIntent.SymbolSnapshot, null, null).Title);

    [Fact]
    public void AScreenerIsTitledAsAFilter()
    {
        var label = ConversationTitle.For("سهم‌های با حجم بیش از دو برابر میانگین", DetectedIntent.Scanner, null, null);

        Assert.Equal("فیلتر: سهم‌های با حجم بیش از دو برابر میانگین", label.Title);
        Assert.Equal(ConversationKind.Screener, label.Kind);
    }

    [Fact]
    public void FundAndStatementQuestionsGetTheirKind()
    {
        Assert.Equal(ConversationKind.Fund, ConversationTitle.For("فهرست صندوق‌های درآمد ثابت", DetectedIntent.FundCategoryList, null, null).Kind);
        Assert.Equal(ConversationKind.Statements, ConversationTitle.For("ترازنامه فولاد", DetectedIntent.FinancialStatementTableLookup, null, "فولاد").Kind);
        Assert.Equal(ConversationKind.Options, ConversationTitle.For("اختیار خودرو", DetectedIntent.OptionScreen, null, null).Kind);
    }

    [Fact]
    public void ALongQuestionIsCutAtAWordBoundary()
    {
        var question = string.Join(' ', Enumerable.Repeat("فروش", 20));
        var title = ConversationTitle.For(question, DetectedIntent.Unknown, null, null).Title;

        Assert.True(title.Length <= ConversationTitle.MaxQuestionLength + 1);
        Assert.EndsWith("فروش…", title);
    }

    [Fact]
    public async Task AGreetingOnlyConversationIsHiddenUntilARealQuestionTitlesIt()
    {
        await using var db = CreateDb();
        var repository = new ConversationRepository(db);
        var (tenant, actor) = (Guid.NewGuid(), Guid.NewGuid());
        var greeting = Guid.NewGuid();
        var other = Guid.NewGuid();
        await repository.PersistExchangeAsync(Exchange(greeting, tenant, actor, "سلام", ConversationKind.Help, false), true, default);
        await repository.PersistExchangeAsync(Exchange(other, tenant, actor, "فروش ماهانه · فولاد", ConversationKind.Symbol, true), true, default);

        Assert.Equal([other], (await repository.ListVisibleByActorAsync(tenant, actor, 20, null, default)).Select(c => c.ConversationId));
        Assert.Equal(2, (await repository.ListVisibleByActorAsync(tenant, actor, 20, greeting, default)).Count);

        await repository.PersistExchangeAsync(Exchange(greeting, tenant, actor, "فیلتر: سهم‌های ارزان", ConversationKind.Screener, true), false, default);

        var listed = await repository.ListVisibleByActorAsync(tenant, actor, 20, null, default);
        var titled = Assert.Single(listed, c => c.ConversationId == greeting);
        Assert.Equal("فیلتر: سهم‌های ارزان", titled.Title);
        Assert.Equal(ConversationKind.Screener, titled.Kind);

        // Once substantive, later questions do not retitle it.
        await repository.PersistExchangeAsync(Exchange(greeting, tenant, actor, "قیمت و وضعیت · خودرو", ConversationKind.Symbol, true), false, default);
        Assert.Equal("فیلتر: سهم‌های ارزان", (await repository.FindAsync(greeting, tenant, actor, default))!.Title);
    }

    private static ConversationExchange Exchange(Guid id, Guid tenant, Guid actor, string title, ConversationKind kind, bool substantive) =>
        new(id, tenant, actor, DateTimeOffset.UtcNow, title, title, "پاسخ", null,
            new AssistantMessagePayload(2, DetectedIntent.Unknown, false, null, "متن", null, null, null, null, null, null, null),
            kind, substantive);

    private static ConversationDbContext CreateDb() => new(new DbContextOptionsBuilder<ConversationDbContext>()
        .UseInMemoryDatabase(Guid.NewGuid().ToString("N")).Options);
}
