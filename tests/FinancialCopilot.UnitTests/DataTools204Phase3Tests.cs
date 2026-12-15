using System.Text.Json;
using FinancialCopilot.Application.DataTools;
using FinancialCopilot.Application.Scanner;
using FinancialCopilot.Domain.Financial.MarketFilters;

namespace FinancialCopilot.UnitTests;

/// <summary>Feature 204 phase 3 tasks 1–3: expression conditions in the scanner plan, validation, adjusted prices.</summary>
public sealed class DataTools204Phase3Tests
{
    private sealed class Series(params (double? Close, double? Pct, double Volume)[] days) : IInstrumentBarSeries
    {
        public int Length => days.Length;

        public double? Get(BarField field, int offset) => offset >= days.Length ? null : field switch
        {
            BarField.Close or BarField.High or BarField.Low or BarField.Open or BarField.Last or BarField.YesterdayClose => days[offset].Close,
            BarField.ClosePercent => days[offset].Pct,
            BarField.Volume or BarField.Value => days[offset].Volume,
            _ => null
        };
    }

    [Fact]
    public void AdjustedSeries_KeepsAsOfPrices_ScalesOlderOnes_LeavesPercentAndVolume()
    {
        // A 2-for-1 capital increase between offset 2 and offset 1: older prices carry factor 0.5.
        var published = new Series((52, 4, 900), (50, 0, 800), (100, 1, 700));
        var adjusted = AdjustedBarSeries.Create(published, [1m, 1m, 0.5m])!;

        Assert.Equal(52, adjusted.Get(BarField.Close, 0));
        Assert.Equal(50, adjusted.Get(BarField.Close, 1));
        Assert.Equal(50, adjusted.Get(BarField.High, 2));
        Assert.Equal(1, adjusted.Get(BarField.ClosePercent, 2));
        Assert.Equal(700, adjusted.Get(BarField.Volume, 2));
        Assert.Equal(700, adjusted.Get(BarField.Value, 2));
    }

    [Fact]
    public void AdjustedSeries_LaterEventChangesNothing_AndMissingFactorsAreUnknown()
    {
        var published = new Series((52, 4, 900), (50, 0, 800), (100, 1, 700));
        var asBuilt = AdjustedBarSeries.Create(published, [1m, 1m, 0.5m])!;
        // An event after the as-of day multiplies every stored factor by the same number.
        var afterLaterEvent = AdjustedBarSeries.Create(published, [0.8m, 0.8m, 0.4m])!;
        for (var offset = 0; offset < 3; offset++)
            Assert.Equal(asBuilt.Get(BarField.Close, offset)!.Value, afterLaterEvent.Get(BarField.Close, offset)!.Value, 9);

        var gap = AdjustedBarSeries.Create(published, [1m, null, 0.5m])!;
        Assert.Null(gap.Get(BarField.Close, 1));
        Assert.Equal(800, gap.Get(BarField.Volume, 1));

        Assert.Null(AdjustedBarSeries.Create(published, [null, 1m, 0.5m]));
        Assert.Null(AdjustedBarSeries.Create(published, []));
    }

    [Fact]
    public void Validate_StoresCanonicalText_Version_AndScannerDefaults()
    {
        var result = ScannerExpressionConditions.Validate(new ScannerExpressionDraft("volume>2*avg(volume,20)   and close_pct>0"));

        Assert.True(result.Succeeded);
        var condition = result.Condition!;
        Assert.Equal("volume > 2 * avg(volume, 20) and close_pct > 0", condition.Expression);
        Assert.Equal(FilterLanguage.Version, condition.LanguageVersion);
        Assert.Equal("shares", condition.Universe);
        Assert.Null(condition.AsOf);
        Assert.Equal(PriceAdjustmentBasis.Adjusted, condition.PriceBasis);
        Assert.Equal(FilterOrigin.Explicit, condition.Origin);

        var raw = ScannerExpressionConditions.Validate(new ScannerExpressionDraft("close > 1000", "etfs", "1405/09/22", "raw")).Condition!;
        Assert.Equal("etfs", raw.Universe);
        Assert.Equal(new DateOnly(2026, 12, 13), raw.AsOf);
        Assert.Equal(PriceAdjustmentBasis.Raw, raw.PriceBasis);
    }

    [Theory]
    [InlineData("price > 1", null, null, null, "ambiguous_name")]
    [InlineData("close >", null, null, null, null)]
    [InlineData("close > 1", "gold", null, null, "shares")]
    [InlineData("close > 1", null, "yesterday", null, null)]
    [InlineData("close > 1", null, null, "nominal", "adjusted")]
    public void Validate_InvalidInput_BecomesPersianClarification(string expression, string? universe, string? asOf, string? basis, string? candidate)
    {
        var result = ScannerExpressionConditions.Validate(new ScannerExpressionDraft(expression, universe, asOf, basis));

        Assert.False(result.Succeeded);
        var item = result.Clarification!;
        Assert.Equal(expression, item.UserTerminology);
        Assert.Matches("[؀-ۿ]", item.Reason);
        if (candidate is not null)
            Assert.Contains(candidate, item.Candidates);
    }

    [Fact]
    public void Plan_WithoutExpressionConditions_ReadsAsBefore_AndRoundTripsWithOne()
    {
        var options = new JsonSerializerOptions(JsonSerializerDefaults.Web);
        var plan = new ScannerQueryPlan(Guid.NewGuid(), "q", "fa", [], [], false, null, [], [], DateTimeOffset.UnixEpoch, "v1");
        var json = JsonSerializer.Serialize(plan, options);
        using (var document = JsonDocument.Parse(json))
        {
            var old = new Dictionary<string, JsonElement>();
            foreach (var property in document.RootElement.EnumerateObject().Where(property => property.Name != "expressionConditions"))
                old[property.Name] = property.Value.Clone();
            var fromOldJson = JsonSerializer.Deserialize<ScannerQueryPlan>(JsonSerializer.Serialize(old, options), options)!;
            Assert.Null(fromOldJson.ExpressionConditions);
        }

        var condition = ScannerExpressionConditions.Validate(new ScannerExpressionDraft("close_pct > 2")).Condition!;
        var withCondition = plan with { ExpressionConditions = [condition] };
        var back = JsonSerializer.Deserialize<ScannerQueryPlan>(JsonSerializer.Serialize(withCondition, options), options)!;
        Assert.Equal(condition, back.ExpressionConditions!.Single());
    }
}
