using System.Buffers.Binary;
using FinancialCopilot.Application.AI.Orchestration;
using FinancialCopilot.Application.FinancialData.Shareholders.Answers;
using FinancialCopilot.Application.Telegram;
using FinancialCopilot.Infrastructure.Authentication;
using Microsoft.Extensions.Logging.Abstractions;

namespace FinancialCopilot.UnitTests;

/// <summary>Feature 191 change «answer-card-images»: seven answer cards go to Telegram as the web share picture.</summary>
public sealed class TelegramAnswerCardImage191Tests
{
    private const string TextAnswer = "متن پاسخ کارت";

    public static TheoryData<string> Kinds() =>
    [
        nameof(AnswerPictureKind.FundPortfolio),
        nameof(AnswerPictureKind.FundHolders),
        nameof(AnswerPictureKind.MajorShareholders),
        nameof(AnswerPictureKind.ShareholderHoldings),
        nameof(AnswerPictureKind.GreenValueBuyers),
        nameof(AnswerPictureKind.GreenValuationRanking),
        nameof(AnswerPictureKind.FundCategoryList)
    ];

    [Theory]
    [MemberData(nameof(Kinds))]
    public async Task Each_card_is_one_photo_with_a_short_caption(string kind)
    {
        var images = new FakeImages();
        var response = await Response(Enum.Parse<AnswerPictureKind>(kind));

        var message = Assert.Single(Renderer(images).Render(response, "fa-IR"));

        Assert.Equal(Enum.Parse<AnswerPictureKind>(kind), images.Picture?.Kind);
        Assert.NotNull(message.Media);
        Assert.StartsWith("📊 ", message.Text);
        Assert.DoesNotContain(TextAnswer, message.Text);
        Assert.True(message.Text.Length <= 1024);
    }

    [Theory]
    [MemberData(nameof(Kinds))]
    public async Task Picture_failure_sends_the_current_text(string kind)
    {
        var messages = Renderer(new FakeImages(fail: true)).Render(await Response(Enum.Parse<AnswerPictureKind>(kind)), "fa-IR");

        Assert.All(messages, message => Assert.Null(message.Media));
        Assert.Contains(TextAnswer, string.Concat(messages.Select(message => message.Text)));
    }

    [Fact]
    public async Task Captions_carry_the_title_and_date()
    {
        string Caption(AiQueryResponse response) => TelegramAnswerPictureCaption.Compose(AnswerPicture.Select(response)!);

        Assert.StartsWith("📊 سهامداران عمدهٔ فولاد\nتاریخ: ۱۴۰۵/", Caption(await Response(AnswerPictureKind.MajorShareholders)));
        Assert.StartsWith("📊 صندوق‌های ", Caption(await Response(AnswerPictureKind.FundCategoryList)));
        Assert.Contains("\nقیمت‌ها: ", Caption(await Response(AnswerPictureKind.FundCategoryList)));
        Assert.StartsWith("📊 سهام سه‌سبز امروز\nارزش‌گذاری: ", Caption(await Response(AnswerPictureKind.GreenValuationRanking)));
        Assert.StartsWith("📊 صندوق‌های خریدار سهام سه‌سبز", Caption(await Response(AnswerPictureKind.GreenValueBuyers)));
    }

    [Fact]
    public void Holder_search_with_more_matches_says_how_many()
    {
        var card = ShareholderHoldings182Tests.SampleCard();
        var more = card with { MoreHolders = 2 };
        var others = more.Holders.Count - 1 + 2;

        var caption = TelegramAnswerPictureCaption.Compose(new AnswerPicture(AnswerPictureKind.ShareholderHoldings, more, "x"));

        Assert.StartsWith($"📊 سهم‌های {card.Holders[0].Name}\nتاریخ: ", caption);
        Assert.EndsWith($"{(char)('۰' + others)} سهامدار دیگر هم با این نام پیدا شد.", caption);
    }

    [Fact]
    public void Cards_without_rows_are_not_drawn()
    {
        var holdings = ShareholderHoldings182Tests.SampleCard();
        var empty = holdings with { Holders = holdings.Holders.Select(holder => holder with { Rows = [] }).ToArray() };
        var list = FundCategories187Tests.SampleCard() with { Rows = [] };

        Assert.Null(AnswerPicture.Select(Response(shareholderHoldings: empty)));
        Assert.Null(AnswerPicture.Select(Response(fundCategoryList: list)));
    }

    [Fact]
    public void Card_request_uses_the_web_card_name()
    {
        var picture = new AnswerPicture(AnswerPictureKind.GreenValuationRanking, GreenValuationRanking190Tests.SampleCard(), "x");

        var json = System.Text.Json.JsonSerializer.Serialize(TelegramFinancialStatementImageRenderer.BuildAnswerPictureRequest(picture));

        Assert.StartsWith("{\"kind\":\"greenValuationRanking\",\"card\":{", json);
    }

    /// <summary>
    /// Opt-in browser check (see the gauge tests): each C# card, serialized as the API serializes it, must pass the
    /// web's parser and draw with the web's card. TELEGRAM_STATEMENT_IMAGE_OUTPUT keeps the PNGs for a visual review.
    /// </summary>
    [Fact]
    public async Task Real_bundle_draws_each_card_when_configured()
    {
        var bundle = Environment.GetEnvironmentVariable("TELEGRAM_STATEMENT_IMAGE_BUNDLE");
        if (string.IsNullOrWhiteSpace(bundle)) return;
        var renderer = new TelegramFinancialStatementImageRenderer(Microsoft.Extensions.Options.Options.Create(
            new TelegramStatementImageOptions { BundleDirectory = bundle }));
        var output = Environment.GetEnvironmentVariable("TELEGRAM_STATEMENT_IMAGE_OUTPUT");

        foreach (var kind in Enum.GetValues<AnswerPictureKind>().Where(kind => kind != AnswerPictureKind.ValuationGauges))
        {
            var picture = AnswerPicture.Select(await Response(kind))!;
            var media = renderer.Render(picture);
            var bytes = Convert.FromBase64String(media.ContentBase64);
            Assert.Equal("photo", media.Kind);
            Assert.Equal(1120, BinaryPrimitives.ReadInt32BigEndian(bytes.AsSpan(16, 4)));
            if (!string.IsNullOrWhiteSpace(output))
                File.WriteAllBytes(Path.Combine(output, $"card-{kind}.png"), bytes);
        }
    }

    private static async Task<AiQueryResponse> Response(AnswerPictureKind kind) => kind switch
    {
        AnswerPictureKind.FundPortfolio => Response(fundPortfolio: FundPortfolioCard179Tests.SampleCard()),
        AnswerPictureKind.FundHolders => Response(fundHolders: FundHolders180Tests.SampleCard()),
        AnswerPictureKind.MajorShareholders => Response(majorShareholders: await MajorShareholders182Tests.SampleCard()),
        AnswerPictureKind.ShareholderHoldings => Response(shareholderHoldings: ShareholderHoldings182Tests.SampleCard()),
        AnswerPictureKind.GreenValueBuyers => Response(greenValueBuyers: GreenValueBuyers184Tests.SampleCard()),
        AnswerPictureKind.GreenValuationRanking => Response(greenRanking: GreenValuationRanking190Tests.SampleCard()),
        AnswerPictureKind.FundCategoryList => Response(fundCategoryList: FundCategories187Tests.SampleCard()),
        _ => throw new ArgumentOutOfRangeException(nameof(kind))
    };

    private static AiQueryResponse Response(
        FinancialCopilot.Application.FinancialData.FundPortfolio.MonthlyImport.FundPortfolioCard? fundPortfolio = null,
        FinancialCopilot.Application.FinancialData.FundPortfolio.Holders.FundHoldersCard? fundHolders = null,
        MajorShareholdersCard? majorShareholders = null,
        ShareholderHoldingsCard? shareholderHoldings = null,
        FinancialCopilot.Application.FinancialData.GreenValueBuyers.GreenValueBuyersCard? greenValueBuyers = null,
        FinancialCopilot.Application.FinancialData.GreenValuationRanking.GreenValuationRankingCard? greenRanking = null,
        FinancialCopilot.Application.FinancialData.FundCatalog.FundCategoryListCard? fundCategoryList = null) =>
        new(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), DetectedIntent.SymbolLookup,
            null, null, null, null, null, TextAnswer, false, null, null,
            FundPortfolioCard: fundPortfolio,
            FundHoldersCard: fundHolders,
            MajorShareholdersCard: majorShareholders,
            ShareholderHoldingsCard: shareholderHoldings,
            GreenValueBuyersCard: greenValueBuyers,
            FundCategoryListCard: fundCategoryList,
            GreenValuationRankingCard: greenRanking);

    private static TelegramAssistantResponseRenderer Renderer(FakeImages images) =>
        new(new TelegramMonthlyTrendChartRenderer(), NullLogger<TelegramAssistantResponseRenderer>.Instance,
            answerPictureRenderer: images);

    private sealed class FakeImages(bool fail = false) : ITelegramAnswerPictureRenderer
    {
        public AnswerPicture? Picture { get; private set; }

        public TelegramAssistantMediaAttachment Render(AnswerPicture picture)
        {
            Picture = picture;
            if (fail) throw new TimeoutException("Answer picture browser renderer is busy.");
            return new TelegramAssistantMediaAttachment("photo", "image/png", "x.png", "AA==", "hash", "v");
        }
    }
}
