import {
  ChartCandlestick,
  FileText,
  Gauge,
  Landmark,
  Layers,
  ShieldCheck,
  TrendingUp,
  Users,
  type LucideIcon,
} from "lucide-react";

/**
 * Desktop icon per question-catalog topic (Feature 183). A topic the frontend does not know yet falls back to the
 * question mark, so every topic id the server sends must be listed here (Feature 213: `technical` was missing).
 */
export const TOPIC_ICONS: Record<string, LucideIcon> = {
  funds: Landmark,
  shareholders: Users,
  valuation: Gauge,
  statements: FileText,
  "production-sales": TrendingUp,
  options: Layers,
  hedge: ShieldCheck,
  technical: ChartCandlestick,
};
