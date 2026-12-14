using System.Net;
using System.Text;
using FinancialCopilot.Application.AI.ProductGuide;
using FinancialCopilot.Application.Telegram;

namespace FinancialCopilot.Application.AI.HelpAssistant.TelegramSupport;

/// <summary>
/// Feature 197 FR-9: turns the helper's validated answer into Telegram HTML. The text is escaped; each <c>/path</c> that is
/// a known guide route becomes a link to the public site; the answer's own page links follow under «صفحه‌های مرتبط:».
/// Nothing else is linked, so no address outside the validated answer can appear. Parts stay within Telegram's limit.
/// </summary>
public static class TelegramHelpAnswerRenderer
{
    public const string ParseMode = "HTML";
    public const int MaxMessageLength = 4096;
    public const string RelatedHeading = "صفحه‌های مرتبط:";

    public static IReadOnlyList<TelegramSupportReply> Render(
        string answer,
        IReadOnlyList<HelpLink> links,
        Func<string, bool> isKnownRoute,
        string publicSiteUrl,
        int maxLength = MaxMessageLength)
    {
        ArgumentNullException.ThrowIfNull(answer);
        ArgumentNullException.ThrowIfNull(isKnownRoute);
        var site = publicSiteUrl.TrimEnd('/');
        var lines = new List<string>();
        foreach (var line in answer.Replace("\r\n", "\n").Split('\n'))
            lines.AddRange(RenderLine(line, isKnownRoute, site, maxLength));

        var related = links
            .Where(link => isKnownRoute(link.Path))
            .DistinctBy(link => link.Path)
            .ToArray();
        if (related.Length > 0)
        {
            lines.Add(string.Empty);
            lines.Add(Escape(RelatedHeading));
            lines.AddRange(related.Select(link => $"• {Anchor(site, link.Path, string.IsNullOrWhiteSpace(link.Label) ? link.Path : link.Label)}"));
        }

        return Pack(lines, maxLength)
            .Select((text, index) => new TelegramSupportReply(index + 1, text, ParseMode))
            .ToArray();
    }

    private static IEnumerable<string> RenderLine(string line, Func<string, bool> isKnownRoute, string site, int maxLength)
    {
        var rendered = LinkPaths(line, isKnownRoute, site);
        if (rendered.Length <= maxLength)
        {
            yield return rendered;
            yield break;
        }

        // Never happens with today's 1200-character answers; a defensive cut on plain text keeps tags whole.
        var chunk = Math.Max(1, maxLength / 8);
        for (var start = 0; start < line.Length; start += chunk)
            yield return Escape(line.Substring(start, Math.Min(chunk, line.Length - start)));
    }

    private static string LinkPaths(string line, Func<string, bool> isKnownRoute, string site)
    {
        var text = new StringBuilder();
        var last = 0;
        foreach (System.Text.RegularExpressions.Match match in HelpAssistantPrompt.PathPattern.Matches(line))
        {
            if (!isKnownRoute(match.Value))
                continue;
            text.Append(Escape(line[last..match.Index]));
            text.Append(Anchor(site, match.Value, match.Value));
            last = match.Index + match.Length;
        }

        text.Append(Escape(line[last..]));
        return text.ToString();
    }

    private static IEnumerable<string> Pack(IReadOnlyList<string> lines, int maxLength)
    {
        var part = new StringBuilder();
        foreach (var line in lines)
        {
            var extra = part.Length == 0 ? line.Length : line.Length + 1;
            if (part.Length > 0 && part.Length + extra > maxLength)
            {
                if (part.ToString().Trim().Length > 0)
                    yield return part.ToString().Trim('\n');
                part.Clear();
            }

            if (part.Length > 0)
                part.Append('\n');
            part.Append(line);
        }

        var rest = part.ToString().Trim('\n');
        if (rest.Trim().Length > 0)
            yield return rest;
    }

    // A known outside address (the TahlilApp plans page) is linked as it is; a route is linked on the public site.
    private static string Anchor(string site, string path, string label) =>
        $"<a href=\"{WebUtility.HtmlEncode(ProductGuideRoutes.IsExternal(path) ? path : site + path)}\">{Escape(label)}</a>";

    /// <summary>Telegram HTML needs only &lt;, &gt; and &amp; escaped in text.</summary>
    public static string Escape(string text) =>
        text.Replace("&", "&amp;", StringComparison.Ordinal)
            .Replace("<", "&lt;", StringComparison.Ordinal)
            .Replace(">", "&gt;", StringComparison.Ordinal);
}
