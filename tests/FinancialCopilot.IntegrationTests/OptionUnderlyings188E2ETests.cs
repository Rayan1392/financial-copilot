using System.Net;
using System.Text.Json;
using FinancialCopilot.Application.FinancialData.Options;
using Microsoft.Extensions.DependencyInjection;

namespace FinancialCopilot.IntegrationTests;

/// <summary>
/// Feature 188 part A: <c>GET /api/v1/market/options/underlyings</c> stays as it is (AC-A03), and <c>detail=true</c>
/// gives one row per underlying with its stored counts (AC-A01). The seed is Feature 168's: شاراک with three calls and
/// one put, the put with an ask in a current book.
/// </summary>
public sealed class OptionUnderlyings188E2ETests : IClassFixture<OptionAnswersApiFactory>
{
    private readonly OptionAnswersApiFactory _factory;

    public OptionUnderlyings188E2ETests(OptionAnswersApiFactory factory)
    {
        _factory = factory;
        _factory.EnsureOptionsSeeded();
    }

    [Fact]
    public async Task ThePlainList_IsTheSymbolArray_ByteForByte()
    {
        var (status, body) = await GetRawAsync("/api/v1/market/options/underlyings");

        Assert.Equal(HttpStatusCode.OK, status);
        using var scope = _factory.Services.CreateScope();
        var symbols = await scope.ServiceProvider.GetRequiredService<IOptionMarketSnapshotReader>()
            .ListUnderlyingSymbolsAsync(CancellationToken.None);
        // Today's response: a JSON array of the symbols as stored, unescaped, nothing else.
        Assert.Equal("[" + string.Join(",", symbols.Select(symbol => "\"" + symbol + "\"")) + "]", body);
        Assert.Contains("شاراک", symbols);
    }

    [Fact]
    public async Task TheDetail_HasOneRowPerUnderlying_WithTheStoredCounts()
    {
        var (status, body) = await GetRawAsync("/api/v1/market/options/underlyings?detail=true");

        Assert.Equal(HttpStatusCode.OK, status);
        var root = JsonDocument.Parse(body).RootElement;
        var rows = root.GetProperty("rows").EnumerateArray().ToArray();
        var row = Assert.Single(rows, item => item.GetProperty("symbol").GetString() == "شاراک");
        Assert.Equal(3, row.GetProperty("activeCalls").GetInt32());
        Assert.Equal(1, row.GetProperty("activePuts").GetInt32());
        Assert.Equal(100, row.GetProperty("putOpenInterest").GetInt64());
        Assert.Equal(1, row.GetProperty("putsWithAsk").GetInt32());
        Assert.Equal("Share", row.GetProperty("underlyingClass").GetString());
        // Change hedge-input-form: the price the hedge form estimates a share count from.
        Assert.True(row.GetProperty("lastPrice").GetDecimal() > 0);
        Assert.False(string.IsNullOrEmpty(row.GetProperty("priceDate").GetString()));
        Assert.True(row.GetProperty("nearestExpiry").GetString()!.CompareTo(row.GetProperty("farthestExpiry").GetString()) < 0);
        Assert.Equal(rows.Length, root.GetProperty("totalUnderlyings").GetInt32());
    }

    private async Task<(HttpStatusCode Status, string Body)> GetRawAsync(string path)
    {
        using var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Add("X-Api-Key", AuthenticationApiFactory.ApiKey);
        using var response = await client.GetAsync(path, CancellationToken.None);
        return (response.StatusCode, await response.Content.ReadAsStringAsync(CancellationToken.None));
    }
}
