/**
 * TahlilApp's Sapio page, where new users sign up for Sapio. One constant, so a changed address is one edit.
 *
 * Not a purchase link: decision D-Q6 (specs/153-mobile-pwa-workspace) keeps purchase guidance text-only until
 * the official TahlilApp purchase destination is confirmed. The one exception is the subscription cooldown denial
 * (change 139 replace-free-credit-cooldown-promise), which links to the plans below.
 */
export const TAHLILAPP_SAPIO_URL = "https://tahlilapp.com/sapio";

/** The plans on that page. Only the subscription cooldown denial links to it. */
export const TAHLILAPP_PLANS_URL = `${TAHLILAPP_SAPIO_URL}#pricing`;
export const TAHLILAPP_PLANS_LABEL = "مشاهده طرح‌ها و خرید";
