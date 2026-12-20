import React, { useCallback, useEffect, useMemo, useRef, useState } from 'react';
import { createPortal } from 'react-dom';
import {
  AlarmClock,
  AlertTriangle,
  CheckCircle2,
  DoorOpen,
  Loader2,
  RefreshCw,
  Search,
  X,
} from 'lucide-react';
import type { CloseLongOccupiedResult, Locker, LongOccupiedLocker } from '../types/clubos';
import { closeLongOccupiedLockers, faNum, fetchLongOccupiedLockers, normFa } from '../api/client';
import { formatOccupiedDuration, isFromPreviousTehranDay } from '../utils/tehranTime';
import { cn } from '../utils/cn';

interface Props {
  lockers: Locker[];
  onRefreshed: () => void | Promise<void>;
  onNotify?: (text: string, kind?: 'ok' | 'err') => void;
}

const THRESHOLD_OPTIONS = [4, 8, 12, 24] as const;
const DEFAULT_THRESHOLD_HOURS = 8;

function formatDuration(hours: number | null): string {
  return formatOccupiedDuration(hours, faNum);
}

export const LongOccupiedPanel: React.FC<Props> = ({ lockers, onRefreshed, onNotify }) => {
  const [hours, setHours] = useState<number>(DEFAULT_THRESHOLD_HOURS);
  const [items, setItems] = useState<LongOccupiedLocker[]>([]);
  const [loading, setLoading] = useState<boolean>(true);
  const [loadError, setLoadError] = useState<string>('');
  const [modalOpen, setModalOpen] = useState(false);
  const [modalSearch, setModalSearch] = useState('');
  const [selected, setSelected] = useState<Set<number>>(new Set());
  const [closing, setClosing] = useState(false);
  const [notice, setNotice] = useState<{ kind: 'ok' | 'err'; text: string } | null>(null);
  const [lastResult, setLastResult] = useState<CloseLongOccupiedResult | null>(null);
  /** فهرستِ منجمدشده هنگام باز شدن پنجرهٔ تأیید؛ با رفرش ۴.۵ثانیه‌ای زیر دست کاربر عوض نمی‌شود */
  const [modalItems, setModalItems] = useState<LongOccupiedLocker[]>([]);
  const requestSeq = useRef(0);
  const loadedOnce = useRef(false);
  const lockersRef = useRef<Locker[]>(lockers);
  lockersRef.current = lockers;

  /**
   * امضای اشغال: App هر ۴.۵ ثانیه آرایهٔ lockers را نو می‌کند؛ اگر به هویت آرایه وابسته باشیم
   * پنل مدام «در حال بررسی» می‌شود و دکمه خاموش/روشن می‌پرد. فقط تغییر واقعی اشغال مهم است.
   */
  const occupancySig = useMemo(
    () =>
      lockers
        .filter((l) => l.status === 'Occupied' || l.status === 'Overdue')
        .map((l) => `${l.number}:${l.memberId ?? l.memberName ?? ''}:${l.enteredAtUtc ?? l.checkInTime ?? ''}`)
        .join('|'),
    [lockers]
  );

  const load = useCallback(
    async (threshold: number, list: Locker[], silent = false) => {
      const seq = ++requestSeq.current;
      if (!silent || !loadedOnce.current) setLoading(true);
      try {
        const found = await fetchLongOccupiedLockers(threshold, list);
        if (seq !== requestSeq.current) return;
        setItems(found);
        setLoadError('');
        loadedOnce.current = true;
      } catch (e: any) {
        if (seq !== requestSeq.current) return;
        // خطای گذرا در رفرش بی‌صدا فهرست قبلی را پاک نکند
        if (!silent || !loadedOnce.current) setItems([]);
        setLoadError(e?.message || 'خطا در بررسی کمدهای طولانی‌مدت‌پر');
      } finally {
        if (seq === requestSeq.current) setLoading(false);
      }
    },
    []
  );

  // تغییر آستانه یا تغییر واقعی اشغال کمدها
  useEffect(() => {
    load(hours, lockersRef.current, loadedOnce.current);
  }, [hours, occupancySig, load]);

  // گذر زمان بدون تغییر اشغال هم کمدی را از آستانه رد می‌کند؛ هر ۶۰ ثانیه بی‌صدا بازبینی شود.
  useEffect(() => {
    const t = setInterval(() => {
      if (document.visibilityState === 'visible' && !modalOpen && !closing) {
        load(hours, lockersRef.current, true);
      }
    }, 60_000);
    return () => clearInterval(t);
  }, [hours, load, modalOpen, closing]);

  useEffect(() => {
    if (!modalOpen) return;
    const onKey = (e: KeyboardEvent) => {
      if (e.key === 'Escape' && !closing) setModalOpen(false);
    };
    window.addEventListener('keydown', onKey);
    return () => window.removeEventListener('keydown', onKey);
  }, [modalOpen, closing]);

  const isEstimated = useMemo(() => items.length > 0 && items.every((x) => x.source === 'estimated'), [items]);
  const prevDayCount = useMemo(
    () => items.filter((x) => isFromPreviousTehranDay(x.checkInTime, x.enteredAtUtc)).length,
    [items]
  );

  const visibleModalItems = useMemo(() => {
    const q = normFa(modalSearch);
    if (!q) return modalItems;
    return modalItems.filter(
      (x) =>
        String(x.number).includes(q) ||
        normFa(x.memberName).includes(q) ||
        normFa(x.checkInTime).includes(q)
    );
  }, [modalItems, modalSearch]);

  const modalPrevDayCount = useMemo(
    () => modalItems.filter((x) => isFromPreviousTehranDay(x.checkInTime, x.enteredAtUtc)).length,
    [modalItems]
  );

  const openModal = () => {
    if (items.length === 0 || closing) return;
    setModalItems(items);
    setModalSearch('');
    setSelected(new Set(items.map((x) => x.number)));
    setModalOpen(true);
  };

  const toggleOne = (num: number) => {
    setSelected((prev) => {
      const next = new Set(prev);
      if (next.has(num)) next.delete(num);
      else next.add(num);
      return next;
    });
  };

  const allVisibleSelected =
    visibleModalItems.length > 0 && visibleModalItems.every((x) => selected.has(x.number));
  const toggleAllVisible = () => {
    setSelected((prev) => {
      const next = new Set(prev);
      if (allVisibleSelected) {
        for (const x of visibleModalItems) next.delete(x.number);
      } else {
        for (const x of visibleModalItems) next.add(x.number);
      }
      return next;
    });
  };

  const selectedItems = modalItems.filter((x) => selected.has(x.number));

  const confirmClose = async () => {
    if (closing || selectedItems.length === 0) return;
    setClosing(true);
    setNotice(null);
    try {
      const result = await closeLongOccupiedLockers(
        selectedItems.map((x) => x.number),
        hours
      );
      setLastResult(result);
      setModalOpen(false);
      if (result.closed.length > 0 && result.failed.length === 0) {
        const text =
          result.message ||
          `${faNum(result.closed.length)} کمد آزاد شد${result.viaBatchApi ? '' : ' (ثبت خروج تک‌به‌تک)'}.`;
        setNotice({ kind: 'ok', text });
        onNotify?.(text, 'ok');
      } else if (result.closed.length > 0 && result.failed.length > 0) {
        const text = `${faNum(result.closed.length)} کمد آزاد شد؛ ${faNum(result.failed.length)} کمد آزاد نشد.`;
        setNotice({ kind: 'err', text });
        onNotify?.(text, 'err');
      } else {
        const first = result.failed[0];
        const text =
          result.failed.length > 0
            ? `هیچ کمدی آزاد نشد${first?.reason ? `: ${first.reason}` : '.'}`
            : result.message || 'هیچ کمدی آزاد نشد.';
        setNotice({ kind: 'err', text });
        onNotify?.(text, 'err');
      }
      await Promise.resolve(onRefreshed());
      await load(hours, lockersRef.current, true);
    } catch (e: any) {
      const text = e?.message || 'خطا در آزادسازی کمدها';
      setNotice({ kind: 'err', text });
      onNotify?.(text, 'err');
    } finally {
      setClosing(false);
    }
  };

  const hasStale = items.length > 0;

  return (
    <>
      <div
        data-stale-lockers-bar
        data-stale-count={items.length}
        className={cn(
          'hw-panel relative overflow-hidden px-3.5 py-2.5 flex flex-wrap items-center justify-between gap-2.5 border-r-[3px] transition-colors',
          hasStale ? 'border-r-rose-500/80' : 'border-r-club-border'
        )}
      >
        {/* Right: title + live count */}
        <div className="flex items-center gap-2.5 min-w-0">
          <div
            className={cn(
              'w-9 h-9 rounded-xl border flex items-center justify-center shrink-0',
              hasStale
                ? 'bg-rose-500/15 border-rose-500/35 text-rose-400'
                : 'bg-club-surface2 border-club-border text-club-muted'
            )}
          >
            <AlarmClock className="w-4 h-4" />
          </div>
          <div className="min-w-0">
            <div className="flex items-center gap-2 flex-wrap">
              <span className="text-[12.5px] font-black">کمدهای طولانی‌مدت‌پر</span>
              {loading ? (
                <span className="text-[10.5px] font-bold text-club-muted inline-flex items-center gap-1">
                  <Loader2 className="w-3 h-3 animate-spin" />
                  در حال بررسی...
                </span>
              ) : hasStale ? (
                <span
                  data-stale-count-badge
                  className="px-2 py-0.5 rounded-full bg-rose-500/15 border border-rose-500/40 text-rose-400 text-[10.5px] font-black tnum"
                >
                  {faNum(items.length)} کمد بیش از {faNum(hours)} ساعت
                </span>
              ) : (
                <span className="text-[10.5px] font-bold text-club-muted tnum">
                  کمدی بیش از {faNum(hours)} ساعت پر نمانده
                </span>
              )}
            </div>
            <div className="text-[10.5px] text-club-muted mt-0.5">
              کمدهایی که زمان ورودشان از آستانه انتخابی گذشته را می‌توانید پس از تأیید، گروهی ببندید و آزاد کنید.
              {prevDayCount > 0 && !loading && (
                <span className="text-amber-400 font-bold tnum"> ({faNum(prevDayCount)} مورد از روزهای قبل)</span>
              )}
              {isEstimated && !loading && (
                <span className="text-amber-400 font-bold"> (تخمین از تاریخ/ساعت ورود)</span>
              )}
              {loadError && <span className="text-rose-400 font-bold"> {loadError}</span>}
            </div>
          </div>
        </div>

        {/* Left: threshold + actions */}
        <div className="flex flex-wrap items-center gap-2">
          <div className="flex items-center gap-1 hw-recessed rounded-xl px-1.5 py-1 border border-club-border">
            <span className="text-[10.5px] font-extrabold text-club-muted px-1.5">آستانه</span>
            {THRESHOLD_OPTIONS.map((h) => {
              const active = hours === h;
              return (
                <button
                  key={h}
                  type="button"
                  data-stale-threshold={h}
                  onClick={() => setHours(h)}
                  className={cn(
                    'h-6 px-2 rounded-lg text-[10.5px] font-extrabold tnum transition-colors border',
                    active
                      ? 'bg-club-primary/20 border-club-primary/50 text-club-primary'
                      : 'bg-transparent border-transparent text-club-muted hover:text-club-text'
                  )}
                >
                  {faNum(h)} ساعت
                </button>
              );
            })}
          </div>

          <button
            type="button"
            onClick={() => load(hours, lockersRef.current)}
            disabled={loading || closing}
            title="بررسی مجدد کمدهای طولانی‌مدت‌پر"
            aria-label="بررسی مجدد کمدهای طولانی‌مدت‌پر"
            className="hw-btn-ghost h-8 w-8 inline-flex items-center justify-center disabled:opacity-50"
          >
            <RefreshCw className={cn('w-3.5 h-3.5', loading && 'animate-spin')} />
          </button>

          <button
            type="button"
            data-stale-lockers-open
            onClick={openModal}
            disabled={!hasStale || loading || closing}
            title={
              hasStale
                ? 'بازبینی فهرست و بستن گروهی کمدهای طولانی‌مدت‌پر'
                : 'در حال حاضر کمدی از آستانه انتخابی قدیمی‌تر نیست'
            }
            className={cn(
              'h-8 px-3 rounded-[11px] text-[11.5px] font-extrabold inline-flex items-center gap-1.5 border transition-all active:scale-[0.97] disabled:opacity-45 disabled:cursor-not-allowed disabled:active:scale-100',
              hasStale
                ? 'bg-rose-500/15 border-rose-500/45 text-rose-300 hover:bg-rose-500 hover:text-white'
                : 'bg-club-surface2 border-club-border text-club-muted'
            )}
          >
            <DoorOpen className="w-3.5 h-3.5" />
            <span>بستن و آزادسازی گروهی</span>
            {hasStale && (
              <span className="px-1.5 rounded-md bg-rose-500/25 text-[10.5px] font-black tnum">
                {faNum(items.length)}
              </span>
            )}
          </button>
        </div>

        {notice && (
          <div
            role="status"
            className={cn(
              'w-full flex items-center justify-between gap-2 rounded-xl px-3 py-1.5 text-[11px] font-bold border',
              notice.kind === 'ok'
                ? 'bg-emerald-500/10 border-emerald-500/35 text-club-ok'
                : 'bg-rose-500/10 border-rose-500/35 text-rose-300'
            )}
          >
            <span className="inline-flex items-center gap-1.5">
              {notice.kind === 'ok' ? (
                <CheckCircle2 className="w-3.5 h-3.5 shrink-0" />
              ) : (
                <AlertTriangle className="w-3.5 h-3.5 shrink-0" />
              )}
              <span>{notice.text}</span>
              {lastResult && lastResult.failed.length > 0 && lastResult.closed.length > 0 && (
                <span className="opacity-85">
                  (ناموفق: {lastResult.failed.map((f) => `${faNum(f.number)}${f.reason ? ` - ${f.reason}` : ''}`).join('، ')})
                </span>
              )}
            </span>
            <button
              type="button"
              onClick={() => setNotice(null)}
              aria-label="بستن پیام"
              className="opacity-70 hover:opacity-100"
            >
              <X className="w-3.5 h-3.5" />
            </button>
          </div>
        )}
      </div>

      {modalOpen && typeof document !== 'undefined' && createPortal(
        <div
          dir="rtl"
          role="dialog"
          aria-modal="true"
          aria-labelledby="stale-lockers-title"
          data-stale-lockers-modal
          className="fixed inset-0 z-[70] flex items-center justify-center p-4 bg-black/65 backdrop-blur-sm"
          onMouseDown={(e) => {
            if (e.target === e.currentTarget && !closing) setModalOpen(false);
          }}
        >
          <div className="hw-panel w-full max-w-xl max-h-[88vh] flex flex-col overflow-hidden shadow-2xl">
            {/* Header */}
            <div className="flex items-start justify-between gap-3 p-4 border-b border-club-border bg-rose-500/[0.07]">
              <div className="flex items-start gap-3">
                <div className="w-10 h-10 rounded-xl bg-rose-500/15 border border-rose-500/40 text-rose-400 flex items-center justify-center shrink-0">
                  <AlertTriangle className="w-5 h-5" />
                </div>
                <div>
                  <h2 id="stale-lockers-title" className="text-[15px] font-black">
                    تأیید بستن و آزادسازی گروهی کمدها
                  </h2>
                  <p className="text-[11.5px] text-club-muted mt-0.5 leading-relaxed">
                    کمدهای زیر بیش از <b className="text-club-text tnum">{faNum(hours)} ساعت</b> پر مانده‌اند. کمدهای
                    انتخابی را بررسی و سپس تأیید کنید.
                  </p>
                </div>
              </div>
              <button
                type="button"
                onClick={() => !closing && setModalOpen(false)}
                aria-label="بستن پنجره"
                className="w-8 h-8 rounded-lg border border-club-border text-club-muted hover:text-club-text inline-flex items-center justify-center shrink-0"
              >
                <X className="w-4 h-4" />
              </button>
            </div>

            {modalPrevDayCount > 0 && (
              <div className="px-4 py-2 border-b border-club-border bg-amber-500/10 text-[11px] font-bold text-amber-300 leading-relaxed tnum">
                {faNum(modalPrevDayCount)} مورد از این فهرست مربوط به روزهای قبل (احتمالاً داده قدیمی یا جامانده) است؛
                تاریخ ورود هر ردیف را پیش از آزادسازی بررسی کنید.
              </div>
            )}

            {/* Select all + quick filter */}
            <div className="flex flex-wrap items-center justify-between gap-2 px-4 py-2 border-b border-club-border bg-club-recessed/50">
              <label className="inline-flex items-center gap-2 text-[11.5px] font-extrabold cursor-pointer select-none">
                <input
                  type="checkbox"
                  checked={allVisibleSelected}
                  onChange={toggleAllVisible}
                  disabled={closing || visibleModalItems.length === 0}
                  className="w-4 h-4 accent-rose-500"
                />
                <span>
                  {modalSearch.trim()
                    ? `انتخاب نتایج (${faNum(visibleModalItems.length)} کمد)`
                    : `انتخاب همه (${faNum(modalItems.length)} کمد)`}
                </span>
              </label>

              <div className="flex items-center gap-2">
                {modalItems.length > 5 && (
                  <div className="hw-recessed flex items-center gap-1.5 px-2.5 h-7 rounded-lg border border-club-border">
                    <Search className="w-3 h-3 text-club-muted shrink-0" />
                    <input
                      value={modalSearch}
                      onChange={(e) => setModalSearch(e.target.value)}
                      placeholder="جست‌وجو شماره یا نام..."
                      className="w-32 sm:w-36 bg-transparent text-[11px] outline-none placeholder:text-club-muted"
                    />
                  </div>
                )}
                <span className="text-[11px] font-bold text-club-muted tnum">
                  انتخاب‌شده: {faNum(selectedItems.length)} از {faNum(modalItems.length)}
                </span>
              </div>
            </div>

            {/* List */}
            <div className="flex-1 overflow-y-auto p-3 flex flex-col gap-2">
              {visibleModalItems.length === 0 ? (
                <div className="py-8 text-center text-[12px] font-bold text-club-muted">
                  موردی با عبارت جست‌وجو شده یافت نشد.
                </div>
              ) : (
                visibleModalItems.map((item) => {
                  const checked = selected.has(item.number);
                  const oldDay = isFromPreviousTehranDay(item.checkInTime, item.enteredAtUtc);
                  return (
                    <label
                      key={item.number}
                      data-stale-row={item.number}
                      className={cn(
                        'flex items-center justify-between gap-3 rounded-xl border px-3 py-2.5 cursor-pointer transition-colors select-none',
                        checked
                          ? 'bg-rose-500/10 border-rose-500/40'
                          : 'bg-club-recessed border-club-border opacity-75 hover:opacity-100'
                      )}
                    >
                      <div className="flex items-center gap-3 min-w-0">
                        <input
                          type="checkbox"
                          checked={checked}
                          onChange={() => toggleOne(item.number)}
                          disabled={closing}
                          className="w-4 h-4 accent-rose-500 shrink-0"
                        />
                        <span className="w-11 h-11 rounded-xl bg-club-surface2 border border-club-borderStrong flex items-center justify-center font-black text-[18px] tnum shrink-0">
                          {faNum(item.number)}
                        </span>
                        <div className="min-w-0">
                          <div className="flex items-center gap-1.5 min-w-0">
                            <span className="text-[12.5px] font-extrabold truncate">
                              {item.memberName || 'بدون نام ثبت‌شده'}
                            </span>
                            {oldDay && (
                              <span className="px-1.5 py-0.5 rounded bg-amber-500/15 border border-amber-500/35 text-amber-300 text-[9.5px] font-black shrink-0">
                                روز قبل
                              </span>
                            )}
                          </div>
                          <div className="text-[10.5px] text-club-muted tnum mt-0.5">
                            ورود: {item.checkInTime} • مدت حضور: {formatDuration(item.hoursOccupied)}
                          </div>
                        </div>
                      </div>
                      <span className="px-2 py-0.5 rounded-lg bg-rose-500/15 border border-rose-500/35 text-rose-300 text-[10.5px] font-black tnum shrink-0">
                        {formatDuration(item.hoursOccupied)}
                      </span>
                    </label>
                  );
                })
              )}
            </div>

            {/* Footer warning + buttons */}
            <div className="p-4 border-t border-club-border flex flex-col gap-3 bg-club-surface2/40">
              <div className="rounded-xl bg-amber-500/10 border border-amber-500/35 px-3 py-2 text-[11px] font-bold text-amber-300 leading-relaxed">
                با تأیید، برای کمدهای انتخاب‌شده «خروج» ثبت و کمد آزاد می‌شود؛ اشتراک و اعتبار عضو تغییری نمی‌کند. این عملیات
                قابل بازگشت نیست، پس فقط کمدهای واقعاً رهاشده را انتخاب کنید.
                {isEstimated && (
                  <span className="block mt-1 text-amber-400/90">
                    مدت‌ها از روی تاریخ/ساعت ورود تخمین زده شده‌اند.
                  </span>
                )}
              </div>
              <div className="flex flex-wrap items-center justify-end gap-2">
                <button
                  type="button"
                  onClick={() => setModalOpen(false)}
                  disabled={closing}
                  className="hw-btn-ghost h-9 px-4 text-[12px] disabled:opacity-50"
                >
                  انصراف
                </button>
                <button
                  type="button"
                  data-stale-lockers-confirm
                  onClick={confirmClose}
                  disabled={closing || selectedItems.length === 0}
                  className="h-9 px-4 rounded-[11px] bg-rose-500 text-white text-[12px] font-extrabold inline-flex items-center gap-2 hover:bg-rose-600 active:scale-[0.97] transition-all disabled:opacity-45 disabled:cursor-not-allowed disabled:active:scale-100"
                >
                  {closing ? (
                    <Loader2 className="w-4 h-4 animate-spin" />
                  ) : (
                    <DoorOpen className="w-4 h-4" />
                  )}
                  <span>
                    {closing
                      ? 'در حال آزادسازی...'
                      : `تأیید و آزادسازی ${faNum(selectedItems.length)} کمد`}
                  </span>
                </button>
              </div>
            </div>
          </div>
        </div>,
        document.body
      )}
    </>
  );
};
