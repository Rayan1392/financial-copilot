import * as DialogPrimitive from "@radix-ui/react-dialog";
import { useServerFn } from "@tanstack/react-start";
import { useState, type FormEvent } from "react";
import {
  erasePractice,
  resetPractice,
  type PracticeAccount,
} from "@/lib/option-practice.functions";
import { moment } from "@/lib/option-practice/format";
import {
  ERASE_WORD,
  PANEL_TEXT,
  PRACTICE_LIMITS,
  PRACTICE_TEXT,
  failureText,
} from "@/lib/option-practice/wording";
import { usePracticeWrite } from "./practice-queries";
import { BUTTON, Field, INPUT, Notice, SECONDARY, Section } from "./practice-ui";

/**
 * Change 174 broker-style-terminal (D3, requirement 24): reset, erase and the limits of the simulation, one click away
 * from every view of the terminal. The fixed label and the judging date stay on the page itself.
 */
export function SettingsDialog({ account }: { account: PracticeAccount }) {
  return (
    <DialogPrimitive.Root>
      <DialogPrimitive.Trigger
        className={SECONDARY.replace("min-h-11", "min-h-9 pointer-coarse:min-h-11")}
      >
        {PANEL_TEXT.settings}
      </DialogPrimitive.Trigger>
      <DialogPrimitive.Portal>
        <DialogPrimitive.Overlay className="fixed inset-0 z-50 bg-black/60" />
        <DialogPrimitive.Content
          dir="rtl"
          aria-describedby={undefined}
          className="fixed top-1/2 left-1/2 z-50 flex max-h-[90vh] w-[min(40rem,calc(100vw-2rem))] -translate-x-1/2 -translate-y-1/2 flex-col gap-3 rounded-2xl border border-border bg-background p-4 text-right shadow-lg"
        >
          <div className="flex items-center justify-between gap-3">
            <DialogPrimitive.Title className="text-base font-bold">
              {PANEL_TEXT.settingsTitle}
            </DialogPrimitive.Title>
            <DialogPrimitive.Close className={SECONDARY}>
              {PANEL_TEXT.closeDialog}
            </DialogPrimitive.Close>
          </div>
          <div className="min-h-0 space-y-4 overflow-y-auto">
            <Settings account={account} />
            <Limits />
          </div>
        </DialogPrimitive.Content>
      </DialogPrimitive.Portal>
    </DialogPrimitive.Root>
  );
}

export function Settings({ account }: { account: PracticeAccount }) {
  return (
    <Section title="تنظیمات تمرین">
      <Reset account={account} />
      <Erase />
    </Section>
  );
}

function Reset({ account }: { account: PracticeAccount }) {
  const reset = useServerFn(resetPractice);
  const [asking, setAsking] = useState(false);
  const { mutation, notice, setNotice } = usePracticeWrite<number, PracticeAccount>(
    (cycle) => reset({ data: { cycle } }),
    () => "دورهٔ تازه شروع شد.",
  );
  return (
    <div className="space-y-2 text-sm leading-7">
      <h3 className="font-semibold">شروع دوباره</h3>
      <p className="text-muted-foreground">{PRACTICE_TEXT.resetExplain}</p>
      {!account.resetAllowed ? (
        <p>
          {account.nextResetAt && Date.parse(account.nextResetAt) > Date.now()
            ? `زمان بعدی: ${moment(account.nextResetAt)}`
            : PRACTICE_TEXT.resetWaiting}
        </p>
      ) : asking ? (
        <div role="group" aria-label="تأیید شروع دوباره" className="flex flex-wrap gap-2">
          <button
            type="button"
            className={BUTTON}
            disabled={mutation.isPending}
            onClick={() => mutation.mutate(account.cycle, { onSettled: () => setAsking(false) })}
          >
            بله، دوباره شروع شود
          </button>
          <button type="button" className={SECONDARY} onClick={() => setAsking(false)}>
            انصراف
          </button>
        </div>
      ) : (
        <button
          type="button"
          className={SECONDARY}
          onClick={() => {
            setNotice(null);
            setAsking(true);
          }}
        >
          شروع دوباره
        </button>
      )}
      <Notice notice={notice} />
    </div>
  );
}

function Erase() {
  const erase = useServerFn(erasePractice);
  const [word, setWord] = useState("");
  const { mutation, notice, setNotice } = usePracticeWrite<string, boolean>(
    (confirmation) => erase({ data: { confirmation } }),
    () => null,
  );
  function submit(event: FormEvent) {
    event.preventDefault();
    if (word.trim() !== ERASE_WORD)
      setNotice({ text: failureText("confirmation_needed"), failed: true });
    else mutation.mutate(ERASE_WORD);
  }
  return (
    <form onSubmit={submit} className="space-y-2 border-t border-border pt-3 text-sm leading-7">
      <h3 className="font-semibold">پاک کردن داده‌های تمرین</h3>
      <p className="text-muted-foreground">{PRACTICE_TEXT.eraseExplain}</p>
      <div className="flex flex-wrap items-end gap-2">
        <Field label={`واژهٔ «${ERASE_WORD}»`}>
          <input
            className={INPUT}
            value={word}
            maxLength={16}
            autoComplete="off"
            onChange={(event) => setWord(event.target.value)}
          />
        </Field>
        <button type="submit" className={SECONDARY} disabled={mutation.isPending}>
          پاک کردن همیشگی
        </button>
      </div>
      <Notice notice={notice} />
    </form>
  );
}

/** What the simulation leaves out: on the stacked page, and in the terminal's settings dialog. */
export function Limits() {
  return (
    <Section title="محدودیت‌های شبیه‌سازی">
      <ul className="list-disc space-y-1 ps-5 text-sm leading-7 text-muted-foreground">
        {PRACTICE_LIMITS.map((text) => (
          <li key={text}>{text}</li>
        ))}
      </ul>
    </Section>
  );
}
