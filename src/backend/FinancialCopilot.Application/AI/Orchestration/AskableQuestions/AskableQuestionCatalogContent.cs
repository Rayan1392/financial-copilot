namespace FinancialCopilot.Application.AI.Orchestration;

/// <summary>
/// The content of the askable question catalog (Feature 183, OQ-348). A new answer type is announced by adding one
/// question here, with its release date; nothing else lists questions.
/// </summary>
public static class AskableQuestionCatalogContent
{
    private const string Slot = AskableQuestionRules.SlotToken;

    public static IReadOnlyList<AskableTopic> Topics { get; } =
    [
        // Not every fund's portfolio is imported yet (owner, 2026-12-05): drop the note once they all are.
        new("funds", "صندوق‌ها", 1,
            experimentalNote: "پرتفوی همه‌ی صندوق‌ها هنوز وارد ساپیو نشده و پاسخ‌ها ممکن است کامل نباشند."),
        // Change «hedge-beta-launch» (owner, 2026-12-08): the hedge is new and experimental; it follows only the hedge
        // switch, not the option starter card. Drop the note once the owner calls the hedge finished.
        new("hedge", "پوشش ریسک", 2,
            experimentalNote: "موتور پوشش ریسک تازه است؛ ارقام برای روز سررسید است و پیش از خرید، دفتر سفارش را ببینید."),
        new("shareholders", "سهامداران", 3),
        new("valuation", "ارزش‌گذاری", 4),
        new("statements", "صورت‌های مالی", 5),
        new("production-sales", "تولید و فروش", 6),
        new("options", "اختیار معامله", 7),
        // Feature 199 phase 1 launch: listed while the technical switches are on (availability hides each question otherwise).
        new("technical", "تحلیل تکنیکال", 8)
    ];

    public static IReadOnlyList<AskableQuestion> Questions { get; } =
    [
        // Feature 180, released in v1.50.0.
        new("fund-holders", "funds", FundHoldersCapability.Code, $"کدام صندوق‌ها {Slot} دارند؟",
            slot: AskableQuestionSlot.Symbol, example: "فولاد", v2Only: true, addedOn: new DateOnly(2026, 12, 3)),
        new("fund-entered", "funds", FundHoldersCapability.Code, $"کدام صندوق‌ها وارد {Slot} شدند؟",
            slot: AskableQuestionSlot.Symbol, example: "فملی", v2Only: true, addedOn: new DateOnly(2026, 12, 3)),
        new("fund-exited", "funds", FundHoldersCapability.Code, $"کدام صندوق‌ها از {Slot} خارج شدند؟",
            slot: AskableQuestionSlot.Symbol, example: "فملی", v2Only: true, addedOn: new DateOnly(2026, 12, 3)),
        // Feature 184 slice 1. The catalog shows it only while the switch GreenValueBuyers:FundsEnabled is on.
        new("green-value-fund-buyers", "funds", GreenValueFundBuyersCapability.Code, "کدام صندوق‌ها سهام سه‌سبز خریدند؟",
            "کدام صندوق‌ها در آخرین ماه سهامی خریدند که هر سه عقربه‌اش سبز است؟", detail: "P/E · P/S · قیمت تعادلی",
            v2Only: true, addedOn: new DateOnly(2026, 12, 5)),
        // Feature 187. Shown only while the switch FundCategories:ChatEnabled is on.
        new("fund-category-fixed-income", "funds", FundCategoryListCapability.Code, "فهرست صندوق‌های درآمد ثابت",
            v2Only: true, addedOn: new DateOnly(2026, 12, 6)),
        new("fund-category-leveraged", "funds", FundCategoryListCapability.Code, "فهرست صندوق‌های اهرمی",
            v2Only: true, addedOn: new DateOnly(2026, 12, 6)),
        // Feature 209: the sum of a category's total assets; the same switch as the list.
        new("fund-category-assets-leveraged", "funds", FundCategoryListCapability.Code, "جمع دارایی صندوق‌های اهرمی",
            v2Only: true, addedOn: new DateOnly(2026, 12, 15)),
        // Feature 211: the type titles (free) and the comparison of the types' total assets; the same switch.
        new("fund-types", "funds", FundCategoryListCapability.Code, "انواع صندوق‌ها",
            v2Only: true, addedOn: new DateOnly(2026, 12, 16)),
        new("fund-types-comparison", "funds", FundCategoryListCapability.Code, "مقایسه جمع دارایی انواع صندوق‌ها",
            v2Only: true, addedOn: new DateOnly(2026, 12, 16)),
        // Feature 179, released in v1.48.0.
        new("fund-portfolio", "funds", FundPortfolioCapability.Code, $"پرتفوی {Slot}",
            slot: AskableQuestionSlot.Fund, example: "اهرم", v2Only: true, addedOn: new DateOnly(2026, 12, 2)),

        // Change «hedge-beta-launch»: shown while OptionAnalytics:HedgeEnabled is on; three credits per answer.
        new("protective-put-hedge", "hedge", OptionAnalyticsCapability.HedgeCode, $"پوشش ریسک سهام {Slot} با اختیار فروش",
            slot: AskableQuestionSlot.Hedge, example: "وبملت", detail: "حکم اثربخشی · کف قیمت · سود و زیان در سررسید",
            v2Only: true, addedOn: new DateOnly(2026, 12, 8)),

        // Feature 182, released in v1.51.0; added to the catalog by the owner on 2026-12-04. The wording is the one
        // the symbol menu sends.
        new("major-shareholders", "shareholders", MajorShareholdersCapability.Code, $"سهامداران عمده {Slot}",
            slot: AskableQuestionSlot.Symbol, example: "فولاد", v2Only: true, addedOn: new DateOnly(2026, 12, 4)),
        // Feature 184 slice 2. Shown only while the switch GreenValueBuyers:MajorHoldersEnabled is on.
        new("green-value-major-holder-buyers", "shareholders", GreenValueMajorHolderBuyersCapability.Code,
            "کدام سهامداران عمده سهام سه‌سبز خریدند؟", detail: "۳۰ روز گذشته · P/E · P/S · قیمت تعادلی",
            v2Only: true, addedOn: new DateOnly(2026, 12, 6)),

        new("valuation-gauges", "valuation", ValuationGaugeCapability.Code, $"گیج‌های ارزش‌گذاری {Slot}",
            slot: AskableQuestionSlot.Symbol, example: "گدنا", detail: "P/E · P/S · قیمت تعادلی", v2Only: true),
        // Feature 190. Shown only while the switch GreenValuationRanking:Enabled is on.
        new("green-valuation-ranking", "valuation", GreenValuationRankingCapability.Code, "کدام سهم‌ها سه‌سبزند؟",
            detail: "P/E · P/S · قیمت تعادلی", v2Only: true, addedOn: new DateOnly(2026, 12, 7)),
        new("industry-comparison", "valuation", ChatCapabilityAvailability.PeerComparisonCapabilityCode,
            $"{Slot} را با صنعت خودش مقایسه کن",
            slot: AskableQuestionSlot.Symbol, example: "شاراک", v2Only: true),

        new("quarterly-report", "statements", "financial_statement_table", $"عملکرد مالی فصلی {Slot}",
            $"عملکرد مالی فصلی {Slot} را بررسی کن",
            AskableQuestionSlot.Symbol, "فولاد",
            englishLabel: "Quarterly report", englishQuestion: $"show {Slot} quarterly income statement"),
        new("balance-sheet", "statements", "financial_statement_table", $"صورت وضعیت مالی {Slot}",
            $"صورت وضعیت مالی {Slot} را بررسی کن",
            AskableQuestionSlot.Symbol, "فاذر",
            englishLabel: "Balance sheet", englishQuestion: $"show {Slot} balance sheet"),
        new("cash-flow", "statements", "financial_statement_table", $"جریان وجه نقد {Slot}",
            slot: AskableQuestionSlot.Symbol, example: "اخابر", gate: AskableQuestionGate.CashFlowScope,
            englishLabel: "Cash flow statement", englishQuestion: $"cash flow statement for {Slot}"),

        new("monthly-sales", "production-sales", "monthly_activity_trend", $"روند فروش ماهانه {Slot}",
            $"روند فروش ماهانه {Slot} را نشان بده",
            AskableQuestionSlot.Symbol, "کگهر",
            englishLabel: "Monthly sales trend", englishQuestion: $"monthly sales trend for {Slot}"),
        // Change 077 «production-sales-quantity-chart».
        new("production-sales-trend", "production-sales", ProductionSalesTrendCapability.Code, $"روند تولید و فروش {Slot}",
            slot: AskableQuestionSlot.Symbol, example: "شگویا", v2Only: true),
        // Kept on one symbol by owner decision (OQ-151): the answer is not yet reliable for every company.
        new("sales-mix", "production-sales", "product_revenue_mix", "ترکیب فروش محصولات کگهر",
            "ترکیب فروش محصولات کگهر را بررسی کن", isFixedExample: true,
            englishLabel: "Product sales mix", englishQuestion: "product revenue mix for کگهر"),
        // The product name belongs to one company, so the question cannot take another symbol.
        new("product-trend", "production-sales", "product_sales_trend", "روند فروش گندله کگهر در ۱۲ ماههٔ اخیر",
            "روند فروش گندله کگهر در ۱۲ ماهه اخیر چطور بوده؟", isFixedExample: true),
        // Feature 205 Slice C: listed only while ImeSalesPreview:Enabled is on (availability hides it otherwise).
        new("ime-sales-preview", "production-sales", ImeSalesPreviewCapability.Code, $"فروش {Slot} در بورس کالا",
            $"فروش {Slot} در بورس کالا این ماه چقدر بوده؟", AskableQuestionSlot.Symbol, "فولاد",
            detail: "پیش‌نمایش فروش ماه جاری از معاملات بورس کالا، پیش از گزارش ماهانهٔ کدال؛ فروش خارج از بورس در آن نیست.",
            v2Only: true, addedOn: new DateOnly(2026, 12, 14)),
        // Feature 208 Slice B: listed only while ImeProductPrice:Enabled is on (availability hides it otherwise). The product
        // belongs to one company, so the question cannot take another symbol.
        new("ime-product-price", "production-sales", ImeProductPriceCapability.Code, "روند قیمت گندله کگهر در بورس کالا",
            "روند قیمت گندله کگهر در بورس کالا", isFixedExample: true,
            detail: "قیمت هر تن در معاملات نقدی بورس کالا، با قیمت پایه، رقابت و نرخ فروش گزارش ماهانه.",
            v2Only: true, addedOn: new DateOnly(2026, 12, 15)),
        new("ranking", "production-sales", "monthly_sales_quality_ranking", "رتبه‌بندی گزارش‌های ماهانه",
            "رتبه‌بندی گزارش‌های ماهانه را نشان بده"),

        // Feature 199 phase 1 launch (2026-12-15): one question per answer type, each hidden while its switch is off.
        new("technical-overview", "technical", TechnicalOverviewCapability.Code, $"تحلیل تکنیکال {Slot}",
            slot: AskableQuestionSlot.Symbol, example: "فولاد", detail: "گیج‌های نوسانگر و میانگین · پیوت · عبورهای اخیر",
            v2Only: true, addedOn: new DateOnly(2026, 12, 15)),
        new("technical-screen-rsi", "technical", TechnicalScreenCapability.Code, "سهم‌های با RSI زیر ۳۰",
            isFixedExample: true, detail: "فیلتر کل بازار از داده‌های پایان روز", v2Only: true, addedOn: new DateOnly(2026, 12, 15)),
        new("technical-screen-golden-cross", "technical", TechnicalScreenCapability.Code, "نمادهایی که این هفته تقاطع طلایی داشته‌اند",
            isFixedExample: true, v2Only: true, addedOn: new DateOnly(2026, 12, 15)),
        new("technical-screen-combined", "technical", TechnicalScreenCapability.Code, "سهم‌های با P/E زیر ۸ و RSI زیر ۴۰",
            isFixedExample: true, detail: "شرط بنیادی و تکنیکال در یک پرسش", v2Only: true, addedOn: new DateOnly(2026, 12, 15)),
        new("technical-radar", "technical", TechnicalRadarCapability.Code, "رادار تکنیکال بازار",
            isFixedExample: true, detail: "شمار عبورها و اشباع‌ها در کل بازار", v2Only: true, addedOn: new DateOnly(2026, 12, 15)),
        new("valuation-pe-list", "valuation", TechnicalScreenCapability.Code, "سهم‌های با P/E زیر ۸",
            isFixedExample: true, detail: "از گیج‌های ارزش‌گذاری · سهم زیان‌ده نمی‌آید", v2Only: true, addedOn: new DateOnly(2026, 12, 15)),

        new("option-calls", "options", OptionComparisonCapability.Code, $"اختیار خرید {Slot}",
            slot: AskableQuestionSlot.Symbol, example: "اخابر", detail: "هزینهٔ مؤثر · سربه‌سر · نرخ ضمنی",
            v2Only: true, gate: AskableQuestionGate.OptionStarterCard),
        new("option-contract-analysis", "options", OptionAnalyticsCapability.ContractAnalysisCode, $"تحلیل {Slot}",
            slot: AskableQuestionSlot.Contract, example: "ضمخا۹۰۲۱", v2Only: true, gate: AskableQuestionGate.OptionStarterCard),
        new("option-volatility", "options", OptionAnalyticsCapability.VolatilityCode, $"نوسان ضمنی و تاریخی {Slot}",
            slot: AskableQuestionSlot.Symbol, example: "اخابر", v2Only: true, gate: AskableQuestionGate.OptionStarterCard),
        new("option-scenario", "options", OptionAnalyticsCapability.ScenarioCode, $"سود و زیان {Slot} در سررسید",
            slot: AskableQuestionSlot.Contract, example: "ضمخا۹۰۲۱", v2Only: true, gate: AskableQuestionGate.OptionStarterCard)
    ];
}
