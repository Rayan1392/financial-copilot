using System.Security.Cryptography;
using System.Text;
using FinancialCopilot.Application.AI.HelpAssistant;
using FinancialCopilot.Application.Administration;
using FinancialCopilot.Application.AI.HelpAssistant.TelegramSupport;
using FinancialCopilot.Application.Telegram;
using FinancialCopilot.Domain.HelpAssistant;

namespace FinancialCopilot.UnitTests;

/// <summary>
/// Feature 197 «پشتیبان هوشمند تلگرام»: the shared helper's channel refactor, the conversation's hand-over rules, the
/// Telegram renderer and the support use case (AC-2, AC-4..AC-12).
/// </summary>
public sealed class TelegramSupport197Tests
{
    private const string Connection = "biz-conn-1";
    private static readonly Guid User = Guid.Parse("11111111-2222-3333-4444-555555555555");
    private static readonly DateTimeOffset Start = DateTimeOffset.Parse("2026-12-09T08:00:00Z");

    private static readonly HelpCorpusView Corpus = new(
        "سند آزمایشی",
        new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["/guide"] = "راهنمای ساپیو",
            ["/options-guide"] = "راهنمای اختیار معامله",
            ["/support"] = "پشتیبانی"
        },
        "abc123");

    // ---- Shared helper refactor (FR-1..FR-4) ----

    [Fact]
    public void SignedInKey_IsUnchanged_AndConversationKeyIsHashed()
    {
        var helper = new Harness().Helper;
        var expected = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes($"salt:{User:N}")));

        Assert.Equal(expected, helper.UserKey(User));
        Assert.Equal(expected, helper.UserKey(HelpAsker.SignedIn(User)));
        var conversation = helper.UserKey(HelpAsker.Conversation("tg-support:c:42"));
        Assert.NotEqual(expected, conversation);
        Assert.Equal(64, conversation.Length);
        Assert.Throws<ArgumentException>(() => HelpAsker.Conversation(" "));
    }

    [Theory]
    [InlineData(true, false, true, false)]
    [InlineData(false, true, false, true)]
    [InlineData(true, true, true, true)]
    [InlineData(false, false, false, false)]
    public void ChannelSwitches_AreIndependent(bool web, bool support, bool webOn, bool supportOn)
    {
        var options = On();
        options.Enabled = web;
        options.TelegramSupport.Enabled = support;

        Assert.Equal(webOn, options.IsChannelEnabled(HelpChannels.Web));
        Assert.Equal(webOn, options.IsChannelEnabled(HelpChannels.Mobile));
        Assert.Equal(supportOn, options.IsChannelEnabled(HelpChannels.TelegramSupport));
        options.Validate();
    }

    [Fact]
    public void SupportOptions_AreValidatedOnlyWhenOn()
    {
        var options = On();
        options.TelegramSupport.Enabled = false;
        options.TelegramSupport.PublicSiteUrl = "http://sapioai.ir";
        options.Validate();

        options.TelegramSupport.Enabled = true;
        Assert.Throws<InvalidOperationException>(options.Validate);
        options.TelegramSupport.PublicSiteUrl = "https://sapioai.ir";
        options.TelegramSupport.HumanReplyPauseHours = 0;
        Assert.Throws<InvalidOperationException>(options.Validate);
    }

    [Fact]
    public async Task WebAsker_CannotClaimTheTelegramChannel()
    {
        var harness = new Harness(options => { options.Enabled = true; options.TelegramSupport.Enabled = false; });
        harness.Model.Reply(Valid);

        await harness.Helper.AskAsync(new HelpAskRequest(User, HelpChannels.TelegramSupport, "سلام", []), CancellationToken.None);

        var row = Assert.Single(harness.Log.Rows);
        Assert.Equal(HelpChannels.Web, row.Channel);
        Assert.Null(row.ConversationKey);
        Assert.DoesNotContain(harness.Model.Prompts.Single(), message => message.Text.Contains("یادداشت کانال"));
    }

    [Fact]
    public async Task ConversationAsker_UsesTheSupportSwitch_EvenWithTheWebsiteOff()
    {
        var harness = new Harness(options => { options.Enabled = false; options.TelegramSupport.Enabled = true; });
        harness.Model.Reply(Valid);

        var result = await harness.Helper.AskAsync(
            new HelpAskRequest(HelpAsker.Conversation("tg-support:c:42"), HelpChannels.Web, "سلام", [], 7), CancellationToken.None);

        Assert.Equal(HelpOutcomes.Answered, result.Outcome);
        var row = Assert.Single(harness.Log.Rows);
        Assert.Equal(HelpChannels.TelegramSupport, row.Channel);
        Assert.Equal("tg-support:c:42", row.ConversationKey);
        Assert.Equal(7, row.SourceMessageId);
        Assert.Null(row.UserId);
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            harness.Helper.AskAsync(new HelpAskRequest(User, HelpChannels.Web, "سلام", []), CancellationToken.None));
    }

    [Fact]
    public void Prompt_TelegramNoteIsData_AndTheWebsitePromptIsUnchanged()
    {
        var question = HelpQuestion.TryCreate("سؤال", 500)!;
        var web = HelpAssistantPrompt.Build(Corpus, HelpHistory.Empty, question);
        var telegram = HelpAssistantPrompt.Build(Corpus, HelpHistory.Empty, question, HelpChannelNotes.For(HelpChannels.TelegramSupport));

        Assert.Equal(4, web.Count);
        Assert.Null(HelpChannelNotes.For(HelpChannels.Web));
        Assert.Equal(6, telegram.Count);
        Assert.Equal(web[0], telegram[0]); // the one system prompt
        Assert.Equal(web[1], telegram[1]); // the one corpus
        Assert.Contains("@SapioAI_Support", telegram[3].Text);
        Assert.Equal(web[^1], telegram[^1]); // the question stays last
    }

    // ---- Conversation aggregate (FR-6, D2) ----

    [Fact]
    public void Conversation_HumanReplyPausesAndExpires_AdminPauseNeedsResume()
    {
        var conversation = SupportConversation.Start(Connection, 42, "Sara", Start);
        Assert.True(conversation.CanAutoReply(Start));
        Assert.Equal("tg-support:biz-conn-1:42", conversation.ConversationKey);

        conversation.MarkNeedsHuman(Start);
        conversation.RecordHumanReply(TimeSpan.FromHours(12), Start);
        Assert.False(conversation.NeedsHuman);
        Assert.Equal(SupportAiState.PausedByHumanReply, conversation.AiState);
        Assert.False(conversation.CanAutoReply(Start.AddHours(11)));
        Assert.True(conversation.CanAutoReply(Start.AddHours(12)));
        conversation.RecordCustomerMessage(null, Start.AddHours(13));
        Assert.Equal(SupportAiState.Active, conversation.AiState);
        Assert.Equal("Sara", conversation.DisplayName);

        conversation.Pause(Start.AddHours(14));
        conversation.RecordHumanReply(TimeSpan.FromHours(1), Start.AddHours(15));
        Assert.Equal(SupportAiState.PausedByAdmin, conversation.AiState);
        Assert.False(conversation.CanAutoReply(Start.AddDays(30)));
        conversation.MarkNeedsHuman(Start.AddDays(30));
        conversation.Resume(Start.AddDays(30));
        Assert.True(conversation.CanAutoReply(Start.AddDays(30)));
        Assert.False(conversation.NeedsHuman);
    }

    // ---- Renderer (FR-9, AC-4) ----

    [Fact]
    public void Renderer_EscapesHtml_LinksOnlyKnownPaths_AndAddsRelatedPages()
    {
        var parts = TelegramHelpAnswerRenderer.Render(
            "۱. به /options-guide بروید <b>\n۲. در ربات /ask را بزنید & /nowhere",
            [new HelpLink("راهنمای اختیار معامله", "/options-guide"), new HelpLink("x", "/admin")],
            Corpus.IsKnownRoute,
            "https://sapioai.ir/");

        var part = Assert.Single(parts);
        Assert.Equal("HTML", part.ParseMode);
        Assert.Equal(1, part.PartNumber);
        Assert.Contains("<a href=\"https://sapioai.ir/options-guide\">/options-guide</a>", part.Text);
        Assert.Contains("&lt;b&gt;", part.Text);
        Assert.Contains("/ask را بزنید &amp; /nowhere", part.Text);
        Assert.Contains("\n۲. ", part.Text);
        Assert.Contains("صفحه‌های مرتبط:\n• <a href=\"https://sapioai.ir/options-guide\">راهنمای اختیار معامله</a>", part.Text);
        Assert.DoesNotContain("/admin", part.Text);
        Assert.Equal(2, CountOf(part.Text, "<a href="));
    }

    [Fact]
    public void Renderer_SplitsLongAnswersOnLines_WithinTheLimit()
    {
        var answer = string.Join('\n', Enumerable.Range(1, 30).Select(index => $"خط {index} " + new string('ا', 40)));

        var parts = TelegramHelpAnswerRenderer.Render(answer, [], Corpus.IsKnownRoute, "https://sapioai.ir", maxLength: 300);

        Assert.True(parts.Count > 1);
        Assert.All(parts, part => Assert.True(part.Text.Length <= 300));
        Assert.Equal(Enumerable.Range(1, parts.Count), parts.Select(part => part.PartNumber));
        Assert.Equal(answer, string.Join('\n', parts.Select(part => part.Text)));
    }

    // ---- Use case (FR-5..FR-17) ----

    [Fact]
    public async Task Customer_GetsTheSharedHelpersAnswer_InTelegramHtml()
    {
        var support = new SupportHarness();
        support.Model.Reply("""{"disposition":"Answered","answer":"به /options-guide بروید.","pagePaths":["/options-guide"]}""");

        var result = await support.Send(Customer(42, 100, "آپشن کجاست؟"));

        Assert.Equal(TelegramSupportStatuses.Answered, result.Status);
        Assert.Contains("<a href=\"https://sapioai.ir/options-guide\">", Assert.Single(result.Messages).Text);
        var prompt = support.Model.Prompts.Single();
        Assert.Contains(prompt, message => message.Text.Contains("@SapioAI_Support"));
        Assert.Contains("آپشن کجاست؟", prompt[^1].Text);
        var row = Assert.Single(support.Log.Rows);
        Assert.Equal(HelpChannels.TelegramSupport, row.Channel);
        Assert.Equal(100, row.SourceMessageId);
        var conversation = support.Conversations.Single();
        Assert.Equal("Sara", conversation.DisplayName);
        Assert.False(conversation.NeedsHuman);
    }

    [Fact]
    public async Task StarterQuestion_GetsTheFixedAnswer_WithNoModelCall_AndIsKeptAsHistory()
    {
        var support = new SupportHarness();
        support.Model.Reply(Valid);

        var result = await support.Send(Customer(42, 100, "چطور تلگرام را به حسابم وصل کنم"));

        Assert.Equal(TelegramSupportStatuses.Answered, result.Status);
        Assert.Contains("دکمهٔ «START»", Assert.Single(result.Messages).Text);
        Assert.Empty(support.Model.Prompts);
        Assert.Equal(HelpOutcomes.FixedAnswer, Assert.Single(support.Log.Rows).Outcome);
        Assert.False(support.Conversations.Single().NeedsHuman);

        await support.Send(Customer(42, 101, "ربات را پیدا نکردم"));
        Assert.Contains(support.Model.Prompts.Single(), message => message.Text.Contains("دکمهٔ «START»"));
    }

    [Fact]
    public async Task DuplicateMessage_IsNeverAskedTwice()
    {
        var support = new SupportHarness();
        support.Model.Reply(Valid);
        var first = await support.Send(Customer(42, 100, "سلام"));

        var again = await support.Send(Customer(42, 100, "سلام"));

        Assert.Equal(TelegramSupportStatuses.Duplicate, again.Status);
        Assert.Equal(first.Messages.Single().Text, again.Messages.Single().Text);
        Assert.Single(support.Model.Prompts);
        Assert.Single(support.Log.Rows);
    }

    [Fact]
    public async Task FollowUp_GetsOnlyThisChatsRecentTurns()
    {
        var support = new SupportHarness();
        support.Model.Reply(Valid);
        support.Model.Reply(Valid);
        support.Model.Reply(Valid);
        support.Model.Reply(Valid);
        await support.Send(Customer(42, 1, "پرسش سارا"));
        await support.Send(Customer(77, 1, "پرسش علی"));
        support.Clock.Advance(TimeSpan.FromMinutes(5));

        await support.Send(Customer(42, 2, "ادامهٔ سارا"));
        var sara = support.Model.Prompts[2];
        Assert.Contains(sara, message => message.Text.Contains("پرسش سارا"));
        Assert.DoesNotContain(sara, message => message.Text.Contains("پرسش علی"));

        support.Clock.Advance(TimeSpan.FromMinutes(61));
        await support.Send(Customer(42, 3, "بعداً"));
        Assert.DoesNotContain(support.Model.Prompts[3], message => message.Text.Contains("ادامهٔ سارا"));
    }

    [Fact]
    public async Task HumanAgentReply_PausesAi_UntilTheWindowEnds()
    {
        var support = new SupportHarness();
        support.Model.Reply(Valid);

        var human = await support.Send(Message(42, 5, TelegramSupportAuthor.HumanAgent, "سلام، من همکار پشتیبانی هستم"));
        var paused = await support.Send(Customer(42, 6, "ممنون"));
        support.Clock.Advance(TimeSpan.FromHours(12));
        var back = await support.Send(Customer(42, 7, "یک سؤال دیگر"));

        Assert.Equal(TelegramSupportStatuses.Paused, human.Status);
        Assert.Equal(TelegramSupportStatuses.Paused, paused.Status);
        Assert.Empty(paused.Messages);
        Assert.Equal(TelegramSupportStatuses.Answered, back.Status);
        Assert.Single(support.Model.Prompts);
    }

    [Fact]
    public async Task BotOwnMessages_AreIgnored_WithNoState()
    {
        var support = new SupportHarness();

        var result = await support.Send(Message(42, 5, TelegramSupportAuthor.Bot, "پاسخ خودکار"));

        Assert.Equal(TelegramSupportStatuses.Ignored, result.Status);
        Assert.Empty(support.Conversations);
        Assert.Empty(support.Model.Prompts);
    }

    [Fact]
    public async Task NonText_GetsNoReply_AndFlagsTheChat()
    {
        var support = new SupportHarness();

        var result = await support.Send(Customer(42, 9, null) with { HasNonText = true });

        Assert.Equal(TelegramSupportStatuses.NeedsHuman, result.Status);
        Assert.Empty(result.Messages);
        Assert.True(support.Conversations.Single().NeedsHuman);
        Assert.Empty(support.Model.Prompts);
    }

    [Fact]
    public async Task NotInGuide_FlagsTheChat_ButAnswers()
    {
        var support = new SupportHarness();
        support.Model.Reply("""{"disposition":"NotInGuide","answer":"این در راهنما نیست؛ همکاران پشتیبانی همین‌جا می‌بینند.","pagePaths":[]}""");

        var result = await support.Send(Customer(42, 9, "اشتراکم را منتقل کنید"));

        Assert.Equal(TelegramSupportStatuses.Answered, result.Status);
        Assert.Single(result.Messages);
        Assert.True(support.Conversations.Single().NeedsHuman);
    }

    [Fact]
    public async Task Limits_PerChatDay_AndBurst()
    {
        var support = new SupportHarness(options => { options.TelegramSupport.DailyLimitPerChat = 1; options.TelegramSupport.BurstPerMinute = 2; });
        support.Model.Reply(Valid);
        await support.Send(Customer(42, 1, "یک"));

        var daily = await support.Send(Customer(42, 2, "دو"));
        Assert.Equal(TelegramSupportStatuses.Limited, daily.Status);
        Assert.Single(daily.Messages); // the fixed limit text
        Assert.True(support.Conversations.Single(item => item.ChatId == 42).NeedsHuman);

        var burst = await support.Send(Customer(42, 3, "سه"));
        Assert.Equal(TelegramSupportStatuses.Limited, burst.Status);
        Assert.Empty(burst.Messages);
        Assert.Single(support.Model.Prompts);
    }

    [Fact]
    public async Task SwitchOff_AndMalformed_AreSilent()
    {
        var off = new SupportHarness(options => options.TelegramSupport.Enabled = false);
        Assert.Equal(TelegramSupportStatuses.Disabled, (await off.Send(Customer(42, 1, "سلام"))).Status);
        Assert.Empty(off.Conversations);

        var on = new SupportHarness();
        Assert.Equal(TelegramSupportStatuses.Invalid, (await on.Send(Customer(42, 1, "سلام") with { MessageIds = [] })).Status);
        Assert.Equal(TelegramSupportStatuses.Invalid, (await on.Send(Customer(0, 1, "سلام"))).Status);
        Assert.Empty(on.Model.Prompts);
    }

    [Fact]
    public async Task JoinedMessages_KeepTheNewestPart_AndStoreTheLastId()
    {
        var support = new SupportHarness(options => options.MaxQuestionLength = 20);
        support.Model.Reply(Valid);

        await support.Send(Customer(42, 3, new string('ا', 30) + "\nآخرین پیام") with { MessageIds = [3, 4] });

        var row = Assert.Single(support.Log.Rows);
        Assert.Equal(4, row.SourceMessageId);
        Assert.EndsWith("آخرین پیام", row.Question);
        Assert.True(row.Question.Length <= 20);
    }

    // ---- Helpers ----

    // ---- Change answer-on-resume (FR-1..FR-6, AC-1..AC-6) ----

    [Fact]
    public void WaitingQuestion_KeepsTheNewestPart_AndIsClearedByAHuman()
    {
        var conversation = SupportConversation.Start(Connection, 42, null, Start);
        conversation.RememberWaitingQuestion(new string('ا', 600) + " آخر", 7, Start);

        Assert.Equal(SupportWaitingQuestion.MaximumLength, conversation.WaitingQuestion!.Text.Length);
        Assert.EndsWith("آخر", conversation.WaitingQuestion.Text);
        Assert.Equal(7, conversation.WaitingQuestion.SourceMessageId);
        Assert.True(conversation.WaitingQuestion.IsFresh(Start.AddMinutes(60), TimeSpan.FromMinutes(60)));
        Assert.False(conversation.WaitingQuestion.IsFresh(Start.AddMinutes(61), TimeSpan.FromMinutes(60)));

        conversation.RecordHumanReply(TimeSpan.FromHours(12), Start.AddMinutes(1));
        Assert.Null(conversation.WaitingQuestion);

        conversation.RememberWaitingQuestion("سؤال", 8, Start.AddMinutes(2));
        Assert.Equal(8, conversation.TakeWaitingQuestion(Start.AddMinutes(3))!.SourceMessageId);
        Assert.Null(conversation.TakeWaitingQuestion(Start.AddMinutes(3)));
        Assert.Throws<ArgumentException>(() => SupportWaitingQuestion.Create(" ", 1, Start));
    }

    [Fact]
    public async Task PausedChat_RemembersTheText_AndAPhotoGoesToAHuman()
    {
        var support = new SupportHarness();
        await support.Send(Message(42, 5, TelegramSupportAuthor.HumanAgent, "سلام"));

        var paused = await support.Send(Customer(42, 6, "آپشن چیه"));
        Assert.Equal(TelegramSupportStatuses.Paused, paused.Status);
        Assert.Equal("آپشن چیه", support.Conversations.Single().WaitingQuestion!.Text);

        await support.Send(Customer(42, 7, null));
        var conversation = support.Conversations.Single();
        Assert.Null(conversation.WaitingQuestion);
        Assert.True(conversation.NeedsHuman);
        Assert.Empty(support.Model.Prompts);
    }

    [Fact]
    public async Task Resume_AnswersTheWaitingQuestion_Once()
    {
        var support = await PausedWithQuestionAsync();
        support.Model.Reply(Valid);
        support.Clock.Advance(TimeSpan.FromMinutes(10));

        var outcome = await support.Resume();
        var again = await support.Resume();

        Assert.Equal(SupportResumeOutcome.Answered, outcome);
        Assert.Equal(SupportResumeOutcome.NothingWaiting, again);
        var sent = Assert.Single(support.Sender.Sent);
        Assert.Equal("support:biz-conn-1:42:6:part:1", sent.Key);
        Assert.Equal(42, sent.ChatId);
        Assert.Contains("https://sapioai.ir/guide", sent.Reply.Text);
        Assert.Contains("آپشن چیه", Assert.Single(support.Model.Prompts)[^1].Text);
        Assert.Equal(6, Assert.Single(support.Log.Rows).SourceMessageId);
        var conversation = support.Conversations.Single();
        Assert.True(conversation.CanAutoReply(support.Clock.GetUtcNow()));
        Assert.Null(conversation.WaitingQuestion);
    }

    [Fact]
    public async Task Resume_LeavesAnOldQuestion_ToTheColleague()
    {
        var support = await PausedWithQuestionAsync();
        support.Clock.Advance(TimeSpan.FromMinutes(61));

        Assert.Equal(SupportResumeOutcome.TooOld, await support.Resume());
        Assert.Empty(support.Sender.Sent);
        Assert.Empty(support.Model.Prompts);
        Assert.True(support.Conversations.Single().CanAutoReply(support.Clock.GetUtcNow()));
    }

    [Fact]
    public async Task Resume_AfterTheColleagueAnswered_SendsNothing()
    {
        var support = await PausedWithQuestionAsync();
        await support.Send(Message(42, 8, TelegramSupportAuthor.HumanAgent, "جواب همکار"));

        Assert.Equal(SupportResumeOutcome.NothingWaiting, await support.Resume());
        Assert.Empty(support.Sender.Sent);
    }

    [Fact]
    public async Task Resume_AfterAPhoto_SendsNothing()
    {
        var support = new SupportHarness();
        await support.Send(Message(42, 5, TelegramSupportAuthor.HumanAgent, "سلام"));
        await support.Send(Customer(42, 6, null));

        Assert.Equal(SupportResumeOutcome.NothingWaiting, await support.Resume());
        Assert.Empty(support.Sender.Sent);
        Assert.Empty(support.Model.Prompts);
    }

    [Fact]
    public async Task Resume_WithSupportOff_SendsNothing()
    {
        var support = await PausedWithQuestionAsync();
        support.Options.TelegramSupport.Enabled = false;

        Assert.Equal(SupportResumeOutcome.Disabled, await support.Resume());
        Assert.Empty(support.Sender.Sent);
        Assert.True(support.Conversations.Single().CanAutoReply(support.Clock.GetUtcNow()));
    }

    [Fact]
    public async Task Resume_OverTheChatsDailyLimit_SendsNothing()
    {
        var support = await PausedWithQuestionAsync(options => options.TelegramSupport.DailyLimitPerChat = 0);

        Assert.Equal(SupportResumeOutcome.Limited, await support.Resume());
        Assert.Empty(support.Sender.Sent);
    }

    [Fact]
    public async Task Resume_WhenTheCustomerWroteMeanwhile_LeavesItToTheLivePath()
    {
        var support = await PausedWithQuestionAsync();
        support.Model.Reply(Valid);
        support.Model.OnCall = () =>
        {
            support.Clock.Advance(TimeSpan.FromSeconds(2));
            support.Conversations.Single().RecordCustomerMessage(null, support.Clock.GetUtcNow());
        };

        Assert.Equal(SupportResumeOutcome.Superseded, await support.Resume());
        Assert.Empty(support.Sender.Sent);
    }

    [Fact]
    public async Task Resume_ReportsAFailedSend()
    {
        var support = await PausedWithQuestionAsync();
        support.Model.Reply(Valid);
        support.Sender.Result = new TelegramGatewayOperationResult(false, ErrorCode: "ConnectionRefused");

        Assert.Equal(SupportResumeOutcome.SendFailed, await support.Resume());
    }

    private static async Task<SupportHarness> PausedWithQuestionAsync(Action<HelpAssistantOptions>? configure = null)
    {
        var support = new SupportHarness(configure);
        await support.Send(Message(42, 5, TelegramSupportAuthor.HumanAgent, "سلام، من همکار هستم"));
        await support.Send(Customer(42, 6, "آپشن چیه"));
        return support;
    }

    private const string Valid = """{"disposition":"Answered","answer":"به /guide بروید.","pagePaths":["/guide"]}""";

    private static int CountOf(string text, string value) =>
        (text.Length - text.Replace(value, string.Empty, StringComparison.Ordinal).Length) / value.Length;

    private static TelegramSupportMessageRequest Customer(long chatId, long messageId, string? text) =>
        Message(chatId, messageId, TelegramSupportAuthor.Customer, text);

    private static TelegramSupportMessageRequest Message(long chatId, long messageId, TelegramSupportAuthor author, string? text) =>
        new(1000 + messageId, Connection, chatId, [messageId], author, text, false, author == TelegramSupportAuthor.Customer ? "Sara" : null,
            Start, "corr");

    private static HelpAssistantOptions On() =>
        new()
        {
            Enabled = true,
            UserKeySalt = "salt",
            Primary = new() { Provider = "OpenAI", Model = "gpt-6-luna", ApiKey = "k" },
            TelegramSupport = new() { Enabled = true }
        };

    private class Harness
    {
        public Harness(Action<HelpAssistantOptions>? configure = null)
        {
            Options = On();
            configure?.Invoke(Options);
            Log = new MemoryLog(Clock);
            Helper = new AskHelpAssistant(Options, new FixedCorpus(), Model, new InMemoryHelpAssistantAllowance(Clock),
                new HelpAssistantBreaker(Clock), Log, Clock);
        }

        public HelpAssistantOptions Options { get; }
        public ManualClock Clock { get; } = new(Start);
        public ScriptedModel Model { get; } = new();
        public MemoryLog Log { get; }
        public AskHelpAssistant Helper { get; }
    }

    private sealed class SupportHarness : Harness
    {
        private readonly MemoryConversations repository = new();

        public SupportHarness(Action<HelpAssistantOptions>? configure = null) : base(configure)
        {
            UseCase = new AnswerTelegramSupportMessage(Options, Helper, new FixedCorpus(), Log, repository,
                new TelegramSupportBurstGuard(), Clock);
            Manage = new ManageSupportConversation(repository, UseCase, Sender, Options, Clock);
        }

        public AnswerTelegramSupportMessage UseCase { get; }
        public ManageSupportConversation Manage { get; }
        public RecordingSender Sender { get; } = new();

        public Task<SupportResumeOutcome> Resume() =>
            Manage.ResumeAsync(repository.All.Single().Id, CancellationToken.None);
        public IReadOnlyCollection<SupportConversation> Conversations => repository.All;

        public Task<TelegramSupportMessageResult> Send(TelegramSupportMessageRequest request) =>
            UseCase.HandleAsync(request, CancellationToken.None);
    }

    private sealed class RecordingSender : ITelegramSupportSender
    {
        public List<(string Connection, long ChatId, TelegramSupportReply Reply, string Key)> Sent { get; } = [];
        public TelegramGatewayOperationResult Result { get; set; } = new(true, "900");

        public Task<TelegramGatewayOperationResult> SendSupportMessageAsync(
            string businessConnectionId, long chatId, TelegramSupportReply reply, string idempotencyKey, CancellationToken cancellationToken)
        {
            Sent.Add((businessConnectionId, chatId, reply, idempotencyKey));
            return Task.FromResult(Result);
        }
    }

    private sealed class FixedCorpus : IHelpCorpus
    {
        public HelpCorpusView Read() => Corpus;
    }

    private sealed class ScriptedModel : IHelpAssistantModel
    {
        private readonly Queue<string> replies = new();

        public List<IReadOnlyList<HelpPromptMessage>> Prompts { get; } = [];

        /// <summary>Runs while the model "thinks", to simulate what happens meanwhile.</summary>
        public Action? OnCall { get; set; }

        public void Reply(string content) => replies.Enqueue(content);

        public Task<HelpModelReply> CompleteAsync(HelpModelTarget target, IReadOnlyList<HelpPromptMessage> messages, CancellationToken cancellationToken)
        {
            Prompts.Add(messages);
            OnCall?.Invoke();
            return Task.FromResult(new HelpModelReply("OpenAI", "m", replies.Dequeue(), new HelpModelUsage(120, 100, 30)));
        }
    }

    private sealed class MemoryLog(TimeProvider clock) : IHelpAssistantInteractionLog
    {
        public List<HelpAssistantInteraction> Rows { get; } = [];

        public Task AddAsync(HelpAssistantInteraction interaction, CancellationToken cancellationToken)
        {
            if (interaction.SourceMessageId is not null &&
                Rows.Any(row => row.ConversationKey == interaction.ConversationKey && row.SourceMessageId == interaction.SourceMessageId))
                throw new HelpInteractionDuplicateException();
            Rows.Add(interaction with { CreatedAt = clock.GetUtcNow() });
            return Task.CompletedTask;
        }

        public Task<bool> SetFeedbackAsync(Guid interactionId, string userKeyHash, bool helpful, CancellationToken cancellationToken) =>
            Task.FromResult(false);

        public Task<int> DeleteOlderThanAsync(DateTimeOffset cutoff, CancellationToken cancellationToken) => Task.FromResult(0);

        public Task<HelpAssistantInteraction?> FindBySourceAsync(string conversationKey, long sourceMessageId, CancellationToken cancellationToken) =>
            Task.FromResult(Rows.FirstOrDefault(row => row.ConversationKey == conversationKey && row.SourceMessageId == sourceMessageId));

        public Task<IReadOnlyList<HelpAssistantInteraction>> RecentAnsweredAsync(
            string conversationKey, DateTimeOffset since, int maxExchanges, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<HelpAssistantInteraction>>(Rows
                .Where(row => row.ConversationKey == conversationKey && row.CreatedAt >= since && HelpOutcomes.Answers.Contains(row.Outcome))
                .OrderByDescending(row => row.CreatedAt).Take(maxExchanges).OrderBy(row => row.CreatedAt).ToArray());
    }

    private sealed class MemoryConversations : ISupportConversationRepository
    {
        private readonly Dictionary<Guid, SupportConversation> rows = [];

        public IReadOnlyCollection<SupportConversation> All => rows.Values;

        public Task<SupportConversation?> FindAsync(string businessConnectionId, long chatId, CancellationToken cancellationToken) =>
            Task.FromResult(rows.Values.FirstOrDefault(row => row.BusinessConnectionId == businessConnectionId && row.ChatId == chatId));

        public Task<SupportConversation?> FindAsync(Guid id, CancellationToken cancellationToken) =>
            Task.FromResult(rows.GetValueOrDefault(id));

        public Task SaveAsync(SupportConversation conversation, CancellationToken cancellationToken)
        {
            rows[conversation.Id] = conversation;
            return Task.CompletedTask;
        }

        public Task<int> DeleteIdleSinceAsync(DateTimeOffset cutoff, CancellationToken cancellationToken) => Task.FromResult(0);
    }

    private sealed class ManualClock(DateTimeOffset now) : TimeProvider
    {
        private DateTimeOffset current = now;
        public void Advance(TimeSpan by) => current += by;
        public override DateTimeOffset GetUtcNow() => current;
    }
}
