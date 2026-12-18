import { isAdvanced } from "@/lib/chart/advanced-drawings";
import type { LayerKind } from "@/lib/chart/structure";
import { useEffect, useRef, useState } from "react";
import { useBlocker } from "@tanstack/react-router";
import { getChartBars, layoutRequest } from "@/lib/chart/chart.functions";
import { LayoutWriter, type LayoutDoc, type SaveState, type Slot } from "@/lib/chart/layout-writer";
import { DrawingSession } from "@/lib/chart/drawings";
import { loadIndicators } from "@/lib/chart/indicator-memory";
import type { ActiveIndicator } from "@/lib/chart/adapter";

type Entry = {
  id: string;
  name: string;
  revision: number;
  context?: string;
  kind: "template" | "chart";
  editableTemplate: boolean;
  updated: string;
};
type List = {
  paid: boolean;
  owner: string;
  last?: string;
  used: number;
  limit: number;
  items: Entry[];
};
type Props = {
  hiddenLayers: LayerKind[];
  setLayers: (v: LayerKind[]) => void;
  context: string;
  sessions: Map<string, DrawingSession>;
  indicators: ActiveIndicator[];
  apply: (items: ActiveIndicator[]) => void;
  jump: (symbol: string, context: string) => void;
  resume?: (context: string) => void;
};
const labels: Record<SaveState, string> = {
  idle: "",
  dirty: "تغییر ذخیره‌نشده",
  saving: "در حال ذخیره…",
  saved: "ذخیره شد",
  retry: "ذخیره نشد",
  incompatible: "ذخیره متوقف شد. نسخهٔ نمودار را به‌روز کنید",
  blocked: "اشتراک را بررسی کنید",
  conflict: "تداخل ویرایش",
  review: "تاریخچه نیاز به بررسی دارد",
};
async function request<T>(action: string, body: object): Promise<T> {
  const result = await layoutRequest({
    data: { action, body: JSON.stringify({ ...body, clientVersion: 2 }) },
  });
  if (result.code !== 200) throw result.code;
  return JSON.parse(result.json) as T;
}
function failure(e: unknown) {
  return e === 426
    ? labels.incompatible
    : e === 409
      ? "نسخه تغییر کرده، سهمیه پر است یا نقاط تاریخی نیاز به بررسی دارند."
      : e === 403
        ? "این عملیات در دسترس حساب شما نیست."
        : e === 413
          ? "حجم تحلیل بیش از ۶۴ کیلوبایت است."
          : e === 400
            ? "محتوای تحلیل معتبر نیست. سقف ۱۵ اندیکاتور و ۲۰۰ ترسیم است."
            : "ارتباط برقرار نشد. دوباره تلاش کنید.";
}
const button = "rounded-lg border border-hairline px-3 py-2 hover:bg-muted disabled:opacity-40";
export function LayoutPanel({
  context,
  sessions,
  indicators,
  apply,
  resume,
  jump,
  hiddenLayers,
  setLayers,
}: Props) {
  const [list, setList] = useState<List>();
  const [error, setError] = useState("");
  const [busy, setBusy] = useState(false);
  const [state, setState] = useState<SaveState>("idle");
  const [attempt, retry] = useState(0);
  const dialog = useRef<HTMLDialogElement>(null);
  const writer = useRef<LayoutWriter | undefined>(undefined);
  const model = useRef<DrawingSession | undefined>(undefined);
  const values = useRef(indicators);
  const mounted = useRef(false);
  const layers = useRef(hiddenLayers);
  const latest = useRef({ apply, resume, setLayers });
  useEffect(() => {
    latest.current = { apply, resume, setLayers };
  }, [apply, resume, setLayers]);
  function snapshot(): LayoutDoc {
    const { items, hidden } = model.current!.snapshot();
    return {
      version: items.some((x) => isAdvanced(x.tool)) ? 2 : 1,
      indicators: values.current,
      items,
      hidden,
      hiddenLayers: layers.current,
    };
  }
  useBlocker({
    shouldBlockFn: async () => {
      const current = writer.current;
      if (!current?.dirty) return false;
      await current.flush();
      return current.dirty && !window.confirm("تغییرات ذخیره نشده‌اند. از نمودار خارج می‌شوید؟");
    },
    enableBeforeUnload: () => !!writer.current?.dirty,
  });
  useEffect(() => {
    if (indicators === values.current && layers.current === hiddenLayers) return;
    layers.current = hiddenLayers;
    values.current = indicators;
    if (writer.current) writer.current.edit(snapshot());
  }, [indicators, hiddenLayers]);
  useEffect(() => {
    mounted.current = true;
    let active = true;
    const session = sessions.get(context) ?? new DrawingSession();
    sessions.set(context, session);
    model.current = session;
    let unsubscribe: (() => void) | undefined;
    let initial = session.snapshot();
    const startIndicators = values.current;
    let generation = 0;
    let owner: string | undefined;
    const load = async () => {
      const ticket = ++generation;
      try {
        const info = await request<List>("list", { context });
        if (!active || ticket !== generation) return;
        if (owner && owner !== info.owner) {
          sessions.clear();
          window.location.reload();
          return;
        }
        owner = info.owner;
        setList(info);
        if (!info.paid) {
          unsubscribe?.();
          if (writer.current?.dirty)
            setError("اشتراک تغییر کرد. ویرایش ذخیره‌نشده فقط در این صفحه باقی می‌ماند.");
          session.onCorrection = undefined;
          writer.current?.pause();
          writer.current = undefined;
          setState("idle");
          return;
        }
        if (info.last && info.last !== context && latest.current.resume && !writer.current) {
          latest.current.resume(info.last);
          return;
        }
        if (writer.current?.dirty) return;
        const slot = await request<Slot>("slot", { context, owner });
        if (!active || ticket !== generation || writer.current?.dirty) return;
        if (writer.current && slot.revision === revision && !corrected) return;
        corrected = false;
        const changed =
          initial.items !== session.snapshot().items ||
          initial.hidden !== session.snapshot().hidden ||
          startIndicators !== values.current;
        unsubscribe?.();
        revision = slot.revision;
        const w = new LayoutWriter(
          slot,
          async (update) => {
            const ack = await request<Slot>("autosave", { ...update, owner, context });
            revision = ack.revision;
            return ack;
          },
          (status) => {
            if (active) setState(status);
          },
        );
        const editedWhileLoading = !writer.current && changed;
        writer.current = w;
        if (editedWhileLoading && slot.revision) {
          w.edit(snapshot());
          w.pause();
        } else if (!editedWhileLoading) {
          const doc = slot.document;
          values.current = doc?.indicators ?? loadIndicators();
          layers.current = doc?.hiddenLayers ?? [];
          latest.current.setLayers(layers.current);
          latest.current.apply(values.current);
          session.restore(doc?.items ?? [], !!doc?.hidden);
          setState("idle");
        } else w.edit(snapshot());
        initial = session.snapshot();
        session.onCorrection = () => {
          corrected = true;
          w.pause();
          if (!w.dirty) void load();
        };
        unsubscribe = session.subscribe(() => {
          const next = session.snapshot();
          if (next.items === initial.items && next.hidden === initial.hidden) return;
          initial = next;
          w.edit(snapshot());
        });
        setError("");
      } catch (e) {
        if (active && ticket === generation && e !== 404) {
          setError(failure(e));
          if (e === 426) {
            writer.current?.pause();
            setState("incompatible");
          } else if (e === 409) {
            writer.current?.pause();
            setState("review");
          }
        }
      }
    };
    let corrected = false;
    let revision = -1;
    void load();
    const focus = () => {
      if (!dialog.current?.open) void load();
    };
    const hide = () => void writer.current?.flush();
    const visibility = () => {
      if (document.visibilityState === "hidden") hide();
      else focus();
    };
    document.addEventListener("visibilitychange", visibility);

    window.addEventListener("pagehide", hide);
    window.addEventListener("focus", focus);
    return () => {
      mounted.current = false;
      active = false;
      document.removeEventListener("visibilitychange", visibility);
      unsubscribe?.();
      session.onCorrection = undefined;
      window.removeEventListener("pagehide", hide);
      window.removeEventListener("focus", focus);
      hide();
      writer.current = undefined;
    };
  }, [context, sessions, attempt]);
  async function perform(fn: () => Promise<void>) {
    if (busy) return;
    setBusy(true);
    setError("");
    try {
      await fn();
    } catch (e) {
      if (mounted.current) setError(failure(e));
    } finally {
      if (mounted.current) setBusy(false);
    }
  }
  if (!list && !error) return null;
  if (!list)
    return (
      <button className="text-xs" onClick={() => retry((x) => x + 1)}>
        بازیابی انجام نشد · تلاش دوباره
      </button>
    );
  const info = list;
  const base = { context, owner: info.owner };
  const refresh = async () => {
    const next = await request<List>("list", { context });
    if (next.owner !== info.owner) {
      window.location.reload();
      return;
    }
    if (mounted.current) setList(next);
  };
  const template = (): LayoutDoc => ({ version: 1, indicators: values.current });
  function ask(label: string, name = "") {
    return window.prompt(label, name)?.trim().slice(0, 80);
  }
  async function save(kind: Entry["kind"], source?: Entry) {
    const name = ask(kind === "template" ? "نام قالب" : "نام تحلیل", source?.name);
    if (!name) return;
    const document = source
      ? (await request<Slot>("open", { ...base, id: source.id })).document
      : kind === "template"
        ? template()
        : snapshot();
    await request("create", {
      ...base,
      context: source?.context ?? context,
      kind,
      name,
      document,
      id: crypto.randomUUID(),
      mutation: crypto.randomUUID(),
    });
    await refresh();
  }
  async function change(action: string, item: Entry) {
    const name = action === "rename" ? ask("نام جدید", item.name) : undefined;
    if (action === "rename" && !name) return;
    if (action === "delete" && !confirm("«" + item.name + "» حذف شود؟")) return;
    if (action === "replace" && !confirm("تنظیمات فعلی جایگزین «" + item.name + "» شود؟")) return;
    const document =
      action === "replace" ? (item.kind === "template" ? template() : snapshot()) : undefined;
    await request(action, {
      ...base,
      id: item.id,
      kind: item.kind,
      revision: item.revision,
      name,
      document,
      mutation: crypto.randomUUID(),
    });
    await refresh();
  }
  async function open(item: Entry) {
    await writer.current?.flush();
    if (writer.current?.dirty) throw 409;
    if (item.kind === "chart" && item.context && item.context !== context) {
      const result = await getChartBars({
        data: { insCode: item.context.split("/")[0], limit: 1 },
      });
      if (result.kind !== "ok") throw 404;
      if (mounted.current) jump(result.page.instrument.symbol, item.context);
      return;
    }
    const { document: doc } = await request<Slot>("open", { ...base, id: item.id });
    if (!mounted.current || !doc) return;
    if (writer.current?.dirty) throw 409;
    if (item.kind === "template") {
      if (
        !confirm(
          "اندیکاتورهای فعلی با این موارد جایگزین شوند؟\n" +
            doc.indicators.map((i) => i.id).join("، "),
        )
      )
        return;
    } else {
      if (!confirm("تحلیل انتخاب‌شده جایگزین نمودار کاری شود؟")) return;
      setLayers(doc.hiddenLayers ?? []);
      model.current!.restore(doc.items ?? [], !!doc.hidden);
    }
    apply(doc.indicators);
    dialog.current?.close();
  }
  async function resolve(overwrite: boolean) {
    const slot = await request<Slot>("slot", base);
    if (!mounted.current) return;
    if (!writer.current) {
      retry((x) => x + 1);
      return;
    }
    if (overwrite) {
      if (
        !confirm(
          "نسخهٔ سرور با " +
            (slot.document?.items?.length ?? 0) +
            " ترسیم و " +
            (slot.document?.indicators.length ?? 0) +
            " اندیکاتور جایگزین شود؟",
        )
      )
        return;
      writer.current.resolve(slot, snapshot());
    } else if (confirm("تغییرات محلی کنار گذاشته شود؟")) {
      writer.current.pause();
      model.current!.restore(slot.document?.items ?? [], !!slot.document?.hidden);
      values.current = slot.document?.indicators ?? loadIndicators();
      layers.current = slot.document?.hiddenLayers ?? [];
      setLayers(layers.current);
      apply(values.current);
      retry((x) => x + 1);
    }
  }
  return (
    <div
      dir="rtl"
      className="flex shrink-0 items-center gap-3 border-b border-hairline px-3 py-1 text-xs"
    >
      <button
        className="font-bold text-primary"
        onClick={() => {
          dialog.current?.showModal();
          void perform(refresh);
        }}
      >
        تحلیل‌ها و قالب‌ها
      </button>
      <span role="status">{info.paid ? labels[state] : "ترسیم‌ها فقط در این صفحه می‌مانند"}</span>
      {state === "retry" && <button onClick={() => void writer.current?.flush()}>تلاش مجدد</button>}
      {error && <span className="truncate text-destructive">{error}</span>}
      <dialog
        ref={dialog}
        className="fixed inset-x-0 bottom-0 top-auto mx-auto max-h-[84dvh] w-full max-w-xl overflow-auto rounded-t-2xl bg-background p-4 pb-[max(1rem,env(safe-area-inset-bottom))] text-foreground shadow-xl backdrop:bg-black/40 sm:inset-y-0 sm:my-auto sm:rounded-2xl"
        aria-label="تحلیل‌ها و قالب‌ها"
      >
        <div className="flex items-center justify-between">
          <strong className="text-sm">تحلیل‌ها و قالب‌های من</strong>
          <button className={button} onClick={() => dialog.current?.close()}>
            بستن
          </button>
        </div>
        <p className="my-3">
          {info.paid
            ? info.used + " از " + info.limit + " مورد · ذخیرهٔ خودکار رایگان"
            : "یک قالب اندیکاتور · بدون ذخیرهٔ تحلیل"}
        </p>
        <p role="alert" className="text-destructive">
          {error}
        </p>
        <fieldset disabled={busy} className="space-y-3">
          {(state === "conflict" || state === "review") && (
            <div className="space-y-2 rounded-lg bg-muted p-3">
              <p>{labels[state]} · قبل از بازیابی می‌توانید یک نسخهٔ جدا ذخیره کنید.</p>
              <button className={button} onClick={() => void perform(() => resolve(false))}>
                بازیابی از سرور
              </button>
              {state === "conflict" && (
                <button className={button} onClick={() => void perform(() => resolve(true))}>
                  بررسی و جایگزینی
                </button>
              )}
            </div>
          )}
          <div className="flex flex-wrap gap-2">
            {info.paid && (
              <button
                disabled={info.used >= info.limit}
                className={button}
                onClick={() => void perform(() => save("chart"))}
              >
                ذخیرهٔ تحلیل با نام
              </button>
            )}
            <button
              className={button}
              disabled={
                info.paid ? info.used >= info.limit : info.items.some((x) => x.kind === "template")
              }
              onClick={() => void perform(() => save("template"))}
            >
              قالب جدید
            </button>
          </div>
          {info.items.map((item) => {
            const same = item.kind === "template" || item.context === context;
            const editable = info.paid || item.editableTemplate;
            return (
              <div key={item.id} className="space-y-2 border-t border-hairline pt-3">
                <strong className="break-words">{item.name}</strong>
                <div className="text-muted-foreground">
                  {item.kind === "template" ? "قالب اندیکاتور" : item.context} ·{" "}
                  {new Date(item.updated).toLocaleString("fa-IR")}
                </div>
                <div className="flex flex-wrap gap-1">
                  <button className={button} onClick={() => void perform(() => open(item))}>
                    {same ? "باز کردن" : "رفتن به نمودار"}
                  </button>
                  {editable && same && (
                    <button
                      className={button}
                      onClick={() => void perform(() => change("replace", item))}
                    >
                      به‌روزرسانی
                    </button>
                  )}
                  {editable && (
                    <button
                      className={button}
                      onClick={() => void perform(() => change("rename", item))}
                    >
                      تغییر نام
                    </button>
                  )}
                  {!editable && item.kind === "template" && (
                    <button
                      className={button}
                      onClick={() => void perform(() => change("choose", item))}
                    >
                      انتخاب برای ویرایش
                    </button>
                  )}
                  {info.paid && info.used < info.limit && (
                    <button
                      className={button}
                      onClick={() => void perform(() => save(item.kind, item))}
                    >
                      کپی
                    </button>
                  )}
                  <button
                    className={button}
                    onClick={() => void perform(() => change("delete", item))}
                  >
                    حذف
                  </button>
                </div>
              </div>
            );
          })}
        </fieldset>
      </dialog>
    </div>
  );
}
