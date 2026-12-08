import { Link, useLocation, useRouter } from "@tanstack/react-router";
import {
  ArrowRight,
  BookOpenText,
  ChevronDown,
  Copy,
  List,
  MessageSquareText,
  Search,
} from "lucide-react";
import {
  createContext,
  useCallback,
  useContext,
  useEffect,
  useId,
  useMemo,
  useRef,
  useState,
  type MouseEvent,
  type ReactNode,
} from "react";
import { SapioMark } from "@/components/app/sapio-mark";
import { ThemeToggle } from "@/components/app/theme-toggle";
import { isAuthenticated } from "@/integrations/financial-copilot/auth";
import { clientMobileRedirectTarget, readExperiencePreference } from "@/lib/experience/client";
import {
  OPTIONS_GUIDE_FAQ,
  OPTIONS_GUIDE_LEVELS,
  OPTIONS_GUIDE_SECTIONS,
  OPTIONS_GUIDE_TEXT,
  optionsGuideSectionNumber,
  optionsGuideSectionsOf,
  searchOptionsGuideGlossary,
  type OptionsGuideSection,
} from "@/lib/options-guide/content";
import {
  isOptionsGuideAnchor,
  OPTIONS_GUIDE_TITLE,
  optionsGuideHref,
  optionsGuideReturnPath,
  type OptionsGuideAnchor,
  type OptionsGuideSource,
} from "@/lib/options-guide/navigation";
import { toPersianNumerals } from "@/lib/format/persian";
import { cn } from "@/lib/utils";
import { OptionsGuideDiagram } from "./options-guide-diagram";

/*
 * Feature 173: the public options learning guide. Static content from `lib/options-guide/content.ts`, no API call.
 * An anchor in the address (`#greeks`) scrolls to that section and moves focus to its heading; index links do the same
 * and replace the address's anchor without adding a history entry, so «بازگشت به ساپیو» still returns to the answer
 * the reader came from.
 */

const T = OPTIONS_GUIDE_TEXT;
const control =
  "inline-flex min-h-11 items-center justify-center gap-2 rounded-xl px-3 py-2 text-sm font-semibold focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-ring";
const secondary = `${control} border border-border bg-card text-foreground hover:bg-accent`;
const primary = `${control} bg-primary text-primary-foreground hover:brightness-110`;
const indexLink =
  "flex min-h-11 items-center gap-2 rounded-lg px-2 py-1.5 text-sm leading-6 text-foreground hover:bg-accent focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-ring lg:min-h-9";

const fill = (template: string, ...values: string[]) =>
  values.reduce((text, value, index) => text.replace(`{${index}}`, value), template);

const isPlainClick = (event: MouseEvent<HTMLAnchorElement>) =>
  event.button === 0 && !event.metaKey && !event.ctrlKey && !event.shiftKey && !event.altKey;

/** Scrolls to a section (or the glossary or questions) and focuses its heading. */
function goToAnchor(anchor: OptionsGuideAnchor) {
  const target = document.getElementById(anchor);
  if (!target) return;
  target.scrollIntoView?.({ block: "start" });
  target.querySelector<HTMLElement>("[data-guide-heading]")?.focus({ preventScroll: true });
}

type AnchorClick = (
  anchor: OptionsGuideAnchor,
  after?: () => void,
) => (event: MouseEvent<HTMLAnchorElement>) => void;

const AnchorClickContext = createContext<AnchorClick>(() => () => {});

export function OptionsGuidePage({
  source,
  ending,
}: {
  source?: OptionsGuideSource;
  /** What the route adds after the last paragraph. */
  ending?: ReactNode;
}) {
  const router = useRouter();
  const hash = useLocation({ select: (location) => location.hash });
  const [indexOpen, setIndexOpen] = useState(false);

  useEffect(() => {
    const anchor = decodeURIComponent(hash);
    if (!isOptionsGuideAnchor(anchor)) return;
    const frame = window.requestAnimationFrame(() => goToAnchor(anchor));
    return () => window.cancelAnimationFrame(frame);
  }, [hash]);

  const anchorClick = useCallback<AnchorClick>(
    (anchor, after) => (event) => {
      if (!isPlainClick(event)) return;
      event.preventDefault();
      after?.();
      goToAnchor(anchor);
      // Replace, not push: the anchor changes but «بازگشت» still returns to where the reader came from.
      void router.navigate({
        to: "/options-guide",
        search: source ? { source } : {},
        hash: anchor,
        replace: true,
        resetScroll: false,
        hashScrollIntoView: false,
      });
    },
    [router, source],
  );

  const returnPath = optionsGuideReturnPath(source);
  const back = (event: MouseEvent<HTMLAnchorElement>) => {
    if (!isPlainClick(event)) return;
    event.preventDefault();
    if (router.history.canGoBack()) router.history.back();
    else void router.navigate({ to: returnPath });
  };

  return (
    <AnchorClickContext.Provider value={anchorClick}>
      <main dir="rtl" className="min-h-screen bg-background text-foreground">
        <div className="mx-auto max-w-7xl px-4 pb-10 sm:px-8">
          <div className="flex min-h-17 items-center justify-between gap-3">
            <a
              href={returnPath}
              onClick={back}
              className="flex min-h-11 items-center gap-2 rounded-xl text-sm font-semibold focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-ring"
            >
              <ArrowRight className="size-4" aria-hidden="true" />
              <SapioMark className="size-8 text-emerald" />
              {T.back}
            </a>
            <ThemeToggle className="size-11" />
          </div>

          <header className="rounded-3xl border border-emerald/20 bg-linear-to-bl from-emerald-soft via-surface to-surface p-5 sm:p-8 lg:p-10">
            <h1 className="text-3xl leading-tight font-bold text-balance sm:text-4xl">
              {OPTIONS_GUIDE_TITLE}
            </h1>
            <p className="mt-4 max-w-3xl text-base leading-8 text-muted-foreground">{T.intro}</p>
            <nav aria-label={T.levels} className="mt-5 grid gap-2 sm:grid-cols-3">
              {OPTIONS_GUIDE_LEVELS.map((level) => {
                const first = optionsGuideSectionsOf(level.id)[0];
                return (
                  <a
                    key={level.id}
                    href={`#${first.anchor}`}
                    onClick={anchorClick(first.anchor)}
                    className="block min-h-11 rounded-2xl border border-border bg-card p-3 hover:bg-accent focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-ring"
                  >
                    <span className="block font-bold">{level.title}</span>
                    <span className="mt-1 block text-sm leading-6 text-muted-foreground">
                      {level.summary}
                    </span>
                  </a>
                );
              })}
            </nav>
          </header>

          <div className="mt-6 lg:hidden">
            <button
              type="button"
              aria-expanded={indexOpen}
              aria-controls="options-guide-index-mobile"
              onClick={() => setIndexOpen((open) => !open)}
              className={cn(secondary, "w-full justify-between")}
            >
              <span className="inline-flex items-center gap-2">
                <List className="size-4" aria-hidden="true" />
                {T.index}
              </span>
              <ChevronDown
                className={cn("size-4 transition-transform", indexOpen && "rotate-180")}
                aria-hidden="true"
              />
            </button>
            <div
              id="options-guide-index-mobile"
              hidden={!indexOpen}
              className="mt-2 rounded-2xl border border-border bg-card p-2"
            >
              <GuideIndex label={T.index} onNavigate={() => setIndexOpen(false)} />
            </div>
          </div>

          <div className="mt-6 grid items-start gap-6 lg:grid-cols-[16rem_minmax(0,1fr)] xl:grid-cols-[18rem_minmax(0,1fr)]">
            <aside className="sticky top-4 hidden max-h-[calc(100dvh-2rem)] overflow-y-auto rounded-2xl border border-border bg-card p-2 lg:block">
              <GuideIndex label={T.index} />
            </aside>

            <div className="min-w-0 space-y-10">
              {OPTIONS_GUIDE_LEVELS.map((level) => (
                <section key={level.id} aria-labelledby={`level-${level.id}`} className="space-y-4">
                  <div>
                    <h2 id={`level-${level.id}`} className="text-2xl font-bold">
                      {level.title}
                    </h2>
                    <p className="mt-1 text-sm leading-7 text-muted-foreground">{level.summary}</p>
                  </div>
                  {optionsGuideSectionsOf(level.id).map((section) => (
                    <GuideSection key={section.anchor} section={section} source={source} />
                  ))}
                </section>
              ))}

              <Glossary />

              <section id="faq" aria-labelledby="faq-title" className="scroll-mt-4">
                <h2
                  id="faq-title"
                  tabIndex={-1}
                  data-guide-heading
                  className="text-2xl font-bold focus:outline-none"
                >
                  {T.faq}
                </h2>
                <div className="mt-4 space-y-2">
                  {OPTIONS_GUIDE_FAQ.map((item) => (
                    <details
                      key={item.question}
                      className="group rounded-2xl border border-border bg-card px-4"
                    >
                      <summary className="flex min-h-12 cursor-pointer items-center justify-between gap-3 py-2 font-semibold focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-ring [&::-webkit-details-marker]:hidden">
                        {item.question}
                        <ChevronDown
                          className="size-4 shrink-0 transition-transform group-open:rotate-180"
                          aria-hidden="true"
                        />
                      </summary>
                      <p className="pb-4 leading-8 text-muted-foreground">{item.answer}</p>
                    </details>
                  ))}
                </div>
              </section>

              <p className="rounded-2xl border border-border bg-surface p-4 text-sm leading-7 text-muted-foreground">
                {T.closing}
              </p>
              {ending}
            </div>
          </div>
        </div>
      </main>
    </AnchorClickContext.Provider>
  );
}

function GuideIndex({ label, onNavigate }: { label: string; onNavigate?: () => void }) {
  const anchorClick = useContext(AnchorClickContext);
  return (
    <nav aria-label={label}>
      {OPTIONS_GUIDE_LEVELS.map((level) => (
        <div key={level.id} className="mb-2">
          <p className="px-2 pt-2 pb-1 text-xs font-bold text-muted-foreground">{level.title}</p>
          <ol>
            {optionsGuideSectionsOf(level.id).map((section) => (
              <li key={section.anchor}>
                <a
                  href={`#${section.anchor}`}
                  onClick={anchorClick(section.anchor, onNavigate)}
                  className={indexLink}
                >
                  <span className="w-6 shrink-0 text-xs text-muted-foreground tabular-nums">
                    {toPersianNumerals(optionsGuideSectionNumber(section.anchor))}
                  </span>
                  <span className="min-w-0">{section.title}</span>
                </a>
              </li>
            ))}
          </ol>
        </div>
      ))}
      <div className="border-t border-border pt-2">
        <a href="#glossary" onClick={anchorClick("glossary", onNavigate)} className={indexLink}>
          {T.glossary}
        </a>
        <a href="#faq" onClick={anchorClick("faq", onNavigate)} className={indexLink}>
          {T.faq}
        </a>
      </div>
    </nav>
  );
}

function GuideSection({
  section,
  source,
}: {
  section: OptionsGuideSection;
  source?: OptionsGuideSource;
}) {
  const level = OPTIONS_GUIDE_LEVELS.find((item) => item.id === section.level)!;
  const titleId = `${section.anchor}-title`;
  return (
    <article
      id={section.anchor}
      aria-labelledby={titleId}
      className="scroll-mt-4 rounded-2xl border border-border bg-card p-4 shadow-sm sm:p-6"
      data-testid="options-guide-section"
    >
      <p className="text-xs font-semibold text-muted-foreground">
        {fill(T.sectionNumber, toPersianNumerals(optionsGuideSectionNumber(section.anchor)))} ·{" "}
        {level.title}
      </p>
      <h3
        id={titleId}
        tabIndex={-1}
        data-guide-heading
        className="mt-1 text-xl leading-9 font-bold focus:outline-none sm:text-2xl"
      >
        {section.title}
        {section.english && (
          <>
            {" "}
            <span lang="en" dir="ltr" className="text-base font-normal text-muted-foreground">
              ({section.english})
            </span>
          </>
        )}
      </h3>
      <div className="mt-3 max-w-3xl space-y-3 leading-8">
        {section.paragraphs.map((paragraph) => (
          <p key={paragraph}>{paragraph}</p>
        ))}
      </div>
      {section.terms && (
        <dl className="mt-4 grid max-w-3xl gap-2">
          {section.terms.map((term) => (
            <div key={term.name} className="rounded-xl border border-border bg-surface p-3">
              <dt className="font-bold">
                {term.name}{" "}
                <span lang="en" dir="ltr" className="text-sm font-normal text-muted-foreground">
                  ({term.english})
                </span>
              </dt>
              <dd className="mt-1 leading-7">{term.text}</dd>
            </div>
          ))}
        </dl>
      )}
      {section.diagrams && (
        <div
          className={cn(
            "mt-4 grid gap-3",
            section.diagrams.length > 1 && "sm:grid-cols-2",
            section.diagrams.length === 1 && "max-w-md",
          )}
        >
          {section.diagrams.map((kind) => (
            <OptionsGuideDiagram key={kind} kind={kind} />
          ))}
        </div>
      )}
      <div className="mt-4 max-w-3xl rounded-xl border border-border bg-surface p-3 sm:p-4">
        <p className="text-sm font-bold">{T.example}</p>
        <div className="mt-1 space-y-1 leading-8">
          {section.example.map((line) => (
            <p key={line}>{line}</p>
          ))}
        </div>
      </div>
      <SampleQuestion section={section} source={source} />
    </article>
  );
}

function SampleQuestion({
  section,
  source,
}: {
  section: OptionsGuideSection;
  source?: OptionsGuideSource;
}) {
  const router = useRouter();
  const [copyStatus, setCopyStatus] = useState("");
  const [opening, setOpening] = useState(false);
  const [error, setError] = useState("");
  const questionRef = useRef<HTMLParagraphElement>(null);

  async function copy() {
    setError("");
    try {
      await navigator.clipboard.writeText(section.question);
      setCopyStatus(T.copied);
    } catch {
      const selection = window.getSelection();
      if (!selection || !questionRef.current) return;
      const range = document.createRange();
      range.selectNodeContents(questionRef.current);
      selection.removeAllRanges();
      selection.addRange(range);
      setCopyStatus(T.selected);
    }
  }

  async function open() {
    setOpening(true);
    setError("");
    const experience: OptionsGuideSource =
      clientMobileRedirectTarget("/chat") === "/m"
        ? "mobile"
        : (source ?? readExperiencePreference() ?? "desktop");
    try {
      if (!(await isAuthenticated())) {
        await router.navigate({
          to: "/auth",
          search: { redirect: optionsGuideHref(experience, section.anchor) },
        });
        return;
      }
      // The question travels in router state: an editable draft, never sent and never in the address.
      await router.navigate({
        to: experience === "mobile" ? "/m" : "/chat",
        state: { prefillQuestion: section.question },
      });
    } catch {
      setError(T.openFailed);
    } finally {
      setOpening(false);
    }
  }

  return (
    <div className="mt-4 max-w-3xl rounded-xl bg-emerald-soft p-3 sm:p-4">
      <p className="flex items-center gap-2 text-sm font-bold emerald-ink-text">
        <MessageSquareText className="size-4" aria-hidden="true" />
        {T.inSapio}
      </p>
      <p className="mt-1 leading-8">{section.inSapio}</p>
      {section.inSapioGuide && (
        <p className="mt-1">
          <Link
            to={section.inSapioGuide.path}
            hash={section.inSapioGuide.hash}
            data-testid="options-guide-in-sapio-guide"
            className="inline-flex min-h-11 items-center gap-1.5 font-semibold emerald-ink-text underline-offset-4 hover:underline focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-ring sm:min-h-8"
          >
            <BookOpenText className="size-4 shrink-0" aria-hidden="true" />
            {section.inSapioGuide.title}
          </Link>
        </p>
      )}
      <div className="mt-3 flex flex-wrap items-end justify-between gap-3">
        <div className="min-w-0 flex-[1_1_16rem]">
          <p className="text-sm font-semibold emerald-ink-text">{T.sampleQuestion}</p>
          <p ref={questionRef} className="mt-1 font-medium" data-testid="options-guide-question">
            {section.question}
          </p>
          {/* Plain foreground: the muted color is under 4.5:1 on the soft emerald panel. */}
          <p className="mt-1 text-xs leading-6 text-foreground">{T.sampleNote}</p>
        </div>
        <div className="flex flex-wrap gap-2">
          <button type="button" onClick={copy} className={secondary}>
            <Copy className="size-4" aria-hidden="true" /> {T.copy}
          </button>
          <button
            type="button"
            onClick={open}
            disabled={opening}
            className={`${primary} disabled:opacity-60`}
          >
            {opening ? T.opening : T.open}
          </button>
        </div>
        <span role="status" className={copyStatus ? "basis-full text-sm" : "sr-only"}>
          {copyStatus}
        </span>
        {error && (
          <p role="alert" className="basis-full text-sm text-destructive">
            {error}
          </p>
        )}
      </div>
    </div>
  );
}

function Glossary() {
  const anchorClick = useContext(AnchorClickContext);
  const [query, setQuery] = useState("");
  const inputId = useId();
  const entries = useMemo(() => searchOptionsGuideGlossary(query), [query]);
  const titleOf = useCallback(
    (anchor: OptionsGuideSection["anchor"]) =>
      OPTIONS_GUIDE_SECTIONS.find((section) => section.anchor === anchor)?.title ?? anchor,
    [],
  );

  return (
    <section id="glossary" aria-labelledby="glossary-title" className="scroll-mt-4">
      <h2
        id="glossary-title"
        tabIndex={-1}
        data-guide-heading
        className="text-2xl font-bold focus:outline-none"
      >
        {T.glossary}
      </h2>
      <div className="mt-3 max-w-xl">
        <label htmlFor={inputId} className="text-sm font-semibold">
          {T.glossarySearch}
        </label>
        <div className="relative mt-1">
          <Search
            className="pointer-events-none absolute top-1/2 right-3 size-4 -translate-y-1/2 text-muted-foreground"
            aria-hidden="true"
          />
          <input
            id={inputId}
            type="search"
            value={query}
            onChange={(event) => setQuery(event.target.value)}
            placeholder={T.glossaryPlaceholder}
            aria-describedby={`${inputId}-count`}
            className="min-h-11 w-full rounded-xl border border-border bg-card py-2 ps-9 pe-3 text-base placeholder:text-muted-foreground focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-ring"
          />
        </div>
        <p id={`${inputId}-count`} role="status" className="mt-2 text-sm text-muted-foreground">
          {entries.length > 0
            ? fill(T.glossaryCount, toPersianNumerals(entries.length))
            : T.glossaryEmpty}
        </p>
      </div>
      <dl className="mt-3 grid gap-2 md:grid-cols-2" data-testid="options-guide-glossary">
        {entries.map((entry) => (
          <div key={entry.term} className="min-w-0 rounded-xl border border-border bg-card p-3">
            <dt className="font-bold">
              {entry.term}{" "}
              <span lang="en" dir="ltr" className="text-sm font-normal text-muted-foreground">
                ({entry.english})
              </span>
            </dt>
            <dd className="mt-1 leading-7">{entry.definition}</dd>
            <dd className="mt-1">
              <a
                href={`#${entry.section}`}
                onClick={anchorClick(entry.section)}
                className="inline-flex min-h-11 items-center text-sm font-semibold emerald-ink-text underline-offset-4 hover:underline focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-ring lg:min-h-8"
              >
                {fill(T.glossarySection, titleOf(entry.section))}
              </a>
            </dd>
          </div>
        ))}
      </dl>
    </section>
  );
}
