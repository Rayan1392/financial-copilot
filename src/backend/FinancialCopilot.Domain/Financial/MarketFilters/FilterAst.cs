namespace FinancialCopilot.Domain.Financial.MarketFilters;

/// <summary>A per-bar value a Market Filter Expression can read (Feature 204, design §5.2).</summary>
public enum BarField
{
    /// <summary>«قیمت پایانی» — the official, volume-weighted closing price.</summary>
    Close,

    /// <summary>«آخرین قیمت» — the last trade of the session.</summary>
    Last,
    Open,
    High,
    Low,

    /// <summary>The reference price of the day (previous close, adjusted by the exchange).</summary>
    YesterdayClose,

    /// <summary>(close − yclose) ÷ yclose × 100; day-local, safe across corporate actions.</summary>
    ClosePercent,

    /// <summary>(last − yclose) ÷ yclose × 100.</summary>
    LastPercent,
    Volume,

    /// <summary>Traded value in rials.</summary>
    Value,
    Trades
}

public enum WindowFunction
{
    Average,
    Sum,
    Minimum,
    Maximum,
    StandardDeviation,
    Median
}

public enum FilterBinaryOperator
{
    Or,
    And,
    Less,
    LessOrEqual,
    Greater,
    GreaterOrEqual,
    Equal,
    NotEqual,
    Add,
    Subtract,
    Multiply,
    Divide
}

public enum FilterValueType
{
    Number,
    Boolean
}

/// <summary>Node of a parsed Market Filter Expression. Immutable; built only by <see cref="FilterExpressionParser"/>.</summary>
public abstract record FilterNode(FilterValueType Type);

public sealed record NumberLiteral(double Value) : FilterNode(FilterValueType.Number);

public sealed record FieldReference(BarField Field) : FilterNode(FilterValueType.Number);

/// <summary>
/// Feature 199 F1 / Feature 204 task 4: <c>ta.rsi14</c> and siblings, a stored technical snapshot value (metric code
/// <see cref="Code"/> of <c>TechnicalMetricCatalog</c>). Lag only (OQ-536): never inside a window or count.
/// </summary>
public sealed record TechnicalFieldReference(string Code) : FilterNode(FilterValueType.Number);

/// <summary><c>x[n]</c>: the value of <see cref="Inner"/> n market days before the evaluated day.</summary>
public sealed record LagNode(FilterNode Inner, int Bars) : FilterNode(Inner.Type);

/// <summary><c>avg(x, n)</c> and siblings over the last n market days, the evaluated day included.</summary>
public sealed record WindowNode(WindowFunction Function, FilterNode Series, int Length) : FilterNode(FilterValueType.Number);

/// <summary><c>count(condition, n)</c>: how many of the last n market days satisfy the condition.</summary>
public sealed record CountNode(FilterNode Condition, int Length) : FilterNode(FilterValueType.Number);

public sealed record AbsoluteNode(FilterNode Operand) : FilterNode(FilterValueType.Number);

public sealed record NegateNode(FilterNode Operand) : FilterNode(FilterValueType.Number);

public sealed record NotNode(FilterNode Operand) : FilterNode(FilterValueType.Boolean);

public sealed record BinaryNode(FilterBinaryOperator Operator, FilterNode Left, FilterNode Right)
    : FilterNode(ResultType(Operator))
{
    public static FilterValueType ResultType(FilterBinaryOperator op) => op switch
    {
        FilterBinaryOperator.Add or FilterBinaryOperator.Subtract or FilterBinaryOperator.Multiply
            or FilterBinaryOperator.Divide => FilterValueType.Number,
        _ => FilterValueType.Boolean
    };

    public bool IsComparison => Operator is FilterBinaryOperator.Less or FilterBinaryOperator.LessOrEqual
        or FilterBinaryOperator.Greater or FilterBinaryOperator.GreaterOrEqual or FilterBinaryOperator.Equal
        or FilterBinaryOperator.NotEqual;
}
