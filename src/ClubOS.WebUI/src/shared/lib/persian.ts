/**
 * ابزارهای کمکی نمایش و نرمال‌سازی متن و اعداد فارسی
 */

const PERSIAN_DIGITS = '۰۱۲۳۴۵۶۷۸۹';

/** تبدیل عدد یا رشته عددی به ارقام فارسی با جداکننده هزارگان */
export function faNum(val: number | string): string {
  const s = typeof val === 'number' ? val.toLocaleString('en-US') : String(val);
  return s.replace(/[0-9]/g, (d) => PERSIAN_DIGITS[Number(d)]);
}

/** نرمال‌سازی حروف عربی/فارسی و تبدیل ارقام فارسی به انگلیسی برای جستجوی دقیق */
export function normFa(s: string): string {
  return (s || '')
    .trim()
    .toLowerCase()
    .replace(/ي/g, 'ی')
    .replace(/ك/g, 'ک')
    .replace(/[۰-۹]/g, (d) => String(PERSIAN_DIGITS.indexOf(d)));
}
