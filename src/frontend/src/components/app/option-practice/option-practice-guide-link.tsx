import { Link } from "@tanstack/react-router";
import { useEffect, useState } from "react";
import {
  getStoredAuthenticatedUser,
  subscribeToAuthChanges,
} from "@/integrations/financial-copilot/auth";
import { useChatCapabilityAvailability } from "@/lib/chat/use-capability-availability";
import { PRACTICE_LABEL, PRACTICE_TITLE } from "@/lib/option-practice/wording";
import { SECONDARY } from "./practice-ui";

/** The way from the public options guide to the practice. A guest never asks the API, which needs a sign-in. */
export function OptionPracticeGuideLink({ source }: { source?: "desktop" | "mobile" }) {
  const [signedIn, setSignedIn] = useState(false);
  useEffect(() => {
    const read = () => setSignedIn(getStoredAuthenticatedUser() !== null);
    read();
    return subscribeToAuthChanges(read);
  }, []);
  return signedIn ? <AvailableLink source={source} /> : null;
}

function AvailableLink({ source }: { source?: "desktop" | "mobile" }) {
  const { optionPractice } = useChatCapabilityAvailability();
  return optionPractice ? (
    <div className="space-y-2 rounded-2xl border border-border bg-surface p-4 text-sm leading-7">
      <p>{PRACTICE_LABEL}</p>
      <Link
        to={source === "mobile" ? "/m/option-practice" : "/option-practice"}
        className={SECONDARY}
      >
        {PRACTICE_TITLE}
      </Link>
    </div>
  ) : null;
}
