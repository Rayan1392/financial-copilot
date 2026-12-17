using System.Globalization;
using System.Text;

namespace FinancialCopilot.Domain.Financial.Dividends;

public enum DisclosedNumberKind
{
    /// <summary>A number was read.</summary>
    Value,

    /// <summary>The cell is empty or a dash: no value, never zero.</summary>
    Empty,

    /// <summary>Text that is not a number in any of the accepted writings.</summary>
    Invalid
}

/// <summary>
/// Feature 216: a number as Codal writes it in a disclosure cell. Persian (۰–۹) and Arabic (٠–٩) digits; thousands
/// separators «,» «،» «٬»; decimal mark «٫» or «.»; a negative as «(۱۲۳)», «-123» or «−123»; an empty cell or a dash
/// («-», «–», «—») is <see cref="DisclosedNumberKind.Empty"/>, never zero.
/// </summary>
public readonly record struct DisclosedNumber(DisclosedNumberKind Kind, decimal Value)
{
    public static readonly DisclosedNumber Empty = new(DisclosedNumberKind.Empty, 0m);
    public static readonly DisclosedNumber Invalid = new(DisclosedNumberKind.Invalid, 0m);

    public bool HasValue => Kind == DisclosedNumberKind.Value;

    public static DisclosedNumber Parse(string? text)
    {
        if (text is null) return Empty;
        var compact = new StringBuilder(text.Length);
        foreach (var character in text)
        {
            if (char.IsWhiteSpace(character) || char.GetUnicodeCategory(character) == UnicodeCategory.Format) continue;
            compact.Append(character switch
            {
                >= '۰' and <= '۹' => (char)('0' + character - '۰'),
                >= '٠' and <= '٩' => (char)('0' + character - '٠'),
                '٫' => '.',
                '−' => '-',
                _ => character
            });
        }

        var value = compact.ToString();
        if (value.Length == 0 || value is "-" or "–" or "—" or "--") return Empty;

        var negative = false;
        if (value.Length >= 2 && value[0] == '(' && value[^1] == ')')
        {
            negative = true;
            value = value[1..^1];
        }

        if (value.StartsWith('-'))
        {
            if (negative) return Invalid;
            negative = true;
            value = value[1..];
        }

        var digits = new StringBuilder(value.Length);
        var seenDecimal = false;
        var lastSeparator = -1;
        for (var index = 0; index < value.Length; index++)
        {
            var character = value[index];
            if (char.IsAsciiDigit(character))
            {
                digits.Append(character);
                continue;
            }

            if (character is ',' or '،' or '٬')
            {
                // A thousands separator sits between digits, before the decimal mark, three digits after the previous one.
                if (seenDecimal || digits.Length == 0 || (lastSeparator >= 0 && index - lastSeparator != 4)) return Invalid;
                lastSeparator = index;
                continue;
            }

            if (character == '.')
            {
                if (seenDecimal || digits.Length == 0) return Invalid;
                if (lastSeparator >= 0 && index - lastSeparator != 4) return Invalid;
                seenDecimal = true;
                digits.Append('.');
                continue;
            }

            return Invalid;
        }

        if (lastSeparator >= 0 && !seenDecimal && value.Length - lastSeparator != 4) return Invalid;
        if (digits.Length == 0 || digits[^1] == '.') return Invalid;
        if (!decimal.TryParse(digits.ToString(), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var number))
            return Invalid;
        return new DisclosedNumber(DisclosedNumberKind.Value, negative ? -number : number);
    }
}
