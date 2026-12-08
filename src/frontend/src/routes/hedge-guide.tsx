import { createFileRoute, Link, useLocation, useRouter } from "@tanstack/react-router";
import { ArrowRight, MessageSquareText } from "lucide-react";
import { useEffect, type MouseEvent, type ReactNode } from "react";
import { SapioMark } from "@/components/app/sapio-mark";
import { ThemeToggle } from "@/components/app/theme-toggle";
import {
  HEDGE_GUIDE_ANCHORS,
  HEDGE_GUIDE_ANSWER_INTRO,
  HEDGE_GUIDE_ANSWER_TITLE,
  HEDGE_GUIDE_ASK,
  HEDGE_GUIDE_FAQ,
  HEDGE_GUIDE_FAQ_TITLE,
  HEDGE_GUIDE_INTRO,
  HEDGE_GUIDE_NOT_ADVICE,
  HEDGE_GUIDE_PARTS,
  HEDGE_GUIDE_TITLE,
  HEDGE_GUIDE_WHAT,
  type HedgeGuideAnchor,
} from "@/lib/hedge-guide/content";
import { publicPageHead } from "@/lib/seo/head";

// Feature 188 change hedge-guide: the public «راهنمای پوشش ریسک». A standalone top-level route (outside `_app`), so
// guests open it too. Static content, no API call; the hedge answer card links to `#answer`.
export const Route = createFileRoute("/hedge-guide")({
  head: () => publicPageHead("/hedge-guide", { faq: HEDGE_GUIDE_FAQ }),
  component: HedgeGuidePage,
});

const SECTION_TITLES: Record<HedgeGuideAnchor, string> = {
  what: HEDGE_GUIDE_WHAT.title,
  ask: HEDGE_GUIDE_ASK.title,
  answer: HEDGE_GUIDE_ANSWER_TITLE,
  faq: HEDGE_GUIDE_FAQ_TITLE,
};

const isPlainClick = (event: MouseEvent<HTMLAnchorElement>) =>
  event.button === 0 && !event.metaKey && !event.ctrlKey && !event.shiftKey && !event.altKey;

function goToAnchor(anchor: string) {
  const target = document.getElementById(anchor);
  if (!target) return;
  target.scrollIntoView?.({ block: "start" });
  target.querySelector<HTMLElement>("[data-guide-heading]")?.focus({ preventScroll: true });
}

const isAnchor = (value: string): value is HedgeGuideAnchor =>
  (HEDGE_GUIDE_ANCHORS as readonly string[]).includes(value);

export function HedgeGuidePage() {
  const router = useRouter();
  const hash = useLocation({ select: (location) => location.hash });

  useEffect(() => {
    const anchor = decodeURIComponent(hash);
    if (!isAnchor(anchor)) return;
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
          <h1 className="text-2xl font-bold leading-10 sm:text-3xl">{HEDGE_GUIDE_TITLE}</h1>
          <p className="mt-3 text-sm leading-7 text-muted-foreground sm:text-base sm:leading-8">
            {HEDGE_GUIDE_INTRO}
          </p>
        </header>

        <nav aria-label="فهرست بخش‌ها" className="mt-6" data-testid="hedge-guide-index">
          <ul className="flex flex-wrap gap-2">
            {HEDGE_GUIDE_ANCHORS.map((anchor) => (
              <li key={anchor}>
                <a
                  href={`#${anchor}`}
                  className="inline-flex min-h-11 items-center rounded-full border border-border bg-card px-3 text-sm hover:bg-accent focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-ring sm:min-h-9"
                >
                  {SECTION_TITLES[anchor]}
                </a>
              </li>
            ))}
          </ul>
        </nav>

        <div className="mt-8 space-y-6">
          <GuideSection id="what">
            {HEDGE_GUIDE_WHAT.paragraphs.map((paragraph) => (
              <p key={paragraph} className="mt-2 text-sm leading-7 text-foreground/90">
                {paragraph}
              </p>
            ))}
            <p className="mt-3 text-sm">
              <Link
                to="/options-guide"
                hash="protective-put"
                className="inline-flex min-h-11 items-center font-semibold emerald-ink-text underline-offset-4 hover:underline focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-ring sm:min-h-8"
              >
                {HEDGE_GUIDE_WHAT.conceptLink}
              </Link>
            </p>
          </GuideSection>

          <GuideSection id="ask">
            <h4 className="mt-3 text-sm font-bold">{HEDGE_GUIDE_ASK.formTitle}</h4>
            <ol className="mt-2 list-decimal space-y-1 ps-5 text-sm leading-7 text-foreground/90">
              {HEDGE_GUIDE_ASK.formSteps.map((step) => (
                <li key={step}>{step}</li>
              ))}
            </ol>
            <h4 className="mt-4 text-sm font-bold">{HEDGE_GUIDE_ASK.chatTitle}</h4>
            <p className="mt-2 text-sm leading-7 text-foreground/90">{HEDGE_GUIDE_ASK.chatText}</p>
            <ul className="mt-2 flex flex-col items-start gap-2">
              {HEDGE_GUIDE_ASK.chatExamples.map((example) => (
                <li
                  key={example}
                  className="inline-flex items-center gap-1.5 rounded-xl bg-emerald/10 px-3 py-1.5 text-xs text-foreground ring-1 ring-emerald/30"
                >
                  <MessageSquareText className="size-3.5 text-emerald" aria-hidden />«{example}»
                </li>
              ))}
            </ul>
            <p className="mt-3 text-sm leading-7 text-muted-foreground">
              {HEDGE_GUIDE_ASK.extrasText}
            </p>
            <h4 className="mt-4 text-sm font-bold">{HEDGE_GUIDE_ASK.costTitle}</h4>
            <p className="mt-2 text-sm leading-7 text-foreground/90">{HEDGE_GUIDE_ASK.cost}</p>
          </GuideSection>

          <GuideSection id="answer">
            <p className="mt-2 text-sm leading-7 text-muted-foreground">
              {HEDGE_GUIDE_ANSWER_INTRO}
            </p>
            <dl className="mt-3 space-y-3" data-testid="hedge-guide-parts">
              {HEDGE_GUIDE_PARTS.map((part) => (
                <div key={part.label} className="rounded-xl bg-muted/40 p-3">
                  <dt className="text-sm font-bold">{part.label}</dt>
                  <dd className="mt-1 text-sm leading-7 text-foreground/90">{part.text}</dd>
                </div>
              ))}
            </dl>
          </GuideSection>

          <GuideSection id="faq">
            <dl className="mt-2 space-y-3">
              {HEDGE_GUIDE_FAQ.map((item) => (
                <div key={item.question}>
                  <dt className="text-sm font-bold">{item.question}</dt>
                  <dd className="mt-1 text-sm leading-7 text-foreground/90">{item.answer}</dd>
                </div>
              ))}
            </dl>
          </GuideSection>
        </div>

        <p className="mt-8 rounded-2xl bg-muted/40 p-4 text-xs leading-6 text-muted-foreground">
          {HEDGE_GUIDE_NOT_ADVICE}
        </p>
      </div>
    </main>
  );
}

function GuideSection({ id, children }: { id: HedgeGuideAnchor; children: ReactNode }) {
  return (
    <section
      id={id}
      className="scroll-mt-4 rounded-2xl border border-border bg-card p-4 sm:p-6"
      aria-labelledby={`${id}-title`}
    >
      <h2
        id={`${id}-title`}
        tabIndex={-1}
        data-guide-heading
        className="text-base font-bold focus-visible:outline-none sm:text-lg"
      >
        {SECTION_TITLES[id]}
      </h2>
      {children}
    </section>
  );
}
