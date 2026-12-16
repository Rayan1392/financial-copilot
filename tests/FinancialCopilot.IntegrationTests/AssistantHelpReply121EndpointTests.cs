using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using FinancialCopilot.Application.AI.Orchestration;
using FinancialCopilot.Infrastructure.Conversations.Persistence;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace FinancialCopilot.IntegrationTests;

/// <summary>Feature 121 change: the greeting and help reply on the V2 path. In-memory databases only.</summary>
public sealed class AssistantHelpReply121EndpointTests : IClassFixture<AssistantHelpReply121ApiFactory>
{
    private readonly AssistantHelpReply121ApiFactory _factory;

    public AssistantHelpReply121EndpointTests(AssistantHelpReply121ApiFactory factory)
    {
        _factory = factory;
        factory.EnsureBillingSeeded();
    }

    [Fact]
    public async Task AiQuery_Greeting_ReturnsIntroductionAnsweredFreeWithOneSamplePerTopic()
    {
        using var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Add("X-Api-Key", AuthenticationApiFactory.ApiKey);

        using var response = await client.PostAsJsonAsync("/api/ai/v1/query", new { message = "سلام" });
        var body = await response.Content.ReadAsStringAsync();
        Assert.True(response.StatusCode == HttpStatusCode.OK, $"{response.StatusCode}: {body}");
        using var document = JsonDocument.Parse(body);
        var root = document.RootElement;

        Assert.Equal("Answered", root.GetProperty("outcome").GetString());
        Assert.Equal("assistant_help", root.GetProperty("outcomeReasonCode").GetString());
        Assert.Equal("assistant_help", root.GetProperty("semanticCapabilityCode").GetString());
        // Feature 183: the samples are the first question of each topic of the askable question catalog.
        var catalog = await CatalogAsync(client);
        var samples = catalog.GetProperty("topics").EnumerateArray().Select(topic => topic.GetProperty("questions")[0]).ToArray();
        Assert.NotEmpty(samples);
        var slotToken = catalog.GetProperty("slotToken").GetString()!;
        var expectedText =
            $"سلام! من ساپیو، دستیار هوشمند بازار سرمایه هستم. الان به {Persian(catalog.GetProperty("questionCount").GetInt32())} پرسش در {Persian(catalog.GetProperty("topicCount").GetInt32())} موضوع پاسخ می‌دهم. برای نمونه بپرسید:" +
            string.Concat(samples.Select(sample =>
                "\n• " + sample.GetProperty("question").GetString()!.Replace(slotToken, sample.GetProperty("example").GetString() ?? string.Empty)));
        Assert.Equal(expectedText, root.GetProperty("textAnswer").GetString());
        Assert.Equal(0m, root.GetProperty("usage").GetProperty("creditsCharged").GetDecimal());
        Assert.Equal(
            samples.Select(sample => "assistant_help:" + sample.GetProperty("id").GetString()),
            root.GetProperty("suggestedActions").EnumerateArray().Select(action => action.GetProperty("id").GetString()!));
        Assert.Equal(0, AssistantHelpReply121ProposalProvider.Calls);

        using var scope = _factory.Services.CreateScope();
        var conversations = scope.ServiceProvider.GetRequiredService<ConversationDbContext>();
        var conversationId = root.GetProperty("conversationId").GetGuid();
        var payloadJson = await conversations.Messages.AsNoTracking()
            .Where(message => message.ConversationId == conversationId && message.AssistantPayloadJson != null)
            .Select(message => message.AssistantPayloadJson!)
            .SingleAsync();
        using var payload = JsonDocument.Parse(payloadJson);
        Assert.Equal((int)DialogueOutcome.Answered, payload.RootElement.GetProperty("Outcome").GetInt32());
        Assert.Equal("assistant_help", payload.RootElement.GetProperty("OutcomeReasonCode").GetString());
        Assert.Equal("assistant_help", payload.RootElement.GetProperty("SemanticCapabilityCode").GetString());
    }

    // ---- Change «capability-questions» ----

    [Fact]
    public async Task AiQuery_WhatCanIAsk_ReturnsTheWholeCatalogFreeWithTheCatalogAction()
    {
        using var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Add("X-Api-Key", AuthenticationApiFactory.ApiKey);
        var callsBefore = AssistantHelpReply121ProposalProvider.Calls;

        using var response = await client.PostAsJsonAsync("/api/ai/v1/query", new { message = "چه بپرسم؟" });
        var body = await response.Content.ReadAsStringAsync();
        Assert.True(response.StatusCode == HttpStatusCode.OK, $"{response.StatusCode}: {body}");
        using var document = JsonDocument.Parse(body);
        var root = document.RootElement;

        Assert.Equal("Answered", root.GetProperty("outcome").GetString());
        Assert.Equal("assistant_help", root.GetProperty("outcomeReasonCode").GetString());
        Assert.Equal(0m, root.GetProperty("usage").GetProperty("creditsCharged").GetDecimal());
        Assert.Equal(callsBefore, AssistantHelpReply121ProposalProvider.Calls);

        var catalog = await CatalogAsync(client);
        var text = root.GetProperty("textAnswer").GetString()!;
        Assert.StartsWith(
            $"الان به {Persian(catalog.GetProperty("questionCount").GetInt32())} پرسش در {Persian(catalog.GetProperty("topicCount").GetInt32())} موضوع پاسخ می‌دهم:",
            text);
        foreach (var topic in catalog.GetProperty("topics").EnumerateArray())
            Assert.Contains(topic.GetProperty("title").GetString()!, text);
        Assert.Equal(catalog.GetProperty("questionCount").GetInt32(), text.Split('\n').Count(line => line.StartsWith("• ", StringComparison.Ordinal)));

        var actions = root.GetProperty("suggestedActions").EnumerateArray().ToArray();
        Assert.Equal("assistant_help:open-catalog", actions[0].GetProperty("id").GetString());
        Assert.Equal("OpenQuestionCatalog", actions[0].GetProperty("kind").GetString());
        Assert.Equal(catalog.GetProperty("topicCount").GetInt32() + 1, actions.Length);
    }

    // ---- Feature 183, AC-05: the catalog endpoint ----

    [Fact]
    public async Task QuestionCatalog_ForASignedInActor_ReturnsListedTopicsWithConsistentCounts()
    {
        using var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Add("X-Api-Key", AuthenticationApiFactory.ApiKey);

        var catalog = await CatalogAsync(client);
        var topics = catalog.GetProperty("topics").EnumerateArray().ToArray();
        var questions = topics.SelectMany(topic => topic.GetProperty("questions").EnumerateArray()).ToArray();

        Assert.Equal("{slot}", catalog.GetProperty("slotToken").GetString());
        Assert.NotEmpty(topics);
        Assert.Equal(topics.Length, catalog.GetProperty("topicCount").GetInt32());
        Assert.Equal(questions.Length, catalog.GetProperty("questionCount").GetInt32());
        Assert.Equal(questions.Count(question => question.GetProperty("isNew").GetBoolean()), catalog.GetProperty("newQuestionCount").GetInt32());
        Assert.All(topics, topic => Assert.NotEmpty(topic.GetProperty("questions").EnumerateArray()));
        // Change funds-experimental-mark: every topic carries the field; only the funds topic has a note.
        Assert.All(topics, topic => Assert.Equal(
            topic.GetProperty("id").GetString() == "funds" ? JsonValueKind.String : JsonValueKind.Null,
            topic.GetProperty("experimentalNote").ValueKind));
        // The monthly sales question needs no optional switch, so it is listed in every configuration.
        var monthlySales = questions.Single(question => question.GetProperty("id").GetString() == "monthly-sales");
        Assert.Equal("symbol", monthlySales.GetProperty("slot").GetString());
        Assert.Equal("روند فروش ماهانه {slot} را نشان بده", monthlySales.GetProperty("question").GetString());
        Assert.Equal("روند فروش ماهانه {slot}", monthlySales.GetProperty("display").GetString());
        Assert.Equal("کگهر", monthlySales.GetProperty("example").GetString());
        // The cash flow switch is off in this host.
        Assert.DoesNotContain(questions, question => question.GetProperty("id").GetString() == "cash-flow");
    }

    [Fact]
    public async Task QuestionCatalog_WithoutCredentials_IsRejected()
    {
        using var client = _factory.CreateClient();

        using var response = await client.GetAsync("/api/ai/v1/questions/catalog");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    private static async Task<JsonElement> CatalogAsync(HttpClient client)
    {
        using var response = await client.GetAsync("/api/ai/v1/questions/catalog");
        var body = await response.Content.ReadAsStringAsync();
        Assert.True(response.StatusCode == HttpStatusCode.OK, $"{response.StatusCode}: {body}");
        return JsonDocument.Parse(body).RootElement.Clone();
    }

    private static string Persian(int value) =>
        string.Concat(value.ToString(System.Globalization.CultureInfo.InvariantCulture).Select(digit => "۰۱۲۳۴۵۶۷۸۹"[digit - '0']));
}

public sealed class AssistantHelpReply121ApiFactory : AiFacadeApiFactory
{
    protected override bool ForceV1Orchestration => false;

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        base.ConfigureWebHost(builder);
        builder.ConfigureAppConfiguration((_, config) => config.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["AiOrchestration:Mode"] = "MicrosoftAgentFrameworkV2",
            // Feature 161 adds a fifth «جریان وجوه نقد کگل» sample when its switch is on (Development turns it on);
            // this class covers the Feature 121 reply, and AssistantHelpReply121Tests cover the switch.
            ["CashFlowReport:Enabled"] = "false"
        }));
        builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<IQueryInterpretationProposalProvider>();
            services.AddSingleton<IQueryInterpretationProposalProvider, AssistantHelpReply121ProposalProvider>();
        });
    }
}

internal sealed class AssistantHelpReply121ProposalProvider : IQueryInterpretationProposalProvider
{
    private static int _calls;

    public static int Calls => _calls;

    public Task<QueryInterpretationProposal?> ProposeAsync(
        string originalText,
        Guid tenantId,
        string correlationId,
        CancellationToken cancellationToken)
    {
        Interlocked.Increment(ref _calls);
        return Task.FromResult<QueryInterpretationProposal?>(new QueryInterpretationProposal([], [], null, 0.9m, []));
    }
}
