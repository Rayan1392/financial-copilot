import { codalNote, UNLISTED_LABEL } from "@/lib/fund-portfolio/fund-label";
import type { FundIdentity } from "@/integrations/financial-copilot/fund-portfolio-admin-client";

/** Change 179 «unlisted-funds»: «بدون نماد», and the Codal symbol when the fund has one. */
export function UnlistedBadge({ fund }: { fund: FundIdentity }) {
  const codal = codalNote(fund);
  return (
    <span className="ms-1 inline-flex flex-wrap items-center gap-1 align-middle">
      <span className="rounded-full border border-border bg-muted px-1.5 py-0.5 text-[10px] font-normal text-muted-foreground">
        {UNLISTED_LABEL}
      </span>
      {codal && <span className="text-[10px] font-normal text-muted-foreground">{codal}</span>}
    </span>
  );
}
