using System.Text;

namespace FinancialCopilot.Application.Telegram;

/// <summary>
/// Feature 202: Bale has no <c>parse_mode</c>; it parses every message and caption as its own Markdown. Bold is
/// <c>*text*</c> with a space (or line edge) before the first and after the second star, italic is <c>_text_</c> with
/// the same spacing, links are <c>[text](url)</c> and <c>```[text]note```</c> is an instant-view note. No escape is
/// documented, so data characters that could open formatting are replaced by look-alikes.
/// <para>
/// The answer renderers keep producing Telegram MarkdownV2; this converts their final text so composers stay one
/// source for both messengers. Bold survives, italic/underline/strike/spoiler/code markers are dropped (their text
/// stays), links stay, block quotes lose the marker.
/// </para>
/// </summary>
public static class BaleMarkdown
{
    /// <summary>Shown instead of a literal <c>*</c> (U+2217 ASTERISK OPERATOR).</summary>
    public const char SafeAsterisk = '∗';

    /// <summary>Shown instead of a literal <c>_</c> that would start italic (U+FF3F FULLWIDTH LOW LINE).</summary>
    public const char SafeUnderscore = '＿';

    /// <summary>Shown instead of a literal back-tick (U+2035 REVERSED PRIME).</summary>
    public const char SafeBacktick = '‵';

    /// <summary>Converts a message for the given Telegram parse mode (<c>MarkdownV2</c>, <c>HTML</c> is not used by the bot, or none).</summary>
    public static string FromTelegram(string? text, string? parseMode) =>
        string.Equals(parseMode, "MarkdownV2", StringComparison.Ordinal)
            ? FromMarkdownV2(text)
            : FromPlain(text);

    /// <summary>Plain text: only characters that Bale could read as formatting are replaced.</summary>
    public static string FromPlain(string? text)
    {
        if (string.IsNullOrEmpty(text)) return string.Empty;
        var output = new StringBuilder(text.Length);
        foreach (var character in text) AppendLiteral(output, character);
        return output.ToString();
    }

    /// <summary>Telegram MarkdownV2 (as built by <c>TelegramMarkdownV2</c>) → Bale Markdown.</summary>
    public static string FromMarkdownV2(string? text)
    {
        if (string.IsNullOrEmpty(text)) return string.Empty;
        var output = new StringBuilder(text.Length + 16);
        var bold = false;
        var index = 0;
        while (index < text.Length)
        {
            var character = text[index];
            switch (character)
            {
                case '\\' when index + 1 < text.Length:
                    AppendLiteral(output, text[index + 1]);
                    index += 2;
                    continue;
                case '*':
                    if (bold) CloseBold(output, text, index + 1);
                    else OpenBold(output);
                    bold = !bold;
                    index++;
                    continue;
                case '_':
                    // "_" italic and "__" underline: markers only.
                    index += index + 1 < text.Length && text[index + 1] == '_' ? 2 : 1;
                    continue;
                case '~':
                    index++;
                    continue;
                case '|' when index + 1 < text.Length && text[index + 1] == '|':
                    index += 2;
                    continue;
                case '`':
                    index = SkipCodeMarker(text, index);
                    continue;
                case '[':
                    if (TryCopyLink(text, index, output, out var next))
                    {
                        index = next;
                        continue;
                    }
                    output.Append('[');
                    index++;
                    continue;
                case '>' when index == 0 || text[index - 1] == '\n':
                    // Block quote marker ("**>" expandable quotes too); Bale has none.
                    index++;
                    if (index < text.Length && text[index] == ' ') index++;
                    continue;
                default:
                    output.Append(character);
                    index++;
                    continue;
            }
        }

        if (bold) CloseBold(output, text, text.Length);
        return output.ToString();
    }

    private static void AppendLiteral(StringBuilder output, char character)
    {
        switch (character)
        {
            case '*':
                output.Append(SafeAsterisk);
                return;
            case '`':
                output.Append(SafeBacktick);
                return;
            case '_' when output.Length == 0 || char.IsWhiteSpace(output[^1]):
                output.Append(SafeUnderscore);
                return;
            default:
                output.Append(character);
                return;
        }
    }

    private static void OpenBold(StringBuilder output)
    {
        if (output.Length > 0 && !char.IsWhiteSpace(output[^1])) output.Append(' ');
        output.Append('*');
    }

    private static void CloseBold(StringBuilder output, string source, int nextIndex)
    {
        // Bale needs a space after the closing star unless the line ends.
        while (output.Length > 0 && output[^1] == ' ') output.Length--;
        output.Append('*');
        if (nextIndex < source.Length && !char.IsWhiteSpace(source[nextIndex])) output.Append(' ');
    }

    /// <summary>Skips "`" or a "```lang" opening line / "```" closing marker; the code text itself stays.</summary>
    private static int SkipCodeMarker(string text, int index)
    {
        if (index + 2 < text.Length && text[index + 1] == '`' && text[index + 2] == '`')
        {
            var next = index + 3;
            // An opening fence may name a language up to the line end.
            var lineEnd = text.IndexOf('\n', next);
            if (lineEnd > next && text[next..lineEnd].All(char.IsLetterOrDigit)) return lineEnd + 1;
            return next;
        }

        return index + 1;
    }

    /// <summary>Copies <c>[text](url)</c>; MarkdownV2 escapes inside both parts are removed.</summary>
    private static bool TryCopyLink(string text, int index, StringBuilder output, out int next)
    {
        next = index;
        var label = new StringBuilder();
        var position = index + 1;
        while (position < text.Length && text[position] != ']')
        {
            if (text[position] == '\\' && position + 1 < text.Length) position++;
            else if (text[position] is '*' or '_' or '~' or '`') { position++; continue; }
            label.Append(text[position]);
            position++;
        }

        if (position + 1 >= text.Length || text[position + 1] != '(') return false;
        var url = new StringBuilder();
        position += 2;
        while (position < text.Length && text[position] != ')')
        {
            if (text[position] == '\\' && position + 1 < text.Length) position++;
            url.Append(text[position]);
            position++;
        }

        if (position >= text.Length || label.Length == 0 || url.Length == 0) return false;
        output.Append('[').Append(label.ToString().Replace('[', '(').Replace(']', ')'))
            .Append("](").Append(url).Append(')');
        next = position + 1;
        return true;
    }
}
