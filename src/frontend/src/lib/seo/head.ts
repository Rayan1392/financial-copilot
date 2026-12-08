/*
 * Feature 193: head tags of the public pages — own title/description, canonical without `?source=`, Open Graph,
 * Twitter, `robots: index` (the root route says `noindex` for every other page), and schema.org JSON-LD.
 */
import { INSTAGRAM_SUPPORT, TELEGRAM_SUPPORT } from "@/lib/support/channels";
import { publicPage, type PublicPagePath } from "./public-pages";
import { BUILD_DATE, SITE_NAME, absoluteUrl } from "./site";

export const INDEX_ROBOTS = "index, follow, max-image-preview:large, max-snippet:-1";
export const NOINDEX_ROBOTS = "noindex, nofollow";

const SOCIAL_IMAGE_PATH = "/sapio-social-preview.png";
const LOGO_PATH = "/android-chrome-512x512.png";

export interface FaqItem {
  question: string;
  answer: string;
}

type Meta = Record<string, unknown>;
type Link = { rel: string; href: string };

const organization = () => ({
  "@type": "Organization",
  "@id": `${absoluteUrl("/")}#organization`,
  name: SITE_NAME,
  alternateName: "Sapio",
  url: absoluteUrl("/"),
  logo: absoluteUrl(LOGO_PATH),
  sameAs: [TELEGRAM_SUPPORT.url, INSTAGRAM_SUPPORT.pageUrl],
});

/** JSON-LD objects for one public page. */
export function publicPageStructuredData(path: PublicPagePath, faq?: readonly FaqItem[]): object[] {
  const page = publicPage(path);
  const url = absoluteUrl(path);

  if (page.kind === "home") {
    return [
      { "@context": "https://schema.org", ...organization() },
      {
        "@context": "https://schema.org",
        "@type": "WebSite",
        name: SITE_NAME,
        url,
        inLanguage: "fa",
        description: page.description,
        publisher: { "@id": `${absoluteUrl("/")}#organization` },
      },
    ];
  }

  const data: object[] = [
    {
      "@context": "https://schema.org",
      "@type": "Article",
      headline: page.title,
      description: page.description,
      inLanguage: "fa",
      url,
      mainEntityOfPage: url,
      image: absoluteUrl(SOCIAL_IMAGE_PATH),
      dateModified: BUILD_DATE,
      author: organization(),
      publisher: organization(),
    },
    {
      "@context": "https://schema.org",
      "@type": "BreadcrumbList",
      itemListElement: [
        { "@type": "ListItem", position: 1, name: SITE_NAME, item: absoluteUrl("/") },
        { "@type": "ListItem", position: 2, name: page.title, item: url },
      ],
    },
  ];

  if (faq && faq.length > 0) {
    data.push({
      "@context": "https://schema.org",
      "@type": "FAQPage",
      inLanguage: "fa",
      url,
      mainEntity: faq.map((item) => ({
        "@type": "Question",
        name: item.question,
        acceptedAnswer: { "@type": "Answer", text: item.answer },
      })),
    });
  }
  return data;
}

/** The `head` of a public route: `head: () => publicPageHead("/guide")`. */
export function publicPageHead(
  path: PublicPagePath,
  options: { faq?: readonly FaqItem[] } = {},
): { meta: Meta[]; links: Link[] } {
  const page = publicPage(path);
  const title = page.kind === "home" ? page.title : `${page.title} — ${SITE_NAME}`;
  const url = absoluteUrl(path);
  return {
    meta: [
      { title },
      { name: "description", content: page.description },
      { name: "robots", content: INDEX_ROBOTS },
      { property: "og:title", content: title },
      { property: "og:description", content: page.description },
      { property: "og:url", content: url },
      { property: "og:type", content: page.kind === "home" ? "website" : "article" },
      { property: "og:site_name", content: SITE_NAME },
      { property: "og:locale", content: "fa_IR" },
      { name: "twitter:title", content: title },
      { name: "twitter:description", content: page.description },
      ...publicPageStructuredData(path, options.faq).map((data) => ({ "script:ld+json": data })),
    ],
    links: [{ rel: "canonical", href: url }],
  };
}
