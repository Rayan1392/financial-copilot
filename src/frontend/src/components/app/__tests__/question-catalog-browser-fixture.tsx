import { useCallback, useState } from "react";
import { createRoot } from "react-dom/client";
import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { NewChatHome } from "../new-chat-home";
import { ComposerFinePrint, PromptInput } from "../prompt-input";
import { QuestionSymbolPickerDialog } from "../question-symbol-picker-dialog";
import { MobileComposer } from "@/components/mobile/mobile-composer";
import { QuestionCatalogSheet } from "@/components/mobile/question-catalog-sheet";
import { QuestionHeadline } from "@/components/mobile/question-headline";
import type {
  CatalogQuestion,
  ComposerSeed,
  QuestionCatalog,
  QuestionSlot,
} from "@/lib/chat/question-catalog";
import { useComposerSeed } from "@/lib/chat/use-composer-seed";
import { useQuestionSelection } from "@/lib/chat/use-question-selection";
import "../../../styles.css";

// Browser fixture of the askable question catalog (Feature 183):
// ?view=desktop|mobile&state=ready|loading|failed&watch=1|0. The desktop view repeats the empty `/chat` page with its
// symbol picker dialog; the mobile view repeats the `/m` home with the catalog sheet. What a row or the picker sends
// is written to the «sent» line. The catalog below is sample data in the shape the API returns.
const params = new URLSearchParams(location.search);
const mobile = params.get("view") === "mobile";
const state = params.get("state") ?? "ready";
const watchlistSymbols = params.get("watch") === "1" ? ["شپنا", "فملی"] : [];

const SLOT = "{slot}";
function q(
  id: string,
  display: string,
  slot: QuestionSlot = "none",
  example: string | null = null,
  extra: Partial<CatalogQuestion> = {},
): CatalogQuestion {
  return {
    id,
    display,
    question: display,
    slot,
    example,
    detail: null,
    isFixedExample: false,
    isNew: false,
    ...extra,
  };
}

const CATALOG: QuestionCatalog = {
  questionCount: 19,
  topicCount: 6,
  newQuestionCount: 5,
  slotToken: SLOT,
  topics: [
    {
      id: "funds",
      title: "صندوق‌ها",
      isNew: true,
      experimentalNote:
        "پرتفوی همه‌ی صندوق‌ها هنوز وارد ساپیو نشده و پاسخ‌ها ممکن است کامل نباشند.",
      questions: [
        q("fund-holders", `کدام صندوق‌ها ${SLOT} دارند؟`, "symbol", "فولاد", { isNew: true }),
        q("fund-entered", `کدام صندوق‌ها وارد ${SLOT} شدند؟`, "symbol", "فملی", { isNew: true }),
        q("fund-exited", `کدام صندوق‌ها از ${SLOT} خارج شدند؟`, "symbol", "فملی", { isNew: true }),
        q("fund-portfolio", `پرتفوی ${SLOT}`, "fund", "اهرم", { isNew: true }),
      ],
    },
    {
      id: "shareholders",
      title: "سهامداران",
      isNew: true,
      experimentalNote: null,
      questions: [
        q("major-shareholders", `سهامداران عمده ${SLOT}`, "symbol", "فولاد", { isNew: true }),
      ],
    },
    {
      id: "valuation",
      title: "ارزش‌گذاری",
      isNew: false,
      experimentalNote: null,
      questions: [
        q("valuation-gauges", `گیج‌های ارزش‌گذاری ${SLOT}`, "symbol", "گدنا", {
          detail: "P/E · P/S · قیمت تعادلی",
        }),
        q("industry-comparison", `${SLOT} را با صنعت خودش مقایسه کن`, "symbol", "شاراک"),
      ],
    },
    {
      id: "statements",
      title: "صورت‌های مالی",
      isNew: false,
      experimentalNote: null,
      questions: [
        q("quarterly-report", `عملکرد مالی فصلی ${SLOT}`, "symbol", "فولاد", {
          question: `عملکرد مالی فصلی ${SLOT} را بررسی کن`,
        }),
        q("balance-sheet", `صورت وضعیت مالی ${SLOT}`, "symbol", "فاذر", {
          question: `صورت وضعیت مالی ${SLOT} را بررسی کن`,
        }),
        q("cash-flow", `جریان وجه نقد ${SLOT}`, "symbol", "اخابر"),
      ],
    },
    {
      id: "production-sales",
      title: "تولید و فروش",
      isNew: false,
      experimentalNote: null,
      questions: [
        q("monthly-sales", `روند فروش ماهانه ${SLOT}`, "symbol", "کگهر", {
          question: `روند فروش ماهانه ${SLOT} را نشان بده`,
        }),
        q("production-sales-trend", `روند تولید و فروش ${SLOT}`, "symbol", "شگویا"),
        q("sales-mix", "ترکیب فروش محصولات کگهر", "none", null, {
          question: "ترکیب فروش محصولات کگهر را بررسی کن",
          isFixedExample: true,
        }),
        q("product-trend", "روند فروش گندله کگهر در ۱۲ ماههٔ اخیر", "none", null, {
          question: "روند فروش گندله کگهر در ۱۲ ماهه اخیر چطور بوده؟",
          isFixedExample: true,
        }),
        q("ranking", "رتبه‌بندی گزارش‌های ماهانه", "none", null, {
          question: "رتبه‌بندی گزارش‌های ماهانه را نشان بده",
        }),
      ],
    },
    {
      id: "options",
      title: "اختیار معامله",
      isNew: false,
      experimentalNote: null,
      questions: [
        q("option-calls", `اختیار خرید ${SLOT}`, "symbol", "اخابر", {
          detail: "هزینهٔ مؤثر · سربه‌سر · نرخ ضمنی",
        }),
        q("option-contract-analysis", `تحلیل ${SLOT}`, "contract", "ضمخا۹۰۲۱"),
        q("option-volatility", `نوسان ضمنی و تاریخی ${SLOT}`, "symbol", "اخابر"),
        q("option-scenario", `سود و زیان ${SLOT} در سررسید`, "contract", "ضمخا۹۰۲۱"),
      ],
    },
  ],
};

const catalog = state === "ready" ? CATALOG : undefined;
const failed = state === "failed";

function useSent() {
  const [sent, setSent] = useState<string[]>([]);
  const send = useCallback((text: string) => setSent((current) => [...current, text]), []);
  return { sent, send };
}

function Sent({ sent }: { sent: string[] }) {
  return (
    <output className="sr-only" data-testid="sent">
      {sent.join("|")}
    </output>
  );
}

export function Desktop() {
  const { sent, send } = useSent();
  const [seed, setSeed] = useState<{
    text: string;
    selection?: { start: number; end: number };
    version: number;
  }>({ text: "", version: 0 });
  const prefill = useCallback(
    (next: ComposerSeed) =>
      setSeed((current) => ({
        text: next.text,
        selection: { start: next.selectionStart, end: next.selectionEnd },
        version: current.version + 1,
      })),
    [],
  );
  const selection = useQuestionSelection({ slotToken: SLOT, submit: send, prefill });
  return (
    <div className="flex h-dvh flex-col" data-testid="catalog-root">
      <Sent sent={sent} />
      {/* Same structure as the empty `/chat` page. */}
      <div className="flex min-h-0 flex-1 flex-col overflow-y-auto px-6 pt-6 scrollbar-thin md:px-8">
        <NewChatHome
          catalog={catalog}
          failed={failed}
          onRetry={() => {}}
          disabled={false}
          onSelect={selection.select}
          composer={
            <PromptInput
              key={seed.version}
              variant="inline"
              initialValue={seed.text}
              initialSelection={seed.selection}
              onSubmit={send}
            />
          }
        />
        <ComposerFinePrint className="mt-auto shrink-0 py-4" />
      </div>
      <QuestionSymbolPickerDialog
        question={selection.question}
        slotToken={SLOT}
        open={selection.open}
        watchlistSymbols={watchlistSymbols}
        onPick={selection.pick}
        onAsk={selection.ask}
        onClose={selection.close}
        onCloseAutoFocus={selection.restoreFocus}
      />
    </div>
  );
}

export function Mobile() {
  const { sent, send } = useSent();
  const [draft, setDraft] = useState("");
  const [open, setOpen] = useState(false);
  const seed = useComposerSeed(setDraft);
  return (
    <div className="flex h-dvh flex-col overflow-hidden text-m-body" data-testid="catalog-root">
      <Sent sent={sent} />
      <header className="flex h-14 shrink-0 items-center px-4 text-m-head font-bold">ساپیو</header>
      <main className="relative min-h-0 flex-1 overflow-y-auto overflow-x-hidden">
        {/* Same structure as the `/m` home. */}
        <div className="mx-auto flex min-h-full max-w-xl flex-col justify-end px-4 py-4">
          <QuestionHeadline catalog={catalog} onOpen={() => setOpen(true)} />
          <section aria-labelledby="my-symbols" className="mt-6">
            <h3 id="my-symbols" className="mb-2 text-m-title font-bold text-muted-foreground">
              دیده‌بان من
            </h3>
            <ul className="relative -mx-4 flex gap-2.5 overflow-x-auto px-4 pb-1 scrollbar-hide">
              {["شگل", "اخابر", "فاذر", "گدنا"].map((symbol) => (
                <li key={symbol} className="shrink-0">
                  <button
                    type="button"
                    className="flex min-h-[92px] min-w-[128px] flex-col items-start gap-0.5 rounded-2xl bg-surface px-3.5 py-3 text-right ring-1 ring-hairline"
                  >
                    <bdi className="text-m-body font-bold leading-7 text-foreground">{symbol}</bdi>
                    <span className="text-m-sub tabular-nums font-fanum text-foreground">
                      ۴٬۲۵۰
                    </span>
                  </button>
                </li>
              ))}
            </ul>
          </section>
        </div>
      </main>
      <MobileComposer
        value={draft}
        onChange={setDraft}
        onSubmit={(text) => {
          setDraft("");
          send(text);
        }}
        pending={false}
        online
        onOpenQuestions={() => setOpen(true)}
        selection={seed.selection}
      />
      <QuestionCatalogSheet
        open={open}
        onOpenChange={setOpen}
        catalog={catalog}
        failed={failed}
        onRetry={() => {}}
        watchlistSymbols={watchlistSymbols}
        disabled={false}
        onAsk={send}
        onPrefill={seed.prefill}
      />
    </div>
  );
}

createRoot(document.getElementById("root")!).render(
  <QueryClientProvider client={new QueryClient()}>
    <div className="min-h-dvh bg-background text-foreground">
      {mobile ? <Mobile /> : <Desktop />}
    </div>
  </QueryClientProvider>,
);
