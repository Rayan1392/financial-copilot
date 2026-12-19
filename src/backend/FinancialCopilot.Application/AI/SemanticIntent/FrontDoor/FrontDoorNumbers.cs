using System.Globalization;

namespace FinancialCopilot.Application.AI.SemanticIntent.FrontDoor;

/// <summary>
/// Feature 217 FR-2a: checks a number the model read against its evidence with the shared Feature 196 parser
/// (<see cref="IntentValueParsers"/>): the model gives the meaning (kind, normalized value), the backend re-reads the
/// words and rejects a mismatch. Amounts are rials; percent stays in percent units.
/// </summary>
public static class FrontDoorNumbers
{
    public static string? Check(FrontDoorNumber? number, string? evidence)
    {
        if (number is null)
            return "number_missing";
        var phrases = IntentValueParsers.NumberPhrases(IntentValueParsers.Tokens(evidence));
        if (phrases.Count == 0)
            return "number_not_in_evidence";
        switch (number.Kind)
        {
            case NumberKind.Amount:
            {
                var amount = IntentValueParsers.Amount(evidence);
                if (!amount.Ok)
                    return "number_mismatch";
                var rials = amount.Value!.Rial ?? amount.Value.Value;
                return Same(number.Value, rials) ? null : "number_mismatch";
            }
            case NumberKind.Percent:
            {
                var percent = IntentValueParsers.Percent(evidence);
                return percent.Ok && Same(Math.Abs(number.Value), percent.Value!.Magnitude) ? null : "number_mismatch";
            }
            default:
                return phrases.Count == 1 && Same(number.Value, phrases[0].Value) ? null : "number_mismatch";
        }
    }

    /// <summary>The comparable form of a number: «kind:value» with an invariant value.</summary>
    public static string Canonical(FrontDoorNumber number) =>
        number.Kind.ToString().ToLowerInvariant() + ":" + number.Value.ToString("0.############", CultureInfo.InvariantCulture);

    /// <summary>
    /// Whether two numbers mean the same (scorer): equal kind and value, or a multiplier m and a percent growth of
    /// (m − 1) × 100 («دو برابر» = 100% growth).
    /// </summary>
    public static bool Equivalent(NumberKind leftKind, decimal left, NumberKind rightKind, decimal right)
    {
        if (leftKind == rightKind)
            return Same(left, right);
        return (leftKind, rightKind) switch
        {
            (NumberKind.Multiplier, NumberKind.Percent) => Same((left - 1m) * 100m, right),
            (NumberKind.Percent, NumberKind.Multiplier) => Same(left, (right - 1m) * 100m),
            (NumberKind.Count, NumberKind.Quantity) or (NumberKind.Quantity, NumberKind.Count) => Same(left, right),
            (NumberKind.Ratio, NumberKind.Dimensionless) or (NumberKind.Dimensionless, NumberKind.Ratio) => Same(left, right),
            _ => false
        };
    }

    public static bool TryParseCanonical(string? text, out NumberKind kind, out decimal value)
    {
        kind = NumberKind.Dimensionless;
        value = 0m;
        if (string.IsNullOrWhiteSpace(text))
            return false;
        var colon = text.IndexOf(':', StringComparison.Ordinal);
        return colon > 0 &&
               Enum.TryParse(text[..colon], ignoreCase: true, out kind) &&
               decimal.TryParse(text[(colon + 1)..], NumberStyles.Float, CultureInfo.InvariantCulture, out value);
    }

    private static bool Same(decimal left, decimal right) =>
        left == right || Math.Abs(left - right) <= Math.Max(Math.Abs(left), Math.Abs(right)) * 0.000001m;
}
