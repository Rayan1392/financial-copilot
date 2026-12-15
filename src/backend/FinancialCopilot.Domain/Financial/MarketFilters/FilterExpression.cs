using System.Globalization;
using System.Text;

namespace FinancialCopilot.Domain.Financial.MarketFilters;

/// <summary>
/// A validated Market Filter Expression (Feature 204). Created only by <see cref="FilterExpressionParser"/>, so every
/// instance is a boolean condition within the configured limits.
/// </summary>
public sealed class FilterExpression
{
    internal FilterExpression(FilterNode root, int lookbackBars)
    {
        Root = root;
        LookbackBars = lookbackBars;
        Normalized = FilterPrinter.Print(root);
        PriceSpan = FilterAnalysis.PriceLevelSpan(root);
        Operands = FilterAnalysis.ExplainOperands(root);
        TechnicalReads = FilterAnalysis.TechnicalReads(root);
    }

    public FilterNode Root { get; }

    /// <summary>Boolean for a condition, Number for a sort/value expression.</summary>
    public FilterValueType Type => Root.Type;

    /// <summary>Market days the evaluation reads, the as-of day included (1 = only the as-of day).</summary>
    public int LookbackBars { get; }

    /// <summary>Canonical text: one space around operators, integers without exponent.</summary>
    public string Normalized { get; }

    /// <summary>Offsets (0 = as-of day) between which price-level fields are compared; null when none are read.</summary>
    public (int Newest, int Oldest)? PriceSpan { get; }

    /// <summary>True when price-level fields of more than one day meet in the expression (design §5.5).</summary>
    public bool ComparesPricesAcrossDays => PriceSpan is { } span && span.Oldest > span.Newest;

    /// <summary>The non-literal operands of every comparison, shown per row to explain why it matched.</summary>
    public IReadOnlyList<FilterNode> Operands { get; }

    /// <summary>
    /// Feature 199 F1: the <c>ta.*</c> metric codes the expression reads and, per code, the day offsets (0 = as-of day).
    /// Empty when it reads none. Lag only (OQ-536), so the offsets are exact, not ranges.
    /// </summary>
    public IReadOnlyDictionary<string, IReadOnlySet<int>> TechnicalReads { get; }

    public bool ReadsTechnical => TechnicalReads.Count > 0;

    public static FilterParseResult Parse(string? text, FilterLanguageLimits? limits = null) =>
        FilterExpressionParser.Parse(text, limits);

    public override string ToString() => Normalized;
}

/// <summary>Static facts about an AST: lookback, price span, explain operands.</summary>
public static class FilterAnalysis
{
    public static int LookbackBars(FilterNode node) => MaxOffset(node) + 1;

    /// <summary>Each <c>ta.*</c> code in the tree with the day offsets it is read at.</summary>
    public static IReadOnlyDictionary<string, IReadOnlySet<int>> TechnicalReads(FilterNode root)
    {
        var reads = new Dictionary<string, HashSet<int>>(StringComparer.Ordinal);
        Walk(root, 0);
        return reads.ToDictionary(pair => pair.Key, pair => (IReadOnlySet<int>)pair.Value, StringComparer.Ordinal);

        void Walk(FilterNode node, int offset)
        {
            switch (node)
            {
                case TechnicalFieldReference technical:
                    if (!reads.TryGetValue(technical.Code, out var offsets))
                        reads[technical.Code] = offsets = [];
                    offsets.Add(offset);
                    break;
                case LagNode lag:
                    Walk(lag.Inner, offset + lag.Bars);
                    break;
                case WindowNode window:
                    // The parser refuses ta.* in windows (OQ-536); walking each day keeps this honest if that changes.
                    for (var day = 0; day < window.Length; day++)
                        Walk(window.Series, offset + FilterLanguage.WindowStartOffset + day);
                    break;
                case CountNode count:
                    for (var day = 0; day < count.Length; day++)
                        Walk(count.Condition, offset + day);
                    break;
                case AbsoluteNode abs:
                    Walk(abs.Operand, offset);
                    break;
                case NegateNode negate:
                    Walk(negate.Operand, offset);
                    break;
                case NotNode not:
                    Walk(not.Operand, offset);
                    break;
                case BinaryNode binary:
                    Walk(binary.Left, offset);
                    Walk(binary.Right, offset);
                    break;
            }
        }
    }

    private static int MaxOffset(FilterNode node) => node switch
    {
        NumberLiteral or FieldReference or TechnicalFieldReference => 0,
        LagNode lag => lag.Bars + MaxOffset(lag.Inner),
        WindowNode window => FilterLanguage.WindowStartOffset + window.Length - 1 + MaxOffset(window.Series),
        CountNode count => count.Length - 1 + MaxOffset(count.Condition),
        AbsoluteNode abs => MaxOffset(abs.Operand),
        NegateNode negate => MaxOffset(negate.Operand),
        NotNode not => MaxOffset(not.Operand),
        BinaryNode binary => Math.Max(MaxOffset(binary.Left), MaxOffset(binary.Right)),
        _ => throw new InvalidOperationException($"Unknown node {node.GetType().Name}.")
    };

    public static (int Newest, int Oldest)? PriceLevelSpan(FilterNode root)
    {
        int? newest = null;
        int? oldest = null;
        Walk(root, 0, 0);
        return newest is null || oldest is null ? null : (newest.Value, oldest.Value);

        void Walk(FilterNode node, int from, int to)
        {
            switch (node)
            {
                case FieldReference field when FilterLanguage.IsPriceLevel(field.Field):
                    newest = newest is null ? from : Math.Min(newest.Value, from);
                    oldest = oldest is null ? to : Math.Max(oldest.Value, to);
                    break;
                case LagNode lag:
                    Walk(lag.Inner, from + lag.Bars, to + lag.Bars);
                    break;
                case WindowNode window:
                    Walk(window.Series, from + FilterLanguage.WindowStartOffset,
                        to + FilterLanguage.WindowStartOffset + window.Length - 1);
                    break;
                case CountNode count:
                    Walk(count.Condition, from, to + count.Length - 1);
                    break;
                case AbsoluteNode abs:
                    Walk(abs.Operand, from, to);
                    break;
                case NegateNode negate:
                    Walk(negate.Operand, from, to);
                    break;
                case NotNode not:
                    Walk(not.Operand, from, to);
                    break;
                case BinaryNode binary:
                    Walk(binary.Left, from, to);
                    Walk(binary.Right, from, to);
                    break;
            }
        }
    }

    public static IReadOnlyList<FilterNode> ExplainOperands(FilterNode root)
    {
        var result = new List<FilterNode>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        Collect(root);
        return result;

        void Collect(FilterNode node)
        {
            switch (node)
            {
                case BinaryNode { IsComparison: true } comparison:
                    Add(comparison.Left);
                    Add(comparison.Right);
                    break;
                case BinaryNode binary:
                    Collect(binary.Left);
                    Collect(binary.Right);
                    break;
                case NotNode not:
                    Collect(not.Operand);
                    break;
                case LagNode lag when lag.Type == FilterValueType.Boolean:
                    Collect(lag.Inner);
                    break;
            }
        }

        void Add(FilterNode operand)
        {
            if (operand is NumberLiteral || operand.Type != FilterValueType.Number)
                return;
            if (seen.Add(FilterPrinter.Print(operand)))
                result.Add(operand);
        }
    }
}

/// <summary>Prints an AST as canonical text, with parentheses only where precedence needs them.</summary>
public static class FilterPrinter
{
    public static string Print(FilterNode node)
    {
        var builder = new StringBuilder();
        Write(builder, node, 0);
        return builder.ToString();
    }

    public static string FormatNumber(double value)
    {
        if (Math.Abs(value) < 1e17 && value == Math.Floor(value))
            return ((long)value).ToString(CultureInfo.InvariantCulture);
        return value.ToString("R", CultureInfo.InvariantCulture);
    }

    private static int Precedence(FilterNode node) => node switch
    {
        BinaryNode { Operator: FilterBinaryOperator.Or } => 1,
        BinaryNode { Operator: FilterBinaryOperator.And } => 2,
        NotNode => 3,
        BinaryNode { IsComparison: true } => 4,
        BinaryNode { Operator: FilterBinaryOperator.Add or FilterBinaryOperator.Subtract } => 5,
        BinaryNode => 6,
        NegateNode => 7,
        NumberLiteral literal when literal.Value < 0 => 7,
        _ => 8
    };

    private static void Write(StringBuilder builder, FilterNode node, int parentPrecedence)
    {
        var own = Precedence(node);
        var wrap = own < parentPrecedence;
        if (wrap)
            builder.Append('(');
        switch (node)
        {
            case NumberLiteral literal:
                builder.Append(FormatNumber(literal.Value));
                break;
            case FieldReference field:
                builder.Append(FilterLanguage.NameOf(field.Field));
                break;
            case TechnicalFieldReference technical:
                builder.Append(FilterLanguage.NameOfTechnical(technical.Code));
                break;
            case LagNode lag:
                Write(builder, lag.Inner, 8);
                builder.Append('[').Append(lag.Bars.ToString(CultureInfo.InvariantCulture)).Append(']');
                break;
            case WindowNode window:
                builder.Append(FilterLanguage.NameOf(window.Function)).Append('(');
                Write(builder, window.Series, 0);
                builder.Append(", ").Append(window.Length.ToString(CultureInfo.InvariantCulture)).Append(')');
                break;
            case CountNode count:
                builder.Append(FilterLanguage.CountFunction).Append('(');
                Write(builder, count.Condition, 0);
                builder.Append(", ").Append(count.Length.ToString(CultureInfo.InvariantCulture)).Append(')');
                break;
            case AbsoluteNode abs:
                builder.Append(FilterLanguage.AbsFunction).Append('(');
                Write(builder, abs.Operand, 0);
                builder.Append(')');
                break;
            case NegateNode negate:
                builder.Append('-');
                Write(builder, negate.Operand, 8);
                break;
            case NotNode not:
                builder.Append("not ");
                Write(builder, not.Operand, 4);
                break;
            case BinaryNode binary:
                // Left-associative: the right child needs parentheses at equal precedence (a - (b - c)).
                Write(builder, binary.Left, own);
                builder.Append(' ').Append(Symbol(binary.Operator)).Append(' ');
                Write(builder, binary.Right, own + 1);
                break;
        }

        if (wrap)
            builder.Append(')');
    }

    private static string Symbol(FilterBinaryOperator op) => op switch
    {
        FilterBinaryOperator.Or => "or",
        FilterBinaryOperator.And => "and",
        FilterBinaryOperator.Less => "<",
        FilterBinaryOperator.LessOrEqual => "<=",
        FilterBinaryOperator.Greater => ">",
        FilterBinaryOperator.GreaterOrEqual => ">=",
        FilterBinaryOperator.Equal => "==",
        FilterBinaryOperator.NotEqual => "!=",
        FilterBinaryOperator.Add => "+",
        FilterBinaryOperator.Subtract => "-",
        FilterBinaryOperator.Multiply => "*",
        FilterBinaryOperator.Divide => "/",
        _ => throw new ArgumentOutOfRangeException(nameof(op))
    };
}
