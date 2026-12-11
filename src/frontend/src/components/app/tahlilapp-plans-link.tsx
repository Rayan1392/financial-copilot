import { TAHLILAPP_PLANS_LABEL, TAHLILAPP_PLANS_URL } from "@/lib/external-links";
import { useIsTelegramMiniApp } from "@/lib/telegram-mini-app/telegram-mini-app";

/** Shown instead of the plans link inside the Telegram Mini App, where Sapio sells nothing (Feature 200, OQ-498). */
export const TELEGRAM_PURCHASE_TEXT = "خرید اشتراک و اعتبار از طریق تحلیل‌اپ انجام می‌شود.";

/** The TahlilApp plans link, or plain text inside the Telegram Mini App. */
export function TahlilAppPlansLink({ className }: { className: string }) {
  const inTelegram = useIsTelegramMiniApp();
  if (inTelegram)
    return (
      <span className="text-xs leading-6 text-muted-foreground">{TELEGRAM_PURCHASE_TEXT}</span>
    );
  return (
    <a href={TAHLILAPP_PLANS_URL} target="_blank" rel="noopener noreferrer" className={className}>
      {TAHLILAPP_PLANS_LABEL}
    </a>
  );
}
