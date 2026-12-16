import { useEffect, useId, useRef, useState, type KeyboardEvent, type ReactNode } from "react";
import {
  ArrowLeft,
  ChevronDown,
  ChevronUp,
  CircleHelp,
  FileText,
  Gauge,
  Landmark,
  Layers,
  ShieldCheck,
  TrendingUp,
  Users,
  type LucideIcon,
} from "lucide-react";
import {
  QuestionDetail,
  QuestionExampleMark,
  QuestionNewMark,
  QuestionPhrase,
  TopicExperimentalMark,
} from "@/components/app/question-phrase";
import {
  QUESTION_CATALOG_TITLE,
  QUESTION_HEADLINE,
  catalogSummary,
  questionTopicTone,
  type CatalogQuestion,
  type CatalogTopic,
  type QuestionCatalog,
  type QuestionTopicTone,
} from "@/lib/chat/question-catalog";
import { cn } from "@/lib/utils";

/** Desktop icon per topic; a topic the frontend does not know yet gets the question mark. */
const TOPIC_ICONS: Record<string, LucideIcon> = {
  funds: Landmark,
  shareholders: Users,
  valuation: Gauge,
  statements: FileText,
  "production-sales": TrendingUp,
  options: Layers,
  hedge: ShieldCheck,
};

/** Theme-aware classes per tone; literal strings so Tailwind keeps them. */
const TONE_TILES: Record<QuestionTopicTone, string> = {
  emerald: "bg-emerald-soft emerald-ink-text",
  // Darker ink in the light theme keeps the icon at >= 3:1 contrast on its tint.
  gold: "bg-gold/15 text-gold [.light_&]:text-[oklch(0.47_0.11_70)]",
  valuation: "bg-valuation/12 text-valuation",
  neutral: "bg-surface-2 text-muted-foreground",
};

const FOCUS_RING =
  "focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-emerald/45 focus-visible:ring-offset-2 focus-visible:ring-offset-background";

interface NewChatHomeProps {
  /** Undefined while the catalog is loading or after it failed. */
  catalog: QuestionCatalog | undefined;
  failed: boolean;
  onRetry: () => void;
  /** A question is being sent: rows and chips do nothing. */
  disabled: boolean;
  onSelect: (question: CatalogQuestion) => void;
  /** The composer; it keeps its place and its text while the catalog opens and closes. */
  composer: ReactNode;
  /** Change «capability-questions»: each increase opens the catalog (from «همهٔ پرسش‌ها» under a help answer). */
  openRequest?: number;
}

/**
 * The empty new-chat page on the desktop (Feature 183): a large headline that opens the askable question catalog in
 * place, the composer in the middle of the column, and one row of topic chips. Every row of the catalog is a
 * question; there is no menu and no second search box.
 */
export function NewChatHome({
  catalog,
  failed,
  onRetry,
  disabled,
  onSelect,
  composer,
  openRequest = 0,
}: NewChatHomeProps) {
  const [open, setOpen] = useState(false);
  // The topic a chip asked for; it gets the focus and is scrolled into view once the catalog is open.
  const [target, setTarget] = useState<{ topicId: string | null; version: number } | null>(null);
  const panelId = useId();
  const headlineRef = useRef<HTMLButtonElement>(null);
  const titleRef = useRef<HTMLHeadingElement>(null);
  const closed = useRef(false);
  const summary = catalog ? catalogSummary(catalog) : null;

  const topicElementId = (topicId: string) => `${panelId}-topic-${topicId}`;

  function openAt(topicId: string | null) {
    setOpen(true);
    setTarget((current) => ({ topicId, version: (current?.version ?? 0) + 1 }));
  }

  useEffect(() => {
    // Opens once per request; `openAt` only sets state.
    if (openRequest > 0) openAt(null);
  }, [openRequest]);

  function close() {
    closed.current = true;
    setOpen(false);
    setTarget(null);
  }

  // Focus follows the user: into the opened catalog (its title, or the asked topic), back to the headline on close.
  useEffect(() => {
    if (!open || !target) return;
    const heading = target.topicId
      ? document.getElementById(`${topicElementId(target.topicId)}-title`)
      : titleRef.current;
    heading?.focus({ preventScroll: true });
    if (target.topicId) {
      const reduced = window.matchMedia?.("(prefers-reduced-motion: reduce)").matches === true;
      document
        .getElementById(topicElementId(target.topicId))
        ?.scrollIntoView?.({ block: "start", behavior: reduced ? "auto" : "smooth" });
    }
    // `topicElementId` only reads `panelId`, which never changes.
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [open, target]);
  useEffect(() => {
    if (open || !closed.current) return;
    closed.current = false;
    headlineRef.current?.focus();
  }, [open]);

  function onKeyDown(event: KeyboardEvent<HTMLDivElement>) {
    if (event.key !== "Escape" || !open) return;
    // Escape inside the composer belongs to the composer.
    if (event.target instanceof HTMLTextAreaElement || event.target instanceof HTMLInputElement)
      return;
    event.preventDefault();
    close();
  }

  return (
    <div
      dir="rtl"
      onKeyDown={onKeyDown}
      data-testid="new-chat-home"
      data-open={open ? "" : undefined}
      className={cn(
        "@container mx-auto w-full max-w-3xl animate-fade-up",
        open ? "py-2" : "my-auto py-6 md:py-10",
      )}
    >
      {open ? (
        <header className="flex flex-wrap items-start justify-between gap-3 text-right">
          <div className="min-w-0">
            <h1
              ref={titleRef}
              tabIndex={-1}
              className="text-2xl font-extrabold leading-[1.5] text-foreground focus:outline-none"
            >
              {QUESTION_CATALOG_TITLE}
            </h1>
            <SummaryLine summary={summary} className="mt-1" />
          </div>
          <button
            type="button"
            onClick={close}
            aria-expanded="true"
            aria-controls={panelId}
            className={cn(
              "inline-flex min-h-11 cursor-pointer items-center gap-1.5 rounded-full border border-border px-4 text-sm font-medium text-foreground transition-colors hover:bg-surface",
              FOCUS_RING,
            )}
          >
            بستن
            <ChevronUp className="size-4" aria-hidden="true" />
          </button>
        </header>
      ) : (
        <header className="text-center">
          <p className="mb-3 text-sm font-medium text-muted-foreground">
            ساپیو · دستیار هوشمند بازار سرمایه
          </p>
          <h1 className="text-3xl font-extrabold leading-[1.45] text-foreground text-balance @2xl:text-[2.5rem]">
            <button
              ref={headlineRef}
              type="button"
              onClick={() => openAt(null)}
              aria-expanded="false"
              aria-controls={panelId}
              className={cn(
                "group inline-flex cursor-pointer flex-wrap items-center justify-center gap-x-4 gap-y-2 rounded-2xl px-3 py-1 text-balance",
                FOCUS_RING,
              )}
            >
              {QUESTION_HEADLINE}
              <span
                aria-hidden="true"
                className="flex size-11 shrink-0 items-center justify-center rounded-full bg-emerald-soft emerald-ink-text transition-transform duration-200 group-hover:translate-y-0.5 motion-reduce:transition-none motion-reduce:group-hover:translate-y-0"
              >
                <ChevronDown className="size-5" />
              </span>
            </button>
          </h1>
          <SummaryLine summary={summary} className="mt-3 justify-center" />
        </header>
      )}

      <div className={open ? "mt-5" : "mt-7"}>{composer}</div>

      {!open && catalog && catalog.topics.length > 0 && (
        <nav aria-label="موضوع‌ها" className="mt-5 flex flex-wrap justify-center gap-2.5">
          {catalog.topics.map((topic) => (
            <TopicChip
              key={topic.id}
              topic={topic}
              disabled={disabled}
              onClick={() => openAt(topic.id)}
            />
          ))}
        </nav>
      )}

      {/* The region stays mounted so `aria-controls` always points at an element. */}
      <section id={panelId} aria-label="فهرست پرسش‌ها" hidden={!open} className="mt-5 text-right">
        {open &&
          (catalog ? (
            <>
              <nav aria-label="پرش به موضوع" className="flex flex-wrap gap-2">
                {catalog.topics.map((topic) => (
                  <button
                    key={topic.id}
                    type="button"
                    onClick={() => openAt(topic.id)}
                    className={cn(
                      "inline-flex min-h-11 cursor-pointer items-center rounded-full border border-border px-4 text-sm font-medium text-foreground transition-colors hover:bg-surface",
                      FOCUS_RING,
                    )}
                  >
                    {topic.title}
                  </button>
                ))}
              </nav>
              <div className="mt-6 gap-x-12 @2xl:columns-2">
                {catalog.topics.map((topic) => (
                  <TopicSection
                    key={topic.id}
                    id={topicElementId(topic.id)}
                    topic={topic}
                    slotToken={catalog.slotToken}
                    disabled={disabled}
                    onSelect={onSelect}
                  />
                ))}
              </div>
              <p className="mt-2 border-t border-hairline pt-4 text-sm leading-7 text-muted-foreground">
                روی هر پرسش بزنید تا فرستاده شود؛ اگر نماد بخواهد، همان‌جا انتخابش می‌کنید.
              </p>
            </>
          ) : failed ? (
            <div role="alert" className="py-8 text-center text-sm text-muted-foreground">
              <p>فهرست پرسش‌ها بارگذاری نشد.</p>
              <button
                type="button"
                onClick={onRetry}
                className={cn(
                  "mt-3 min-h-11 cursor-pointer rounded-xl bg-surface px-5 font-medium text-foreground ring-1 ring-hairline transition-colors hover:bg-surface-2",
                  FOCUS_RING,
                )}
              >
                تلاش دوباره
              </button>
            </div>
          ) : (
            <p role="status" className="py-8 text-center text-sm text-muted-foreground">
              در حال بارگذاری فهرست پرسش‌ها…
            </p>
          ))}
      </section>
    </div>
  );
}

function SummaryLine({
  summary,
  className,
}: {
  summary: { size: string; fresh: string | null } | null;
  className?: string;
}) {
  if (!summary) return null;
  return (
    <p
      className={cn(
        "flex flex-wrap items-center gap-x-2.5 gap-y-1 text-sm text-muted-foreground font-fanum",
        className,
      )}
      data-testid="question-catalog-summary"
    >
      <span>{summary.size}</span>
      {summary.fresh && (
        <span className="inline-flex items-center gap-1.5 rounded-full bg-emerald-soft px-3 py-0.5 text-[13px] font-bold emerald-ink-text">
          <span aria-hidden="true" className="size-1.5 rounded-full bg-emerald" />
          {summary.fresh}
        </span>
      )}
    </p>
  );
}

function TopicChip({
  topic,
  disabled,
  onClick,
}: {
  topic: CatalogTopic;
  disabled: boolean;
  onClick: () => void;
}) {
  const Icon = TOPIC_ICONS[topic.id] ?? CircleHelp;
  return (
    <button
      type="button"
      onClick={onClick}
      disabled={disabled}
      className={cn(
        "inline-flex min-h-11 cursor-pointer items-center gap-2 rounded-full border px-4 text-[15px] font-medium text-foreground transition-colors hover:bg-surface disabled:pointer-events-none disabled:opacity-50",
        topic.isNew ? "border-emerald/45 bg-emerald-soft/60" : "border-border",
        topic.experimentalNote && "relative",
        FOCUS_RING,
      )}
    >
      <Icon className="size-[18px] text-muted-foreground" aria-hidden="true" />
      {topic.title}
      {topic.isNew && <span className="text-xs font-bold emerald-ink-text">تازه</span>}
      {topic.experimentalNote && (
        // Sits on the chip's top edge like a tag, so the chip keeps one inline mark and its size.
        <span
          className="absolute -top-2 left-4 rounded-full border border-gold/45 bg-background px-1.5 text-[10.5px] font-bold leading-4 gold-ink-text"
          data-testid="topic-experimental-mark"
        >
          آزمایشی
        </span>
      )}
    </button>
  );
}

function TopicSection({
  id,
  topic,
  slotToken,
  disabled,
  onSelect,
}: {
  id: string;
  topic: CatalogTopic;
  slotToken: string;
  disabled: boolean;
  onSelect: (question: CatalogQuestion) => void;
}) {
  const Icon = TOPIC_ICONS[topic.id] ?? CircleHelp;
  const allNew = topic.questions.every((question) => question.isNew);
  return (
    <section
      id={id}
      aria-labelledby={`${id}-title`}
      className="mb-7 scroll-mt-4 break-inside-avoid"
      data-testid="question-topic"
    >
      <div className="flex items-center gap-2.5 pb-2">
        <span
          aria-hidden="true"
          className={cn(
            "flex size-9 shrink-0 items-center justify-center rounded-[10px]",
            TONE_TILES[questionTopicTone(topic.id)],
          )}
        >
          <Icon className="size-[18px]" />
        </span>
        <h2
          id={`${id}-title`}
          tabIndex={-1}
          className="text-[17px] font-bold text-foreground focus:outline-none"
        >
          {topic.title}
        </h2>
        {topic.isNew && <QuestionNewMark />}
        {topic.experimentalNote && <TopicExperimentalMark />}
      </div>
      {topic.experimentalNote && (
        <p className="pb-2 text-[13px] leading-5 text-muted-foreground">{topic.experimentalNote}</p>
      )}
      <ul>
        {topic.questions.map((question) => (
          <li key={question.id}>
            <button
              type="button"
              onClick={() => onSelect(question)}
              disabled={disabled}
              aria-haspopup={
                question.slot === "symbol" || question.slot === "hedge" ? "dialog" : undefined
              }
              className="group flex min-h-12 w-full cursor-pointer items-center gap-3 border-t border-hairline px-1 py-2 text-right transition-colors hover:bg-surface focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-inset focus-visible:ring-emerald/45 disabled:pointer-events-none disabled:opacity-50"
            >
              <span className="min-w-0 flex-1">
                <span className="block text-base leading-7 text-foreground">
                  <QuestionPhrase question={question} slotToken={slotToken} />
                </span>
                {question.detail && (
                  <QuestionDetail
                    detail={question.detail}
                    className="block text-[13px] leading-5"
                  />
                )}
              </span>
              {question.isFixedExample && <QuestionExampleMark />}
              {question.isNew && !allNew && <QuestionNewMark />}
              <ArrowLeft
                className="size-4 shrink-0 text-muted-foreground transition-transform duration-200 group-hover:-translate-x-0.5 motion-reduce:transition-none motion-reduce:group-hover:translate-x-0"
                aria-hidden="true"
              />
            </button>
          </li>
        ))}
      </ul>
    </section>
  );
}
