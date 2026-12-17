import { FinancialCopilotAuthError } from "@/integrations/financial-copilot/auth";

/**
 * Persian texts for the signed-in email requests (profile «تأیید نشانی ایمیل» and «تغییر ایمیل»).
 * The server tells these callers why nothing was sent (spec 145 change signed-in-email-send-reasons);
 * public flows (sign-up, forgot password) stay generic and do not use this module.
 */
export const EMAIL_LINK_SENT_TEXT =
  "پیوند تأیید به این نشانی ارسال شد. پوشه‌های ناخواسته را نیز بررسی کنید.";

export const EMAIL_ALREADY_REGISTERED_TEXT =
  "این نشانی به حساب دیگری وصل است. با همان ایمیل و گذرواژه‌اش وارد شوید یا نشانی دیگری وارد کنید.";

export const EMAIL_REQUEST_THROTTLED_TEXT =
  "برای درخواست دوباره کمی صبر کنید و بعد دوباره تلاش کنید.";

export const EMAIL_DELIVERY_FAILED_TEXT =
  "ارسال ایمیل الان انجام نشد. چند دقیقه بعد دوباره تلاش کنید.";

export const EMAIL_DELIVERY_UNAVAILABLE_TEXT = "ارسال ایمیل در حال حاضر در دسترس نیست.";

export const EMAIL_INVALID_TEXT = "نشانی ایمیل معتبر نیست.";

/** Text for a failed signed-in email request, or null when the error is not one of these outcomes. */
export function emailRequestFailureText(error: unknown): string | null {
  if (!(error instanceof FinancialCopilotAuthError)) return null;
  const code = error.type?.split("/").pop();
  if (code === "email-already-registered") return EMAIL_ALREADY_REGISTERED_TEXT;
  if (code === "email-request-throttled" || error.status === 429)
    return EMAIL_REQUEST_THROTTLED_TEXT;
  if (code === "email-delivery-failed") return EMAIL_DELIVERY_FAILED_TEXT;
  if (code === "email-delivery-unavailable") return EMAIL_DELIVERY_UNAVAILABLE_TEXT;
  if (code === "invalid-email") return EMAIL_INVALID_TEXT;
  return null;
}
