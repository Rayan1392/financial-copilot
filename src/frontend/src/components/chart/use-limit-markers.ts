import { useEffect, useState } from "react";

const limitsKey = "sapio.chart.limitMarkers.v1";
let sessionLimits = true;
let storageUnavailable = false;

export function useLimitMarkers() {
  const [showLimits, setVisible] = useState(true);
  useEffect(() => {
    if (storageUnavailable) {
      setVisible(sessionLimits);
      return;
    }
    try {
      sessionLimits = localStorage.getItem(limitsKey) !== "false";
    } catch {
      // Restricted WebViews can still retain the current session preference.
    }
    setVisible(sessionLimits);
  }, []);

  function setShowLimits(visible: boolean) {
    sessionLimits = visible;
    setVisible(visible);
    try {
      localStorage.setItem(limitsKey, String(visible));
    } catch {
      storageUnavailable = true;
    }
  }

  return { showLimits, setShowLimits };
}
