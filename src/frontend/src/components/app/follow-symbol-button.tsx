import { Binoculars, Check } from "@phosphor-icons/react";
import { useMutation, useQueryClient } from "@tanstack/react-query";
import { useServerFn } from "@tanstack/react-start";
import { followSymbolByExternalId } from "@/lib/followed-symbols.functions";
import { searchSymbolMetadata } from "@/lib/metadata.functions";

type FollowSymbolButtonProps = {
  symbol?: string;
  externalCompanyId?: string;
  compact?: boolean;
  /** Feature 210: a 28 px icon button for screener rows (binoculars, a check once followed). */
  icon?: boolean;
  followed?: boolean;
};

export function FollowSymbolButton({
  symbol,
  externalCompanyId,
  compact = false,
  icon = false,
  followed = false,
}: FollowSymbolButtonProps) {
  const qc = useQueryClient();
  const followById = useServerFn(followSymbolByExternalId);
  const searchSymbols = useServerFn(searchSymbolMetadata);
  const follow = useMutation({
    mutationFn: async () => {
      const resolvedId = externalCompanyId ?? (await resolveExternalCompanyId());
      if (!resolvedId) throw new Error("Symbol could not be resolved.");
      return followById({ data: { externalCompanyId: resolvedId } });
    },
    onSuccess: () => {
      qc.invalidateQueries({ queryKey: ["followed-symbols"] });
      qc.invalidateQueries({ queryKey: ["watchlist"] });
    },
  });

  async function resolveExternalCompanyId() {
    if (!symbol) return null;
    const matches = await searchSymbols({ data: { search: symbol, limit: 5 } });
    const exact = matches.find(
      (item) => item.symbolCode.localeCompare(symbol, undefined, { sensitivity: "accent" }) === 0,
    );
    return (exact ?? matches[0])?.externalCompanyId ?? null;
  }

  if (!symbol && !externalCompanyId) return null;

  if (icon) {
    const done = followed || follow.isSuccess;
    return done ? (
      <span
        className="grid size-7 shrink-0 place-items-center rounded-lg bg-emerald-soft text-emerald"
        title="در دیده‌بان شماست"
        aria-label={`${symbol ?? ""} دنبال می‌شود`}
        role="img"
      >
        <Check weight="bold" className="size-3.5" aria-hidden />
      </span>
    ) : (
      <button
        type="button"
        onClick={(event) => {
          event.preventDefault();
          follow.mutate();
        }}
        disabled={follow.isPending}
        className="grid size-7 shrink-0 place-items-center rounded-lg text-muted-foreground ring-1 ring-hairline transition hover:bg-emerald-soft hover:text-emerald disabled:opacity-50"
        title="افزودن به دیده‌بان"
        aria-label={`دنبال کردن ${symbol ?? "نماد"}`}
      >
        <Binoculars className="size-3.5" aria-hidden />
      </button>
    );
  }

  if (followed) {
    return (
      <span
        className={
          compact
            ? "inline-block rounded-full border border-emerald/30 px-2 py-0.5 text-[10px] text-emerald"
            : "inline-block rounded-lg border border-emerald/30 px-3 py-1.5 text-xs font-medium text-emerald"
        }
      >
        دنبال می‌شود
      </span>
    );
  }

  return (
    <button
      type="button"
      onClick={(event) => {
        event.preventDefault();
        follow.mutate();
      }}
      disabled={follow.isPending}
      className={
        compact
          ? "rounded-full border border-emerald/30 px-2 py-0.5 text-[10px] text-emerald hover:bg-emerald/10 disabled:opacity-50"
          : "rounded-lg border border-emerald/30 px-3 py-1.5 text-xs font-medium text-emerald hover:bg-emerald/10 disabled:opacity-50"
      }
    >
      {follow.isSuccess
        ? "دنبال می‌شود"
        : follow.isPending
          ? "در حال افزودن..."
          : "دنبال کردن نماد"}
    </button>
  );
}
