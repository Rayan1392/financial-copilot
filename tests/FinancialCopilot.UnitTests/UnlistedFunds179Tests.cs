using FinancialCopilot.Application.AI.Orchestration;
using FinancialCopilot.Application.FinancialData.FundPortfolio.MonthlyImport;
using FinancialCopilot.Infrastructure.Financial.FundPortfolio.MonthlyDisclosure;

namespace FinancialCopilot.UnitTests;

/// <summary>Change 179 «unlisted-funds»: rules, chat names and the cleanup of funds with no exchange symbol.</summary>
public sealed class UnlistedFunds179Tests
{
    private static readonly Guid PishroId = Guid.NewGuid();
    private static readonly Guid AhromId = Guid.NewGuid();

    [Theory]
    [InlineData("صندوق سرمایه گذاری مشترک پیشرو مفید", "پیشرو مفید")]
    [InlineData("صندوق سرمايه‌گذاري مشترك پيشتاز مفيد", "پیشتاز مفید")]
    [InlineData("صندوق سرمایه گذاری ثروت آفرین تمدن", "ثروت آفرین تمدن")]
    [InlineData("پیشرو مفید", null)] // nothing to remove
    [InlineData("صندوق سرمایه گذاری مشترک", null)] // nothing left
    [InlineData(null, null)]
    public void ShortName_DropsLeadingFundWords(string? reportName, string? expected) =>
        Assert.Equal(expected, UnlistedFundRules.SuggestShortName(reportName));

    [Fact]
    public void CodalSymbol_IsTrimmedAndLimited()
    {
        Assert.Equal(("پیشرو سهام", (string?)null), UnlistedFundRules.CodalSymbol("  پيشرو سهام "));
        Assert.Null(UnlistedFundRules.CodalSymbol("  ").Value);
        Assert.NotNull(UnlistedFundRules.CodalSymbol(new string('ا', 41)).Error);
    }

    private static readonly IReadOnlyList<FundAliasEntry> ChatFunds =
    [
        EfCoreFundAliasCatalog.Entry(PishroId, "صندوق سرمایه گذاری مشترک پیشرو مفید", null, null, "پیشرو سهام", ["پیشرو مفید"]),
        EfCoreFundAliasCatalog.Entry(AhromId, "صندوق سرمایه گذاری اهرمی کاریزما", "اهرم", "اهرمی کاریزما", "رویین", ["اهرم"])
    ];

    [Theory]
    [InlineData("پرتفوی پیشرو مفید")]
    [InlineData("پرتفوی صندوق پیشرو سهام")]
    [InlineData("تغییرات پرتفوی پیشرو مفید آبان ۱۴۰۵")]
    public void Chat_FindsAnUnlistedFund_ByAliasOrCodalSymbol(string message)
    {
        var request = FundPortfolioIntentRules.TryMatch(message, ChatFunds);

        Assert.Equal(PishroId, request?.FundId);
        Assert.Equal("صندوق سرمایه گذاری مشترک پیشرو مفید", request!.FundName);
    }

    [Fact]
    public void Chat_ListedFund_IsNotNamedByItsCodalSymbolOrReportName()
    {
        var listed = ChatFunds[1];
        Assert.Equal("اهرم", listed.DisplayName);
        Assert.DoesNotContain("رویین", listed.Aliases);
        Assert.DoesNotContain("صندوق سرمایه گذاری اهرمی کاریزما", listed.Aliases);
        Assert.Equal(AhromId, FundPortfolioIntentRules.TryMatch("پرتفوی اهرم", ChatFunds)?.FundId);
    }

    [Fact]
    public void Cleanup_MovesTheSymbolToTheCodalSymbol()
    {
        var item = UnlistedFundCleanup.Plan(new UnlistedFundCleanupCandidate(PishroId, "پیشرو", "پیشرو سهام", null, []), catalogHasFundUnit: false);

        Assert.Equal("پیشرو سهام", item.CodalSymbolAfter);
        Assert.Null(item.CodalSymbolBefore);
        Assert.Null(item.AliasAdded);
    }

    [Fact]
    public void Cleanup_SubFund_KeepsItsOwnSymbolAsAlias()
    {
        var item = UnlistedFundCleanup.Plan(new UnlistedFundCleanupCandidate(PishroId, "سورنا غذایی", "سورنافود", "رویین", []), catalogHasFundUnit: true);

        Assert.Equal("رویین", item.CodalSymbolAfter);
        Assert.Equal("سورنافود", item.AliasAdded);
        Assert.True(item.CatalogHasFundUnit);
    }

    [Fact]
    public void Cleanup_AliasAlreadyThere_IsNotAddedTwice() =>
        Assert.Null(UnlistedFundCleanup.Plan(new UnlistedFundCleanupCandidate(PishroId, "x", "سورنافود", "رویین", ["سورنافود"]), false).AliasAdded);

    [Fact]
    public async Task Cleanup_DryRunWritesNothing_AndApplyWritesThePlan()
    {
        var store = new FakeCleanupStore(new UnlistedFundCleanupCandidate(PishroId, "پیشرو", "پیشرو سهام", null, []));
        var useCase = new RunUnlistedFundCleanupUseCase(store, new EmptyCatalog(), new Notifier(), TimeProvider.System);

        var dry = await useCase.ExecuteAsync(apply: false, CancellationToken.None);
        Assert.False(dry.Applied);
        Assert.Single(dry.Items);
        Assert.Null(store.Applied);

        var applied = await useCase.ExecuteAsync(apply: true, CancellationToken.None);
        Assert.True(applied.Applied);
        Assert.Equal(1, applied.Changed);
        Assert.Equal("پیشرو سهام", Assert.Single(store.Applied!).CodalSymbolAfter);
    }

    private sealed class FakeCleanupStore(params UnlistedFundCleanupCandidate[] candidates) : IUnlistedFundCleanupStore
    {
        public IReadOnlyList<UnlistedFundCleanupItem>? Applied { get; private set; }

        public Task<IReadOnlyList<UnlistedFundCleanupCandidate>> GetCandidatesAsync(CancellationToken ct) =>
            Task.FromResult<IReadOnlyList<UnlistedFundCleanupCandidate>>(candidates);

        public Task<int> ApplyAsync(IReadOnlyList<UnlistedFundCleanupItem> plan, DateTimeOffset now, CancellationToken ct)
        {
            Applied = plan;
            return Task.FromResult(plan.Count);
        }
    }

    private sealed class Notifier : IFundPortfolioChangeNotifier
    {
        public void FundsChanged() { }
    }

    private sealed class EmptyCatalog : IFundSecurityCatalog
    {
        public Task<FundSecurityResolver> GetResolverAsync(IReadOnlyList<FundIdentity> funds, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<FundInstrumentRef>> SearchAsync(string query, FundInstrumentSearchKind kind, int limit, CancellationToken ct) =>
            Task.FromResult<IReadOnlyList<FundInstrumentRef>>([]);
        public Task<IReadOnlyDictionary<Guid, FundInstrumentRef>> GetManyAsync(IReadOnlyCollection<Guid> ids, CancellationToken ct) =>
            Task.FromResult<IReadOnlyDictionary<Guid, FundInstrumentRef>>(new Dictionary<Guid, FundInstrumentRef>());
    }
}
