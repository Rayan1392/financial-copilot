using System.Security.Cryptography;
using System.Text;
using FinancialCopilot.Application.AI.ProductGuide;

namespace FinancialCopilot.Application.AI.HelpAssistant;

/// <summary>
/// Feature 194 corpus: the product guide (Feature 186, its single owner) rendered as for the guide answer, plus the
/// labels of every route it names. Slice 3 adds the other public guides from their generated text.
/// </summary>
public sealed class ProductGuideHelpCorpus(IProductGuideDocument guide, IEnumerable<IHelpCorpusPart>? parts = null) : IHelpCorpus
{
    /// <summary>Labels for pages that every corpus may name even when no section lists them.</summary>
    internal static readonly IReadOnlyDictionary<string, string> BaseLabels = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["/guide"] = "راهنمای ساپیو",
        ["/support"] = "پشتیبانی",
        ["/chat"] = "چت ساپیو",
        ["/options-guide"] = "راهنمای اختیار معامله",
        ["/funds-guide"] = "راهنمای صندوق‌ها",
        ["/hedge-guide"] = "راهنمای پوشش ریسک",
        ["/technical-guide"] = "راهنمای خلاصهٔ تکنیکال",
        ["/market-guide"] = "نمونه پرسش‌ها و پاسخ‌ها",
        ["/releases"] = "تازه‌های ساپیو"
    };

    private readonly IReadOnlyList<IHelpCorpusPart> extraParts = parts?.ToArray() ?? [];

    public HelpCorpusView Read()
    {
        var view = guide.Read();
        var labels = new Dictionary<string, string>(BaseLabels, StringComparer.Ordinal);
        foreach (var place in view.Sections.SelectMany(section => section.Places))
            labels.TryAdd(place.Path, place.Label);

        var text = new StringBuilder(ProductGuideDocument.RenderForModel(view));
        foreach (var part in extraParts)
        {
            text.AppendLine();
            text.AppendLine(part.Text);
            foreach (var (path, label) in part.RouteLabels)
                labels.TryAdd(path, label);
        }

        var body = text.ToString();
        var hash = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(body)))[..12];
        return new HelpCorpusView(body, labels, hash);
    }
}

/// <summary>Another owner's text joined to the corpus (slice 3: the frontend guides).</summary>
public interface IHelpCorpusPart
{
    string Text { get; }
    IReadOnlyDictionary<string, string> RouteLabels { get; }
}
