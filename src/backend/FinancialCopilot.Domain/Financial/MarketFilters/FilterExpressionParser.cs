using System.Globalization;
using System.Text;

namespace FinancialCopilot.Domain.Financial.MarketFilters;

/// <summary>A parse or validation failure with the 0-based character position it refers to.</summary>
public sealed record FilterExpressionError(string Code, string Message, int Position);

/// <summary>
/// Recursive-descent parser of the Market Filter Expression (Feature 204, design §5.1). Produces an AST, never SQL.
/// Precedence, lowest first: or, and, not, comparison, + -, * /, unary minus, postfix [n].
/// </summary>
public static class FilterExpressionParser
{
    public static FilterParseResult Parse(string? text, FilterLanguageLimits? limits = null) =>
        Parse(text, limits, FilterValueType.Boolean);

    /// <summary>Parses a number expression (for sorting or explain columns), e.g. <c>value / avg(value, 20)</c>.</summary>
    public static FilterParseResult ParseValue(string? text, FilterLanguageLimits? limits = null) =>
        Parse(text, limits, FilterValueType.Number);

    private static FilterParseResult Parse(string? text, FilterLanguageLimits? limits, FilterValueType expected)
    {
        limits ??= FilterLanguageLimits.Default;
        if (string.IsNullOrWhiteSpace(text))
            return FilterParseResult.Fail(new FilterExpressionError("empty", "The expression is empty.", 0));
        if (text.Length > limits.MaxLength)
            return FilterParseResult.Fail(new FilterExpressionError(
                "too_long", $"The expression is longer than {limits.MaxLength} characters.", limits.MaxLength));

        var normalized = NormalizeDigits(text);
        var lexed = Lexer.Tokenize(normalized);
        if (lexed.Error is not null)
            return FilterParseResult.Fail(lexed.Error);

        var parser = new Parser(lexed.Tokens, limits);
        try
        {
            var root = parser.ParseExpression();
            parser.ExpectEnd();
            if (root.Type != expected)
                throw expected == FilterValueType.Boolean
                    ? new ParseFailure("not_a_condition",
                        "The expression must be a condition (for example volume > 1000000), not a number.", 0)
                    : new ParseFailure("not_a_value", "The expression must be a number (for example value), not a condition.", 0);
            if (parser.NodeCount > limits.MaxNodes)
                throw new ParseFailure("too_many_nodes", $"The expression has more than {limits.MaxNodes} parts.", 0);
            var lookback = FilterAnalysis.LookbackBars(root);
            if (lookback > limits.MaxLookbackBars)
                throw new ParseFailure("lookback_too_long",
                    $"The expression needs {lookback} trading days; the limit is {limits.MaxLookbackBars}.", 0);
            return FilterParseResult.Ok(new FilterExpression(root, lookback));
        }
        catch (ParseFailure failure)
        {
            return FilterParseResult.Fail(new FilterExpressionError(failure.Code, failure.Message, failure.Position));
        }
    }

    /// <summary>Persian and Arabic-Indic digits and separators to ASCII; other text unchanged.</summary>
    public static string NormalizeDigits(string text)
    {
        var builder = new StringBuilder(text.Length);
        foreach (var ch in text)
        {
            builder.Append(ch switch
            {
                >= '۰' and <= '۹' => (char)('0' + (ch - '۰')),
                >= '٠' and <= '٩' => (char)('0' + (ch - '٠')),
                '٫' => '.',
                '٬' => '_',
                '،' => ',',
                _ => ch
            });
        }

        return builder.ToString();
    }

    private sealed class ParseFailure(string code, string message, int position) : Exception(message)
    {
        public string Code { get; } = code;
        public int Position { get; } = position;
    }

    private enum TokenKind
    {
        Number,
        Identifier,
        LeftParen,
        RightParen,
        LeftBracket,
        RightBracket,
        Comma,
        Plus,
        Minus,
        Star,
        Slash,
        Less,
        LessOrEqual,
        Greater,
        GreaterOrEqual,
        Equal,
        NotEqual,
        And,
        Or,
        Not,
        End
    }

    private sealed record Token(TokenKind Kind, string Text, int Position, double Number = 0);

    private sealed record LexResult(IReadOnlyList<Token> Tokens, FilterExpressionError? Error);

    private static class Lexer
    {
        public static LexResult Tokenize(string text)
        {
            var tokens = new List<Token>();
            var i = 0;
            while (i < text.Length)
            {
                var ch = text[i];
                if (char.IsWhiteSpace(ch))
                {
                    i++;
                    continue;
                }

                if (char.IsAsciiDigit(ch) || (ch == '.' && i + 1 < text.Length && char.IsAsciiDigit(text[i + 1])))
                {
                    var start = i;
                    while (i < text.Length && (char.IsAsciiDigit(text[i]) || text[i] is '.' or '_'))
                        i++;
                    if (i < text.Length && text[i] is 'e' or 'E')
                    {
                        var save = i;
                        i++;
                        if (i < text.Length && text[i] is '+' or '-')
                            i++;
                        if (i < text.Length && char.IsAsciiDigit(text[i]))
                        {
                            while (i < text.Length && char.IsAsciiDigit(text[i]))
                                i++;
                        }
                        else
                        {
                            i = save;
                        }
                    }

                    var raw = text[start..i];
                    if (!double.TryParse(raw.Replace("_", string.Empty, StringComparison.Ordinal), NumberStyles.Float,
                            CultureInfo.InvariantCulture, out var number) || double.IsInfinity(number))
                        return new LexResult(tokens, new FilterExpressionError("bad_number", $"'{raw}' is not a number.", start));
                    tokens.Add(new Token(TokenKind.Number, raw, start, number));
                    continue;
                }

                if (char.IsAsciiLetter(ch) || ch == '_')
                {
                    var start = i;
                    while (i < text.Length && (char.IsAsciiLetterOrDigit(text[i]) || text[i] == '_' ||
                               (text[i] == '.' && i + 1 < text.Length && char.IsAsciiLetter(text[i + 1]))))
                        i++;
                    var word = text[start..i].ToLowerInvariant();
                    var kind = word switch
                    {
                        "and" => TokenKind.And,
                        "or" => TokenKind.Or,
                        "not" => TokenKind.Not,
                        _ => TokenKind.Identifier
                    };
                    tokens.Add(new Token(kind, word, start));
                    continue;
                }

                var two = i + 1 < text.Length ? text.Substring(i, 2) : string.Empty;
                TokenKind? twoKind = two switch
                {
                    "<=" => TokenKind.LessOrEqual,
                    ">=" => TokenKind.GreaterOrEqual,
                    "==" => TokenKind.Equal,
                    "!=" => TokenKind.NotEqual,
                    "<>" => TokenKind.NotEqual,
                    "&&" => TokenKind.And,
                    "||" => TokenKind.Or,
                    _ => null
                };
                if (twoKind is { } matched)
                {
                    tokens.Add(new Token(matched, two, i));
                    i += 2;
                    continue;
                }

                TokenKind? oneKind = ch switch
                {
                    '(' => TokenKind.LeftParen,
                    ')' => TokenKind.RightParen,
                    '[' => TokenKind.LeftBracket,
                    ']' => TokenKind.RightBracket,
                    ',' => TokenKind.Comma,
                    '+' => TokenKind.Plus,
                    '-' => TokenKind.Minus,
                    '*' => TokenKind.Star,
                    '/' => TokenKind.Slash,
                    '<' => TokenKind.Less,
                    '>' => TokenKind.Greater,
                    '=' => TokenKind.Equal,
                    '!' => TokenKind.Not,
                    _ => null
                };
                if (oneKind is null)
                    return new LexResult(tokens, new FilterExpressionError(
                        "bad_character", $"Unexpected character '{ch}'. Write the expression in English names, for example close_pct > 0.", i));
                tokens.Add(new Token(oneKind.Value, ch.ToString(), i));
                i++;
            }

            tokens.Add(new Token(TokenKind.End, string.Empty, text.Length));
            return new LexResult(tokens, null);
        }
    }

    private sealed class Parser(IReadOnlyList<Token> tokens, FilterLanguageLimits limits)
    {
        private int index;

        public int NodeCount { get; private set; }

        private Token Current => tokens[index];

        public void ExpectEnd()
        {
            if (Current.Kind != TokenKind.End)
                throw new ParseFailure("unexpected_token", $"Unexpected '{Current.Text}'.", Current.Position);
        }

        public FilterNode ParseExpression() => ParseOr();

        private FilterNode ParseOr()
        {
            var left = ParseAnd();
            while (Current.Kind == TokenKind.Or)
            {
                var token = Advance();
                left = Binary(FilterBinaryOperator.Or, left, ParseAnd(), token);
            }

            return left;
        }

        private FilterNode ParseAnd()
        {
            var left = ParseNot();
            while (Current.Kind == TokenKind.And)
            {
                var token = Advance();
                left = Binary(FilterBinaryOperator.And, left, ParseNot(), token);
            }

            return left;
        }

        private FilterNode ParseNot()
        {
            if (Current.Kind != TokenKind.Not)
                return ParseComparison();
            var token = Advance();
            var operand = ParseNot();
            RequireType(operand, FilterValueType.Boolean, token, "'not' needs a condition");
            return Count(new NotNode(operand));
        }

        private FilterNode ParseComparison()
        {
            var left = ParseAdditive();
            FilterBinaryOperator? op = Current.Kind switch
            {
                TokenKind.Less => FilterBinaryOperator.Less,
                TokenKind.LessOrEqual => FilterBinaryOperator.LessOrEqual,
                TokenKind.Greater => FilterBinaryOperator.Greater,
                TokenKind.GreaterOrEqual => FilterBinaryOperator.GreaterOrEqual,
                TokenKind.Equal => FilterBinaryOperator.Equal,
                TokenKind.NotEqual => FilterBinaryOperator.NotEqual,
                _ => null
            };
            if (op is null)
                return left;
            var token = Advance();
            var right = ParseAdditive();
            var node = Binary(op.Value, left, right, token);
            if (Current.Kind is TokenKind.Less or TokenKind.LessOrEqual or TokenKind.Greater or TokenKind.GreaterOrEqual
                or TokenKind.Equal or TokenKind.NotEqual)
                throw new ParseFailure("chained_comparison",
                    "Chained comparisons are not allowed; write a < b and b < c.", Current.Position);
            return node;
        }

        private FilterNode ParseAdditive()
        {
            var left = ParseMultiplicative();
            while (Current.Kind is TokenKind.Plus or TokenKind.Minus)
            {
                var token = Advance();
                var op = token.Kind == TokenKind.Plus ? FilterBinaryOperator.Add : FilterBinaryOperator.Subtract;
                left = Binary(op, left, ParseMultiplicative(), token);
            }

            return left;
        }

        private FilterNode ParseMultiplicative()
        {
            var left = ParseUnary();
            while (Current.Kind is TokenKind.Star or TokenKind.Slash)
            {
                var token = Advance();
                var op = token.Kind == TokenKind.Star ? FilterBinaryOperator.Multiply : FilterBinaryOperator.Divide;
                left = Binary(op, left, ParseUnary(), token);
            }

            return left;
        }

        private FilterNode ParseUnary()
        {
            if (Current.Kind == TokenKind.Minus)
            {
                var token = Advance();
                var operand = ParseUnary();
                RequireType(operand, FilterValueType.Number, token, "'-' needs a number");
                return operand is NumberLiteral literal ? Count(new NumberLiteral(-literal.Value)) : Count(new NegateNode(operand));
            }

            if (Current.Kind == TokenKind.Plus)
            {
                Advance();
                return ParseUnary();
            }

            return ParsePostfix();
        }

        private FilterNode ParsePostfix()
        {
            var node = ParsePrimary();
            while (Current.Kind == TokenKind.LeftBracket)
            {
                var open = Advance();
                var bars = ReadInteger("lag", 0, limits.MaxLag);
                Expect(TokenKind.RightBracket, "']'");
                if (node is NumberLiteral)
                    throw new ParseFailure("lag_on_number", "A number cannot be lagged.", open.Position);
                if (bars > 0)
                    node = Count(new LagNode(node, bars));
            }

            return node;
        }

        private FilterNode ParsePrimary()
        {
            var token = Current;
            switch (token.Kind)
            {
                case TokenKind.Number:
                    Advance();
                    return Count(new NumberLiteral(token.Number));
                case TokenKind.LeftParen:
                {
                    Advance();
                    var inner = ParseExpression();
                    Expect(TokenKind.RightParen, "')'");
                    return inner;
                }
                case TokenKind.Identifier:
                    Advance();
                    return Current.Kind == TokenKind.LeftParen ? ParseCall(token) : ParseField(token);
                case TokenKind.End:
                    throw new ParseFailure("unexpected_end", "The expression ends too early.", token.Position);
                default:
                    throw new ParseFailure("unexpected_token", $"Unexpected '{token.Text}'.", token.Position);
            }
        }

        private FilterNode ParseField(Token token)
        {
            if (FilterLanguage.Fields.TryGetValue(token.Text, out var field))
                return Count(new FieldReference(field));
            if (FilterLanguage.TechnicalFields.TryGetValue(token.Text, out var code))
                return Count(new TechnicalFieldReference(code));

            if (FilterLanguage.AmbiguousNames.TryGetValue(token.Text, out var hint))
                throw new ParseFailure("ambiguous_name", $"'{token.Text}' is {hint}.", token.Position);
            throw new ParseFailure("unknown_field",
                $"Unknown name '{token.Text}'. Fields: {string.Join(", ", FilterLanguage.Fields.Keys)}.", token.Position);
        }

        private FilterNode ParseCall(Token name)
        {
            Expect(TokenKind.LeftParen, "'('");
            if (name.Text == FilterLanguage.AbsFunction)
            {
                var operand = ParseExpression();
                RequireType(operand, FilterValueType.Number, name, "abs() needs a number");
                Expect(TokenKind.RightParen, "')'");
                return Count(new AbsoluteNode(operand));
            }

            if (name.Text == FilterLanguage.CountFunction)
            {
                var condition = ParseExpression();
                RequireType(condition, FilterValueType.Boolean, name, "count() needs a condition as its first argument");
                Expect(TokenKind.Comma, "','");
                var length = ReadInteger("window", 1, limits.MaxWindow);
                Expect(TokenKind.RightParen, "')'");
                RefuseTechnicalInWindow(condition, name);
                return Count(new CountNode(condition, length));
            }

            if (FilterLanguage.WindowFunctions.TryGetValue(name.Text, out var function))
            {
                var series = ParseExpression();
                RequireType(series, FilterValueType.Number, name, $"{name.Text}() needs a number series");
                Expect(TokenKind.Comma, "',' and a window length, for example avg(volume, 20)");
                var length = ReadInteger("window", 1, limits.MaxWindow);
                Expect(TokenKind.RightParen, "')'");
                RefuseTechnicalInWindow(series, name);
                return Count(new WindowNode(function, series, length));
            }

            throw new ParseFailure("unknown_function",
                $"Unknown function '{name.Text}'. Functions: {string.Join(", ", FilterLanguage.WindowFunctions.Keys)}, count, abs.",
                name.Position);
        }

        // OQ-536: technical fields allow only a lag until their snapshot history is verified (F199 C2).
        private static void RefuseTechnicalInWindow(FilterNode node, Token name)
        {
            if (ContainsTechnical(node))
                throw new ParseFailure("technical_window",
                    $"{name.Text}() cannot read ta.* fields yet; use a lag such as ta.rsi14[1].", name.Position);
        }

        private static bool ContainsTechnical(FilterNode node) => node switch
        {
            TechnicalFieldReference => true,
            LagNode lag => ContainsTechnical(lag.Inner),
            WindowNode window => ContainsTechnical(window.Series),
            CountNode count => ContainsTechnical(count.Condition),
            AbsoluteNode abs => ContainsTechnical(abs.Operand),
            NegateNode negate => ContainsTechnical(negate.Operand),
            NotNode not => ContainsTechnical(not.Operand),
            BinaryNode binary => ContainsTechnical(binary.Left) || ContainsTechnical(binary.Right),
            _ => false
        };

        private int ReadInteger(string what, int minimum, int maximum)
        {
            var token = Current;
            if (token.Kind != TokenKind.Number || token.Number != Math.Floor(token.Number))
                throw new ParseFailure("expected_integer", $"Expected a whole number for the {what}.", token.Position);
            if (token.Number < minimum || token.Number > maximum)
                throw new ParseFailure("out_of_range", $"The {what} must be between {minimum} and {maximum}.", token.Position);
            Advance();
            return (int)token.Number;
        }

        private void Expect(TokenKind kind, string what)
        {
            if (Current.Kind != kind)
                throw new ParseFailure("expected", $"Expected {what}.", Current.Position);
            Advance();
        }

        private Token Advance() => tokens[index++];

        private BinaryNode Binary(FilterBinaryOperator op, FilterNode left, FilterNode right, Token token)
        {
            var operandType = op is FilterBinaryOperator.And or FilterBinaryOperator.Or
                ? FilterValueType.Boolean
                : FilterValueType.Number;
            RequireType(left, operandType, token, $"'{token.Text}' needs {Describe(operandType)} on the left");
            RequireType(right, operandType, token, $"'{token.Text}' needs {Describe(operandType)} on the right");
            return Count(new BinaryNode(op, left, right));
        }

        private static string Describe(FilterValueType type) => type == FilterValueType.Boolean ? "a condition" : "a number";

        private static void RequireType(FilterNode node, FilterValueType type, Token token, string message)
        {
            if (node.Type != type)
                throw new ParseFailure("type_mismatch", message + ".", token.Position);
        }

        private T Count<T>(T node)
        {
            NodeCount++;
            return node;
        }
    }
}

public sealed record FilterParseResult(FilterExpression? Expression, FilterExpressionError? Error)
{
    public bool Succeeded => Expression is not null;

    public static FilterParseResult Ok(FilterExpression expression) => new(expression, null);

    public static FilterParseResult Fail(FilterExpressionError error) => new(null, error);
}
