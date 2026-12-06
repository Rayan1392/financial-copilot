using FinancialCopilot.Application.Authentication;
using FinancialCopilot.Application.Telegram;
using FinancialCopilot.Billing.Services;

namespace FinancialCopilot.UnitTests;

/// <summary>Change 088 channel-gift-and-credits-reply: gift policy, Persian month key and the `/credits` text.</summary>
public sealed class TelegramChannelGiftAndCreditsText088Tests
{
    private static readonly TehranPersianMonth Azar1405 = new(1405, 9);

    [Theory]
    [InlineData("2026-12-06T08:00:00Z", "1405-09")]
    [InlineData("2026-12-21T20:29:00Z", "1405-09")] // 23:59 Tehran, 30 Azar
    [InlineData("2026-12-21T20:30:00Z", "1405-10")] // 00:00 Tehran, 1 Dey
    [InlineData("2027-03-20T20:29:00Z", "1405-12")] // last minute of Esfand 1405
    [InlineData("2027-03-20T20:30:00Z", "1406-01")] // 1 Farvardin 1406
    public void PersianMonth_UsesTehranMidnight(string utc, string expectedKey) =>
        Assert.Equal(expectedKey, TehranPersianMonth.Containing(DateTimeOffset.Parse(utc)).Key);

    [Fact]
    public void Policy_FirstVerifiedMember_GetsWelcome()
    {
        var decision = TelegramChannelGiftPolicy.Decide(true, [], Azar1405, 10m, 5m);

        Assert.NotNull(decision);
        Assert.Equal(TelegramChannelGiftKind.Welcome, decision.Kind);
        Assert.Equal(10m, decision.Amount);
        Assert.Equal("welcome", decision.PeriodKey);
        Assert.Equal("1405-09", decision.MonthKey);
    }

    [Fact]
    public void Policy_NonMember_GetsNothing() =>
        Assert.Null(TelegramChannelGiftPolicy.Decide(false, [], Azar1405, 10m, 5m));

    [Fact]
    public void Policy_WelcomeMonth_GetsNoMonthly() =>
        Assert.Null(TelegramChannelGiftPolicy.Decide(
            true,
            [new TelegramChannelGiftHistoryItem(TelegramChannelGiftKind.Welcome, "1405-09")],
            Azar1405,
            10m,
            5m));

    [Fact]
    public void Policy_LaterMonth_GetsMonthlyOnce()
    {
        var history = new List<TelegramChannelGiftHistoryItem> { new(TelegramChannelGiftKind.Welcome, "1405-08") };
        var decision = TelegramChannelGiftPolicy.Decide(true, history, Azar1405, 10m, 5m);

        Assert.NotNull(decision);
        Assert.Equal(TelegramChannelGiftKind.Monthly, decision.Kind);
        Assert.Equal(5m, decision.Amount);
        Assert.Equal("1405-09", decision.PeriodKey);

        history.Add(new TelegramChannelGiftHistoryItem(TelegramChannelGiftKind.Monthly, "1405-09"));
        Assert.Null(TelegramChannelGiftPolicy.Decide(true, history, Azar1405, 10m, 5m));
    }

    [Fact]
    public void Policy_ZeroWelcome_StillGivesMonthly()
    {
        var decision = TelegramChannelGiftPolicy.Decide(true, [], Azar1405, 0m, 5m);

        Assert.Equal(TelegramChannelGiftKind.Monthly, decision?.Kind);
    }

    [Fact]
    public void Text_FinitePlan_ShowsPlanExpiryRemainingOfIncluded_AndWelcomeGift()
    {
        var text = TelegramCreditStatusText.Build(Status(
            membership: TelegramChannelMembershipOutcome.Member,
            gift: TelegramChannelGiftGranted.Welcome,
            giftAmount: 10m));

        Assert.Contains("وضعیت اعتبار شما", text);
        Assert.Contains("اشتراک: Pro (تا ۱۴۰۵/۱۰/۱۴)", text);
        Assert.Contains("اعتبار باقی‌مانده: ۱٬۶۰۳ از ۲٬۶۰۰", text);
        Assert.Contains("هدیهٔ عضویت کانال: ۱۰ اعتبار همین حالا به حسابتان اضافه شد", text);
    }

    [Fact]
    public void Text_CreditAboveIncluded_ShowsOnlyRemaining()
    {
        var text = TelegramCreditStatusText.Build(Status(available: 3000m));

        Assert.Contains("اعتبار باقی‌مانده: ۳٬۰۰۰", text);
        Assert.DoesNotContain(" از ", text.Split('\n').Single(line => line.StartsWith("اعتبار", StringComparison.Ordinal)));
    }

    [Fact]
    public void Text_Unlimited_NoPlan_ShowsUnlimitedAndFree()
    {
        Assert.Contains("اعتبار: نامحدود", TelegramCreditStatusText.Build(Status(unlimited: true)));
        Assert.Contains("اشتراک: رایگان", TelegramCreditStatusText.Build(Status(planName: null, expires: null)));
    }

    [Fact]
    public void Text_MemberWithGiftThisMonth_SaysReceived_AndHasNoNextStep()
    {
        var status = Status(membership: TelegramChannelMembershipOutcome.Member, receivedThisMonth: true);
        var text = TelegramCreditStatusText.Build(status);

        Assert.Contains("هدیهٔ این ماه دریافت شده است", text);
        Assert.False(TelegramCreditStatusText.OffersMembershipRecheck(status));
        Assert.Equal(4, text.Split('\n', StringSplitOptions.RemoveEmptyEntries).Length);
    }

    [Theory]
    [InlineData(TelegramChannelMembershipOutcome.NotLinked, "تلگرام را به حساب ساپیو وصل کنید", false)]
    [InlineData(TelegramChannelMembershipOutcome.NotMember, "https://t.me/sapioai_ir", true)]
    [InlineData(TelegramChannelMembershipOutcome.Unknown, "الان قابل بررسی نیست", true)]
    public void Text_NextStep_IsPlainPersian(TelegramChannelMembershipOutcome membership, string expected, bool offersRecheck)
    {
        var status = Status(membership: membership);
        var text = TelegramCreditStatusText.Build(status);

        Assert.Contains(expected, text);
        Assert.Equal(offersRecheck, TelegramCreditStatusText.OffersMembershipRecheck(status));
        if (membership == TelegramChannelMembershipOutcome.NotMember)
        {
            Assert.Contains("۱۰ اعتبار هدیه و هر ماه ۵ اعتبار", text);
        }
    }

    [Fact]
    public void Text_NoCreditLeft_PointsToPlans()
    {
        var text = TelegramCreditStatusText.Build(Status(available: 0m, membership: TelegramChannelMembershipOutcome.NoChannel));

        Assert.Contains("اعتبار شما تمام شده است. برای خرید اشتراک /plans را بزنید.", text);
    }

    [Fact]
    public void Text_NeverShowsEnumOrStatusNames()
    {
        var forbidden = Enum.GetNames<TelegramChannelMembershipOutcome>()
            .Concat(Enum.GetNames<TelegramChannelGiftGranted>())
            .Concat(["UnknownProviderFailure", "VerifyMembership", "JoinRequiredChannel", "UsePaidEntitlement", "LinkTelegramAccount", "Ready"]);
        foreach (var membership in Enum.GetValues<TelegramChannelMembershipOutcome>())
        {
            foreach (var gift in Enum.GetValues<TelegramChannelGiftGranted>())
            {
                foreach (var available in new[] { 0m, 12m })
                {
                    var text = TelegramCreditStatusText.Build(Status(membership: membership, gift: gift, giftAmount: 5m, available: available, planName: "Pro"));
                    foreach (var name in forbidden)
                    {
                        Assert.DoesNotContain(name, text, StringComparison.Ordinal);
                    }
                }
            }
        }
    }

    private static TelegramCreditStatusView Status(
        TelegramChannelMembershipOutcome membership = TelegramChannelMembershipOutcome.Member,
        TelegramChannelGiftGranted gift = TelegramChannelGiftGranted.None,
        decimal giftAmount = 0m,
        bool receivedThisMonth = false,
        decimal available = 1603m,
        bool unlimited = false,
        string? planName = "Pro",
        DateTimeOffset? expires = null) =>
        new(
            planName,
            planName is null ? null : expires ?? DateTimeOffset.Parse("2027-01-04T12:00:00Z"),
            unlimited,
            planName is null ? null : 2600m,
            available,
            membership,
            "https://t.me/sapioai_ir",
            gift,
            giftAmount,
            receivedThisMonth,
            10m,
            5m);
}
