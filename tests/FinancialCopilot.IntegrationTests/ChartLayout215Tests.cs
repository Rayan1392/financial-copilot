using System.Text.Json;
using FinancialCopilot.Application.Authentication;
using FinancialCopilot.Billing.Accounts;
using FinancialCopilot.Billing.Contracts;
using FinancialCopilot.Infrastructure.Conversations;
using Microsoft.EntityFrameworkCore;

namespace FinancialCopilot.IntegrationTests;

[Collection(PostgreSqlIntegrationCollection.Name)]
public sealed class ChartLayout215Tests(PostgreSqlIntegrationFixture fixture)
{
    private sealed class Entitlement : IBillableAccountResolver, ISubscriptionPlanRepository
    {
        public string Code { get; set; } = "Free";
        public Task<CustomerAccount> ResolveAsync(BillableActorContext actor, CancellationToken ct) =>
            Task.FromResult(new CustomerAccount(Guid.NewGuid(), Guid.NewGuid(), CustomerAccountType.Organization, BillingMode.Prepaid));
        public Task<SubscriptionPlan?> FindForCustomerAsync(Guid id, CancellationToken ct) =>
            Task.FromResult<SubscriptionPlan?>(new SubscriptionPlan(Code, Code, 10, "test"));
    }

    [Theory]
    [InlineData("Free", 1)]
    [InlineData("PLUS", 10)]
    [InlineData("Pro", 20)]
    [InlineData("Max", 50)]
    [InlineData("unknown", 0)]
    public void Limits(string code, int limit) => Assert.Equal(limit, ChartDocument.Limit(code));

    [Fact]
    public void Adjustment_requires_unchanged_underlying_data()
    {
        Assert.Equal(150m, LayoutAnchors.Reprice(100, new(.5m,"same"), new(.75m,"same")));
        Assert.Null(LayoutAnchors.Reprice(100, new(.5m,"old"), new(.75m,"new")));
        Assert.Null(LayoutAnchors.Reprice(100, new(0,"same"), new(.75m,"same")));
    }

    [Fact]
    public void Validate_limits_and_reject_wrong_document_kind()
    {
        var indicators = Enumerable.Range(1, 15).Select(n =>
            new LayoutIndicator($"id{n}", "sma", new() { ["period"] = 20 }, true)).ToArray();
        var template = new ChartDocument(1, indicators);
        Assert.True(template.Valid(true));
        Assert.False(template.Valid(false));
        Assert.False((template with { Version = 2 }).Valid(true));
        Assert.False((template with { Indicators = [.. indicators, new("more", "volume", new(), true)] }).Valid(true));
        Assert.False((template with { Indicators = [new("bad", "sma", new() { ["period"] = 501 }, true)] }).Valid(true));
        var lines = Enumerable.Range(1, 200).Select(n => new LayoutDrawing($"manual_{n}",
            "segment", [new(new(2026,1,1),100), new(new(2026,1,2),200)], "#123abc", 1, false, false)).ToArray();
        var doc = template with { Items = lines, Hidden = false };
        Assert.True(doc.Valid(false));
        Assert.False(doc.Valid(true));
        Assert.False((doc with { Items = [.. lines, lines[0] with { Id = "manual_201" }] }).Valid(false));
        Assert.False((doc with { Items = [lines[0] with { Points = [] }] }).Valid(false));
    }

    [SkippableFact]
    public async Task Isolate_owners_serialize_last_slot_and_reject_stale_writes()
    {
        await using var database = await fixture.CreateDatabaseAsync();
        await using (var setup = database.CreateConversationContext())
            await setup.Database.MigrateAsync();
        var user = new CurrentActor(ActorType.User, Guid.NewGuid(), Guid.NewGuid(), AuthenticationMode.WebAppUser, Guid.NewGuid());
        var plan = new Entitlement();
        async Task<int> Call(LayoutRequest command, CurrentActor? who = null)
        {
            await using var db = database.CreateConversationContext();
            var service = new ChartLayoutService(db, plan, plan, new LayoutAnchors(null!));
            var actor = who ?? user;
            var result = await service.ExecuteAsync(actor, command with { Owner = $"{actor.TenantId:N}/{actor.UserId:N}" }, default);
            return result.Status;
        }
        var doc = JsonSerializer.SerializeToElement(new {version=1, indicators=Array.Empty<object>()});
        var template = new LayoutRequest("create", Guid.NewGuid(), 0, Guid.NewGuid(), "template", Name:"t", Document:doc);
        var chart = new LayoutRequest("create", Guid.NewGuid(), 0, Guid.NewGuid(), "chart","123/Daily/Raw","chart",
            JsonSerializer.SerializeToElement(new {version=1, indicators=Array.Empty<object>(), items=Array.Empty<object>(), hidden=false}));
        Assert.Equal(403,await Call(chart));
        Assert.Equal(400,await Call(template with {Document=chart.Document}));
        Assert.Equal(200,await Call(template));
        Assert.Equal(200,await Call(template));
        Assert.Equal(409,await Call(template with {Id=Guid.NewGuid()}));
        Assert.Equal(404,await Call(new("open",template.Id), user with {UserId=Guid.NewGuid()}));
        plan.Code="Plus";
        for(var i=0;i<8;i++) Assert.Equal(200,await Call(chart with {Id=Guid.NewGuid(), Mutation=Guid.NewGuid()}));
        var results=await Task.WhenAll(Call(chart),Call(chart with {Id=Guid.NewGuid(), Mutation=Guid.NewGuid()}));
        Assert.Equal(new[]{200,409},results.Order().ToArray());
        var slot=chart with { Action="autosave", Id=Guid.NewGuid(), Mutation=Guid.NewGuid() };
        Assert.Equal(200,await Call(slot));
        Assert.Equal(409,await Call(slot with {Mutation=Guid.NewGuid()}));
        plan.Code="Free";
        Assert.Equal(403,await Call(slot with {Revision=1, Mutation=Guid.NewGuid()}));
        Assert.Equal(200,await Call(new("delete",template.Id,1,Guid.NewGuid())));
        Assert.Equal(409,await Call(template));
    }
}
