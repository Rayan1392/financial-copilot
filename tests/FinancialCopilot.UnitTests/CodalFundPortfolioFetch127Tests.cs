using FinancialCopilot.Application.FinancialData.FundPortfolio.CodalFetch;
using FinancialCopilot.Application.FinancialData.FundPortfolio.MonthlyImport;

namespace FinancialCopilot.UnitTests;

/// <summary>BUG-127: runs over the real umbrella letters (fixtures codal-bug127) against the fakes of this class.</summary>
public sealed partial class CodalFundPortfolioFetchTests
{
    /// <summary>The production funds of 2026-12-08 that matter here: registered, no Codal symbol set, linked to their unit.</summary>
    private Dictionary<string, CodalFund> Bug127Setup(params string[] latinNames)
    {
        fundUnits.AddRange(CodalSubFundDetection127Tests.CatalogUnits());
        var registered = new Dictionary<string, CodalFund>(StringComparer.Ordinal);
        foreach (var symbol in new[] { "تابش", "رزگلد", "رسانا", "زرفام", "سیمان", "سیگلو", "فارما کیان", "لیان", "مسگون", "نقرفام", "نمک", "چتر" })
        {
            var unit = fundUnits.First(item => CodalSubFundText.Key(item.Symbol) == CodalSubFundText.Key(symbol));
            var fund = new CodalFund(new FundIdentity(Guid.NewGuid(), unit.Name, null, symbol, unit.TradingInstrumentId, []), null);
            store.Funds.Add(fund);
            registered[symbol] = fund;
        }

        foreach (var group in CodalSubFundDetection127Tests.Manifest().Where(row => latinNames.Any(name => row.FileName.StartsWith(name + "-", StringComparison.Ordinal)))
                     .GroupBy(row => row.TracingNo))
        {
            var letter = CodalSubFundDetection127Tests.Letter(group.First());
            source.Letters[letter.CodalSymbol] = [letter];
            source.Attachments[letter.TracingNo] = group.Select(row => new CodalAttachment(row.FileName, row.Description, true)).ToList();
            foreach (var row in group) source.Files[row.FileName] = CodalSubFundDetection127Tests.Workbook(row.FileName);
        }

        return registered;
    }

    private Guid? FundOf(string fileName) => import.Confirms.SingleOrDefault(request =>
        store.Items.Any(item => item.AttachmentId == fileName && item.FundId == request.FundId))?.FundId;

    [Fact]
    public async Task Bug127_RasanaCorrection_ReplacesTheMonthOfAllFourSubFunds()
    {
        var funds = Bug127Setup("rasana");
        foreach (var fund in funds.Values) import.FundsWithMonth.Add(fund.Fund.FundId);

        var status = await Runner().ExecuteAsync(Run(), CancellationToken.None);

        Assert.Equal(CodalFetchRunStatus.Succeeded, status);
        Assert.Equal(funds["رسانا"].Fund.FundId, store.Items.Single(item => item.AttachmentId == "rasana-1.xlsx").FundId);
        Assert.Equal(funds["چتر"].Fund.FundId, store.Items.Single(item => item.AttachmentId == "rasana-2.xlsx").FundId);
        Assert.Equal(funds["نمک"].Fund.FundId, store.Items.Single(item => item.AttachmentId == "rasana-3.xlsx").FundId);
        Assert.Equal(funds["مسگون"].Fund.FundId, store.Items.Single(item => item.AttachmentId == "rasana-4.xlsx").FundId);
        Assert.All(store.Items, item => Assert.Equal(CodalFetchOutcome.Replaced, item.Outcome));
        Assert.All(import.Confirms, request => Assert.True(request.ReplaceExisting));
        // The descriptions name every fund: nothing is downloaded before the import, and each file once.
        Assert.Equal(4, source.Downloads.Count);
        Assert.Equal("رسانا", store.Funds.Single(fund => fund.Fund.FundId == funds["چتر"].Fund.FundId).CodalSymbol);
    }

    [Fact]
    public async Task Bug127_Petrosaba_ImportsBothAndRegistersBunkerUnderPetrosaba()
    {
        Bug127Setup("petrosaba");

        await Runner().ExecuteAsync(Run(), CancellationToken.None);

        Assert.All(store.Items, item => Assert.Equal(CodalFetchOutcome.Imported, item.Outcome));
        var registered = import.Confirms.Where(request => request.CodalFund is not null).Select(request => request.CodalFund!).ToArray();
        Assert.Equal(["بنکر", "پتروصبا"], registered.Select(fund => fund.Symbol).Order(StringComparer.Ordinal).ToArray());
        Assert.All(registered, fund => Assert.Equal("پتروصبا", fund.LetterCodalSymbol));
        Assert.Equal("پتروصبا", store.Funds.Single(fund => fund.Fund.Symbol == "بنکر").EffectiveCodalSymbol);
    }

    [Theory]
    [InlineData("zarfam", "زرفام", "سیگلو")]
    [InlineData("rozgold", "نقراتی", "رزگلد")]
    [InlineData("taban-tamadon", "تابش", "نقرفام")]
    [InlineData("lian", "سیان", "لیان")]
    public async Task Bug127_TwoFileLetters_GiveEachFileItsOwnFund(string latin, string first, string second)
    {
        var funds = Bug127Setup(latin);

        await Runner().ExecuteAsync(Run(), CancellationToken.None);

        Assert.Equal(2, store.Items.Count);
        Assert.DoesNotContain(store.Items, item => item.Outcome == CodalFetchOutcome.FundNotDetected);
        Assert.Equal(first, store.Items.Single(item => item.AttachmentId == $"{latin}-1.xlsx").FundSymbol);
        Assert.Equal(second, store.Items.Single(item => item.AttachmentId == $"{latin}-2.xlsx").FundSymbol);
        Assert.Equal(2, source.Downloads.Count);
        if (funds.TryGetValue(first, out var known))
            Assert.Equal(known.Fund.FundId, store.Items.Single(item => item.AttachmentId == $"{latin}-1.xlsx").FundId);
    }

    [Fact]
    public async Task Bug127_PharmaKian_ThreeFilesThreeFunds_UtilityRegistered()
    {
        var funds = Bug127Setup("pharma-kian");

        await Runner().ExecuteAsync(Run(), CancellationToken.None);

        Assert.Equal(funds["سیمان"].Fund.FundId, store.Items.Single(item => item.AttachmentId == "pharma-kian-1.xlsx").FundId);
        Assert.Equal(funds["فارما کیان"].Fund.FundId, store.Items.Single(item => item.AttachmentId == "pharma-kian-2.xlsx").FundId);
        Assert.Equal("یوتیلیتی", Assert.Single(import.Confirms, request => request.CodalFund is not null).CodalFund!.Symbol);
    }

    [Fact]
    public async Task Bug127_TwoFilesWithTheSameSymbol_BothStayForReview_AndTheAdminAssignsOne()
    {
        Bug127Setup();
        var royin = new CodalFund(Fund("رویین"), null);
        store.Funds.Add(royin);
        source.Letters["رویین"] = [Letter(20, "رویین")];
        source.Attachments[20] = [new CodalAttachment("a", "پرتفوی (نماد رویین)", true), new CodalAttachment("b", "پرتفوی - نماد رویین", true)];

        await Runner().ExecuteAsync(Run(), CancellationToken.None);

        Assert.All(store.Items, item => Assert.Equal(CodalFetchOutcome.FundNotDetected, item.Outcome));
        Assert.Contains("نماد «رویین» در ۲ پیوست پیدا شد", store.Items[0].Message);
        Assert.Empty(import.Confirms);

        var assign = new CodalFetchAssignUseCase(source, store, import, import);
        var result = await assign.AssignAsync(store.Items[0].Id, royin.Fund.FundId, "admin", CancellationToken.None);
        var again = await assign.AssignAsync(store.Items[0].Id, royin.Fund.FundId, "admin", CancellationToken.None);

        Assert.Equal(CodalAssignFailure.None, result.Failure);
        Assert.Equal(CodalFetchOutcome.Imported, store.Items[0].Outcome);
        Assert.Equal(royin.Fund.FundId, store.Items[0].FundId);
        Assert.StartsWith(CodalFetchAssignUseCase.ManualNote, store.Items[0].Message);
        Assert.Equal(CodalAssignFailure.NotAssignable, again.Failure);
        Assert.Equal(CodalAssignFailure.FundNotFound,
            (await assign.AssignAsync(store.Items[1].Id, Guid.NewGuid(), "admin", CancellationToken.None)).Failure);

        // A later run does not process the assigned workbook again.
        var confirms = import.Confirms.Count;
        await Runner().ExecuteAsync(Run(), CancellationToken.None);
        Assert.Equal(confirms, import.Confirms.Count);
    }

    [Fact]
    public async Task Bug127_AssignOfACorrectionRow_ReplacesAndSourceFailureLeavesTheRow()
    {
        Bug127Setup();
        var fund = new CodalFund(Fund("نقراتی"), null);
        store.Funds.Add(fund);
        import.FundsWithMonth.Add(fund.Fund.FundId);
        var row = new CodalFetchItem(Guid.NewGuid(), Guid.NewGuid(), 30, "x", "رزگلد", "d", "1405/08/30", true, null, null,
            CodalFetchOutcome.FundNotDetected, "m", null, null, null, null, DateTimeOffset.UtcNow);
        store.Items.Add(row);
        var assign = new CodalFetchAssignUseCase(source, store, import, import);

        source.FailDownloadOf["x"] = new CodalSourceException(CodalSourceFailure.Unavailable, "timeout");
        Assert.Equal(CodalAssignFailure.SourceFailed, (await assign.AssignAsync(row.Id, fund.Fund.FundId, "admin", CancellationToken.None)).Failure);
        Assert.Equal(CodalFetchOutcome.FundNotDetected, store.Items[0].Outcome);

        source.FailDownloadOf.Clear();
        var result = await assign.AssignAsync(row.Id, fund.Fund.FundId, "admin", CancellationToken.None);
        Assert.Equal(CodalFetchOutcome.Replaced, result.Item!.Outcome);
        Assert.True(import.Confirms.Single().ReplaceExisting);
    }

    [Fact]
    public async Task Bug127_SingleWorkbookLetters_KeepTheirOldPath()
    {
        Bug127Setup();
        var darya = new CodalFund(Fund("دریا"), null);
        store.Funds.Add(darya);
        source.Letters["دریا"] = [Letter(40, "دریا")];
        source.Attachments[40] = [new CodalAttachment("darya", "گزارش پرتفوي ماهانه صندوق سرمايه گذاري براي دوره ماهانه منتهي به 30 آبان 1405", true)];
        source.Letters["رخش"] = [Letter(41, "رخش")];
        source.Attachments[41] = [new CodalAttachment("rakhsh", "صورت وضعيت پورتفوي صندوق سرمايه گذاري دوره ۱ ماهه منتهي به 1405.08.30", true)];

        await Runner().ExecuteAsync(Run(), CancellationToken.None);

        Assert.Equal(darya.Fund.FundId, store.Items.Single(item => item.AttachmentId == "darya").FundId);
        Assert.Equal("رخش", Assert.Single(import.Confirms, request => request.CodalFund is not null).CodalFund!.Symbol);
        Assert.Equal(["darya", "rakhsh"], source.Downloads.Order(StringComparer.Ordinal).ToArray());
    }
}
