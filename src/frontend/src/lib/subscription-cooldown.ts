const subscriptionCooldownPrefix = "اشتراک شما به پایان رسیده است";

/** Plain text: the error notices show it as it is and add the link to the plans themselves. */
export function formatSubscriptionCooldownDeniedMessage(
  _cooldownUntilUtc: string | null | undefined,
  _freePlanCredits: number | null | undefined,
): string {
  return `${subscriptionCooldownPrefix} و در حال حاضر نمی‌توانید پرسشی ارسال کنید. برای خرید اشتراک یا تهیه اعتبار اضافه، طرح‌ها را ببینید.`;
}

export function isSubscriptionCooldownMessage(message: string): boolean {
  return message.startsWith(subscriptionCooldownPrefix);
}
