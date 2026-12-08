using FinancialCopilot.Application.AI.HelpAssistant;
using FinancialCopilot.Application.AI.ProductGuide;
using FinancialCopilot.Application.OptionPractice;

namespace FinancialCopilot.UnitTests;

/// <summary>Feature 194 slice 4: Feature 186's guide answer through the help engine once the helper has a key.</summary>
public sealed class HelpAssistant194ProductGuideTests
{
    private static readonly ProductGuideView Guide = new ProductGuideDocument(
        AskableQuestionCatalog183Tests.CatalogWithEverythingOn(), new OptionPracticeOptions { Enabled = true }).Read();

    private const string Answered = """{"disposition":"Answered","answer":"به /option-practice بروید.","pagePaths":["/option-practice"]}""";

    [Fact]
    public async Task HelpEngine_SendsF186PromptAsJsonAndParsesWithF186Rules()
    {
        var model = new FakeModel(_ => Reply(Answered));
        var sut = new HelpEngineProductGuideAnswerModel(model, Keyed(), new ProductGuideOptions());

        var reply = await sut.AnswerAsync("آپشن کجاست؟", Guide, Guid.NewGuid(), "corr", CancellationToken.None);

        Assert.Equal(ProductGuideDisposition.Answered, reply.Disposition);
        Assert.Equal(["/option-practice"], reply.PagePaths);
        var (target, messages) = Assert.Single(model.Calls);
        Assert.Equal(HelpModelTarget.Primary, target);
        Assert.True(messages[0].IsSystem);
        Assert.StartsWith(LlmProductGuideAnswerModel.SystemPrompt, messages[0].Text);
        Assert.Contains("JSON", messages[0].Text);
        Assert.Contains("آپشن کجاست؟", messages[1].Text);
        Assert.Contains("سند راهنما", messages[1].Text);
    }

    [Fact]
    public async Task HelpEngine_TriesTheFallbackOnceOnARetryableFailureOnly()
    {
        var retried = new FakeModel(target => target == HelpModelTarget.Primary ? throw new HelpModelException("http_503", true) : Reply(Answered));
        var withFallback = Keyed();
        withFallback.Fallback = new() { Provider = "Gemini", Model = "g", ApiKey = "k2" };
        await new HelpEngineProductGuideAnswerModel(retried, withFallback, new ProductGuideOptions())
            .AnswerAsync("q", Guide, Guid.NewGuid(), "corr", CancellationToken.None);
        Assert.Equal([HelpModelTarget.Primary, HelpModelTarget.Fallback], retried.Calls.Select(call => call.Target));

        var permanent = new FakeModel(_ => throw new HelpModelException("http_401", false));
        var failure = await Assert.ThrowsAsync<ProductGuideModelUnavailableException>(() =>
            new HelpEngineProductGuideAnswerModel(permanent, withFallback, new ProductGuideOptions())
                .AnswerAsync("q", Guide, Guid.NewGuid(), "corr", CancellationToken.None));
        Assert.Equal("help_engine:http_401", failure.Reason);
        Assert.Single(permanent.Calls);
    }

    [Fact]
    public async Task HelpEngine_MapsTimeoutAndBadOutputToUnavailable()
    {
        var slow = new FakeModel(_ => throw new OperationCanceledException());
        var timeout = await Assert.ThrowsAsync<ProductGuideModelUnavailableException>(() =>
            new HelpEngineProductGuideAnswerModel(slow, Keyed(), new ProductGuideOptions())
                .AnswerAsync("q", Guide, Guid.NewGuid(), "corr", CancellationToken.None));
        Assert.Equal("timeout", timeout.Reason);

        var unknownPath = new FakeModel(_ => Reply("""{"disposition":"Answered","answer":"به /nowhere بروید.","pagePaths":[]}"""));
        var invalid = await Assert.ThrowsAsync<ProductGuideModelUnavailableException>(() =>
            new HelpEngineProductGuideAnswerModel(unknownPath, Keyed(), new ProductGuideOptions())
                .AnswerAsync("q", Guide, Guid.NewGuid(), "corr", CancellationToken.None));
        Assert.Equal("unknown_path_in_answer", invalid.Reason);
    }

    [Fact]
    public async Task Selector_UsesTheHelpEngineOnlyWhenTheHelperHasAKey()
    {
        var helpEngine = new NamedModel();
        var chat = new NamedModel();
        Assert.False(ProductGuideAnswerModelSelector.UsesHelpEngine(new HelpAssistantOptions()));

        await new ProductGuideAnswerModelSelector(new HelpAssistantOptions(), () => helpEngine, () => chat)
            .AnswerAsync("q", Guide, Guid.NewGuid(), "c", CancellationToken.None);
        Assert.Equal((0, 1), (helpEngine.Calls, chat.Calls));

        // The helper's own switch does not matter: a key alone moves the guide answer.
        var keyed = Keyed();
        keyed.Enabled = false;
        await new ProductGuideAnswerModelSelector(keyed, () => helpEngine, () => chat)
            .AnswerAsync("q", Guide, Guid.NewGuid(), "c", CancellationToken.None);
        Assert.Equal((1, 1), (helpEngine.Calls, chat.Calls));

        var unknownProvider = Keyed();
        unknownProvider.Primary.Provider = "Nope";
        Assert.False(ProductGuideAnswerModelSelector.UsesHelpEngine(unknownProvider));
        var noBaseUrl = Keyed();
        noBaseUrl.Primary.Provider = HelpAssistantProviders.OpenAICompatible;
        Assert.False(ProductGuideAnswerModelSelector.UsesHelpEngine(noBaseUrl));
    }

    private static HelpAssistantOptions Keyed() => new()
    {
        Primary = new() { Provider = "OpenAI", Model = "gpt-6-luna", ApiKey = "k" }
    };

    private static HelpModelReply Reply(string content) => new("OpenAI", "m", content, new HelpModelUsage(10, 0, 5));

    private sealed class FakeModel(Func<HelpModelTarget, HelpModelReply> answer) : IHelpAssistantModel
    {
        public List<(HelpModelTarget Target, IReadOnlyList<HelpPromptMessage> Messages)> Calls { get; } = [];

        public Task<HelpModelReply> CompleteAsync(HelpModelTarget target, IReadOnlyList<HelpPromptMessage> messages, CancellationToken cancellationToken)
        {
            Calls.Add((target, messages));
            return Task.FromResult(answer(target));
        }
    }

    private sealed class NamedModel : IProductGuideAnswerModel
    {
        public int Calls { get; private set; }

        public Task<ProductGuideModelReply> AnswerAsync(string question, ProductGuideView guide, Guid tenantId, string correlationId, CancellationToken cancellationToken)
        {
            Calls++;
            return Task.FromResult(new ProductGuideModelReply(ProductGuideDisposition.Answered, "a", []));
        }
    }
}
