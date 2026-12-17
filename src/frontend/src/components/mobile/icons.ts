/**
 * The one owner of the phone workspace's icons (Feature 153 change mobile-ui-refresh). Every `/m` file takes its
 * icons from here under a semantic name, so the icon set can be replaced in this file alone. ESLint forbids
 * importing an icon library directly in `components/mobile/**` and `routes/m.*`.
 *
 * Weights: `fill` for the active tab, `duotone` inside an IconTile, `regular` (the default) elsewhere.
 *
 * Each icon is imported from its own file. The package's main entry re-exports about 1,500 icons, which makes
 * unbundled loads (Vitest, the dev server) slow enough to time out tests.
 */
export type { Icon as MobileIcon, IconWeight as MobileIconWeight } from "@phosphor-icons/react";

// Bottom navigation
export { ChatCircleDots as NavChatIcon } from "@phosphor-icons/react/dist/csr/ChatCircleDots";
export { ClockCounterClockwise as NavHistoryIcon } from "@phosphor-icons/react/dist/csr/ClockCounterClockwise";
export { ChartLineUp as NavMarketIcon } from "@phosphor-icons/react/dist/csr/ChartLineUp";
export { Binoculars as NavWatchlistIcon } from "@phosphor-icons/react/dist/csr/Binoculars";

// App bar and common actions
export { NotePencil as NewChatIcon } from "@phosphor-icons/react/dist/csr/NotePencil";
export { Wallet as CreditIcon } from "@phosphor-icons/react/dist/csr/Wallet";
export { User as AccountIcon } from "@phosphor-icons/react/dist/csr/User";
export { GearSix as AdminIcon } from "@phosphor-icons/react/dist/csr/GearSix";
export { ArrowUp as SendIcon } from "@phosphor-icons/react/dist/csr/ArrowUp";
export { X as CloseIcon } from "@phosphor-icons/react/dist/csr/X";
export { MagnifyingGlass as SearchIcon } from "@phosphor-icons/react/dist/csr/MagnifyingGlass";
export { DotsThree as MoreIcon } from "@phosphor-icons/react/dist/csr/DotsThree";
export { CaretLeft as ChevronIcon } from "@phosphor-icons/react/dist/csr/CaretLeft";
export { CaretRight as BackIcon } from "@phosphor-icons/react/dist/csr/CaretRight";
export { CaretUp as OpenSheetIcon } from "@phosphor-icons/react/dist/csr/CaretUp";
export { Question as AskHelpIcon } from "@phosphor-icons/react/dist/csr/Question";
export { Plus as AddIcon } from "@phosphor-icons/react/dist/csr/Plus";
export { ArrowsClockwise as RefreshIcon } from "@phosphor-icons/react/dist/csr/ArrowsClockwise";
export { DownloadSimple as DownloadIcon } from "@phosphor-icons/react/dist/csr/DownloadSimple";
export { Trash as DeleteIcon } from "@phosphor-icons/react/dist/csr/Trash";

// Symbol analysis
export { ChartPieSlice as SalesMixIcon } from "@phosphor-icons/react/dist/csr/ChartPieSlice";
export { TrendUp as MonthlySalesIcon } from "@phosphor-icons/react/dist/csr/TrendUp";
export { ChartBar as ProductTrendIcon } from "@phosphor-icons/react/dist/csr/ChartBar";
export { ListNumbers as RankingIcon } from "@phosphor-icons/react/dist/csr/ListNumbers";
export { FileText as QuarterlyReportIcon } from "@phosphor-icons/react/dist/csr/FileText";
export { Scales as BalanceSheetIcon } from "@phosphor-icons/react/dist/csr/Scales";
export { Money as CashFlowIcon } from "@phosphor-icons/react/dist/csr/Money";
export { ArrowsLeftRight as IndustryComparisonIcon } from "@phosphor-icons/react/dist/csr/ArrowsLeftRight";
export { Gauge as ValuationGaugesIcon } from "@phosphor-icons/react/dist/csr/Gauge";

// Account
export { EnvelopeSimple as MessagesIcon } from "@phosphor-icons/react/dist/csr/EnvelopeSimple";
export { Bell as AlertsIcon } from "@phosphor-icons/react/dist/csr/Bell";
export { BookOpen as MarketGuideIcon } from "@phosphor-icons/react/dist/csr/BookOpen";
export { Question as ProductGuideIcon } from "@phosphor-icons/react/dist/csr/Question";
export { Lifebuoy as SupportIcon } from "@phosphor-icons/react/dist/csr/Lifebuoy";
export { GraduationCap as OptionPracticeIcon } from "@phosphor-icons/react/dist/csr/GraduationCap";
// Feature 203: «راهنما و پشتیبانی» hub
export { Lifebuoy as HelpHubIcon } from "@phosphor-icons/react/dist/csr/Lifebuoy";
export { Compass as HubProductGuideIcon } from "@phosphor-icons/react/dist/csr/Compass";
export { BookOpenText as HubMarketGuideIcon } from "@phosphor-icons/react/dist/csr/BookOpenText";
export { ChartLineUp as HubOptionsGuideIcon } from "@phosphor-icons/react/dist/csr/ChartLineUp";
export { Umbrella as HubHedgeGuideIcon } from "@phosphor-icons/react/dist/csr/Umbrella";
export { ChartPieSlice as HubFundsGuideIcon } from "@phosphor-icons/react/dist/csr/ChartPieSlice";
export { Headset as HubSupportIcon } from "@phosphor-icons/react/dist/csr/Headset";
export { ChatCircleText as HubAssistantIcon } from "@phosphor-icons/react/dist/csr/ChatCircleText";
export { ShieldCheck as SecurityIcon } from "@phosphor-icons/react/dist/csr/ShieldCheck";
export { TelegramLogo as TelegramIcon } from "@phosphor-icons/react/dist/csr/TelegramLogo";
export { ChatsCircle as MessengersIcon } from "@phosphor-icons/react/dist/csr/ChatsCircle";
export { Moon as DarkThemeIcon } from "@phosphor-icons/react/dist/csr/Moon";
export { Desktop as DesktopIcon } from "@phosphor-icons/react/dist/csr/Desktop";
export { SignOut as SignOutIcon } from "@phosphor-icons/react/dist/csr/SignOut";
export { Export as ShareIcon } from "@phosphor-icons/react/dist/csr/Export";

// States
export { WifiSlash as OfflineIcon } from "@phosphor-icons/react/dist/csr/WifiSlash";
export { WarningCircle as ErrorIcon } from "@phosphor-icons/react/dist/csr/WarningCircle";

// Feature 215: the Sapio chart.
export { ChartLine as ChartCandlesIcon } from "@phosphor-icons/react/dist/csr/ChartLine";
export { Faders as ChartIndicatorsIcon } from "@phosphor-icons/react/dist/csr/Faders";
export { CornersOut as FullScreenIcon } from "@phosphor-icons/react/dist/csr/CornersOut";
export { CornersIn as ExitFullScreenIcon } from "@phosphor-icons/react/dist/csr/CornersIn";
