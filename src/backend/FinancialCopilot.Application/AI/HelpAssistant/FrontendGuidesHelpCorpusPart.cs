using System.Reflection;

namespace FinancialCopilot.Application.AI.HelpAssistant;

/// <summary>
/// Feature 194 slice 3: the guides whose text lives in the frontend (/options-guide, /funds-guide, /hedge-guide,
/// /market-guide, /support), read from <c>Corpus/frontend-guides.generated.md</c>. The frontend writes that file
/// (<c>npm run help-corpus</c>) from the same content modules its pages render, and a frontend test fails when it is
/// stale, so the guides keep one owner. Each page starts with <c># title</c> and <c>نشانی: /path</c>; those pairs
/// become the route labels the answer may cite.
/// </summary>
public sealed class FrontendGuidesHelpCorpusPart : IHelpCorpusPart
{
    internal const string ResourceName = "FinancialCopilot.Application.AI.HelpAssistant.Corpus.frontend-guides.generated.md";
    private const string AddressPrefix = "نشانی: ";

    private FrontendGuidesHelpCorpusPart(string text, IReadOnlyDictionary<string, string> routeLabels)
    {
        Text = text;
        RouteLabels = routeLabels;
    }

    public string Text { get; }

    public IReadOnlyDictionary<string, string> RouteLabels { get; }

    /// <summary>Reads the embedded file; fails at startup, not on a user's question, when it is missing or empty.</summary>
    public static FrontendGuidesHelpCorpusPart Load()
    {
        using var stream = typeof(FrontendGuidesHelpCorpusPart).Assembly.GetManifestResourceStream(ResourceName)
            ?? throw new InvalidOperationException($"Embedded help corpus '{ResourceName}' is missing.");
        using var reader = new StreamReader(stream);
        return FromText(reader.ReadToEnd());
    }

    internal static FrontendGuidesHelpCorpusPart FromText(string generated)
    {
        var lines = generated.Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n');
        var body = string.Join('\n', lines.Where(line => !line.StartsWith("<!--", StringComparison.Ordinal))).Trim();
        if (body.Length == 0)
            throw new InvalidOperationException("Embedded help corpus is empty.");

        var labels = new Dictionary<string, string>(StringComparer.Ordinal);
        string? title = null;
        foreach (var line in lines)
        {
            if (line.StartsWith("# ", StringComparison.Ordinal))
                title = line[2..].Trim();
            else if (title is not null && line.StartsWith(AddressPrefix, StringComparison.Ordinal))
            {
                var path = line[AddressPrefix.Length..].Trim();
                if (path.StartsWith('/'))
                    labels.TryAdd(path, title);
                title = null;
            }
        }

        if (labels.Count == 0)
            throw new InvalidOperationException("Embedded help corpus names no page.");
        return new FrontendGuidesHelpCorpusPart(body, labels);
    }
}
