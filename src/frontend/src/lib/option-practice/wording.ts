/**
 * Feature 174: the Persian texts of the option practice. One owner, so the fixed label and the banned words are
 * checked by test. The practice never advises: it only says what happened and why.
 */
export const PRACTICE_TITLE = "تمرین اختیار معامله";
export const PRACTICE_LABEL = "شبیه‌سازی آموزشی؛ پول و سفارش واقعی نیست";

/** What the user types to erase their practice; the API checks the same word. */
export const ERASE_WORD = "حذف";

export const PRACTICE_TEXT = {
  intro:
    "با موجودی مجازی، خرید و فروش اختیار معامله را روی داده‌های واقعی بازار تمرین کنید. سفارش‌ها و موجودی فقط در همین صفحه معنا دارند.",
  start: "شروع تمرین",
  off: "تمرین اختیار معامله فعلاً در دسترس نیست.",
  loadFailed: "دریافت اطلاعات تمرین ناموفق بود.",
  retry: "تلاش دوباره",
  stale: "به‌روزرسانی ناموفق بود؛ آخرین اطلاعات دریافت‌شده نشان داده شده است.",
  loading: "در حال دریافت…",
  notProcessed: "هنوز هیچ روزی پردازش نشده است.",
  mayNotFill:
    "سفارش یک بار در ساعت بازار و یک بار پس از پایان روز بررسی می‌شود؛ ممکن است انجام نشود",
  mayNotFillCloseOnly: "سفارش یک بار پس از پایان روز بررسی می‌شود؛ ممکن است انجام نشود",
  endOfDayOff:
    "بررسی روزانه فعلاً خاموش است. سفارش‌ها و قراردادها تا روشن شدن آن بدون تغییر می‌مانند.",
  noPositions: "قراردادی ندارید.",
  noPending: "سفارش بازی ندارید.",
  noHistory: "هنوز چیزی ثبت نشده است.",
  notCurrent: "قیمت این روز موجود نبود؛ آخرین قیمت نشان داده شده است.",
  noPrice: "هنوز قیمتی برای این قرارداد ثبت نشده است.",
  noSeller: "در آخرین دفتر فروشنده‌ای نیست",
  noBuyer: "در آخرین دفتر خریداری نیست",
  bookIsPast: "سفارش با این قیمت‌ها انجام نمی‌شود؛ با دفترهای بعدی بررسی می‌شود.",
  notRecentlyQuoted:
    "دارایی پایه در پنج روز معاملاتی اخیر قیمتی نداشته است و خرید این قرارداد ممکن نیست.",
  nothingSellable:
    "اکنون قراردادی برای فروش آزاد نیست. قراردادی که امروز خریده شده از روز معاملاتی بعد قابل فروش است.",
  cancelClosed: "تا پردازش این روز، لغو سفارش ممکن نیست.",
  lapses:
    "اگر تا نیم ساعت پیش از پایان معاملات روز سررسید درخواست اعمال ثبت نکنید و قرارداد را نفروشید، بدون ارزش پایان می‌یابد.",
  exerciseRequested: "درخواست اعمال ثبت شده است.",
  exerciseClosed: "مهلت ثبت یا پس گرفتن درخواست اعمال تمام شده است.",
  awaitingExpiry: "قرارداد سررسید شده و در انتظار پردازش است.",
  lossUnknown: "قیمتی از دارایی پایه نداریم و نتیجهٔ اعمال قابل محاسبه نیست.",
  resetExplain:
    "شروع دوباره سفارش‌های باز را لغو می‌کند، قراردادها را بدون ارزش می‌بندد و موجودی را به مقدار اول برمی‌گرداند. هر ۳۰ روز یک بار ممکن است.",
  resetWaiting: "سفارشی در انتظار پردازش روز است. شروع دوباره پس از آن ممکن می‌شود.",
  eraseExplain: "همهٔ داده‌های تمرین شما برای همیشه پاک می‌شود. برای ادامه واژهٔ «حذف» را بنویسید.",
  partlyNotCurrent: "قرارداد با قیمت روزهای قبل محاسبه شده است.",
} as const;

/** What the simulation leaves out; always on the page (design D3, D5, D10). */
export const PRACTICE_LIMITS: readonly string[] = [
  "سفارش یا کامل انجام می‌شود یا انجام نمی‌شود، و فقط با سطر اول دفتر سفارش سنجیده می‌شود.",
  "صف سفارش، عمق بازار، تأخیر، سفارش دیگران و اثر سفارش شما بر بازار در نظر گرفته نمی‌شود.",
  "فروش تعهدی، وجه تضمین و مالیات بر سود شبیه‌سازی نمی‌شود.",
  "اعمال با فرض تسویهٔ فیزیکی با درخواست دارنده حساب می‌شود؛ سهم با قیمت همان روز فروخته‌شده به شمار می‌آید و تاریخ واقعی تسویه و نکول طرف مقابل در نظر گرفته نمی‌شود.",
  "تصمیم با پول واقعی دشوارتر است؛ نتیجهٔ این تمرین معیار معاملهٔ واقعی نیست.",
];

const OUTCOME: Record<string, string> = {
  filled: "انجام شد",
  no_seller: "انجام نشد: فروشنده نبود",
  no_buyer: "انجام نشد: خریدار نبود",
  beyond_limit: "انجام نشد: قیمت فروشنده بالاتر از سقف شما بود",
  depth_too_small: "انجام نشد: حجم طرف مقابل کمتر از سفارش بود",
  halted: "انجام نشد: نماد متوقف بود",
  no_data: "انجام نشد: داده‌ای برای بررسی نبود",
  contract_changed: "انجام نشد: مشخصات قرارداد تغییر کرد",
  expired: "انجام نشد: قرارداد به سررسید رسید",
  cancelled: "لغو شد",
  reset: "با شروع دوباره لغو شد",
};
const SELL_BEYOND_LIMIT = "انجام نشد: قیمت خریدار پایین‌تر از کف شما بود";

const EVENT: Record<string, string> = {
  opened: "خرید",
  added: "خرید بیشتر",
  sold: "فروش",
  terms_changed: "مشخصات قرارداد تعدیل شد",
  exercise_requested: "درخواست اعمال ثبت شد",
  exercise_withdrawn: "درخواست اعمال پس گرفته شد",
  exercised: "اعمال و تسویه شد",
  lapsed: "بدون درخواست اعمال، در سررسید بی‌ارزش پایان یافت",
  lapsed_insufficient_cash: "پول کافی برای اعمال نبود و قرارداد بی‌ارزش پایان یافت",
  closed_without_data: "بسته‌شده به دلیل نبود داده؛ بهای پرداخت‌شده برگشت",
  reset: "با شروع دوباره بسته شد",
};

const LEDGER: Record<string, string> = {
  start: "موجودی شروع",
  buy: "خرید",
  sell: "فروش",
  fee: "کارمزد معامله",
  exercise_paid: "پرداخت برای اعمال",
  exercise_received: "دریافت از اعمال",
  exercise_fee: "کارمزد اعمال",
  transfer_tax: "مالیات نقل‌وانتقال",
  refund: "برگشت بهای پرداخت‌شده",
  reset: "بستن دوره",
};

const FAILURE: Record<string, string> = {
  quantity_out_of_range: "تعداد باید بین ۱ تا ۱٬۰۰۰ قرارداد باشد.",
  price_out_of_range: "قیمت باید عدد صحیح و دست‌کم ۱ ریال باشد.",
  reason_too_long: "دلیل باید حداکثر ۵۰۰ نویسه باشد.",
  contract_expired: "این قرارداد سررسید شده است.",
  expires_on_trading_date: "این قرارداد در روز بررسی سفارش سررسید می‌شود و خرید آن ممکن نیست.",
  underlying_not_quoted: PRACTICE_TEXT.notRecentlyQuoted,
  too_many_orders: "حداکثر ۲۰ سفارش باز و ۲۰ قرارداد باز ممکن است.",
  order_already_pending: "برای این قرارداد یک سفارش باز از همین نوع دارید.",
  insufficient_cash: "قدرت خرید برای این سفارش کافی نیست.",
  no_open_position: "این قرارداد دیگر باز نیست.",
  not_sellable: "این تعداد اکنون قابل فروش نیست.",
  order_not_found: "این سفارش پیدا نشد.",
  order_decided: "این سفارش پیش از لغو بررسی شده است.",
  awaiting_judgement: "تا پردازش روز، این تغییر ممکن نیست.",
  exercise_closed: PRACTICE_TEXT.exerciseClosed,
  loss_not_accepted: "اعمال این قرارداد با قیمت کنونی سودی ندارد.",
  reset_too_soon: "از شروع دوبارهٔ قبلی هنوز ۳۰ روز نگذشته است.",
  confirmation_needed: "برای پاک کردن، واژهٔ «حذف» را بنویسید.",
  unknown_contract: "قراردادی با این نماد پیدا نشد.",
  not_started: "ابتدا تمرین را شروع کنید.",
  try_again: "هم‌زمان تغییر دیگری ثبت شد. دوباره تلاش کنید.",
  too_many_requests: "تعداد درخواست‌ها زیاد است. یک دقیقه بعد دوباره تلاش کنید.",
  idempotency_key_reused: "این سفارش قبلاً با محتوای دیگری ثبت شده است.",
  option_practice_off: PRACTICE_TEXT.off,
  unknown_underlying: "برای این نماد اختیار معامله‌ای فهرست نشده است.",
  unknown_expiry: "این سررسید برای نماد انتخاب‌شده فهرست نشده است.",
  chain_unavailable: "دریافت زنجیره بیش از حد طول کشید. کمی بعد دوباره تلاش کنید.",
};

/** Change 174 broker-style-terminal: texts of the chain. Nothing is called live; the book's time is always shown. */
export const CHAIN_TEXT = {
  title: "زنجیرهٔ اختیار معامله",
  underlying: "نماد پایه",
  expiry: "سررسید",
  calls: "اختیار خرید",
  puts: "اختیار فروش",
  strike: "قیمت اعمال",
  symbol: "نماد",
  last: "آخرین معامله",
  lastChange: "تغییر آخرین",
  bid: "خریدار",
  ask: "فروشنده",
  theoretical: "ارزش نظری",
  caption: "اختیار خرید در سمت راست و اختیار فروش در سمت چپ قیمت اعمال",
  noUnderlyings: "اکنون نمادی با اختیار معاملهٔ فهرست‌شده نیست.",
  loadFailed: "دریافت زنجیره ناموفق بود.",
  figuresMissing: "ارزش نظری اکنون در دسترس نیست و نشان داده نشده است.",
  noBook: "زمان دفتر سفارش ثبت نشده است.",
  atTheMoney: "نزدیک‌ترین قیمت اعمال به قیمت دارایی پایه",
  display: "نمایش",
  displayBoth: "خرید و فروش",
  displayCalls: "فقط اختیار خرید",
  displayPuts: "فقط اختیار فروش",
  searchHint: "دست‌کم دو حرف از نماد یا نام شرکت، یا نماد کامل قرارداد",
  searchGo: "جست‌وجو",
  suggestions: "نمادهای پایهٔ پیدا شده",
  noSuggestion:
    "نماد پایه‌ای که اختیار فعال داشته باشد با این نوشته پیدا نشد. برای نماد کامل قرارداد «جست‌وجو» را بزنید.",
  searchMissing: "نماد پایه یا قراردادی با این نام فهرست نشده است.",
  columns: "ستون‌های بیشتر",
  columnClosing: "قیمت پایانی و تغییر آن",
  columnDepth: "حجم سطر اول دفتر سفارش",
  columnOpenInterest: "موقعیت‌های باز",
  columnImpliedVolatility: "نوسان ضمنی",
  closing: "قیمت پایانی",
  closingChange: "تغییر پایانی",
  bidDepth: "حجم خرید",
  askDepth: "حجم فروش",
  openInterest: "موقعیت باز",
  impliedVolatility: "نوسان ضمنی",
  inTheMoney: "در سود",
  legend: "خانهٔ سایه‌دار: قرارداد در سود (خرید با اعمال زیر قیمت پایه، فروش با اعمال بالای آن)",
  book: "دفتر سفارش",
  actions: "عملیات",
  buy: "خرید",
  sell: "فروش",
  atPrice: "با قیمت",
  held: "قرارداد",
  heldSpoken: "دارید:",
  pending: "سفارش باز",
  notHeld: "فروش فقط برای قراردادی است که دارید؛ فروش تعهدی در این تمرین نیست.",
  priceLine: "قیمت دارایی پایه",
  oneSideCalls: "جای هر دو طرف نیست؛ فقط اختیار خرید (طرف دیگر از «نمایش»)",
  oneSidePuts: "جای هر دو طرف نیست؛ فقط اختیار فروش (طرف دیگر از «نمایش»)",
  stale: "به‌روزرسانی زنجیره ناموفق بود؛ آخرین زنجیرهٔ دریافت‌شده نشان داده شده است.",
} as const;

/** Change 174 broker-style-terminal: texts of the order ticket (design D2). */
export const TICKET_TEXT = {
  buyTitle: "خرید مجازی",
  sellTitle: "فروش مجازی",
  close: "بستن",
  quantity: "تعداد قرارداد",
  sellQuantity: "تعداد برای فروش",
  fewer: "یک قرارداد کمتر",
  more: "یک قرارداد بیشتر",
  shareOfCash: "از تعدادی که قدرت خرید اجازه می‌دهد",
  shareOfSellable: "از تعداد قابل فروش",
  needPrice: "برای پر کردن تعداد از موجودی، ابتدا قیمت را بنویسید.",
  buyLimit: "سقف قیمت هر سهم (ریال)",
  sellLimit: "کف قیمت هر سهم (ریال)",
  buyReason: "دلیل خرید (اختیاری)",
  sellReason: "دلیل فروش (اختیاری)",
  usePrice: "قرار دادن به‌عنوان قیمت سفارش",
  value: "ارزش معامله",
  fee: "کارمزد معامله",
  largestLoss: "بیشترین زیان ممکن (با کارمزد)",
  leastReceived: "کمترین دریافتی در صورت انجام (پس از کارمزد)",
  breakEvenCall: "سربه‌سر در سررسید (دارایی پایه بالاتر از)",
  breakEvenPut: "سربه‌سر در سررسید (دارایی پایه پایین‌تر از)",
  sellable: "قابل فروش:",
  judgingDate: "روز بررسی:",
  submit: "ثبت سفارش مجازی",
  placed: "سفارش ثبت شد. روز بررسی:",
  sellPlaced: "سفارش فروش ثبت شد. روز بررسی:",
  quoteFailed: "دریافت اطلاعات قرارداد ناموفق بود.",
} as const;

/** Change 174 broker-style-terminal: texts of the page frame. */
export const TERMINAL_TEXT = {
  freeCash: "قدرت خرید",
  reserved: "قفل‌شده در سفارش‌ها",
  positionsValue: "ارزش قراردادها",
  total: "جمع آخرین روز پردازش‌شده",
  judgingDate: "روز بررسی سفارش",
  divider: "تغییر اندازهٔ زنجیره و بخش پایین",
  change: "تغییر نسبت به روز پردازش‌شدهٔ قبل",
} as const;

/** Change 174 broker-style-terminal: the lower panel of the terminal (requirements 19–24). */
export const PANEL_TEXT = {
  tabs: "بخش‌های پایین صفحه",
  narrowTabs: "بخش‌های صفحه",
  chain: "زنجیره",
  positionsShort: "موقعیت‌ها",
  more: "بیشتر",
  positions: "موقعیت‌های باز",
  orders: "سفارش‌ها",
  ledger: "گردش موجودی",
  trades: "معاملات",
  records: "روزها",
  events: "رویدادها",
  ordersFilter: "کدام سفارش‌ها",
  active: "فعال",
  results: "نتیجه‌ها",
  contract: "قرارداد",
  contracts: "تعداد",
  averagePrice: "میانگین قیمت (با کارمزد)",
  latestTrade: "آخرین معامله",
  value: "ارزش پایان روز",
  profit: "سود یا زیان",
  estimate: "برآورد با آخرین معامله",
  actions: "عملیات",
  close: "بستن موقعیت",
  notSellable: "فعلاً قابل فروش نیست",
  sum: "جمع",
  leftOut: "موقعیت بی‌قیمت در جمع نیست",
  estimateNote:
    "«برآورد با آخرین معامله» فقط برای دیدن است و در هیچ موجودی، جمع روز یا سابقه‌ای حساب نمی‌شود. ارزش و سود یا زیان با قیمت پایان روز است.",
  priceOf: "قیمت",
  date: "تاریخ",
  kind: "شرح",
  amount: "مبلغ",
  balanceAfter: "موجودی پس از آن",
  cycle: "دوره",
  action: "خرید یا فروش",
  price: "قیمت هر سهم",
  fee: "کارمزد",
  cash: "نقد",
  positionsValue: "ارزش قراردادها",
  total: "جمع",
  notCurrent: "با قیمت روزهای قبل",
  settings: "تنظیمات و محدودیت‌ها",
  settingsTitle: "تنظیمات و محدودیت‌های تمرین",
  closeDialog: "بستن",
} as const;

const UNKNOWN_FAILURE = "انجام نشد. دوباره تلاش کنید.";

export function outcomeText(code: string | null, action: "buy" | "sell" = "buy"): string {
  if (code === "beyond_limit" && action === "sell") return SELL_BEYOND_LIMIT;
  return (code && OUTCOME[code]) || "نامشخص";
}

export function eventText(kind: string): string {
  return EVENT[kind] ?? "رویداد";
}

export function ledgerText(kind: string): string {
  return LEDGER[kind] ?? "تغییر موجودی";
}

export function failureText(code: string): string {
  return FAILURE[code] ?? UNKNOWN_FAILURE;
}

/** Every text of the module, for the wording test. */
export const ALL_PRACTICE_TEXTS: readonly string[] = [
  PRACTICE_TITLE,
  PRACTICE_LABEL,
  SELL_BEYOND_LIMIT,
  UNKNOWN_FAILURE,
  ...PRACTICE_LIMITS,
  ...[
    PRACTICE_TEXT,
    OUTCOME,
    EVENT,
    LEDGER,
    FAILURE,
    CHAIN_TEXT,
    TERMINAL_TEXT,
    TICKET_TEXT,
    PANEL_TEXT,
  ].flatMap((texts) => Object.values(texts)),
];
