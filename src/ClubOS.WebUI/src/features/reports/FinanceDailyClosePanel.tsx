import React, { useEffect, useState } from 'react';
import { Wallet, RotateCcw, RefreshCw, CreditCard } from 'lucide-react';
import { apiGet, apiPost } from '@shared/api/client';
import { faNum } from '@shared/lib/persian';

interface MethodBreakdown {
  method: number;
  label: string;
  totalIrr: number;
  count: number;
}

interface DailyCloseDto {
  dateShamsi: string;
  grossReceiptsIrr: number;
  totalDiscountsIrr: number;
  totalTaxIrr: number;
  totalRefundsIrr: number;
  netCashFlowIrr: number;
  paymentCount: number;
  refundCount: number;
  splitBreakdown: MethodBreakdown[];
}

export const FinanceDailyClosePanel: React.FC = () => {
  const [report, setReport] = useState<DailyCloseDto | null>(null);
  const [shahriehToman, setShahriehToman] = useState(2000000);
  const [posSharePct, setPosSharePct] = useState(60);
  const [discountPct, setDiscountPct] = useState(0);
  const [taxPct, setTaxPct] = useState(0);
  const [refundSubId, setRefundSubId] = useState('');
  const [refundToman, setRefundToman] = useState(500000);
  const [refundReason, setRefundReason] = useState('انصراف عضو');
  const [statusMsg, setStatusMsg] = useState('');

  const loadClose = async () => {
    try {
      const data = await apiGet<DailyCloseDto>('/api/v1/finance/daily-close');
      setReport(data);
    } catch {
      // Offline preview fallback
    }
  };

  useEffect(() => {
    loadClose();
  }, []);

  const handleSplitPayment = async () => {
    const grossIrr = Math.max(0, shahriehToman) * 10;
    const discIrr = Math.round((grossIrr * discountPct) / 100);
    const taxable = Math.max(0, grossIrr - discIrr);
    const taxIrr = Math.round((taxable * taxPct) / 100);
    const netIrr = taxable + taxIrr;
    const posIrr = Math.round((netIrr * posSharePct) / 100);
    const cashIrr = Math.max(0, netIrr - posIrr);

    try {
      const res = await apiPost<{ succeeded: boolean; message: string; netTotalIrr: number }>('/api/v1/payments', {
        idempotencyKey: `ui-split-${Date.now()}`,
        shahriehIrr: grossIrr,
        discountPercent: discountPct,
        taxRatePercent: taxPct,
        splits: [
          { method: 'CardPos', amountIrr: posIrr },
          { method: 'Cash', amountIrr: cashIrr },
        ],
        notes: 'ثبت پرداخت ترکیبی از پنل گزارش مالی',
      });
      setStatusMsg(res.message || 'پرداخت ترکیبی ثبت شد.');
      await loadClose();
    } catch (e: any) {
      setStatusMsg(`خطا در ثبت پرداخت ترکیبی: ${e?.message || 'نامشخص'}`);
    }
  };

  const handleRefund = async () => {
    const subId = Number(refundSubId);
    if (!subId) {
      setStatusMsg('شناسه اشتراک را برای استرداد وارد کنید.');
      return;
    }
    try {
      const res = await apiPost<{ succeeded: boolean; message: string }>(`/api/v1/subscriptions/${subId}/refund`, {
        idempotencyKey: `ui-refund-${subId}-${Date.now()}`,
        refundAmountIrr: Math.max(0, refundToman) * 10,
        refundMethod: 'BankTransfer',
        reason: refundReason,
        deactivateSubscription: true,
      });
      setStatusMsg(res.message || 'استرداد با سند جبرانی ثبت شد.');
      await loadClose();
    } catch (e: any) {
      setStatusMsg(`خطا در استرداد: ${e?.message || 'نامشخص'}`);
    }
  };

  return (
    <div className="club-card p-6 flex flex-col gap-4">
      <div className="flex flex-wrap items-center justify-between gap-2">
        <div className="flex items-center gap-2">
          <Wallet className="w-4 h-4 text-emerald-500" />
          <h2 className="text-[15.5px] font-black">بستن صندوق روزانه، پرداخت ترکیبی (نقد/کارت‌خوان) و استرداد</h2>
        </div>
        <div className="flex items-center gap-2">
          {report && (
            <span className="px-3 py-1 rounded-full text-[11px] font-extrabold bg-emerald-500/10 text-emerald-600 tnum">
              تاریخ: {report.dateShamsi}
            </span>
          )}
          <button
            onClick={loadClose}
            className="p-1.5 rounded-lg bg-club-bg border border-club-border hover:border-club-primary/50"
            title="بروزرسانی گزارش صندوق"
          >
            <RefreshCw className="w-3.5 h-3.5 text-club-muted" />
          </button>
        </div>
      </div>

      {/* KPI Strip */}
      <div className="grid grid-cols-2 lg:grid-cols-4 gap-3 text-[12px] tnum">
        <div className="rounded-xl bg-club-bg/80 border border-club-border p-3">
          <div className="text-club-muted text-[11px]">دریافتی کل امروز</div>
          <div className="font-black text-[15px] text-emerald-600 mt-1">
            {faNum(Math.round((report?.grossReceiptsIrr ?? 0) / 10))} تومان
          </div>
        </div>
        <div className="rounded-xl bg-club-bg/80 border border-club-border p-3">
          <div className="text-club-muted text-[11px]">تخفیف / مالیات</div>
          <div className="font-black text-[14px] mt-1">
            {faNum(Math.round((report?.totalDiscountsIrr ?? 0) / 10))} / {faNum(Math.round((report?.totalTaxIrr ?? 0) / 10))}
          </div>
        </div>
        <div className="rounded-xl bg-club-bg/80 border border-club-border p-3">
          <div className="text-club-muted text-[11px]">استردادها ({faNum(report?.refundCount ?? 0)})</div>
          <div className="font-black text-[15px] text-rose-500 mt-1">
            {faNum(Math.round((report?.totalRefundsIrr ?? 0) / 10))} تومان
          </div>
        </div>
        <div className="rounded-xl bg-club-bg/80 border border-club-border p-3">
          <div className="text-club-muted text-[11px]">خالص گردش صندوق</div>
          <div className="font-black text-[15px] text-club-primary mt-1">
            {faNum(Math.round((report?.netCashFlowIrr ?? 0) / 10))} تومان
          </div>
        </div>
      </div>

      {report && report.splitBreakdown.length > 0 && (
        <div className="flex flex-wrap gap-2 text-[11.5px] tnum">
          {report.splitBreakdown.map((b) => (
            <span key={b.method} className="px-3 py-1 rounded-full bg-club-bg border border-club-border font-bold">
              {b.label}: {faNum(Math.round(b.totalIrr / 10))} تومان ({faNum(b.count)} تراکنش)
            </span>
          ))}
        </div>
      )}

      {/* Split Payment + Refund Forms */}
      <div className="grid grid-cols-1 lg:grid-cols-2 gap-3.5 text-[12px]">
        <div className="rounded-xl bg-club-bg/60 border border-club-border p-3.5 flex flex-col gap-2.5">
          <div className="flex items-center gap-1.5 font-extrabold">
            <CreditCard className="w-4 h-4 text-club-primary" />
            <span>ثبت سریع پرداخت ترکیبی (کارت‌خوان + نقدی)</span>
          </div>
          <div className="grid grid-cols-2 gap-2">
            <label className="flex flex-col gap-1">
              <span className="text-[10.5px] text-club-muted">شهریه (تومان)</span>
              <input
                type="number"
                value={shahriehToman}
                onChange={(e) => setShahriehToman(Number(e.target.value))}
                className="rounded-lg bg-club-surface border border-club-border px-2.5 py-1.5 tnum"
              />
            </label>
            <label className="flex flex-col gap-1">
              <span className="text-[10.5px] text-club-muted">سهم کارت‌خوان (٪)</span>
              <input
                type="number"
                min={0}
                max={100}
                value={posSharePct}
                onChange={(e) => setPosSharePct(Number(e.target.value))}
                className="rounded-lg bg-club-surface border border-club-border px-2.5 py-1.5 tnum"
              />
            </label>
            <label className="flex flex-col gap-1">
              <span className="text-[10.5px] text-club-muted">تخفیف (٪)</span>
              <input
                type="number"
                min={0}
                max={100}
                value={discountPct}
                onChange={(e) => setDiscountPct(Number(e.target.value))}
                className="rounded-lg bg-club-surface border border-club-border px-2.5 py-1.5 tnum"
              />
            </label>
            <label className="flex flex-col gap-1">
              <span className="text-[10.5px] text-club-muted">مالیات (٪)</span>
              <input
                type="number"
                min={0}
                max={100}
                value={taxPct}
                onChange={(e) => setTaxPct(Number(e.target.value))}
                className="rounded-lg bg-club-surface border border-club-border px-2.5 py-1.5 tnum"
              />
            </label>
          </div>
          <button onClick={handleSplitPayment} className="btn-soft-accent py-2 rounded-xl text-[12px]">
            ثبت در دفتر کل (کارت‌خوان {faNum(posSharePct)}٪ / نقدی {faNum(100 - posSharePct)}٪)
          </button>
        </div>

        <div className="rounded-xl bg-club-bg/60 border border-club-border p-3.5 flex flex-col gap-2.5">
          <div className="flex items-center gap-1.5 font-extrabold">
            <RotateCcw className="w-4 h-4 text-rose-500" />
            <span>استرداد ساختاریافته اشتراک (با سند جبرانی)</span>
          </div>
          <div className="grid grid-cols-2 gap-2">
            <input
              value={refundSubId}
              onChange={(e) => setRefundSubId(e.target.value)}
              placeholder="شناسه اشتراک (ID)"
              className="rounded-lg bg-club-surface border border-club-border px-2.5 py-1.5 tnum"
            />
            <input
              type="number"
              value={refundToman}
              onChange={(e) => setRefundToman(Number(e.target.value))}
              placeholder="مبلغ استرداد (تومان)"
              className="rounded-lg bg-club-surface border border-club-border px-2.5 py-1.5 tnum"
            />
          </div>
          <input
            value={refundReason}
            onChange={(e) => setRefundReason(e.target.value)}
            placeholder="علت استرداد"
            className="rounded-lg bg-club-surface border border-club-border px-2.5 py-1.5"
          />
          <button
            onClick={handleRefund}
            className="py-2 rounded-xl bg-rose-500/15 text-rose-500 border border-rose-500/30 font-extrabold text-[12px]"
          >
            ثبت استرداد و غیرفعال‌سازی اشتراک
          </button>
        </div>
      </div>

      {statusMsg && (
        <div className="rounded-xl bg-club-primary/10 border border-club-primary/30 px-3 py-2 text-[12px] font-bold text-club-primary">
          {statusMsg}
        </div>
      )}
    </div>
  );
};
