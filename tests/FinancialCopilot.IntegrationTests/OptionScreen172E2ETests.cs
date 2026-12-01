using FinancialCopilot.Application.FinancialData.Options.Analytics;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;

namespace FinancialCopilot.IntegrationTests;

/// <summary>
/// Feature 172 end to end on the V2 path: the sample questions of the options guide reach the option screen while its
/// switch is on, never the stock scanner. No provider or model call is made on this path.
/// </summary>
public sealed class OptionScreen172E2ETests : IClassFixture<OptionScreenApiFactory>
{
    private readonly OptionScreenApiFactory _factory;

    public OptionScreen172E2ETests(OptionScreenApiFactory factory)
    {
        _factory = factory;
        factory.EnsureAnalyticsSeeded();
        factory.ResetRecorders();
    }

    [Theory]
    [InlineData("اختیار خریدهای شاراک با اسپرد کمتر از ۵٪")]
    [InlineData("اختیار خریدهای شاراک با اسپرد کمتر از ۵٪ و دلتای بالای ۰٫۵")]
    [InlineData("اختیارهای شاراک به ترتیب اهرم")]
    public async Task AGuideQuestion_ReachesTheOptionScreen(string question)
    {
        var root = await ValuationGaugeChat.AskAsync(_factory, question);

        Assert.Equal("option_screen", root.GetProperty("semanticCapabilityCode").GetString());
        Assert.DoesNotContain("metric terms", ValuationGaugeChat.Text(root), StringComparison.Ordinal);
    }

    [Fact]
    public async Task AfterASnapshot_TheScreenAnswersWithContracts()
    {
        using (var scope = _factory.Services.CreateScope())
        {
            var result = await scope.ServiceProvider.GetRequiredService<IOptionDailyAnalyticsSnapshotUseCase>()
                .ExecuteAsync(null, CancellationToken.None);
            Assert.Empty(result.Failures);
            Assert.True(result.Contracts > 0);
        }

        var root = await ValuationGaugeChat.AskAsync(_factory, "اختیارهای شاراک به ترتیب اهرم");

        Assert.Equal("option_screen", root.GetProperty("semanticCapabilityCode").GetString());
        var analytics = root.GetProperty("optionAnalytics");
        Assert.Equal("Screen", analytics.GetProperty("kind").GetString());
        Assert.NotEqual(0, analytics.GetProperty("screen").GetProperty("rows").GetArrayLength());
    }
}

public sealed class OptionScreenApiFactory : OptionAnalyticsApiFactory
{
    protected override bool ScenarioEnabled => true;

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        base.ConfigureWebHost(builder);
        builder.UseSetting("OptionAnalytics:ScreenEnabled", "true");
    }
}
