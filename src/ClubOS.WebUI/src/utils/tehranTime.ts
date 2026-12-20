/**
 * توابع کمکی خالص برای زمان تهران (+03:30) و برچسب‌های شمسی ورود/خروج برنا و ClubOS.
 * بدون هیچ وابستگی خارجی یا شبکه (۱۰۰٪ آفلاین).
 */

const TEHRAN_OFFSET_MS = 3.5 * 3_600_000;
const HOUR_MS = 3_600_000;

export function normalizeDigits(s: string): string {
  return (s || '')
    .trim()
    .replace(/[۰-۹]/g, (d) => String('۰۱۲۳۴۵۶۷۸۹'.indexOf(d)))
    .replace(/[٠-٩]/g, (d) => String('٠١٢٣٤٥٦٧٨٩'.indexOf(d)));
}

/**
 * تبدیل رشته ISO به میلی‌ثانیه UTC.
 * اگر پسوند منطقه زمانی (`Z` یا `±HH:MM`) وجود نداشته باشد، UTC فرض می‌شود
 * تا مرورگر زمان سرور را به‌اشتباه محلی (تهران) تفسیر نکند.
 */
export function parseUtcIsoMs(iso?: string | null): number | null {
  if (!iso || typeof iso !== 'string') return null;
  const trimmed = iso.trim();
  if (!trimmed) return null;
  const hasZone = /([zZ]|[+-]\d{2}:?\d{2})$/.test(trimmed);
  const normalized = hasZone ? trimmed : `${trimmed}Z`;
  const ms = Date.parse(normalized);
  return Number.isFinite(ms) ? ms : null;
}

export function normalizeUtcIso(iso?: string | null): string | undefined {
  const ms = parseUtcIsoMs(iso);
  return ms === null ? undefined : new Date(ms).toISOString();
}

/** تبدیل تاریخ جلالی (شمسی) به میلادی [year, month(1..12), day(1..31)]. */
export function jalaliToGregorian(jy: number, jm: number, jd: number): [number, number, number] {
  let gy = jy <= 979 ? 621 : 1600;
  let jYear = jy <= 979 ? jy : jy - 979;
  let days =
    365 * jYear +
    Math.floor(jYear / 33) * 8 +
    Math.floor(((jYear % 33) + 3) / 4) +
    78 +
    jd +
    (jm < 7 ? (jm - 1) * 31 : (jm - 7) * 30 + 186);
  gy += 400 * Math.floor(days / 146097);
  days %= 146097;
  if (days > 36524) {
    gy += 100 * Math.floor(--days / 36524);
    days %= 36524;
    if (days >= 365) days++;
  }
  gy += 4 * Math.floor(days / 1461);
  days %= 1461;
  gy += Math.floor((days - 1) / 365);
  if (days > 365) days = (days - 1) % 365;
  let gd = days + 1;
  const isLeap = (gy % 4 === 0 && gy % 100 !== 0) || gy % 400 === 0;
  const monthDays = [0, 31, isLeap ? 29 : 28, 31, 30, 31, 30, 31, 31, 30, 31, 30, 31];
  let gm = 1;
  while (gm <= 12 && gd > monthDays[gm]) {
    gd -= monthDays[gm];
    gm++;
  }
  return [gy, gm, gd];
}

/** تاریخ جلالی «امروز» به وقت تهران. */
export function getTehranTodayJalali(nowMs: number = Date.now()): {
  jy: number;
  jm: number;
  jd: number;
} {
  try {
    const parts = new Intl.DateTimeFormat('en-US-u-ca-persian', {
      timeZone: 'Asia/Tehran',
      year: 'numeric',
      month: 'numeric',
      day: 'numeric',
    }).formatToParts(new Date(nowMs));
    const jy = Number(parts.find((p) => p.type === 'year')?.value);
    const jm = Number(parts.find((p) => p.type === 'month')?.value);
    const jd = Number(parts.find((p) => p.type === 'day')?.value);
    if (Number.isFinite(jy) && Number.isFinite(jm) && Number.isFinite(jd) && jy > 1300) {
      return { jy, jm, jd };
    }
  } catch {
    // Fallback below
  }
  const t = new Date(nowMs + TEHRAN_OFFSET_MS);
  const gy = t.getUTCFullYear();
  const gm = t.getUTCMonth() + 1;
  const gd = t.getUTCDate();
  const gdm = [0, 31, 59, 90, 120, 151, 181, 212, 243, 273, 304, 334];
  const gy2 = gm > 2 ? gy + 1 : gy;
  let days =
    355666 +
    365 * gy +
    Math.floor((gy2 + 3) / 4) -
    Math.floor((gy2 + 99) / 100) +
    Math.floor((gy2 + 399) / 400) +
    gd +
    gdm[gm - 1];
  let jy = -1595 + 33 * Math.floor(days / 12053);
  days %= 12053;
  jy += 4 * Math.floor(days / 1461);
  days %= 1461;
  if (days > 365) {
    jy += Math.floor((days - 1) / 365);
    days = (days - 1) % 365;
  }
  const jm = days < 186 ? 1 + Math.floor(days / 31) : 7 + Math.floor((days - 186) / 30);
  const jd = 1 + (days < 186 ? days % 31 : (days - 186) % 30);
  return { jy, jm, jd };
}

function jalaliTehranToUtcMs(jy: number, jm: number, jd: number, hh: number, mm: number, ss = 0): number | null {
  if (jm < 1 || jm > 12 || jd < 1 || jd > 31 || hh > 23 || mm > 59 || ss > 59) return null;
  const [gy, gm, gd] = jalaliToGregorian(jy, jm, jd);
  return Date.UTC(gy, gm - 1, gd, hh, mm, ss, 0) - TEHRAN_OFFSET_MS;
}

/**
 * تبدیل برچسب نمایشی ورود به میلی‌ثانیه UTC.
 * از هر سه فرمت پشتیبانی می‌کند:
 * 1) `YYYY/MM/DD HH:mm[:ss]` (جلالی کامل، پاسخ `/api/lockers/long-occupied`)
 * 2) `MM/DD HH:mm[:ss]` (جلالی کوتاه، پاسخ `/api/bootstrap`)
 * 3) `HH:mm[:ss]` (امروز تهران، مثل ستون EnterTime برنا)
 */
export function parseCheckInLabelToUtcMs(checkInLabel: string, nowMs: number = Date.now()): number | null {
  const s = normalizeDigits(checkInLabel);
  if (!s || s === '—' || s === '-') return null;

  // 1) Full Jalali date + time: 1405/09/24 08:52[:00]
  const full = s.match(/^(\d{4})[\/\-](\d{1,2})[\/\-](\d{1,2})\s+(\d{1,2}):(\d{2})(?::(\d{2}))?$/);
  if (full) {
    return jalaliTehranToUtcMs(
      Number(full[1]),
      Number(full[2]),
      Number(full[3]),
      Number(full[4]),
      Number(full[5]),
      Number(full[6] || 0)
    );
  }

  // 2) Short Jalali date + time: 09/24 08:52[:00]
  const shortDate = s.match(/^(\d{1,2})[\/\-](\d{1,2})\s+(\d{1,2}):(\d{2})(?::(\d{2}))?$/);
  if (shortDate) {
    const today = getTehranTodayJalali(nowMs);
    const jm = Number(shortDate[1]);
    const jd = Number(shortDate[2]);
    const hh = Number(shortDate[3]);
    const mm = Number(shortDate[4]);
    const ss = Number(shortDate[5] || 0);
    let ms = jalaliTehranToUtcMs(today.jy, jm, jd, hh, mm, ss);
    // عبور از سال جدید شمسی (مثلاً برچسب ۱۲/۲۹ در فروردین ۱۴۰۶)
    if (ms !== null && ms > nowMs + HOUR_MS) {
      ms = jalaliTehranToUtcMs(today.jy - 1, jm, jd, hh, mm, ss);
    }
    return ms;
  }

  // 3) Clock only: HH:mm[:ss]
  const clock = s.match(/^(\d{1,2}):(\d{2})(?::(\d{2}))?$/);
  if (clock) {
    const today = getTehranTodayJalali(nowMs);
    const hh = Number(clock[1]);
    const mm = Number(clock[2]);
    const ss = Number(clock[3] || 0);
    const ms = jalaliTehranToUtcMs(today.jy, today.jm, today.jd, hh, mm, ss);
    if (ms === null) return null;
    return ms > nowMs ? ms - 24 * HOUR_MS : ms;
  }

  return null;
}

/** تخمین ساعت‌های حضور از UTC دقیق یا برچسب نمایشی ساعت/تاریخ ورود. */
export function estimateOccupiedHours(
  checkInLabel: string,
  enteredAtUtc?: string | null,
  nowMs: number = Date.now()
): number | null {
  const exactMs = parseUtcIsoMs(enteredAtUtc);
  if (exactMs !== null) return Math.max(0, (nowMs - exactMs) / HOUR_MS);

  const labelMs = parseCheckInLabelToUtcMs(checkInLabel, nowMs);
  if (labelMs === null) return null;
  return Math.max(0, (nowMs - labelMs) / HOUR_MS);
}

/** آیا لحظه ورود قبل از شروع «امروزِ تهران» (۰۰:۰۰) بوده است؟ */
export function isFromPreviousTehranDay(
  checkInLabel: string,
  enteredAtUtc?: string | null,
  nowMs: number = Date.now()
): boolean {
  const entryMs = parseUtcIsoMs(enteredAtUtc) ?? parseCheckInLabelToUtcMs(checkInLabel, nowMs);
  if (entryMs === null) return false;
  const tehranNow = new Date(nowMs + TEHRAN_OFFSET_MS);
  const tehranEntry = new Date(entryMs + TEHRAN_OFFSET_MS);
  return (
    tehranEntry.getUTCFullYear() !== tehranNow.getUTCFullYear() ||
    tehranEntry.getUTCMonth() !== tehranNow.getUTCMonth() ||
    tehranEntry.getUTCDate() !== tehranNow.getUTCDate()
  );
}

/** نمایش خوانای مدت اشغال کمد (برای بیش از ۲۴ ساعت به‌صورت روز و ساعت). */
export function formatOccupiedDuration(
  hours: number | null,
  formatNumber: (v: number | string) => string
): string {
  if (hours === null || !Number.isFinite(hours)) return 'نامشخص';
  const totalMinutes = Math.max(0, Math.round(hours * 60));
  if (totalMinutes >= 24 * 60) {
    const days = Math.floor(totalMinutes / (24 * 60));
    const remHours = Math.floor((totalMinutes % (24 * 60)) / 60);
    if (remHours === 0) return `${formatNumber(days)} روز`;
    return `${formatNumber(days)} روز و ${formatNumber(remHours)} ساعت`;
  }
  const h = Math.floor(totalMinutes / 60);
  const m = totalMinutes % 60;
  if (h <= 0) return `${formatNumber(m)} دقیقه`;
  if (m === 0) return `${formatNumber(h)} ساعت`;
  return `${formatNumber(h)} ساعت و ${formatNumber(m)} دقیقه`;
}
