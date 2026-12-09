using FinancialCopilot.Application.AI.SemanticIntent;

namespace FinancialCopilot.Application.AI.SemanticIntent.Packs.Options;

/// <summary>Intent types of the options pack (Feature 196 design §4).</summary>
public static class OptionIntentTypes
{
    public const string ChainView = "chain_view";
    public const string ContractAnalysis = "contract_analysis";
    public const string ValuationCompare = "valuation_compare";
    public const string ContractSelection = "contract_selection";
    public const string PositionSizing = "position_sizing";
    public const string ScenarioAnalysis = "scenario_analysis";
    public const string Hedge = "hedge";
    public const string CoveredCall = "covered_call";
    public const string ExerciseOrSell = "exercise_or_sell";
    public const string StrategyCompare = "strategy_compare";
    public const string UnderlyingsList = "underlyings_list";
    public const string Screen = "screen";
    public const string Volatility = "volatility";
    public const string Education = "education";

    /// <summary>
    /// Gate B addition G5: the intents that need an underlying (or a contract). Market-wide screen, underlyings list,
    /// valuation comparison across the market, education and strategy questions do not.
    /// </summary>
    public static bool NeedsUnderlying(string type) => type is ContractSelection or PositionSizing or ScenarioAnalysis or Hedge or
        CoveredCall or ChainView or Volatility or ExerciseOrSell;

    /// <summary>A named contract is enough for these (its underlying is looked up).</summary>
    public static bool ContractIsEnough(string type) => type is ContractAnalysis or ScenarioAnalysis or ExerciseOrSell or PositionSizing;
}

/// <summary>Parameter names and closed lists of the options pack schema (C1: every intent has its own).</summary>
public static class OptionIntentParameters
{
    public const string Underlying = "underlying";
    public const string Contract = "contract";
    public const string OptionSide = "option_side";
    public const string TradeSide = "trade_side";
    public const string Money = "money";
    public const string SharesHeld = "shares_held";
    public const string SharesToAcquire = "shares_to_acquire";
    public const string ContractsQuantity = "contracts_qty";
    public const string Expiry = "expiry";
    public const string Direction = "direction";
    public const string ExpectedMove = "expected_move";
    public const string RiskAppetite = "risk_appetite";
    public const string Goal = "goal";
    public const string EntryPrice = "entry_price";
    public const string PlanMode = "plan_mode";

    public const string TotalCapital = "total_capital";
    public const string OptionBudget = "option_budget";
    public const string MaxLoss = "max_loss";
    public const string HoldingValue = "holding_value";
    public const string UnknownRole = "unknown";

    public static readonly IReadOnlyList<IntentParameterSpec> All =
    [
        new(Underlying, "the share or fund the options are on, as written («اهرم»)."),
        new(Contract, "one option contract symbol as written («ضهرم۹۰۱۲»)."),
        new(OptionSide, "call or put.", ["call", "put"]),
        new(TradeSide, "buy the option, write (sell) it, or an option already held.", ["buy", "write", "hold"]),
        new(Money, "an amount of money with its words («یک میلیارد تومان»، «۱۰ درصد») and its role. total_capital: the user's whole capital or assets («سرمایه»، «دارایی»). option_budget: only when tied to buying options («برای خرید اختیار ۲۰۰ میلیون»، «بودجهٔ اختیار»). max_loss: the most the user accepts to lose. holding_value: the value of shares held. unknown when unclear. Never change a role to another.",
            Roles: [TotalCapital, OptionBudget, MaxLoss, HoldingValue, UnknownRole]),
        new(SharesHeld, "number of shares the user already holds («۱۰ هزار سهم دارم»)."),
        new(SharesToAcquire, "number of shares the user wants to buy through the options («۵۰۰ هزار سهم بخرم»); never shares already held."),
        new(ContractsQuantity, "number of option contracts («۵ قرارداد»)."),
        new(Expiry, "the expiry as written («برج ۹»، «آذر»، «سررسید بعدی»); value next|nearest|same_as_before only for relative words.", ["next", "nearest", "same_as_before"]),
        new(Direction, "expected direction of the underlying.", ["up", "down", "flat"]),
        new(ExpectedMove, "the expected move or target as written («۱۵ درصد رشد»، «به ۵۰۰ تومان برسد»)."),
        new(RiskAppetite, "risk appetite as stated.", ["low", "medium", "high"]),
        new(Goal, "the purpose: trade_profit (profit from the option itself), acquire_underlying (own the share by exercise), protect_holding, income (writing calls).",
            ["trade_profit", "acquire_underlying", "protect_holding", "income"]),
        new(EntryPrice, "the price the user bought the share or option at, as written."),
        new(PlanMode, "only when the user says the positions are taken together with the same money: allocation; when the intents are alternatives for the same money: alternatives.",
            ["alternatives", "allocation"])
    ];

    private static readonly string[] Common = [Underlying, Contract, OptionSide, Expiry, Money, RiskAppetite, Goal, Direction, ExpectedMove, PlanMode];

    public static readonly IReadOnlyList<IntentTypeSpec> Types =
    [
        new(OptionIntentTypes.ChainView, "show the calls or puts of an underlying (the table).", "اختیارهای خرید اهرم را نشان بده", [Underlying, OptionSide, Expiry, TradeSide]),
        new(OptionIntentTypes.ContractAnalysis, "figures of one named contract (Greeks, theoretical value, leverage).", "دلتای ضهرم۹۰۱۲ چقدر است", [Contract, Underlying, ContractsQuantity]),
        new(OptionIntentTypes.ValuationCompare, "which contracts are cheap or expensive against their theoretical value or volatility.", "کدام اختیارهای خرید اهرم ارزان‌تر از ارزش نظری‌اند", [Underlying, OptionSide, Expiry]),
        new(OptionIntentTypes.ContractSelection, "which contract(s) fit the user's money, goal or risk.", "با یک میلیارد تومان سرمایه کدام اختیار خرید اهرم مناسب‌تر است", [.. Common, SharesHeld, SharesToAcquire]),
        new(OptionIntentTypes.PositionSizing, "how many contracts with an amount of money.", "با ۲۰۰ میلیون چند قرارداد ضهرم۹۰۱۲ می‌توانم بخرم", [.. Common, ContractsQuantity, SharesHeld, SharesToAcquire]),
        new(OptionIntentTypes.ScenarioAnalysis, "profit or loss if the underlying moves or reaches a price.", "اگر اهرم ۱۵ درصد رشد کند سود ضهرم۹۰۱۲ چقدر است", [Underlying, Contract, OptionSide, Expiry, Direction, ExpectedMove, ContractsQuantity, EntryPrice, TradeSide]),
        new(OptionIntentTypes.Hedge, "protect shares the user holds with puts.", "۱۰۰ هزار سهم فملی دارم، با اختیار فروش پوشش ریسک بده", [Underlying, SharesHeld, Money, EntryPrice, Expiry]),
        new(OptionIntentTypes.CoveredCall, "write calls against shares held.", "روی سهم‌های خساپا کاورد کال بنویسم", [Underlying, SharesHeld, Expiry, Money]),
        new(OptionIntentTypes.ExerciseOrSell, "sell an option held or exercise it.", "ضهرم۹۰۱۲ دارم، اعمال کنم یا بفروشم", [Contract, Underlying, ContractsQuantity, EntryPrice]),
        new(OptionIntentTypes.StrategyCompare, "compare strategies (spread, collar, straddle).", "اسپرد بهتر است یا خرید کال", [Underlying, Expiry]),
        new(OptionIntentTypes.UnderlyingsList, "which symbols have listed options.", "کدام نمادها اختیار فروش دارند", [OptionSide]),
        new(OptionIntentTypes.Screen, "filter or sort contracts across the market.", "اختیارهای خرید با دلتای بالای ۰٫۵ و سررسید کمتر از ۳۰ روز", [Underlying, OptionSide, Expiry]),
        new(OptionIntentTypes.Volatility, "historical or implied volatility of an underlying.", "نوسان ضمنی اهرم چقدر است", [Underlying]),
        new(OptionIntentTypes.Education, "how options work.", "اعمال اختیار خرید چطور است", [])
    ];

    public const string PromptGuide =
        "Options rules:\n" +
        "- «اختیار خرید» is a call and «اختیار فروش» a put; «خرید اختیار» alone does not say the side.\n" +
        "- A contract symbol is letters followed by digits («ضهرم۹۰۱۲», «طاهرم۱۲۰۷»). Put it in contract, never in underlying.\n" +
        "- «سرمایه» or «دارایی» alone is total_capital, never option_budget. A maximum loss («حداکثر زیان ۱۰ درصد») is max_loss.\n" +
        "- «برج ۹» and «ماه ۹» are the Jalali month Azar; copy the words, do not convert them.\n" +
        "- «کدام قرارداد»، «پیشنهاد»، «مناسب» with money or a goal is contract_selection; «چند قرارداد» is position_sizing.\n" +
        "- «اگر … رشد/افت کند» or «اگر به … برسد» is scenario_analysis; the move or price goes in expected_move.\n" +
        "- Shares held with a put or a loss limit is hedge. Questions that are not about options return no intents.";
}
