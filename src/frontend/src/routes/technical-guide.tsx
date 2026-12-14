import { createFileRoute, useLocation, useRouter } from "@tanstack/react-router";
import { ArrowRight, MessageSquareText } from "lucide-react";
import { useEffect, type MouseEvent } from "react";
import { SapioMark } from "@/components/app/sapio-mark";
import { ThemeToggle } from "@/components/app/theme-toggle";
import {
  TECHNICAL_GUIDE_ANCHORS,
  TECHNICAL_GUIDE_INTRO,
  TECHNICAL_GUIDE_NOT_ADVICE,
  TECHNICAL_GUIDE_SECTIONS,
  TECHNICAL_GUIDE_TITLE,
  type TechnicalGuideBlock,
} from "@/lib/technical-guide/content";

// Feature 199 phase 1 E1: the technical overview guide. A standalone top-level route (outside `_app`), so guests open
// it too. Static content, no API call; the overview card links to it. Not in the public page list (sitemap, llms.txt,
// help assistant corpus) until the overview is turned on in production (slice I).
export const Route = createFileRoute("/technical-guide")({
  head: () => ({
    meta: [{ title: `${TECHNICAL_GUIDE_TITLE} — ساپیو` }, { name: "robots", content: "noindex" }],
  }),
  component: TechnicalGuidePage,
});

const isPlainClick = (event: MouseEvent<HTMLAnchorElement>) =>
  event.button === 0 && !event.metaKey && !event.ctrlKey && !event.shiftKey && !event.altKey;

function goToAnchor(anchor: string) {
  const target = document.getElementById(anchor);
  if (!target) return;
  target.scrollIntoView?.({ block: "start" });
  target.querySelector<HTMLElement>("[data-guide-heading]")?.focus({ preventScroll: true });
}

export function TechnicalGuidePage() {
  const router = useRouter();
  const hash = useLocation({ select: (location) => location.hash });

  useEffect(() => {
    const anchor = decodeURIComponent(hash);
    if (!TECHNICAL_GUIDE_ANCHORS.includes(anchor)) return;
    const frame = window.requestAnimationFrame(() => goToAnchor(anchor));
    return () => window.cancelAnimationFrame(frame);
  }, [hash]);

  const back = (event: MouseEvent<HTMLAnchorElement>) => {
    if (!isPlainClick(event)) return;
    event.preventDefault();
    if (router.history.canGoBack()) router.history.back();
    else void router.navigate({ to: "/" });
  };

  return (
    <main dir="rtl" className="min-h-screen bg-background text-foreground">
      <div className="mx-auto max-w-4xl px-4 pb-10 sm:px-8">
        <div className="flex min-h-17 items-center justify-between gap-3">
          <a
            href="/"
            onClick={back}
            className="flex min-h-11 items-center gap-2 rounded-xl text-sm font-semibold focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-ring"
          >
            <ArrowRight className="size-4" aria-hidden="true" />
            <SapioMark className="size-8 text-emerald" />
            بازگشت به ساپیو
          </a>
          <ThemeToggle className="size-11" />
        </div>

        <header className="rounded-3xl border border-emerald/20 bg-linear-to-bl from-emerald-soft via-surface to-surface p-5 sm:p-8">
          <h1 className="text-2xl font-bold leading-10 sm:text-3xl">{TECHNICAL_GUIDE_TITLE}</h1>
          {TECHNICAL_GUIDE_INTRO.map((paragraph) => (
            <p
              key={paragraph}
              className="mt-3 text-sm leading-7 text-muted-foreground sm:text-base sm:leading-8"
            >
              {paragraph}
            </p>
          ))}
        </header>

        <nav aria-label="فهرست بخش‌ها" className="mt-6" data-testid="technical-guide-index">
          <ul className="flex flex-wrap gap-2">
            {TECHNICAL_GUIDE_SECTIONS.map((block) => (
              <li key={block.id}>
                <a
                  href={`#${block.id}`}
                  className="inline-flex min-h-9 items-center rounded-full border border-border bg-card px-3 text-sm hover:bg-accent focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-ring"
                >
                  {block.title}
                </a>
              </li>
            ))}
          </ul>
        </nav>

        <div className="mt-8 space-y-6">
          {TECHNICAL_GUIDE_SECTIONS.map((block) => (
            <GuideSection key={block.id} block={block} />
          ))}
        </div>

        <p className="mt-8 rounded-2xl bg-muted/40 p-4 text-xs leading-6 text-muted-foreground">
          {TECHNICAL_GUIDE_NOT_ADVICE}
        </p>
      </div>
    </main>
  );
}

function GuideSection({ block }: { block: TechnicalGuideBlock }) {
  return (
    <section
      id={block.id}
      className="scroll-mt-4 rounded-2xl border border-border bg-card p-4 sm:p-6"
      aria-labelledby={`${block.id}-title`}
    >
      <h3
        id={`${block.id}-title`}
        tabIndex={-1}
        data-guide-heading
        className="text-base font-bold focus-visible:outline-none sm:text-lg"
      >
        {block.title}
      </h3>
      {block.paragraphs.map((paragraph) => (
        <p key={paragraph} className="mt-2 text-sm leading-7 text-foreground/90">
          {paragraph}
        </p>
      ))}
      {block.points && (
        <ul className="mt-2 list-disc space-y-1 ps-5 text-sm leading-7 text-muted-foreground">
          {block.points.map((point) => (
            <li key={point}>{point}</li>
          ))}
        </ul>
      )}
      {block.ask && (
        <p className="mt-3 inline-flex items-center gap-1.5 rounded-xl bg-emerald/10 px-3 py-1.5 text-xs text-foreground ring-1 ring-emerald/30">
          <MessageSquareText className="size-3.5 text-emerald" aria-hidden />
          در چت ساپیو بپرسید: «{block.ask}»
        </p>
      )}
    </section>
  );
}
