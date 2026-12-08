using FinancialCopilot.Application.FinancialData.FundPortfolio.CodalFetch;
using FinancialCopilot.Application.FinancialData.FundPortfolio.MonthlyImport;
using FinancialCopilot.Infrastructure.Financial.FundPortfolio.Codal;

namespace FinancialCopilot.UnitTests;

/// <summary>
/// BUG-127: sub-funds of umbrella letters. Fixtures are the real Codal letters downloaded 2026-12-08
/// (Fixtures/FundPortfolio/codal-bug127, manifest.csv with the attachment descriptions exactly as Codal wrote them);
/// catalog names are the production TSETMC names read the same day.
/// </summary>
public sealed class CodalSubFundDetection127Tests
{
    private static readonly string FixtureFolder = Path.Combine(AppContext.BaseDirectory, "Fixtures", "FundPortfolio", "codal-bug127");

    internal sealed record ManifestRow(string CodalSymbol, long TracingNo, string Title, string Published, bool IsCorrection,
        string AttachmentId, string Description, string FileName);

    internal static IReadOnlyList<ManifestRow> Manifest() =>
        File.ReadAllLines(Path.Combine(FixtureFolder, "manifest.csv")).Skip(1).Where(line => line.Length > 0)
            .Select(line => line.Split(','))
            .Select(cells => new ManifestRow(cells[0].TrimStart('﻿'), long.Parse(cells[1]), cells[2], cells[3], bool.Parse(cells[4]), cells[5], cells[6], cells[7]))
            .ToArray();

    internal static byte[] Workbook(string fileName) => File.ReadAllBytes(Path.Combine(FixtureFolder, fileName));

    private static FundInstrumentRef Unit(string symbol, string name) => new(Guid.NewGuid(), symbol, name, "IRT" + Math.Abs(symbol.GetHashCode()));

    /// <summary>Production catalog names (2026-12-08), with lookalikes that must not be candidates.</summary>
    internal static List<FundInstrumentRef> CatalogUnits() =>
    [
        Unit("رسانا", "صندوق س. بخشي گستره فيروزه1"), Unit("رسانا2", "صندوق س. بخشي گستره فيروزه1"),
        Unit("چتر", "صندوق س.بخشي گستره فيروزه2"), Unit("نمك", "صندوق س.بخشي گستره فيروزه3"),
        Unit("نمك4", "صندوق س.بخشي گستره فيروزه3"), Unit("مسگون", "صندوق س. بخشي گستره فيروزه4"),
        Unit("پتروصبا", "صندوق س صنايع انديشه صبا1-بخشي"), Unit("بنكر", "صندوق س صنايع انديشه صبا2-بخشي"),
        Unit("زرفام", "صندوق س.كالاي آشنا"), Unit("سيگلو", "صندوق س.كالاي آشناي1"),
        Unit("رزگلد", "صندوق س. كالاي آرمان آتي"), Unit("نقراتي", "صندوق س.كالاي آرمان آتي1"),
        Unit("آكورد", "صندوق س. آرمان آتي كوثر-د"), Unit("آتيمس", "صندوق س.آرمان آتيه درخشان مس-س"),
        Unit("تابش", "صندوق س.كالاي تابان تمدن"), Unit("نقرفام", "صندوق س.كالاي تابان تمدن1"),
        Unit("فارما كيان", "صندوق س. بخشي كيان1"), Unit("يوتيليتي", "صندوق س. بخشي كيان2"), Unit("سيمان", "صندوق س.بخشي كيان3"),
        Unit("گوهر", "صندوق س.كالاي كيان"), Unit("كيان", "صندوق س. با درآمد ثابت كيان"),
        Unit("ليان", "صندوق س.كالاي ديباي معيار"), Unit("سيان", "صندوق س. كالاي ديباي معيار1"),
        Unit("طلا", "صندوق س. كالاي پارسيان"), Unit("بلد", "صندوق درآمد ثابت برليان شهر")
    ];

    internal static CodalPortfolioLetter Letter(ManifestRow row) =>
        new(row.TracingNo, row.CodalSymbol, row.CodalSymbol, row.Title, "1405/08/30", row.IsCorrection, row.Published, null, "https://www.codal.ir/l");

    private static IReadOnlyList<CodalCandidate> CandidatesOf(string codalSymbol, IReadOnlyList<CodalFund>? funds = null)
    {
        var row = Manifest().First(item => item.CodalSymbol == codalSymbol);
        return CodalUmbrella.Candidates(Letter(row), funds ?? [], CatalogUnits());
    }

    private static string[] Symbols(IReadOnlyList<CodalCandidate> candidates) =>
        candidates.Select(candidate => candidate.Symbol).Order(StringComparer.Ordinal).ToArray();

    // ---- Normalization ----

    [Theory]
    [InlineData("سيگلو", "سیگلو")]
    [InlineData("نمك", "نمک")]
    [InlineData("فارما‌کیان", "فارماکیان")]
    [InlineData("‏‫پتروصـبا‬", "پتروصبا")]
    [InlineData("  یوتیلیتی‎  ", "یوتیلیتی")]
    public void Key_ReadsArabicLettersZwnjDirectionMarksTatweelAndSpacesAlike(string raw, string key) =>
        Assert.Equal(key, CodalSubFundText.Key(raw));

    // ---- Candidates ----

    [Theory]
    [InlineData("رسانا", "رسانا,مسگون,نمک,چتر")]
    [InlineData("پتروصبا", "بنکر,پتروصبا")]
    [InlineData("زرفام", "زرفام,سیگلو")]
    [InlineData("رزگلد", "رزگلد,نقراتی")]
    [InlineData("کالایی تابان تمدن", "تابش,نقرفام")]
    [InlineData("فارما کیان", "سیمان,فارما کیان,یوتیلیتی")]
    [InlineData("لیان", "سیان,لیان")]
    public void Candidates_AreTheUnitsOfTheSameUmbrella_WithoutOtherClassesOrLookalikes(string codalSymbol, string expected) =>
        Assert.Equal(expected.Split(',').Order(StringComparer.Ordinal).ToArray(), Symbols(CandidatesOf(codalSymbol)));

    [Fact]
    public void Candidates_IncludeRegisteredFundsUnderTheLetterSymbol_AndTheirAliases()
    {
        var fund = new CodalFund(new FundIdentity(Guid.NewGuid(), "x", null, "سورنافود", null, ["فود سورنا"]), "رویین");
        var letter = new CodalPortfolioLetter(1, "رویین", "بخشی صنایع سورنا", "t", "1405/08/30", false, "1405/09/04 10:00:00", null, null);

        var symbols = CodalUmbrella.Candidates(letter, [fund], CatalogUnits()).Select(candidate => candidate.Symbol).ToArray();

        Assert.Contains("سورنافود", symbols);
        Assert.Contains("فود سورنا", symbols);
    }

    // ---- Description (الف, ب, ج) ----

    [Theory]
    [InlineData("rasana-1.xlsx", "رسانا")]
    [InlineData("rasana-2.xlsx", "چتر")]
    [InlineData("rasana-3.xlsx", "نمک")]
    [InlineData("rasana-4.xlsx", "مسگون")]
    [InlineData("petrosaba-1.xlsx", "پتروصبا")]
    [InlineData("petrosaba-2.xlsx", "بنکر")]
    [InlineData("zarfam-1.xlsx", "زرفام")]
    [InlineData("zarfam-2.xlsx", "سیگلو")]
    [InlineData("pharma-kian-1.xlsx", "سیمان")]
    [InlineData("pharma-kian-2.xlsx", "فارما کیان")]
    [InlineData("pharma-kian-3.xlsx", "یوتیلیتی")]
    [InlineData("lian-1.xlsx", "سیان")]
    [InlineData("lian-2.xlsx", "لیان")]
    public void Description_OfTheRealLetters_NamesTheSubFund(string fileName, string symbol)
    {
        var row = Manifest().Single(item => item.FileName == fileName);
        Assert.Equal(symbol, CodalDescriptionSymbol.Find(row.Description, CandidatesOf(row.CodalSymbol)));
    }

    [Theory]
    [InlineData("rozgold-1.xlsx")]
    [InlineData("rozgold-2.xlsx")]
    [InlineData("taban-tamadon-1.xlsx")]
    [InlineData("taban-tamadon-2.xlsx")]
    public void Description_WithoutASymbol_NamesNothing(string fileName)
    {
        var row = Manifest().Single(item => item.FileName == fileName);
        Assert.Null(CodalDescriptionSymbol.Find(row.Description, CandidatesOf(row.CodalSymbol)));
    }

    [Theory]
    [InlineData("صورت وضعيت پرتفوي ماهانه منتهي به 1405/08/30 ـ بنکر", "بنکر")]
    [InlineData("صورت وضعيت پرتفوي ماهانه منتهي به 1405/08/30 – بنکر", "بنکر")]
    [InlineData("صورت وضعيت پرتفوي ماهانه منتهي به 1405/08/30 - اصلاحیه", null)]
    [InlineData("گزارش پرتفوي (نماد‌مسگون) منتهي به 1405.08.30", "مسگون")]
    public void Description_DashAndSymbolWordForms(string description, string? symbol) =>
        Assert.Equal(symbol, CodalDescriptionSymbol.Find(description, CandidatesOf(description.Contains("بنکر") ? "پتروصبا" : "رسانا")));

    // ---- Negatives: whole words only ----

    [Theory]
    [InlineData("صورت وضعيت پرتفوي صندوق ليان منتهي به 1405.08.30", "سیان", "لیان")]
    [InlineData("صورت وضعيت پرتفوي صندوق سيان منتهي به 1405.08.30", "لیان", "سیان")]
    [InlineData("صورت وضعيت پرتفوي صندوق ثروتم منتهي به 1405/08/30", "ثروت", "ثروتم")]
    [InlineData("صورت وضعيت پرتفوي صندوق ثروت منتهي به 1405/08/30", "ثروتم", "ثروت")]
    public void WholeWord_NeverMatchesAPartOfAnotherSymbol(string description, string wrong, string right)
    {
        var onlyWrong = new[] { new CodalCandidate(wrong) };
        Assert.Null(CodalDescriptionSymbol.Find(description, onlyWrong));
        Assert.Equal(right, CodalDescriptionSymbol.Find(description, [new CodalCandidate(wrong), new CodalCandidate(right)]));
        Assert.Empty(CodalWorkbookSymbols.Find([$"صندوق کالایی ({right})", $"نماد {right}"], onlyWrong));
    }

    [Fact]
    public void WholeWord_WithTwoDifferentCandidates_NamesNothing() =>
        Assert.Null(CodalDescriptionSymbol.Find("پرتفوی لیان و سیان", [new CodalCandidate("لیان"), new CodalCandidate("سیان")]));

    // ---- File text (د) ----

    [Theory]
    [InlineData("rozgold-1.xlsx", "نقراتی")]
    [InlineData("rozgold-2.xlsx", "رزگلد")]
    [InlineData("taban-tamadon-1.xlsx", "تابش")]
    [InlineData("taban-tamadon-2.xlsx", "نقرفام")]
    [InlineData("pharma-kian-1.xlsx", "سیمان")]
    [InlineData("pharma-kian-3.xlsx", "یوتیلیتی")]
    [InlineData("lian-1.xlsx", "سیان")]
    [InlineData("lian-2.xlsx", "لیان")]
    [InlineData("zarfam-2.xlsx", "سیگلو")]
    public void WorkbookText_OfTheRealFiles_NamesOnlyItsOwnSubFund(string fileName, string symbol)
    {
        var row = Manifest().Single(item => item.FileName == fileName);
        var texts = new WorkbookTextReader().ReadTexts(Workbook(fileName), CodalFetchRunner.MaxWorkbookTexts);

        Assert.Equal([symbol], CodalWorkbookSymbols.Find(texts, CandidatesOf(row.CodalSymbol)).ToArray());
    }

    [Fact]
    public void WorkbookText_OfMasgoon_AlsoNamesNamak_SoTheDescriptionDecides()
    {
        var texts = new WorkbookTextReader().ReadTexts(Workbook("rasana-4.xlsx"), CodalFetchRunner.MaxWorkbookTexts);
        Assert.Equal(["مسگون", "نمک"], CodalWorkbookSymbols.Find(texts, CandidatesOf("رسانا")).Order(StringComparer.Ordinal).ToArray());
    }

    [Fact]
    public void WorkbookText_OfANonWorkbook_IsEmpty() =>
        Assert.Empty(new WorkbookTextReader().ReadTexts("not a workbook"u8.ToArray(), 100));

    // ---- One file, one symbol ----

    private static IReadOnlySet<string> Set(params string[] symbols) => symbols.ToHashSet(StringComparer.Ordinal);

    [Fact]
    public void Assignment_EliminatesASymbolFoundInTwoFiles()
    {
        var result = CodalLetterAssignment.Assign(
            [new("a", 1, null, Set("رزگلد")), new("b", 2, null, Set("رزگلد", "نقراتی"))], new HashSet<string>());

        Assert.Equal("رزگلد", result.Single(item => item.AttachmentId == "a").Symbol);
        Assert.Equal("نقراتی", result.Single(item => item.AttachmentId == "b").Symbol);
    }

    [Fact]
    public void Assignment_TwoFilesWithTheSameSymbol_StayForReviewWithAnExactMessage()
    {
        var result = CodalLetterAssignment.Assign(
            [new("a", 1, "فارما کیان", null), new("b", 2, null, Set("سیمان")), new("c", 3, null, Set("سیمان"))], new HashSet<string>());

        Assert.Equal("فارما کیان", result[0].Symbol);
        Assert.Null(result[1].Symbol);
        Assert.Null(result[2].Symbol);
        Assert.Equal("۳ پیوست؛ نمادهای یافت‌شده: فارما کیان (پیوست ۱)؛ نامشخص: پیوست ۲، پیوست ۳؛ نماد «سیمان» در ۲ پیوست پیدا شد", result[1].ReviewMessage);
    }

    [Fact]
    public void Assignment_SameDescriptionSymbolTwice_GoesByTheFileText()
    {
        var result = CodalLetterAssignment.Assign(
            [new("a", 1, "رزگلد", Set("رزگلد")), new("b", 2, "رزگلد", Set("نقراتی"))], new HashSet<string>());

        Assert.Equal(new[] { "رزگلد", "نقراتی" }, result.Select(item => item.Symbol!).ToArray());
    }

    [Fact]
    public void Assignment_DoesNotGiveASymbolAnEarlierRunAlreadySettled()
    {
        var result = CodalLetterAssignment.Assign([new("b", 2, null, Set("رزگلد"))], Set(CodalSubFundText.Key("رزگلد")));

        Assert.Null(result[0].Symbol);
        Assert.Equal("۱ پیوست؛ نامشخص: پیوست ۲", result[0].ReviewMessage);
    }
}
