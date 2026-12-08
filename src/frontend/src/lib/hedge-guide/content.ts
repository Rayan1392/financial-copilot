import { HEDGE_INSIGHT } from "@/lib/chat/option-hedge-insight";
import { HEDGE_FORM } from "@/lib/chat/hedge-form";
import { QUESTION_CATALOG_TITLE } from "@/lib/chat/question-catalog";

/*
 * Change 188 hedge-guide: «راهنمای پوشش ریسک», how to ask for a protective put hedge and what each part of the answer
 * means. Every label it explains is imported from the answer's and the form's wording modules, so the guide cannot
 * drift from what the user sees. Neutral wording (OQ-193): no «بهترین», «مناسب», «پیشنهاد», «فرصت» or «تضمین».
 */

export const HEDGE_GUIDE_PATH = "/hedge-guide";
export const HEDGE_GUIDE_TITLE = "راهنمای پوشش ریسک";

/** Section anchors, in page order. Stable: the answer card links to `#answer`. */
export const HEDGE_GUIDE_ANCHORS = ["what", "ask", "answer", "faq"] as const;
export type HedgeGuideAnchor = (typeof HEDGE_GUIDE_ANCHORS)[number];

/** A label as the user sees it, with its placeholders («{0}») shown as «…». */
export const asSeen = (text: string) => text.replace(/\{\d\}/g, "…").trim();

/** One part of the answer: the label shown in the answer and what it means. */
export interface HedgeGuidePart {
  label: string;
  text: string;
}

export interface HedgeGuideQuestion {
  question: string;
  answer: string;
}

const H = HEDGE_INSIGHT;

export const HEDGE_GUIDE_INTRO =
  "پوشش ریسک (آزمایشی) نشان می‌دهد اگر برای سهمی که دارید اختیار فروش بخرید، زیان احتمالی تا روز سررسید چقدر کم می‌شود و چه هزینه‌ای دارد. این صفحه می‌گوید چطور بپرسید و هر بخش پاسخ چه معنایی دارد.";

export const HEDGE_GUIDE_WHAT = {
  title: "پوشش ریسک چیست",
  paragraphs: [
    "با خرید اختیار فروش، حق دارید سهم را تا روز سررسید به قیمت اعمال بفروشید. اگر قیمت سهم زیر قیمت اعمال برود، این حق زیان سهم را جبران می‌کند؛ اگر بالا برود، فقط هزینهٔ خرید اختیار را داده‌اید و سود سهم سر جایش است.",
    "ساپیو با قیمت‌های دفتر سفارش، ترکیبی از اختیارهای فروش را حساب می‌کند که زیان کل داشتهٔ شما را در روز سررسید کم می‌کند و نتیجه را با عدد و نمودار نشان می‌دهد.",
  ],
  conceptLink: "مفهوم «خرید اختیار فروش برای حفاظت از سهم» در راهنما و آموزش اختیار معامله",
} as const;

export const HEDGE_GUIDE_ASK = {
  title: "چطور بپرسید",
  formTitle: "با فرم",
  formSteps: [
    `در صفحهٔ چت، «${QUESTION_CATALOG_TITLE}» را باز کنید و در موضوع «پوشش ریسک» پرسش را بزنید.`,
    `«${HEDGE_FORM.symbolLabel}» را جست‌وجو و انتخاب کنید؛ ${HEDGE_FORM.symbolHint}`,
    `در «${HEDGE_FORM.holdingLabel}»، «${HEDGE_FORM.sharesMode}» یا «${HEDGE_FORM.amountMode}» را بنویسید. اگر مبلغ بنویسید (تومان یا ریال)، تعداد سهم با آخرین قیمت و کارمزد خرید حدود ۰٫۴٪ حدودی حساب و به پایین گرد می‌شود.`,
    `پرسشی که ساخته می‌شود زیر فرم دیده می‌شود؛ «${HEDGE_FORM.send}» آن را در چت می‌فرستد.`,
  ],
  chatTitle: "با نوشتن در چت",
  chatText: "نماد و تعداد سهم یا ارزش آن کافی است:",
  chatExamples: [
    "پوشش ریسک ۲۰۰ هزار سهم وبملت",
    "پوشش ریسک ۵۰۰ میلیون تومان فملی",
    "برای وبملت چه اختیار فروشی بخرم",
  ],
  extrasText:
    "این‌ها اختیاری‌اند و می‌شود همان‌جا یا در پیام بعد نوشت: «قیمت خرید ۲۰۰۰ تومان»، «بودجه ۵ میلیون تومان»، «حداکثر ۱۰٪ زیان»، «سررسید اسفند». اگر تعداد سهم را ننوشته باشید، اول همان را می‌پرسم؛ اگر نماد را ننوشته باشید، نماد را می‌پرسم و بقیهٔ پرسش یادم می‌ماند. پرسشی مثل «۱۰۰ هزار سهم وبملت قیمت خرید ۲۰۰۰ تومان حداکثر زیان ۱۰ درصد» هم بدون واژهٔ «پوشش ریسک» خوانده می‌شود. اگر قیمت خرید را نوشته باشید، حداکثر زیان نسبت به قیمت خرید سنجیده می‌شود.",
  costTitle: "اعتبار",
  cost: "هر پاسخ پوشش ریسک که قرارداد دارد ۳ اعتبار کسر می‌کند. پرسیدن تعداد سهم، پاسخ «پوشش ریسک» بدون نماد و پاسخ‌هایی که هیچ قراردادی ندارند رایگان‌اند. این بخش آزمایشی است.",
} as const;

export const HEDGE_GUIDE_ANSWER_TITLE = "بخش‌های پاسخ";
export const HEDGE_GUIDE_ANSWER_INTRO =
  "پاسخ به همین ترتیب از بالا به پایین می‌آید. هر عنوان همان است که در پاسخ می‌بینید.";

export const HEDGE_GUIDE_PARTS: readonly HedgeGuidePart[] = [
  {
    label: "عنوان و خط اول",
    text: `تعداد سهم و نماد، «${asSeen(H.today)}»، و زمان «${asSeen(H.bookTime)}» که قیمت‌ها از آن خوانده شده‌اند.`,
  },
  {
    label: `${H.verdictEffective.split("،")[0]} / ${H.verdictLimited.split("،")[0]} / پوشش مؤثری … نیست`,
    text: `حکم اثربخشی برای سررسیدی که نشان داده شده، با «${H.reasons}». معیارها در «${H.detailsTitle}» ← «${H.thresholdsTitle}» آمده‌اند: سهام تحت پوشش، کف قیمت، هزینهٔ سالانه و کاهش زیان در یک ریزش مشخص.`,
  },
  {
    label: "هدف شما / بودجهٔ شما",
    text: `فقط وقتی بودجه یا حداکثر زیان نوشته باشید. خط اول هدف را با قیمت پایه‌اش می‌گوید. بعد یکی از این‌ها: «${asSeen(H.targetMet)}»، یا اینکه با بودجهٔ شما حداکثر زیان چقدر می‌شود و رسیدن به هدف چقدر پول لازم دارد، یا اینکه در این سررسید با هیچ ترکیبی به هدف نمی‌رسد و کمترین زیان ممکن چقدر است. همهٔ این ارقام نسبت به همان قیمت پایه و برای روز سررسید است.`,
  },
  {
    label: `${H.planMain} / ${H.planBudget} / ${H.planTarget} / ${H.planCheaper} / ${H.planStronger}`,
    text: "چند طرح در همان سررسید: طرح اصلی، طرحی با هزینهٔ کمتر و طرحی با کاهش زیان بیشتر. با زدن هر کدام، حکم، دلیل‌ها، ارقام، جدول و نمودار همه برای همان طرح عوض می‌شوند.",
  },
  {
    label: `${H.plan}: …`,
    text: `چه قراردادی و چند تا: نام قرارداد، «${asSeen(H.legDetail)}» یعنی قیمت اعمال و بازهٔ قیمتی که از سفارش‌های فروش دفتر سفارش برداشته شده. اگر یک سطح قیمت حجم کافی نداشته باشد، چند قرارداد یا چند سطح کنار هم می‌آیند.`,
  },
  {
    label: H.floor,
    text: `پایین‌ترین قیمتی که هر سهم شما در روز سررسید، پس از جبران اختیار فروش و با کسر هزینهٔ خرید و کارمزدها، به آن می‌رسد. «${asSeen(H.floorNote)}» فاصلهٔ آن تا قیمت امروز است.`,
  },
  {
    label: H.cash,
    text: `پولی که امروز برای خرید این قراردادها لازم است، با کارمزد (${H.cashNote}). این پول با زیان یکی نیست: بخشی از آن در سررسید با اعمال برمی‌گردد.`,
  },
  {
    label: H.maxLoss,
    text: `بیشترین زیان کل داشته در روز سررسید نسبت به قیمت امروز، هر قیمتی که سهم داشته باشد. اگر همهٔ سهام پوشش نداشته باشد، این رقم با قیمت صفر برای بخش بی‌پوشش حساب شده است.`,
  },
  {
    label: H.costIfUnchanged,
    text: `اگر قیمت سهم تا سررسید تغییر نکند، زیان خالص همین است: پول لازم امروز منهای آنچه اعمال در سررسید برمی‌گرداند. «${asSeen(H.costNote)}» سهم آن از ارزش داشته و معادل سالانه‌اش را می‌گوید. «${H.breakdownTitle}» زیر ارقام، این اختلاف را با کارمزدها قدم‌به‌قدم نشان می‌دهد.`,
  },
  {
    label: H.coverage,
    text: "تعداد قرارداد ضرب در اندازهٔ هر قرارداد؛ یعنی تعداد سهام تحت پوشش، نه حذف زیان. هیچ‌وقت بیشتر از سهمی که دارید نیست؛ برای همین ممکن است بخش کوچکی از داشته بی‌پوشش بماند. برای صندوق‌ها همین با «واحد صندوق» نوشته می‌شود.",
  },
  {
    label: H.dropsTitle,
    text: `برای چند ریزش قیمت تا سررسید: زیان «${H.unhedgedColumn}»، زیان «${H.hedgedColumn}» و «${H.reductionColumn}». اگر در ریزشی کوچک، هزینهٔ پوشش از جبرانش بیشتر باشد، ستون آخر «… افزایش زیان» می‌نویسد. خط زیر جدول می‌گوید پوشش از چه ریزشی به بعد بیش از هزینه‌اش سود می‌دهد.`,
  },
  {
    label: H.payoffTitle,
    text: `خط‌چین «${H.payoffUnhedged}» و خط پر «${H.payoffHedged}» است؛ علامت‌های «${H.payoffToday}»، «${H.payoffEntry}» و «${H.payoffFloor}» روی محور قیمت‌اند. با بردن نشانگر روی نمودار یا کلیدهای چپ و راست، سود و زیان هر قیمت دیده می‌شود.`,
  },
  {
    label: asSeen(H.entryTitle),
    text: `فقط وقتی قیمت خرید را نوشته باشید: «${H.capitalTitle}» می‌گوید آیا می‌شود از زیر قیمت خرید نرفت، و «${asSeen(H.profitTitle)}» می‌گوید چه بخشی از سود فعلی در بدترین حالت می‌ماند.`,
  },
  {
    label: H.expiriesTitle,
    text: `برای هر سررسید یک دکمه با حکم همان سررسید. با زدن هر کدام، پاسخ برای آن سررسید نشان داده می‌شود. زیر حکم نوشته می‌شود چرا این سررسید اول نشان داده شده (نزدیک‌ترین سررسید با دست‌کم ۱۴ روز مانده که پوشش آن مؤثر یا محدود است؛ اگر حداکثر زیان نوشته باشید، نزدیک‌ترین سررسیدی که هدف شما را در بودجه برآورده می‌کند) و «${H.shorterTitle}» با پول لازم امروز و حداکثر زیانش کنار آن می‌آید. سررسیدها با هم رتبه‌بندی نمی‌شوند؛ انتخاب با شماست.`,
  },
  {
    label: H.optionsTitle,
    text: `هر نقطه یک ترکیب قابل خرید است: محور افقی «${H.optionsAxisX}» و محور عمودی «${asSeen(H.optionsAxisY)}». نقطهٔ حلقه‌دار «${H.optionsMain}» است. این نمودار فقط وقتی می‌آید که بین هزینه و کاهش زیان واقعاً انتخابی باشد.`,
  },
  {
    label: H.detailsTitle,
    text: `${H.detailsNote} معیارهای حکم هم همین‌جا هستند.`,
  },
  {
    label: "خط پایانی",
    text: H.footer,
  },
];

export const HEDGE_GUIDE_FAQ_TITLE = "پرسش‌های رایج";

export const HEDGE_GUIDE_FAQ: readonly HedgeGuideQuestion[] = [
  {
    question: "چرا همهٔ سهم‌هایم پوشش داده نشده؟",
    answer:
      "هر قرارداد اختیار اندازهٔ ثابتی دارد (مثلاً هزار سهم). تعداد قرارداد طوری حساب می‌شود که بیشتر از داشتهٔ شما نشود؛ باقی‌مانده‌ای که به یک قرارداد کامل نمی‌رسد بی‌پوشش می‌ماند.",
  },
  {
    question: "آیا با همین قیمت می‌توانم بخرم؟",
    answer: `قیمت‌ها از دفتر سفارش در زمانی که زیر عنوان آمده خوانده شده‌اند و ممکن است تا لحظهٔ خرید عوض شوند. اگر هشدار «${H.wideSpread}» آمد، قیمت واقعی ممکن است بیشتر باشد. پیش از خرید، دفتر سفارش را در کارگزاری ببینید.`,
  },
  {
    question: "چرا با اینکه زیان کم می‌شود، حکم «محدود» است؟",
    answer:
      "حکم فقط به کم شدن زیان نگاه نمی‌کند؛ پوشش باید بخش کافی از داشته را بپوشاند، کف قیمت خیلی پایین نباشد، هزینهٔ سالانه زیاد نباشد و در ریزش مشخص‌شده زیان را به اندازهٔ کافی کم کند. هر معیاری که کم آمده در «دلیل» نوشته می‌شود.",
  },
  {
    question: "پیش از سررسید چه می‌شود؟",
    answer:
      "ارقام برای روز سررسید و با اعمال موفق حساب شده‌اند. اگر اختیار را پیش از سررسید بفروشید، نتیجه به قیمت آن روز اختیار بستگی دارد و در این محاسبه نیست.",
  },
  {
    question: "چند اعتبار کسر می‌شود؟",
    answer: HEDGE_GUIDE_ASK.cost,
  },
];

export const HEDGE_GUIDE_NOT_ADVICE =
  "این صفحه آموزشی است و توصیهٔ خرید یا فروش نیست. ارقام هر پاسخ از دادهٔ همان روز بازار می‌آیند و پوشش ریسک بخشی آزمایشی است.";

/** Every Persian string of the page, for the neutral-wording test. */
export const HEDGE_GUIDE_ALL_TEXT: readonly string[] = [
  HEDGE_GUIDE_TITLE,
  HEDGE_GUIDE_INTRO,
  HEDGE_GUIDE_WHAT.title,
  ...HEDGE_GUIDE_WHAT.paragraphs,
  HEDGE_GUIDE_WHAT.conceptLink,
  ...Object.values(HEDGE_GUIDE_ASK).flat(),
  HEDGE_GUIDE_ANSWER_TITLE,
  HEDGE_GUIDE_ANSWER_INTRO,
  ...HEDGE_GUIDE_PARTS.flatMap((part) => [part.label, part.text]),
  HEDGE_GUIDE_FAQ_TITLE,
  ...HEDGE_GUIDE_FAQ.flatMap((item) => [item.question, item.answer]),
  HEDGE_GUIDE_NOT_ADVICE,
];
