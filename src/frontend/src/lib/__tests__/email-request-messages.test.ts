import { describe, expect, it } from "vitest";
import { FinancialCopilotAuthError } from "@/integrations/financial-copilot/auth";
import {
  EMAIL_ALREADY_REGISTERED_TEXT,
  EMAIL_DELIVERY_FAILED_TEXT,
  EMAIL_DELIVERY_UNAVAILABLE_TEXT,
  EMAIL_INVALID_TEXT,
  EMAIL_REQUEST_THROTTLED_TEXT,
  emailRequestFailureText,
} from "../email-request-messages";

const problem = (status: number, code?: string) =>
  new FinancialCopilotAuthError(
    "rejected",
    status,
    code ? `https://financialcopilot/errors/${code}` : undefined,
  );

describe("emailRequestFailureText", () => {
  it.each([
    [problem(409, "email-already-registered"), EMAIL_ALREADY_REGISTERED_TEXT],
    [problem(429, "email-request-throttled"), EMAIL_REQUEST_THROTTLED_TEXT],
    [problem(429), EMAIL_REQUEST_THROTTLED_TEXT],
    [problem(503, "email-delivery-failed"), EMAIL_DELIVERY_FAILED_TEXT],
    [problem(503, "email-delivery-unavailable"), EMAIL_DELIVERY_UNAVAILABLE_TEXT],
    [problem(400, "invalid-email"), EMAIL_INVALID_TEXT],
  ])("maps the server outcome to Persian text", (error, text) => {
    expect(emailRequestFailureText(error)).toBe(text);
  });

  it("leaves other failures to the caller", () => {
    expect(emailRequestFailureText(problem(401))).toBeNull();
    expect(emailRequestFailureText(problem(500, "unexpected"))).toBeNull();
    expect(emailRequestFailureText(new Error("network"))).toBeNull();
  });
});
