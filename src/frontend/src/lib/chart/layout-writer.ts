import type { Drawing } from "./drawings";
import type { ActiveIndicator } from "./adapter";

export type LayoutDoc = {
  version: 1 | 2;
  indicators: ActiveIndicator[];
  items?: Drawing[];
  hidden?: boolean;
  hiddenLayers?: import("./structure").LayerKind[];
};
export type Slot = { id?: string; revision: number; document?: LayoutDoc };
export type SaveState =
  | "idle"
  | "dirty"
  | "saving"
  | "saved"
  | "retry"
  | "incompatible"
  | "conflict"
  | "blocked"
  | "review";
export type Update = { id: string; revision: number; mutation: string; document: LayoutDoc };
export class LayoutWriter {
  private timer?: ReturnType<typeof setTimeout>;
  private pending?: Update;
  private next?: LayoutDoc;
  private active?: Promise<void>;
  private state: SaveState = "idle";
  private paused = false;
  constructor(
    private slot: Slot,
    private send: (update: Update) => Promise<Slot>,
    private notify: (state: SaveState) => void,
  ) {}
  get dirty() {
    return !!(this.next || this.pending);
  }
  private report(state: SaveState) {
    this.state = state;
    this.notify(state);
  }
  edit(doc: LayoutDoc) {
    this.next = doc;
    if (
      this.state === "incompatible" ||
      this.paused ||
      this.state === "conflict" ||
      this.state === "blocked"
    )
      return;
    clearTimeout(this.timer);
    this.report("dirty");
    this.timer = setTimeout(() => void this.flush(), 1000);
  }
  pause() {
    this.paused = true;
    clearTimeout(this.timer);
    this.report("review");
  }
  resolve(slot: Slot, doc: LayoutDoc) {
    this.slot = slot;
    this.pending = undefined;
    this.next = undefined;
    this.paused = false;
    this.report("idle");
    this.edit(doc);
  }
  async flush(): Promise<void> {
    clearTimeout(this.timer);
    if (this.active) return this.active;
    if (
      this.state === "incompatible" ||
      this.paused ||
      this.state === "conflict" ||
      this.state === "blocked"
    )
      return;
    this.active = this.drain();
    try {
      await this.active;
    } finally {
      this.active = undefined;
    }
  }
  private async drain() {
    while (this.dirty && !this.paused) {
      if (!this.pending) {
        this.pending = {
          id: this.slot.id ?? crypto.randomUUID(),
          mutation: crypto.randomUUID(),
          revision: this.slot.revision,
          document: this.next!,
        };
        this.next = undefined;
      }
      this.report("saving");
      try {
        this.slot = await this.send(this.pending);
        this.pending = undefined;
        if (!this.paused) this.report("saved");
      } catch (e) {
        if (this.paused) return;
        if (e === 400 || e === 413) {
          this.next ??= this.pending!.document;
          this.pending = undefined;
        }
        this.report(
          e === 426 ? "incompatible" : e === 409 ? "conflict" : e === 403 ? "blocked" : "retry",
        );
        return;
      }
    }
  }
}
