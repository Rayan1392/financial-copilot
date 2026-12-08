using FinancialCopilot.Application.AI.ProductGuide;

namespace FinancialCopilot.API.Contracts;

/// <summary>Feature 186: the Sapio guide as the public guide page reads it. No user data.</summary>
public sealed record ProductGuideHttpResponse(
    string Version,
    string Title,
    string Intro,
    IReadOnlyList<ProductGuideSectionHttpResponse> Sections,
    AskableQuestionCatalogHttpResponse Catalog,
    IReadOnlyList<string> NotSupported)
{
    public static ProductGuideHttpResponse From(ProductGuideView view) =>
        new(
            view.Version,
            ProductGuideContent.Title,
            view.Intro,
            view.Sections.Select(section => new ProductGuideSectionHttpResponse(
                section.Id,
                section.Title,
                section.Summary,
                section.Places.Select(place => new ProductGuidePlaceHttpResponse(place.Label, place.Path)).ToArray(),
                section.Steps,
                section.Examples,
                section.NotSupported,
                section.Audience == ProductGuideAudience.Public ? "public" : "signed-in",
                section.CatalogTopicId,
                section.Images.Select(image => new ProductGuideImageHttpResponse(
                    image.Step, image.Path, image.DarkPath, image.Alt)).ToArray())).ToArray(),
            AskableQuestionCatalogHttpResponse.From(view.Catalog),
            view.NotSupported);
}

/// <param name="Audience"><c>public</c> (opens without signing in) or <c>signed-in</c>.</param>
/// <param name="CatalogTopicId">The catalog topic whose questions belong under this section; null when none.</param>
/// <param name="Images">Pictures under the steps; empty for most sections.</param>
public sealed record ProductGuideSectionHttpResponse(
    string Id,
    string Title,
    string Summary,
    IReadOnlyList<ProductGuidePlaceHttpResponse> Places,
    IReadOnlyList<string> Steps,
    IReadOnlyList<string> Examples,
    IReadOnlyList<string> NotSupported,
    string Audience,
    string? CatalogTopicId,
    IReadOnlyList<ProductGuideImageHttpResponse> Images);

public sealed record ProductGuidePlaceHttpResponse(string Label, string Path);

/// <param name="Step">The step, counted from 1, that the picture shows.</param>
/// <param name="DarkPath">The dark-theme picture; null = <paramref name="Path"/> in both themes.</param>
public sealed record ProductGuideImageHttpResponse(int Step, string Path, string? DarkPath, string Alt);
