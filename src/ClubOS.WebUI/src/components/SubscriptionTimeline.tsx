import React from 'react';
import { CalendarDays, CalendarCheck2, CalendarX2, Clock } from 'lucide-react';
import { faNum, normFa } from '../api/client';
import { cn } from '../utils/cn';

interface SubscriptionTimelineProps {
  startJalali?: string | null;
  endJalali?: string | null;
  compact?: boolean;
  className?: string;
}

const MS_PER_DAY = 86_400_000;

/** تبدیل تاریخ شمسی (YYYY/MM/DD یا YYYY-MM-DD) به عدد روز نسبی جهت محاسبه دقیق اختلاف روزها */
function parseJalaliToUtcDay(raw?: string | null): number | null {
  if (!raw) return null;
  const cleaned = normFa(raw).trim();
  if (!cleaned || cleaned === '—' || cleaned === '-' || cleaned.includes('بدون')) return null;

  const m = cleaned.match(/^(\d{4})[\/\-](\d{1,2})[\/\-](\d{1,2})/);
  if (!m) return null;

  const jy = Number(m[1]);
  const jm = Number(m[2]);
  const jd = Number(m[3]);
  if (jy < 1300 || jy > 1550 || jm < 1 || jm > 12 || jd < 1 || jd > 31) return null;

  // تبدیل استاندارد شمسی به میلادی (الگوریتم جلالی Borkowski / Kazimierz M.)
  let gy: number;
  let jyAdj = jy - 979;
  let jmAdj = jm - 1;
  let jdAdj = jd - 1;

  let jDayNo = 365 * jyAdj + Math.floor(jyAdj / 33) * 8 + Math.floor(((jyAdj % 33) + 3) / 4);
  for (let i = 0; i < jmAdj; i += 1) {
    jDayNo += i < 6 ? 31 : 30;
  }
  jDayNo += jdAdj;

  let gDayNo = jDayNo + 79;
  gy = 1600 + 400 * Math.floor(gDayNo / 146097);
  gDayNo %= 146097;

  let leap = true;
  if (gDayNo >= 36525) {
    gDayNo -= 1;
    gy += 100 * Math.floor(gDayNo / 36524);
    gDayNo %= 36524;
    if (gDayNo >= 365) gDayNo += 1;
    else leap = false;
  }

  gy += 4 * Math.floor(gDayNo / 1461);
  gDayNo %= 1461;
  if (gDayNo >= 366) {
    leap = false;
    gDayNo -= 1;
    gy += Math.floor(gDayNo / 365);
    gDayNo %= 365;
  }

  const gDaysInMonth = [31, leap ? 29 : 28, 31, 30, 31, 30, 31, 31, 30, 31, 30, 31];
  let gm = 0;
  while (gm < 12 && gDayNo >= gDaysInMonth[gm]) {
    gDayNo -= gDaysInMonth[gm];
    gm += 1;
  }
  const gd = gDayNo + 1;

  return Math.floor(Date.UTC(gy, gm, gd) / MS_PER_DAY);
}

function getTodayUtcDay(): number {
  const now = new Date();
  return Math.floor(Date.UTC(now.getUTCFullYear(), now.getUTCMonth(), now.getUTCDate()) / MS_PER_DAY);
}

function normalizeDisplayDate(raw?: string | null): string | null {
  if (!raw) return null;
  const s = String(raw).trim();
  if (!s || s === '—' || s === '-' || s.includes('بدون')) return null;
  return faNum(s);
}

export const SubscriptionTimeline: React.FC<SubscriptionTimelineProps> = ({
  startJalali,
  endJalali,
  compact = false,
  className,
}) => {
  const startLabel = normalizeDisplayDate(startJalali);
  const endLabel = normalizeDisplayDate(endJalali);
  const startDay = parseJalaliToUtcDay(startJalali);
  const endDay = parseJalaliToUtcDay(endJalali);
  const todayDay = getTodayUtcDay();

  // اگر هیچ تاریخ معتبری ثبت نشده باشد
  if (!startLabel && !endLabel) {
    return (
      <div
        data-subscription-timeline="empty"
        className={cn(
          'rounded-xl bg-club-recessed border border-club-border px-3.5 py-2.5 flex items-center justify-between gap-2 text-[11.5px] text-club-muted',
          className
        )}
      >
        <span className="inline-flex items-center gap-1.5 font-bold">
          <CalendarDays className="w-3.5 h-3.5 shrink-0" />
          <span>بازه زمانی شهریه ثبت نشده است</span>
        </span>
        <span className="text-[10.5px] font-bold px-2 py-0.5 rounded-full bg-club-surface2 border border-club-border">
          نامشخص
        </span>
      </div>
    );
  }

  let status: 'active' | 'expiring' | 'expired' | 'unknown' = 'unknown';
  let progressPct = 0;
  let statusText = 'بازه زمانی ثبت‌شده';
  let totalDays: number | null = null;
  let elapsedDays: number | null = null;
  let remainingDays: number | null = null;

  if (endDay !== null) {
    remainingDays = endDay - todayDay;
    if (remainingDays < 0) {
      status = 'expired';
      statusText = `منقضی (${faNum(Math.abs(remainingDays))} روز گذشته)`;
    } else if (remainingDays === 0) {
      status = 'expiring';
      statusText = 'آخرین روز شهریه';
    } else if (remainingDays <= 5) {
      status = 'expiring';
      statusText = `${faNum(remainingDays)} روز باقی‌مانده`;
    } else {
      status = 'active';
      statusText = `${faNum(remainingDays)} روز باقی‌مانده`;
    }
  }

  if (startDay !== null && endDay !== null && endDay > startDay) {
    totalDays = endDay - startDay;
    elapsedDays = Math.max(0, Math.min(totalDays, todayDay - startDay));
    progressPct = Math.round((elapsedDays / totalDays) * 100);
    if (todayDay > endDay) progressPct = 100;
    if (todayDay < startDay) progressPct = 0;
  } else if (endDay !== null && status === 'expired') {
    progressPct = 100;
  } else if (endDay !== null && remainingDays !== null) {
    // وقتی تاریخ شروع موجود نیست، فقط نسبت روزهای باقی‌مانده به یک دوره ۳۰ روزه نمایش داده نمی‌شود تا داده جعلی ساخته نشود
    progressPct = status === 'expiring' ? 88 : status === 'active' ? 40 : 0;
  }

  const tone =
    status === 'expired'
      ? {
          bar: 'bg-rose-500',
          badge: 'bg-rose-500/15 border-rose-500/35 text-club-danger',
          dot: 'bg-rose-500',
          icon: CalendarX2,
        }
      : status === 'expiring'
      ? {
          bar: 'bg-amber-400',
          badge: 'bg-amber-500/15 border-amber-500/35 text-club-warning',
          dot: 'bg-amber-400',
          icon: Clock,
        }
      : status === 'active'
      ? {
          bar: 'bg-emerald-500',
          badge: 'bg-emerald-500/15 border-emerald-500/35 text-club-ok',
          dot: 'bg-emerald-500',
          icon: CalendarCheck2,
        }
      : {
          bar: 'bg-sky-400',
          badge: 'bg-sky-500/15 border-sky-500/35 text-club-secondary',
          dot: 'bg-sky-400',
          icon: CalendarDays,
        };

  const StatusIcon = tone.icon;

  return (
    <div
      data-subscription-timeline={status}
      className={cn(
        'rounded-xl bg-club-recessed border border-club-border flex flex-col gap-2.5',
        compact ? 'p-3' : 'p-3.5',
        className
      )}
    >
      <div className="flex flex-wrap items-center justify-between gap-2">
        <span className="inline-flex items-center gap-1.5 text-[11px] font-extrabold text-club-muted">
          <CalendarDays className="w-3.5 h-3.5 text-club-primary shrink-0" />
          <span>تایم‌لاین دوره شهریه</span>
        </span>
        <span
          className={cn(
            'inline-flex items-center gap-1 px-2.5 py-0.5 rounded-full border text-[10.5px] font-extrabold tnum',
            tone.badge
          )}
        >
          <StatusIcon className="w-3 h-3 shrink-0" />
          <span>{statusText}</span>
        </span>
      </div>

      {/* Start & End Date Endpoints (RTL: Start on Right, End on Left) */}
      <div className="flex items-center justify-between gap-3 text-[11.5px] tnum">
        <div className="flex flex-col items-start">
          <span className="text-[10px] font-bold text-club-muted">شروع شهریه</span>
          <span className="font-black text-club-text mt-0.5" data-sub-start>
            {startLabel || 'ثبت‌نشده'}
          </span>
        </div>

        {totalDays !== null && (
          <div className="px-2 py-0.5 rounded-md bg-club-surface2 border border-club-border text-[10px] font-bold text-club-muted">
            دوره {faNum(totalDays)} روزه
            {elapsedDays !== null ? ` • ${faNum(progressPct)}٪ گذشته` : ''}
          </div>
        )}

        <div className="flex flex-col items-end">
          <span className="text-[10px] font-bold text-club-muted">پایان شهریه</span>
          <span className="font-black text-club-text mt-0.5" data-sub-end>
            {endLabel || 'ثبت‌نشده'}
          </span>
        </div>
      </div>

      {/* Graphical Progress Track (RTL: fills from right to left) */}
      <div className="relative h-2.5 w-full rounded-full bg-club-surface2 border border-club-border/70 overflow-visible">
        <div
          className={cn('h-full rounded-full transition-all duration-300', tone.bar)}
          style={{ width: `${Math.max(0, Math.min(100, progressPct))}%` }}
        />
        {startDay !== null && endDay !== null && endDay > startDay && todayDay >= startDay && todayDay <= endDay && (
          <div
            title="موقعیت امروز"
            className={cn(
              'absolute top-1/2 -translate-y-1/2 w-3.5 h-3.5 rounded-full border-2 border-club-bg shadow-md pointer-events-none',
              tone.dot
            )}
            style={{
              right: `calc(${Math.max(0, Math.min(100, progressPct))}% - 7px)`,
            }}
          />
        )}
      </div>

      {!startLabel && endLabel && (
        <div className="text-[10px] text-club-muted">
          تاریخ شروع از سرور ارسال نشده است؛ وضعیت بر اساس تاریخ پایان محاسبه شد.
        </div>
      )}
    </div>
  );
};
