/** Persian labels for the listed status of a purchased credit top-up (admin user page). */
const topUpStatusLabels: Record<string, string> = {
  Active: "فعال",
  UsedUp: "تمام‌شده",
  Expired: "منقضی",
  Forfeited: "سوخته",
};

export const topUpStatusLabel = (status: string) => topUpStatusLabels[status] ?? status;
