namespace FinancialCopilot.Domain.Financial.MarketFilters;

/// <summary>
/// One instrument's bars aligned to market trading days. Offset 0 is the as-of day, 1 the market day before, and so on.
/// Implementations follow design §5.5: on a market day without a trade, volume, value and trades are 0 and price
/// fields are null; beyond the loaded history every field is null.
/// </summary>
public interface IInstrumentBarSeries
{
    int Length { get; }

    double? Get(BarField field, int offset);
}

/// <summary>
/// Feature 199 F1: a series that also knows stored technical snapshot values (<c>ta.*</c>). A series without it, or a
/// day without a snapshot, gives missing data, never 0.
/// </summary>
public interface ITechnicalValueSeries
{
    double? GetTechnical(string code, int offset);
}

public enum FilterMatch
{
    Match,
    NoMatch,
    Unknown
}

/// <summary>Why an evaluation could not decide. Codes are stable: they are counted in tool responses.</summary>
public static class FilterUnknownReasons
{
    public const string MissingData = "missing_data";
    public const string InsufficientHistory = "insufficient_history";
    public const string PriceAdjustmentInWindow = "price_adjustment_in_window";
    public const string DivisionByZero = "division_by_zero";

    /// <summary>Adjusted prices were asked for but the instrument has no stored adjusted bar on the as-of day.</summary>
    public const string NoAdjustedBars = "no_adjusted_bars";

    /// <summary>The instrument had no trade in the expression's window (halted or not traded).</summary>
    public const string NoTradesInWindow = "no_trades_in_window";
}

public sealed record FilterOutcome(FilterMatch Match, string? UnknownReason)
{
    public static FilterOutcome Matched { get; } = new(FilterMatch.Match, null);
    public static FilterOutcome NotMatched { get; } = new(FilterMatch.NoMatch, null);

    public static FilterOutcome Unknown(string reason) => new(FilterMatch.Unknown, reason);
}

/// <summary>Pure evaluation of a <see cref="FilterExpression"/> over one <see cref="IInstrumentBarSeries"/>.</summary>
public static class FilterEvaluator
{
    public static FilterOutcome Evaluate(FilterExpression expression, IInstrumentBarSeries series)
    {
        ArgumentNullException.ThrowIfNull(expression);
        ArgumentNullException.ThrowIfNull(series);
        if (series.Length < expression.LookbackBars)
            return FilterOutcome.Unknown(FilterUnknownReasons.InsufficientHistory);

        var context = new Context(series);
        var result = context.Boolean(expression.Root, 0);
        return result switch
        {
            true => FilterOutcome.Matched,
            false => FilterOutcome.NotMatched,
            null => FilterOutcome.Unknown(context.UnknownReason ?? FilterUnknownReasons.MissingData)
        };
    }

    /// <summary>Value of a number node on the as-of day (for explain-why columns); null when unknown.</summary>
    public static double? Value(FilterNode node, IInstrumentBarSeries series)
    {
        ArgumentNullException.ThrowIfNull(node);
        if (node.Type != FilterValueType.Number)
            throw new ArgumentException("Only number nodes have a value.", nameof(node));
        return new Context(series).Number(node, 0);
    }

    private sealed class Context(IInstrumentBarSeries series)
    {
        public string? UnknownReason { get; private set; }

        public bool? Boolean(FilterNode node, int offset)
        {
            switch (node)
            {
                case LagNode lag:
                    return Boolean(lag.Inner, offset + lag.Bars);
                case NotNode not:
                    return Boolean(not.Operand, offset) is { } value ? !value : null;
                case BinaryNode { Operator: FilterBinaryOperator.And } and:
                {
                    // Three-valued logic: false wins over unknown.
                    var left = Boolean(and.Left, offset);
                    if (left == false)
                        return false;
                    var right = Boolean(and.Right, offset);
                    if (right == false)
                        return false;
                    return left is null || right is null ? null : true;
                }
                case BinaryNode { Operator: FilterBinaryOperator.Or } or:
                {
                    var left = Boolean(or.Left, offset);
                    if (left == true)
                        return true;
                    var right = Boolean(or.Right, offset);
                    if (right == true)
                        return true;
                    return left is null || right is null ? null : false;
                }
                case BinaryNode comparison:
                {
                    var left = Number(comparison.Left, offset);
                    var right = Number(comparison.Right, offset);
                    if (left is null || right is null)
                        return null;
                    return comparison.Operator switch
                    {
                        FilterBinaryOperator.Less => left < right,
                        FilterBinaryOperator.LessOrEqual => left <= right,
                        FilterBinaryOperator.Greater => left > right,
                        FilterBinaryOperator.GreaterOrEqual => left >= right,
                        FilterBinaryOperator.Equal => left == right,
                        FilterBinaryOperator.NotEqual => left != right,
                        _ => throw new InvalidOperationException($"Not a comparison: {comparison.Operator}.")
                    };
                }
                default:
                    throw new InvalidOperationException($"Not a condition: {node.GetType().Name}.");
            }
        }

        public double? Number(FilterNode node, int offset)
        {
            switch (node)
            {
                case NumberLiteral literal:
                    return literal.Value;
                case FieldReference field:
                    if (offset >= series.Length)
                    {
                        UnknownReason ??= FilterUnknownReasons.InsufficientHistory;
                        return null;
                    }

                    var value = series.Get(field.Field, offset);
                    if (value is null)
                        UnknownReason ??= FilterUnknownReasons.MissingData;
                    return value;
                case TechnicalFieldReference technical:
                    if (offset >= series.Length)
                    {
                        UnknownReason ??= FilterUnknownReasons.InsufficientHistory;
                        return null;
                    }

                    var technicalValue = (series as ITechnicalValueSeries)?.GetTechnical(technical.Code, offset);
                    if (technicalValue is null)
                        UnknownReason ??= FilterUnknownReasons.MissingData;
                    return technicalValue;
                case LagNode lag:
                    return Number(lag.Inner, offset + lag.Bars);
                case AbsoluteNode abs:
                    return Number(abs.Operand, offset) is { } absolute ? Math.Abs(absolute) : null;
                case NegateNode negate:
                    return -Number(negate.Operand, offset);
                case WindowNode window:
                    return Window(window, offset);
                case CountNode count:
                    return CountWhere(count, offset);
                case BinaryNode binary:
                {
                    var left = Number(binary.Left, offset);
                    var right = Number(binary.Right, offset);
                    if (left is null || right is null)
                        return null;
                    if (binary.Operator == FilterBinaryOperator.Divide && right.Value == 0)
                    {
                        UnknownReason ??= FilterUnknownReasons.DivisionByZero;
                        return null;
                    }

                    return binary.Operator switch
                    {
                        FilterBinaryOperator.Add => left + right,
                        FilterBinaryOperator.Subtract => left - right,
                        FilterBinaryOperator.Multiply => left * right,
                        FilterBinaryOperator.Divide => left / right,
                        _ => throw new InvalidOperationException($"Not arithmetic: {binary.Operator}.")
                    };
                }
                default:
                    throw new InvalidOperationException($"Not a number: {node.GetType().Name}.");
            }
        }

        private double? Window(WindowNode window, int offset)
        {
            // A window statistic covers the n trading days BEFORE the day it is evaluated on (owner decision
            // 2026-12-12): volume > 2*avg(volume,20) compares today with the 20 previous days.
            var values = new List<double>(window.Length);
            var unknown = 0;
            for (var i = 0; i < window.Length; i++)
            {
                if (Number(window.Series, offset + FilterLanguage.WindowStartOffset + i) is { } value)
                    values.Add(value);
                else
                    unknown++;
            }

            if (values.Count == 0 || unknown > window.Length * FilterLanguage.MaxUnknownShareInWindow)
                return null;

            switch (window.Function)
            {
                case WindowFunction.Average:
                    return values.Average();
                case WindowFunction.Sum:
                    // A sum over fewer known days would understate; it is unknown unless every day is known.
                    return unknown == 0 ? values.Sum() : null;
                case WindowFunction.Minimum:
                    return values.Min();
                case WindowFunction.Maximum:
                    return values.Max();
                case WindowFunction.StandardDeviation:
                {
                    if (values.Count < 2)
                        return null;
                    var mean = values.Average();
                    var variance = values.Sum(v => (v - mean) * (v - mean)) / (values.Count - 1);
                    return Math.Sqrt(variance);
                }
                case WindowFunction.Median:
                {
                    values.Sort();
                    var middle = values.Count / 2;
                    return values.Count % 2 == 1 ? values[middle] : (values[middle - 1] + values[middle]) / 2;
                }
                default:
                    throw new InvalidOperationException($"Unknown window function {window.Function}.");
            }
        }

        private double? CountWhere(CountNode count, int offset)
        {
            var hits = 0;
            var unknown = 0;
            for (var i = 0; i < count.Length; i++)
            {
                switch (Boolean(count.Condition, offset + i))
                {
                    case true:
                        hits++;
                        break;
                    case null:
                        unknown++;
                        break;
                }
            }

            return unknown > count.Length * FilterLanguage.MaxUnknownShareInWindow ? null : hits;
        }
    }
}
