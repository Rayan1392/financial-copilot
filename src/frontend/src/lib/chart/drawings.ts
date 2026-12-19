import {
  advancedTools,
  isAdvanced,
  validAdvanced,
  validNote,
  storeMagnet,
  readMagnet,
} from "./advanced-drawings";
import type { ChartBar, ChartBarsPage } from "./types";

export const tools = {
  segment: ["خط روند", 2],
  rayLine: ["نیم‌خط", 2],
  horizontalStraightLine: ["خط افقی", 1],
  verticalStraightLine: ["خط عمودی", 1],
  parallelStraightLine: ["کانال موازی", 3],
  fibonacciLine: ["فیبوناچی اصلاحی", 2],
  ...advancedTools,
} as const;
export type Tool = keyof typeof tools;
export type Anchor = { date: string; price: number };
export type Drawing = {
  id: string;
  tool: Tool;
  points: Anchor[];
  color: string;
  width: number;
  dashed: boolean;
  locked: boolean;
  text?: string;
  opacity?: number;
};
export const levels = [0, 23.6, 38.2, 50, 61.8, 78.6, 100];
export const retracement = (start: number, end: number, percent: number) =>
  end + ((start - end) * percent) / 100;
export const documentKey = (page: ChartBarsPage) =>
  [page.instrument.insCodeKey ?? page.instrument.insCode, page.timeframe, page.basis].join("/");
export function validDrawing(tool: Tool, points: Anchor[], index: (date: string) => number) {
  if (
    points.length !== tools[tool][1] ||
    points.some((p) => !Number.isFinite(p.price) || index(p.date) < 0)
  )
    return false;
  if (isAdvanced(tool)) return validAdvanced(tool, points);
  const [a, b, c] = points;
  if (!b) return true;
  const dx = index(b.date) - index(a.date),
    dy = b.price - a.price;
  if (!dx && !dy) return false;
  if (tool === "fibonacciLine") return dy !== 0;
  return !c || Math.abs(dx * (c.price - a.price) - dy * (index(c.date) - index(a.date))) > 1e-8;
}
export function historyChanged(previous: Map<string, string>, bars: ChartBar[], latest: string) {
  let changed = false;
  for (const bar of bars) {
    if (bar.date >= latest) continue;
    const signature = [bar.open, bar.high, bar.low, bar.close].join("/");
    if (previous.has(bar.date) && previous.get(bar.date) !== signature) changed = true;
    previous.set(bar.date, signature);
  }
  return changed;
}

type State = {
  items: Drawing[];
  selected?: string;
  draft?: Drawing;
  pending?: Drawing;
  hidden: boolean;
  notice?: string;
  step: number;
};
const empty = (): State => ({ items: [], hidden: false, step: 1 });
let serial = 0;
export class DrawingSession {
  private state = empty();
  advanced = false;
  magnet = false;
  configure(enabled: boolean) {
    this.advanced = enabled;
    this.magnet = enabled && readMagnet();
    this.update({});
  }
  toggleMagnet() {
    if (!this.advanced) return;
    this.magnet = !this.magnet;
    storeMagnet(this.magnet);
    this.update({});
  }
  saveNote(id: string, value: string) {
    const text = value.trim();
    if (!validNote(text)) return;
    const pending = this.state.pending;
    if (pending?.id === id && pending.tool === "note")
      this.commit([...this.state.items, { ...pending, text }], id);
    else if (this.state.items.some((x) => x.id === id && x.tool === "note"))
      this.edit(id, { text });
  }
  onCorrection?: () => void;
  restore(items: Drawing[], hidden: boolean) {
    this.past = [];
    this.future = [];
    this.state = { ...empty(), items, hidden };
    for (const item of items) {
      const match = /^manual_([0-9]+)$/.exec(item.id);
      if (match) serial = Math.max(serial, Number(match[1]));
    }
    this.update({});
  }
  private past: Drawing[][] = [];
  private future: Drawing[][] = [];
  private listeners = new Set<() => void>();
  private prices = { Close: new Map<string, string>(), Last: new Map<string, string>() };
  viewport?: { space: number; offset: number; timestamp: number };
  private latest = "";
  get hasHistory() {
    return !!(
      this.state.items.length ||
      this.past.length ||
      this.future.length ||
      this.state.draft ||
      this.state.pending
    );
  }
  snapshot = () => this.state;
  subscribe = (fn: () => void) => {
    this.listeners.add(fn);
    return () => {
      this.listeners.delete(fn);
    };
  };
  get canUndo() {
    return this.past.length > 0;
  }
  get canRedo() {
    return this.future.length > 0;
  }
  private update(change: Partial<State>) {
    this.state = { ...this.state, ...change };
    this.listeners.forEach((fn) => fn());
  }
  observe(bars: ChartBar[], source: "Close" | "Last" = "Close") {
    const last = bars.at(-1)?.date;
    if (last && last > this.latest) this.latest = last;
    if (historyChanged(this.prices[source], bars, this.latest)) {
      this.past = [];
      this.future = [];
      if (this.onCorrection) {
        this.onCorrection();
        return true;
      }
      this.state = empty();
      this.update({ notice: "قیمت‌های تاریخی تغییر کردند. ترسیم‌های این نمودار پاک شدند." });
      return true;
    }
    return false;
  }
  begin(tool: Tool) {
    if (isAdvanced(tool) && !this.advanced) return;
    if (this.state.items.length >= 200) {
      this.update({ notice: "حداکثر ۲۰۰ ترسیم مجاز است. ابتدا یک ترسیم را حذف کنید." });
      return;
    }
    this.update({
      hidden: false,
      selected: undefined,
      pending: undefined,
      step: 1,
      draft: {
        id: "manual_" + (globalThis.crypto?.randomUUID?.() ?? ++serial),
        tool,
        ...(tool === "rectangle" ? { opacity: 0.18 } : {}),
        points: [],
        color: "#2785e8",
        width: 2,
        dashed: false,
        locked: false,
      },
      notice: this.onCorrection
        ? "پس از تکمیل ترسیم، وضعیت ذخیره را بررسی کنید"
        : "ترسیم‌ها فقط تا وقتی این صفحه باز است باقی می‌مانند",
    });
  }
  cancel = (notice?: string) =>
    this.update({ draft: undefined, pending: undefined, selected: undefined, notice, step: 1 });
  progress(id: string, step: number) {
    if (this.state.draft?.id === id && step !== this.state.step) this.update({ step });
  }
  select(id?: string) {
    if (!this.state.draft && !this.state.pending && id !== this.state.selected)
      this.update({ selected: id, notice: undefined });
  }
  private commit(items: Drawing[], selected?: string) {
    this.past = [...this.past.slice(-49), this.state.items];
    this.future = [];
    this.update({ items, selected, draft: undefined, pending: undefined, notice: undefined });
  }
  complete(id: string, points: Anchor[], touch: boolean) {
    const d = this.state.draft;
    if (d?.id !== id) return;
    const item = { ...d, points };
    if (touch || item.tool === "note")
      this.update({ draft: undefined, pending: item, notice: undefined });
    else this.commit([...this.state.items, item], id);
  }
  finish() {
    const d = this.state.pending;
    if (d && d.tool !== "note") this.commit([...this.state.items, { ...d }], d.id);
  }
  edit(id: string, change: Partial<Omit<Drawing, "id" | "tool">>) {
    const old = this.state.items.find((d) => d.id === id);
    if (!old || (old.locked && change.locked !== false)) return;
    if (!this.advanced && isAdvanced(old.tool)) return;
    const next = { ...old, ...change };
    if (next.tool === "note" && !validNote(next.text ?? "")) return;
    if (JSON.stringify(old) === JSON.stringify(next)) return;
    this.commit(
      this.state.items.map((d) => (d === old ? next : d)),
      id,
    );
  }
  remove() {
    const d = this.state.items.find((x) => x.id === this.state.selected);
    if (d && !d.locked && (this.advanced || !isAdvanced(d.tool)))
      this.commit(this.state.items.filter((x) => x !== d));
  }
  toggle() {
    this.cancel();
    this.update({ hidden: !this.state.hidden });
  }
  travel(redo: boolean) {
    const from = redo ? this.future : this.past,
      to = redo ? this.past : this.future;
    const items = from.pop();
    if (!items) return;
    to.push(this.state.items);
    this.update({
      items,
      draft: undefined,
      pending: undefined,
      selected: undefined,
      notice: undefined,
    });
  }
}
