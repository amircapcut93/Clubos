import React, { useEffect, useState } from 'react';
import {
  AlertTriangle,
  CheckCircle2,
  ClipboardCheck,
  Loader2,
  MoonStar,
  UserCheck,
  X,
} from 'lucide-react';
import {
  faNum,
  fetchCurrentOperator,
  fetchNightlyOwnerReport,
  selectOperator,
  submitBlindShiftClose,
  type BlindShiftCloseResponse,
  type NightlyOwnerReport,
} from '../api/client';
import { cn } from '../utils/cn';

interface ShiftCloseCardProps {
  onNotify?: (text: string, kind?: 'ok' | 'err') => void;
}

export const ShiftCloseCard: React.FC<ShiftCloseCardProps> = ({ onNotify }) => {
  const [operatorName, setOperatorName] = useState('پذیرش');
  const [savingOp, setSavingOp] = useState(false);
  const [showCloseModal, setShowCloseModal] = useState(false);
  const [posInput, setPosInput] = useState('0');
  const [cardInput, setCardInput] = useState('0');
  const [cashInput, setCashInput] = useState('0');
  const [notes, setNotes] = useState('');
  const [submitting, setSubmitting] = useState(false);
  const [closeResult, setCloseResult] = useState<BlindShiftCloseResponse | null>(null);
  const [ownerReport, setOwnerReport] = useState<NightlyOwnerReport | null>(null);
  const [loadingOwner, setLoadingOwner] = useState(false);

  useEffect(() => {
    fetchCurrentOperator()
      .then((res) => {
        if (res.operatorName) setOperatorName(res.operatorName);
      })
      .catch(() => {});
  }, []);

  const handleSaveOperator = async () => {
    const clean = operatorName.trim();
    if (!clean) return;
    setSavingOp(true);
    try {
      const res = await selectOperator(clean);
      onNotify?.(res.message || `اپراتور شیفت به «${clean}» تغییر یافت.`, 'ok');
    } catch (e: any) {
      onNotify?.(e?.message || 'خطا در ثبت اپراتور شیفت', 'err');
    } finally {
      setSavingOp(false);
    }
  };

  const handleLoadNightly = async () => {
    setLoadingOwner(true);
    try {
      const rep = await fetchNightlyOwnerReport();
      setOwnerReport(rep);
    } catch (e: any) {
      onNotify?.(e?.message || 'خطا در دریافت گزارش شبانه', 'err');
    } finally {
      setLoadingOwner(false);
    }
  };

  const handleBlindClose = async (e: React.FormEvent) => {
    e.preventDefault();
    setSubmitting(true);
    try {
      const res = await submitBlindShiftClose({
        operatorName: operatorName.trim() || 'پذیرش',
        countedPosToman: Math.max(0, Number(posInput) || 0),
        countedCardToCardToman: Math.max(0, Number(cardInput) || 0),
        countedCashToman: Math.max(0, Number(cashInput) || 0),
        notes: notes.trim(),
      });
      setCloseResult(res);
      onNotify?.(res.message, res.varianceStatus === 'shortage' ? 'err' : 'ok');
    } catch (err: any) {
      onNotify?.(err?.message || 'خطا در بستن صندوق شیفت', 'err');
    } finally {
      setSubmitting(false);
    }
  };

  return (
    <>
      <div
        data-shift-close-card
        className="v4-panel p-4 flex flex-wrap items-center justify-between gap-3"
      >
        <div className="flex flex-wrap items-center gap-3 min-w-0">
          <div className="w-10 h-10 rounded-xl bg-club-primary/15 border border-club-primary/35 text-club-primary flex items-center justify-center shrink-0">
            <ClipboardCheck className="w-5 h-5" />
          </div>
          <div className="min-w-0">
            <h3 className="text-[13.5px] font-black text-club-text">
              تحویل صندوق کور (Blind Close) و گزارش شبانه مدیریت
            </h3>
            <p className="text-[11px] text-club-muted font-semibold mt-0.5">
              متصل به ساعت واقعی تهران و رادار ضدتقلب هسته ClubOS
            </p>
          </div>
        </div>

        <div className="flex flex-wrap items-center gap-2">
          <div className="flex items-center gap-1.5 bg-club-recessed border border-club-border rounded-xl px-2 h-9">
            <UserCheck className="w-3.5 h-3.5 text-club-muted shrink-0" />
            <input
              value={operatorName}
              onChange={(e) => setOperatorName(e.target.value)}
              placeholder="نام اپراتور شیفت"
              className="w-28 bg-transparent text-[11.5px] font-bold text-club-text outline-none"
            />
            <button
              type="button"
              disabled={savingOp}
              onClick={handleSaveOperator}
              className="text-[10.5px] font-extrabold text-club-primary hover:underline px-1"
            >
              {savingOp ? '...' : 'ثبت'}
            </button>
          </div>

          <button
            type="button"
            onClick={handleLoadNightly}
            disabled={loadingOwner}
            className="hw-btn-ghost h-9 px-3 text-[11.5px] inline-flex items-center gap-1.5"
          >
            {loadingOwner ? (
              <Loader2 className="w-3.5 h-3.5 animate-spin" />
            ) : (
              <MoonStar className="w-3.5 h-3.5 text-club-warning" />
            )}
            <span>گزارش شبانه ۲۲:۳۰</span>
          </button>

          <button
            type="button"
            data-open-shift-close
            onClick={() => {
              setCloseResult(null);
              setShowCloseModal(true);
            }}
            className="hw-btn-primary h-9 px-3.5 text-[12px] inline-flex items-center gap-1.5"
          >
            <ClipboardCheck className="w-3.5 h-3.5" />
            <span>بستن صندوق شیفت</span>
          </button>
        </div>
      </div>

      {ownerReport && (
        <div className="v4-panel p-4 space-y-2.5 border border-club-primary/30">
          <div className="flex items-center justify-between gap-2">
            <div className="text-[12.5px] font-black text-club-text flex items-center gap-2">
              <MoonStar className="w-4 h-4 text-club-primary" />
              <span>خلاصه شبانه مدیریت ({ownerReport.generatedAtTehran})</span>
            </div>
            <button
              type="button"
              onClick={() => setOwnerReport(null)}
              className="p-1 rounded-lg hover:bg-club-surface2 text-club-muted"
              aria-label="بستن گزارش شبانه"
            >
              <X className="w-4 h-4" />
            </button>
          </div>
          <pre className="v4-panel-soft p-3 text-[12px] leading-relaxed font-sans whitespace-pre-wrap text-club-text tnum">
            {ownerReport.formattedMessage}
          </pre>
          {ownerReport.anomalies.length > 0 && (
            <div className="flex flex-wrap gap-2">
              {ownerReport.anomalies.map((a, i) => (
                <span
                  key={i}
                  className="px-2.5 py-1 rounded-lg bg-amber-500/15 border border-amber-500/35 text-club-warning text-[11px] font-bold inline-flex items-center gap-1.5"
                >
                  <AlertTriangle className="w-3.5 h-3.5" />
                  <span>{a.message}</span>
                </span>
              ))}
            </div>
          )}
        </div>
      )}

      {showCloseModal && (
        <div
          className="fixed inset-0 z-50 bg-black/65 backdrop-blur-sm flex items-center justify-center p-4"
          onClick={() => setShowCloseModal(false)}
        >
          <div
            className="v4-panel w-full max-w-md p-5 space-y-4 border border-club-borderStrong"
            onClick={(e) => e.stopPropagation()}
          >
            <div className="flex items-center justify-between border-b border-club-border pb-3">
              <h4 className="text-[14px] font-black text-club-text">برگه بستن کور صندوق شیفت</h4>
              <button
                type="button"
                onClick={() => setShowCloseModal(false)}
                className="p-1.5 rounded-lg border border-club-border text-club-muted hover:text-club-text"
              >
                <X className="w-4 h-4" />
              </button>
            </div>

            {closeResult ? (
              <div className="space-y-3 text-[12px] tnum">
                <div
                  className={cn(
                    'p-3 rounded-xl border flex items-center gap-2 font-extrabold',
                    closeResult.varianceStatus === 'matched'
                      ? 'bg-emerald-500/12 border-emerald-500/35 text-club-ok'
                      : closeResult.varianceStatus === 'surplus'
                      ? 'bg-sky-500/12 border-sky-500/35 text-club-secondary'
                      : 'bg-rose-500/12 border-rose-500/35 text-club-danger'
                  )}
                >
                  <CheckCircle2 className="w-4 h-4 shrink-0" />
                  <span>{closeResult.message}</span>
                </div>
                <div className="v4-panel-soft p-3 space-y-1.5">
                  <div className="flex justify-between"><span>مبلغ ثبت‌شده سیستم:</span><strong>{faNum(closeResult.expectedTotalToman)} تومان</strong></div>
                  <div className="flex justify-between"><span>مبلغ شمارش‌شده اپراتور:</span><strong>{faNum(closeResult.countedTotalToman)} تومان</strong></div>
                  <div className="flex justify-between"><span>اختلاف (تراز):</span><strong>{faNum(closeResult.varianceToman)} تومان</strong></div>
                  <div className="flex justify-between text-club-muted text-[11px]"><span>زمان بستن (تهران):</span><span>{closeResult.closedAtTehran}</span></div>
                </div>
                <button
                  type="button"
                  onClick={() => setShowCloseModal(false)}
                  className="hw-btn-primary w-full py-2 text-[12px]"
                >
                  تایید و بستن
                </button>
              </div>
            ) : (
              <form onSubmit={handleBlindClose} className="space-y-3 text-[12px]">
                <p className="text-[11px] text-club-muted font-semibold">
                  مبالغ شمارش‌شده واقعی را بدون دیدن عدد سیستم وارد کنید تا تراز خودکار محاسبه شود.
                </p>
                <label className="block">
                  <span className="font-bold text-club-text">کارت‌خوان (POS) — تومان</span>
                  <input type="number" min={0} value={posInput} onChange={(e) => setPosInput(e.target.value)} className="mt-1 w-full hw-recessed rounded-xl px-3 py-2 tnum outline-none" />
                </label>
                <label className="block">
                  <span className="font-bold text-club-text">کارت‌به‌کارت — تومان</span>
                  <input type="number" min={0} value={cardInput} onChange={(e) => setCardInput(e.target.value)} className="mt-1 w-full hw-recessed rounded-xl px-3 py-2 tnum outline-none" />
                </label>
                <label className="block">
                  <span className="font-bold text-club-text">وجه نقد — تومان</span>
                  <input type="number" min={0} value={cashInput} onChange={(e) => setCashInput(e.target.value)} className="mt-1 w-full hw-recessed rounded-xl px-3 py-2 tnum outline-none" />
                </label>
                <label className="block">
                  <span className="font-bold text-club-text">توضیحات شیفت (اختیاری)</span>
                  <input type="text" value={notes} onChange={(e) => setNotes(e.target.value)} placeholder="مثلاً: تحویل به شیفت شب" className="mt-1 w-full hw-recessed rounded-xl px-3 py-2 outline-none" />
                </label>
                <button type="submit" disabled={submitting} className="hw-btn-primary w-full py-2.5 text-[12px]">
                  {submitting ? 'در حال محاسبه تراز...' : 'ثبت تحویل صندوق و محاسبه تراز'}
                </button>
              </form>
            )}
          </div>
        </div>
      )}
    </>
  );
};
