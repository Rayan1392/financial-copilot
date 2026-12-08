import { Link, useRouter } from "@tanstack/react-router";
import { HelpAssistantEmbed } from "@/components/app/help-assistant/help-assistant-entry";
import { ArrowRight, Check, ChevronLeft, Headset, Link2, MessageSquareText } from "lucide-react";
import { useEffect, useState } from "react";
import { SapioMark } from "@/components/app/sapio-mark";
import { ThemeToggle } from "@/components/app/theme-toggle";
import { isAuthenticated } from "@/integrations/financial-copilot/auth";
import { questionTitle } from "@/lib/chat/question-catalog";
import { clientMobileRedirectTarget } from "@/lib/experience/client";
import {
  guideQuestionText,
  placePath,
  PRODUCT_GUIDE_TITLE,
  sectionIdFromHash,
  sectionQuestions,
  stepImages,
  type ProductGuide,
  type ProductGuideImage,
  type ProductGuideSection,
} from "@/lib/product-guide/guide";
import { useProductGuide } from "@/lib/product-guide/use-product-guide";

const control =
  "inline-flex min-h-11 items-center justify-center gap-2 rounded-xl px-3 py-2 text-sm font-semibold focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-ring";
const secondary = `${control} border border-border bg-card text-foreground hover:bg-accent`;

export type ProductGuideSource = "desktop" | "mobile";

/**
 * Feature 186: the public Sapio guide. Everything shown comes from `GET /api/ai/v1/guide`; a catalog question opens
 * the chat with the question in the composer (sign-in first for a guest), as the market guide does.
 */
export function ProductGuidePage({
  source,
  initialGuide,
}: {
  source?: ProductGuideSource;
  /** Feature 193: the guide the route loader read on the server, so the first HTML already holds it. */
  initialGuide?: ProductGuide | null;
}) {
  const guide = useProductGuide(initialGuide);
  const mobile = source === "mobile";

  return (
    <main dir="rtl" className="min-h-screen bg-background text-foreground">
      <div className="mx-auto max-w-4xl px-4 pb-10 sm:px-8">
        <div className="flex min-h-17 items-center justify-between gap-3">
          <Link
            to={mobile ? "/m/account" : source === "desktop" ? "/chat" : "/"}
            className="flex min-h-11 items-center gap-2 rounded-xl text-sm font-semibold focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-ring"
          >
            <ArrowRight className="size-4" aria-hidden="true" />
            <SapioMark className="size-8 text-emerald" />
            بازگشت به ساپیو
          </Link>
          <ThemeToggle />
        </div>

        <header className="rounded-3xl border border-emerald/20 bg-linear-to-bl from-emerald-soft via-surface to-surface p-5 sm:p-8">
          <h1 className="text-3xl leading-tight font-bold sm:text-4xl">{PRODUCT_GUIDE_TITLE}</h1>
          <p className="mt-3 max-w-prose leading-8 text-muted-foreground">
            {guide.data?.intro ??
              "ساپیو چه کارهایی می‌کند، هر امکان کجاست و چطور از آن استفاده کنید."}
          </p>
        </header>

        <div className="mt-6">
          <HelpAssistantEmbed
            mobile={mobile}
            returnTo={`/guide${source ? `?source=${source}` : ""}`}
          />
        </div>

        {guide.isPending && (
          <p role="status" className="mt-8 text-muted-foreground">
            در حال دریافت راهنما…
          </p>
        )}
        {guide.isError && (
          <div role="alert" className="mt-8 rounded-2xl border border-border bg-card p-4">
            <p>دریافت راهنما ناموفق بود.</p>
            <button type="button" className={`${secondary} mt-3`} onClick={() => guide.refetch()}>
              تلاش دوباره
            </button>
          </div>
        )}
        {guide.data && <GuideBody guide={guide.data} mobile={mobile} />}
        <Link
          to="/support"
          search={{ source }}
          className="mt-8 flex items-center gap-3 rounded-2xl border border-emerald/25 bg-surface p-4 hover:bg-surface-2 focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-ring sm:p-5"
        >
          <span className="flex size-11 shrink-0 items-center justify-center rounded-xl bg-emerald-soft text-emerald">
            <Headset className="size-5" aria-hidden="true" />
          </span>
          <span className="min-w-0 flex-1">
            <span className="block font-semibold">پاسخ‌تان را پیدا نکردید؟</span>
            <span className="mt-0.5 block text-sm text-muted-foreground">
              از تیم پشتیبانی بپرسید: پیام در ساپیو، تلگرام یا دایرکت اینستاگرام.
            </span>
          </span>
          <ChevronLeft className="size-4 shrink-0 text-muted-foreground" aria-hidden="true" />
        </Link>
      </div>
    </main>
  );
}

/**
 * The sections are drawn only after the guide is read, so the browser's own jump to `/guide#telegram` finds no
 * element yet. Scroll to the named section once the guide is on screen, and again when the hash changes.
 */
function useScrollToHashSection(guide: ProductGuide) {
  useEffect(() => {
    const scroll = () => {
      const id = sectionIdFromHash(guide, window.location.hash);
      if (id) document.getElementById(id)?.scrollIntoView({ block: "start" });
    };
    scroll();
    window.addEventListener("hashchange", scroll);
    return () => window.removeEventListener("hashchange", scroll);
  }, [guide]);
}

function GuideBody({ guide, mobile }: { guide: ProductGuide; mobile: boolean }) {
  useScrollToHashSection(guide);
  if (guide.sections.length === 0)
    return <p className="mt-8 text-muted-foreground">راهنما فعلاً خالی است.</p>;
  return (
    <>
      <nav aria-label="بخش‌های راهنما" className="mt-6 flex flex-wrap gap-2">
        {guide.sections.map((section) => (
          <a key={section.id} href={`#${section.id}`} className={`${secondary} rounded-full`}>
            {section.title}
          </a>
        ))}
        <a href="#not-supported" className={`${secondary} rounded-full`}>
          هنوز پشتیبانی نمی‌شود
        </a>
      </nav>

      <div className="mt-6 space-y-4">
        {guide.sections.map((section) => (
          <GuideSection key={section.id} guide={guide} section={section} mobile={mobile} />
        ))}
      </div>

      <section
        id="not-supported"
        aria-labelledby="not-supported-title"
        className="mt-6 scroll-mt-4 rounded-2xl border border-border bg-surface p-4 sm:p-6"
      >
        <h2 id="not-supported-title" className="text-xl font-bold">
          هنوز پشتیبانی نمی‌شود
        </h2>
        <ul className="mt-3 list-disc space-y-1 ps-5 leading-7 text-muted-foreground">
          {guide.notSupported.map((item) => (
            <li key={item}>{item}</li>
          ))}
        </ul>
      </section>
    </>
  );
}

function GuideSection({
  guide,
  section,
  mobile,
}: {
  guide: ProductGuide;
  section: ProductGuideSection;
  mobile: boolean;
}) {
  const questions = sectionQuestions(guide, section);
  return (
    <section
      id={section.id}
      aria-labelledby={`${section.id}-title`}
      className="scroll-mt-4 rounded-2xl border border-border bg-card p-4 shadow-sm sm:p-6"
    >
      <div className="flex items-start justify-between gap-2">
        <h2 id={`${section.id}-title`} className="text-xl font-bold">
          {section.title}
        </h2>
        <CopySectionLink id={section.id} title={section.title} />
      </div>
      <p className="mt-2 leading-7 text-muted-foreground">{section.summary}</p>

      <div className="mt-3 flex flex-wrap gap-2" aria-label="کجا">
        {section.places.map((place) => (
          <a key={place.path} href={placePath(place.path, mobile)} className={secondary}>
            {place.label}
            <ChevronLeft className="size-4" aria-hidden="true" />
          </a>
        ))}
      </div>

      {section.steps.length > 0 && (
        <>
          <h3 className="mt-4 text-sm font-semibold">طرز استفاده</h3>
          <ol className="mt-2 list-decimal space-y-1 ps-5 leading-7">
            {section.steps.map((step, index) => (
              <li key={step}>
                {step}
                {stepImages(section, index + 1).map((image) => (
                  <StepPicture key={image.path} image={image} />
                ))}
              </li>
            ))}
          </ol>
        </>
      )}

      {questions.length > 0 ? (
        <GuideQuestions
          title="نمونه پرسش در چت"
          items={questions.map((question) => ({
            key: question.id,
            label: questionTitle(question, guide.catalog.slotToken),
            text: guideQuestionText(question, guide.catalog.slotToken),
          }))}
          mobile={mobile}
        />
      ) : (
        section.examples.length > 0 && (
          <GuideQuestions
            title="نمونه پرسش در چت"
            items={section.examples.map((example) => ({
              key: example,
              label: example,
              text: example,
            }))}
            mobile={mobile}
          />
        )
      )}

      {section.notSupported.length > 0 && (
        <p className="mt-4 text-sm leading-7 text-muted-foreground">
          پشتیبانی نمی‌شود: {section.notSupported.join("؛ ")}
        </p>
      )}
    </section>
  );
}

/**
 * A step picture: the dark file in the dark theme, the light one otherwise (the theme is the `light` class). Every
 * guide picture is drawn at twice its size on screen (`2x`), so it stays sharp on phones and keeps the app's scale.
 */
function StepPicture({ image }: { image: ProductGuideImage }) {
  const frame =
    "mt-2 mb-3 block h-auto w-auto max-w-full rounded-xl border border-border bg-background shadow-sm";
  const picture = (src: string, className: string) => (
    <img
      src={src}
      srcSet={`${src} 2x`}
      alt={image.alt}
      loading="lazy"
      decoding="async"
      className={className}
    />
  );
  if (!image.darkPath) return picture(image.path, frame);
  return (
    <>
      {picture(image.darkPath, `${frame} [.light_&]:hidden`)}
      {picture(image.path, `${frame} hidden [.light_&]:block`)}
    </>
  );
}

/** Copies the address of a section (`/guide#id`), so a user or support can send a link that opens right there. */
function CopySectionLink({ id, title }: { id: string; title: string }) {
  const [copied, setCopied] = useState(false);
  useEffect(() => {
    if (!copied) return;
    const timer = window.setTimeout(() => setCopied(false), 2000);
    return () => window.clearTimeout(timer);
  }, [copied]);

  async function copy() {
    const url = `${window.location.origin}${window.location.pathname}#${id}`;
    try {
      await navigator.clipboard.writeText(url);
      setCopied(true);
    } catch {
      window.location.hash = id;
    }
  }

  return (
    <button
      type="button"
      onClick={copy}
      className="inline-flex min-h-11 min-w-11 shrink-0 items-center justify-center gap-1 rounded-xl px-2 text-xs text-muted-foreground hover:bg-accent hover:text-foreground focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-ring"
      aria-label={`کپی پیوند بخش «${title}»`}
    >
      {copied ? (
        <>
          <Check className="size-4 text-emerald" aria-hidden="true" />
          <span role="status">کپی شد</span>
        </>
      ) : (
        <Link2 className="size-4" aria-hidden="true" />
      )}
    </button>
  );
}

function GuideQuestions({
  title,
  items,
  mobile,
}: {
  title: string;
  items: { key: string; label: string; text: string }[];
  mobile: boolean;
}) {
  const router = useRouter();
  const [error, setError] = useState("");

  async function ask(text: string) {
    setError("");
    const phone = mobile || clientMobileRedirectTarget("/chat") === "/m";
    try {
      if (!(await isAuthenticated())) {
        await router.navigate({
          to: "/auth",
          search: { redirect: `/guide?source=${phone ? "mobile" : "desktop"}` },
        });
        return;
      }
      await router.navigate({ to: phone ? "/m" : "/chat", state: { prefillQuestion: text } });
    } catch {
      setError("باز کردن گفتگو ممکن نشد. دوباره تلاش کنید.");
    }
  }

  return (
    <>
      <h3 className="mt-4 text-sm font-semibold">{title}</h3>
      <ul className="mt-2 flex flex-wrap gap-2">
        {items.map((item) => (
          <li key={item.key}>
            <button
              type="button"
              onClick={() => ask(item.text)}
              className={`${secondary} justify-start text-start`}
              aria-label={`پرسیدن در چت: ${item.text}`}
            >
              <MessageSquareText className="size-4 shrink-0 text-emerald" aria-hidden="true" />
              {item.label}
            </button>
          </li>
        ))}
      </ul>
      {error && (
        <p role="alert" className="mt-2 text-sm text-destructive">
          {error}
        </p>
      )}
    </>
  );
}
