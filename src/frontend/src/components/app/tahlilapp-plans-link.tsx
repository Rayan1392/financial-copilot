import { TAHLILAPP_PLANS_LABEL, TAHLILAPP_PLANS_URL } from "@/lib/external-links";
import { useIsMessengerMiniApp } from "@/lib/messenger-mini-app/messenger-mini-app";

/** Shown instead of the plans link inside the Telegram or Bale Mini App, where Sapio sells nothing (F200 OQ-498, F202). */
export const TELEGRAM_PURCHASE_TEXT = "خرید اشتراک و اعتبار از طریق تحلیل‌اپ انجام می‌شود.";

/** The TahlilApp plans link, or plain text inside a messenger Mini App. */
export function TahlilAppPlansLink({ className }: { className: string }) {
  const inMiniApp = useIsMessengerMiniApp();
  if (inMiniApp)
    return (
      <span className="text-xs leading-6 text-muted-foreground">{TELEGRAM_PURCHASE_TEXT}</span>
    );
  return (
    <a href={TAHLILAPP_PLANS_URL} target="_blank" rel="noopener noreferrer" className={className}>
      {TAHLILAPP_PLANS_LABEL}
    </a>
  );
}

/**
 * Feature 213: the short «افزایش» button beside the remaining credit. It opens the same TahlilApp plans page and is
 * left out inside a messenger Mini App, where Sapio sells nothing.
 */
export function TahlilAppTopUpButton({ className }: { className: string }) {
  const inMiniApp = useIsMessengerMiniApp();
  if (inMiniApp) return null;
  return (
    <a
      href={TAHLILAPP_PLANS_URL}
      target="_blank"
      rel="noopener noreferrer"
      className={className}
      aria-label={`افزایش اعتبار: ${TAHLILAPP_PLANS_LABEL}`}
    >
      افزایش
    </a>
  );
}
