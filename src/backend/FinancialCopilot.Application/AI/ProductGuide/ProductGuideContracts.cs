using FinancialCopilot.Application.AI.Orchestration;

namespace FinancialCopilot.Application.AI.ProductGuide;

/// <summary>
/// Feature 186 settings. <see cref="Enabled"/> only turns the chat guide answer on; the guide page and its endpoint do
/// not depend on it. Off, every chat reply is byte-identical to the reply before the feature (requirement 11).
/// </summary>
public sealed class ProductGuideOptions
{
    public const string SectionName = "ProductGuide";
    public const int GuideUrlMaxLength = 200;

    public bool Enabled { get; set; }

    // Feature 194 slice 4: Model, ProviderKey and ReasoningEffort apply only while HelpAssistant:Primary has no ApiKey.
    // Once it has one, the guide answer runs on the help assistant's provider and model and these are ignored.

    /// <summary>Model key of the configured provider; empty = the provider's default model.</summary>
    public string Model { get; set; } = "gpt-6-luna";

    /// <summary>Provider of <see cref="Model"/>; empty = any provider that serves the workload.</summary>
    public string ProviderKey { get; set; } = "OpenAI";

    public string ReasoningEffort { get; set; } = "low";
    public int MaxOutputTokens { get; set; } = 600;
    public int TimeoutSeconds { get; set; } = 6;
    public int MaxQuestionLength { get; set; } = 300;
    public int DailyLimitPerUser { get; set; } = 20;

    /// <summary>Absolute public address of the guide page, for chat and Telegram text; empty = no link line.</summary>
    public string GuideUrl { get; set; } = string.Empty;

    public void Validate()
    {
        if (MaxOutputTokens is < 100 or > 2000) throw new InvalidOperationException("ProductGuide:MaxOutputTokens must be between 100 and 2000.");
        if (TimeoutSeconds is < 1 or > 30) throw new InvalidOperationException("ProductGuide:TimeoutSeconds must be between 1 and 30.");
        if (MaxQuestionLength is < 20 or > 2000) throw new InvalidOperationException("ProductGuide:MaxQuestionLength must be between 20 and 2000.");
        if (DailyLimitPerUser is < 0 or > 1000) throw new InvalidOperationException("ProductGuide:DailyLimitPerUser must be between 0 and 1000.");
        if (!string.IsNullOrEmpty(GuideUrl) && !IsValidGuideUrl(GuideUrl))
            throw new InvalidOperationException("ProductGuide:GuideUrl must be an absolute https address without query or fragment.");
    }

    public static bool IsValidGuideUrl(string? value) =>
        !string.IsNullOrWhiteSpace(value) &&
        value.Length <= GuideUrlMaxLength &&
        value == value.Trim() &&
        Uri.TryCreate(value, UriKind.Absolute, out var uri) &&
        uri.Scheme == Uri.UriSchemeHttps &&
        string.IsNullOrEmpty(uri.Query) &&
        string.IsNullOrEmpty(uri.Fragment);
}

/// <summary>Who can open a page.</summary>
public enum ProductGuideAudience
{
    Public,
    SignedIn
}

/// <summary>A switch a section depends on; the section is listed only while the switch is on.</summary>
public enum ProductGuideSectionGate
{
    None,
    OptionPractice,

    /// <summary>Feature 200: listed only while Telegram Mini App sign-in is switched on.</summary>
    TelegramMiniApp,

    /// <summary>Feature 202: listed only while the Bale bot is switched on.</summary>
    Bale,

    /// <summary>Feature 202: listed only while Bale Mini App sign-in is switched on.</summary>
    BaleMiniApp,

    /// <summary>Feature 204 phase 4: listed only while <c>ChatScreener:ExpressionsEnabled</c> is on.</summary>
    MarketScreen
}

/// <summary>A page or a place in the product, with its route.</summary>
public sealed record ProductGuidePlace(string Label, string Path);

/// <summary>
/// A picture shown under one step of a section (Feature 186 change «telegram-connect-illustrated»). The files are
/// served by the web app under <see cref="PathPrefix"/>, drawn at twice their on-screen size; a test pins every path
/// to a file. Only the guide page
/// shows pictures; the chat guide answer reads the step text alone.
/// </summary>
public sealed record ProductGuideImage
{
    public const string PathPrefix = "/guide/";

    public ProductGuideImage(int step, string path, string alt, string? darkPath = null)
    {
        if (step < 1) throw new ArgumentOutOfRangeException(nameof(step), "A guide picture belongs to a step counted from 1.");
        if (!IsValidPath(path)) throw new ArgumentException($"Invalid guide picture path '{path}'.", nameof(path));
        if (darkPath is not null && !IsValidPath(darkPath))
            throw new ArgumentException($"Invalid guide picture path '{darkPath}'.", nameof(darkPath));
        if (string.IsNullOrWhiteSpace(alt)) throw new ArgumentException("A guide picture needs a description.", nameof(alt));
        Step = step;
        Path = path;
        DarkPath = darkPath;
        Alt = alt;
    }

    /// <summary>The step, counted from 1, that the picture shows.</summary>
    public int Step { get; }

    /// <summary>The picture for the light theme, and for the dark theme when <see cref="DarkPath"/> is null.</summary>
    public string Path { get; }

    public string? DarkPath { get; }
    public string Alt { get; }

    private static bool IsValidPath(string? path) =>
        !string.IsNullOrWhiteSpace(path) &&
        path.StartsWith(PathPrefix, StringComparison.Ordinal) &&
        !path.Contains("..", StringComparison.Ordinal) &&
        path.All(c => char.IsAsciiLetterOrDigit(c) || c is '/' or '-' or '.' or '_');
}

/// <summary>
/// One hand-written section of the guide: what a part of Sapio is for, where it is and how to use it. The content is
/// owned by <see cref="ProductGuideContent"/>.
/// </summary>
public sealed record ProductGuideSection
{
    public ProductGuideSection(
        string id,
        string title,
        string summary,
        IReadOnlyList<ProductGuidePlace> places,
        IReadOnlyList<string> steps,
        IReadOnlyList<string>? examples = null,
        IReadOnlyList<string>? notSupported = null,
        ProductGuideAudience audience = ProductGuideAudience.SignedIn,
        ProductGuideSectionGate gate = ProductGuideSectionGate.None,
        string? catalogTopicId = null,
        IReadOnlyList<ProductGuideImage>? images = null)
    {
        if (!AskableQuestionRules.IsValidId(id)) throw new ArgumentException($"Invalid guide section id '{id}'.", nameof(id));
        if (string.IsNullOrWhiteSpace(title)) throw new ArgumentException("A guide section needs a title.", nameof(title));
        if (string.IsNullOrWhiteSpace(summary)) throw new ArgumentException("A guide section needs a summary.", nameof(summary));
        foreach (var place in places)
        {
            if (!ProductGuideRoutes.IsKnown(place.Path))
                throw new ArgumentException($"Guide section '{id}' names the unknown route '{place.Path}'.", nameof(places));
        }

        images ??= [];
        foreach (var image in images)
        {
            if (image.Step > steps.Count)
                throw new ArgumentException($"Guide section '{id}' has a picture for step {image.Step} but {steps.Count} steps.", nameof(images));
        }

        Id = id;
        Title = title;
        Summary = summary;
        Places = places;
        Steps = steps;
        Examples = examples ?? [];
        NotSupported = notSupported ?? [];
        Audience = audience;
        Gate = gate;
        CatalogTopicId = catalogTopicId;
        Images = images;
    }

    public string Id { get; }
    public string Title { get; }
    public string Summary { get; }
    public IReadOnlyList<ProductGuidePlace> Places { get; }
    public IReadOnlyList<string> Steps { get; }
    public IReadOnlyList<string> Examples { get; }
    public IReadOnlyList<string> NotSupported { get; }
    public ProductGuideAudience Audience { get; }
    public ProductGuideSectionGate Gate { get; }

    /// <summary>The Feature 183 catalog topic whose listed questions belong to this section, if any.</summary>
    public string? CatalogTopicId { get; }

    /// <summary>Pictures under the steps, for the guide page only; empty for most sections.</summary>
    public IReadOnlyList<ProductGuideImage> Images { get; }
}

/// <summary>
/// The frontend routes a guide section may point to. Pinned with the frontend route files by a test, so a renamed page
/// fails the build instead of sending users to a missing page.
/// </summary>
public static class ProductGuideRoutes
{
    public const string GuidePath = "/guide";

    public static IReadOnlyList<string> Known { get; } =
    [
        "/chat", "/m", "/m/history", "/followed-symbols", "/m/watchlist", "/disclosures", "/alerts", "/messages",
        "/telegram-link", "/messengers", "/profile", "/top-up", "/option-practice", "/options-guide", "/market-guide", "/releases",
        "/funds-guide", OptionGuideLine.HedgeGuidePath, "/technical-guide", SupportChannels.PagePath, GuidePath
    ];

    /// <summary>
    /// Addresses outside Sapio that a section may link (change purchase-guidance): only TahlilApp's plans page. They are
    /// not frontend routes, so the route-file test skips them; every link renderer opens them as they are.
    /// </summary>
    public static IReadOnlyList<string> External { get; } = [TahlilAppPurchase.PlansUrl];

    public static bool IsKnown(string? path) =>
        path is not null && (Known.Contains(path, StringComparer.Ordinal) || IsExternal(path));

    public static bool IsExternal(string? path) => path is not null && External.Contains(path, StringComparer.Ordinal);

    /// <summary>Bot commands the guide text may name; they look like paths but are not routes.</summary>
    public static IReadOnlyList<string> TelegramCommands { get; } = ["/start", "/help", "/ask"];

    public static bool IsTelegramCommand(string? text) => text is not null && TelegramCommands.Contains(text, StringComparer.Ordinal);
}

/// <summary>The guide as listed now: sections whose switches are on, the catalog topics, and the not-supported list.</summary>
public sealed record ProductGuideView(
    string Version,
    string Intro,
    IReadOnlyList<ProductGuideSection> Sections,
    AskableQuestionCatalogView Catalog,
    IReadOnlyList<string> NotSupported)
{
    /// <summary>Every route named in the listed sections.</summary>
    public IReadOnlySet<string> Paths =>
        Sections.SelectMany(section => section.Places).Select(place => place.Path).ToHashSet(StringComparer.Ordinal);
}

/// <summary>The single owner of the Sapio guide (Feature 186): read by the guide page and the chat guide answer.</summary>
public interface IProductGuideDocument
{
    ProductGuideView Read();
}

public enum ProductGuideDisposition
{
    Answered,
    NotSupported,
    NotAboutSapio
}

/// <summary>A validated model reply: page paths outside the guide are already dropped.</summary>
public sealed record ProductGuideModelReply(
    ProductGuideDisposition Disposition,
    string Answer,
    IReadOnlyList<string> PagePaths);

/// <summary>Thrown for a provider failure, timeout or invalid output; the handler turns it into the fallback reply.</summary>
public sealed class ProductGuideModelUnavailableException(string reason, Exception? inner = null)
    : Exception($"Product guide model unavailable: {reason}.", inner)
{
    public string Reason { get; } = reason;
}

/// <summary>The guide answer call (requirement 6).</summary>
public interface IProductGuideAnswerModel
{
    Task<ProductGuideModelReply> AnswerAsync(
        string question,
        ProductGuideView guide,
        Guid tenantId,
        string correlationId,
        CancellationToken cancellationToken);
}

/// <summary>
/// Free guide answers per user and Tehran day (requirement 9). An abuse guard, not a billing rule: a count lost on a
/// restart only lets a user have a few more free answers.
/// </summary>
public interface IProductGuideUsageCounter
{
    /// <summary>Takes one answer from today's allowance; false when the allowance is used up.</summary>
    bool TryTake(string userKey, int dailyLimit);
}

public sealed record ProductGuideFallbackRequest(
    AiQueryRequest Request,
    DialogueOutcome Outcome,
    string ReasonCode,
    string ReplyLanguage,
    bool ReportDiscussionApplied,
    bool AnalysisOfferAttached,
    ProductGuideTurnKind Kind = ProductGuideTurnKind.GenericNonAnswer);

/// <summary>Which reply the guide answer may replace.</summary>
public enum ProductGuideTurnKind
{
    /// <summary>The generic «این پرسش را نمی‌توانم…» reply (Feature 186).</summary>
    GenericNonAnswer,

    /// <summary>
    /// Change «free-non-answers-and-where-questions» R2: a «… کجاست؟» question without a symbol whose reply is a
    /// clarification, a disambiguation, a no-data or a fixed text. Only a model answer about Sapio replaces it.
    /// </summary>
    WhereQuestion
}

/// <summary>The handler's result: <see cref="Text"/> is null when the reply stays unchanged.</summary>
public sealed record ProductGuideFallbackResult(
    string? Text, string Reason, ProductGuideDisposition? Disposition = null, long? ElapsedMilliseconds = null)
{
    public static ProductGuideFallbackResult Unchanged(string reason) => new(null, reason);
    public bool Replaced => Text is not null;
}
