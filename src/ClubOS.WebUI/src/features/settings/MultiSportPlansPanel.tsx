import React, { useEffect, useState } from 'react';
import { Layers, CalendarClock, Plus } from 'lucide-react';
import { apiGet, apiPost } from '@shared/api/client';
import { faNum } from '@shared/lib/persian';

interface DisciplineItem {
  id: number;
  code: string;
  name: string;
}

interface PlanItem {
  id: number;
  title: string;
  durationDays: number;
  totalSessions: number;
  priceToman: number;
  weeklyLimit?: number | null;
  disciplines: { disciplineId: number; disciplineName: string; sessionLimit: number }[];
}

interface ScheduleItem {
  id: number;
  title: string;
  facilityId: string;
  dayOfWeek: number;
  startTime: string;
  endTime: string;
  capacity: number;
}

const FA_DAYS: Record<number, string> = {
  6: 'شنبه',
  0: 'یکشنبه',
  1: 'دوشنبه',
  2: 'سه‌شنبه',
  3: 'چهارشنبه',
  4: 'پنجشنبه',
  5: 'جمعه',
};

export const MultiSportPlansPanel: React.FC = () => {
  const [disciplines, setDisciplines] = useState<DisciplineItem[]>([]);
  const [plans, setPlans] = useState<PlanItem[]>([]);
  const [schedules, setSchedules] = useState<ScheduleItem[]>([]);
  const [planTitle, setPlanTitle] = useState('پکیج ترکیبی بدنسازی + کراس‌فیت');
  const [durationDays, setDurationDays] = useState(30);
  const [priceToman, setPriceToman] = useState(3200000);
  const [weeklyLimit, setWeeklyLimit] = useState(4);
  const [schedTitle, setSchedTitle] = useState('سانس صبح آقایان');
  const [schedDay, setSchedDay] = useState(6);
  const [schedStart, setSchedStart] = useState('08:00');
  const [schedEnd, setSchedEnd] = useState('11:00');
  const [msg, setMsg] = useState('');

  const load = async () => {
    try {
      const [dRes, pRes, sRes] = await Promise.all([
        apiGet<{ items: DisciplineItem[] }>('/api/v1/disciplines'),
        apiGet<{ items: PlanItem[] }>('/api/v1/plans'),
        apiGet<{ items: ScheduleItem[] }>('/api/v1/schedules'),
      ]);
      setDisciplines(dRes.items || []);
      setPlans(pRes.items || []);
      setSchedules(sRes.items || []);
    } catch {
      // Offline preview fallback
    }
  };

  useEffect(() => {
    load();
  }, []);

  const handleCreatePlan = async () => {
    try {
      const bundle = disciplines.slice(0, 2).map((d, idx) => ({
        disciplineId: d.id,
        sessionLimit: idx === 0 ? 12 : 4,
      }));
      await apiPost('/api/v1/plans', {
        title: planTitle,
        durationDays,
        priceIrr: priceToman * 10,
        weeklyLimit,
        minPaymentIrr: Math.round(priceToman * 5),
        disciplines: bundle,
      });
      setMsg('پکیج چندرشته‌ای جدید با موفقیت ثبت شد.');
      await load();
    } catch (e: any) {
      setMsg(`خطا در ایجاد پکیج: ${e?.message || 'نامشخص'}`);
    }
  };

  const handleCreateSchedule = async () => {
    try {
      await apiPost('/api/v1/schedules', {
        disciplineId: disciplines[0]?.id ?? null,
        facilityId: 'MAIN_HALL',
        title: schedTitle,
        dayOfWeek: schedDay,
        startTime: schedStart,
        endTime: schedEnd,
        capacity: 40,
      });
      setMsg('سانس هفتگی نرمال‌شده ثبت شد.');
      await load();
    } catch (e: any) {
      setMsg(`خطا در ثبت سانس: ${e?.message || 'نامشخص'}`);
    }
  };

  return (
    <div className="club-card p-4 flex flex-col gap-4">
      <div className="flex items-center gap-2 font-black text-[15px]">
        <Layers className="w-4 h-4 text-club-primary" />
        <span>پکیج‌های چندرشته‌ای و سانس‌بندی هفتگی (نرمال‌شده)</span>
      </div>

      <div className="grid grid-cols-1 lg:grid-cols-2 gap-3.5 text-[12px]">
        {/* Multi-Discipline Plan Creator */}
        <div className="rounded-xl bg-club-bg/60 border border-club-border p-3.5 flex flex-col gap-2.5">
          <div className="font-extrabold">تعریف پکیج چندرشته‌ای با سقف هفتگی</div>
          <input
            value={planTitle}
            onChange={(e) => setPlanTitle(e.target.value)}
            placeholder="عنوان پکیج"
            className="rounded-lg bg-club-surface border border-club-border px-2.5 py-1.5"
          />
          <div className="grid grid-cols-3 gap-2">
            <input
              type="number"
              value={durationDays}
              onChange={(e) => setDurationDays(Number(e.target.value))}
              placeholder="روز"
              className="rounded-lg bg-club-surface border border-club-border px-2.5 py-1.5 tnum"
            />
            <input
              type="number"
              value={priceToman}
              onChange={(e) => setPriceToman(Number(e.target.value))}
              placeholder="قیمت (تومان)"
              className="rounded-lg bg-club-surface border border-club-border px-2.5 py-1.5 tnum"
            />
            <input
              type="number"
              value={weeklyLimit}
              onChange={(e) => setWeeklyLimit(Number(e.target.value))}
              placeholder="سقف هفته"
              className="rounded-lg bg-club-surface border border-club-border px-2.5 py-1.5 tnum"
            />
          </div>
          <button onClick={handleCreatePlan} className="btn-soft-accent py-2 rounded-xl flex items-center justify-center gap-1.5">
            <Plus className="w-3.5 h-3.5" />
            <span>ایجاد پکیج چندرشته‌ای</span>
          </button>

          <div className="flex flex-col gap-1.5 mt-1 max-h-32 overflow-y-auto">
            {plans.map((p) => (
              <div key={p.id} className="rounded-lg bg-club-surface/70 border border-club-border px-2.5 py-1.5 flex items-center justify-between">
                <span className="font-bold">{p.title}</span>
                <span className="text-[11px] text-club-muted tnum">
                  {faNum(p.totalSessions)} جلسه • {faNum(p.priceToman)} ت
                  {p.weeklyLimit ? ` • سقف ${faNum(p.weeklyLimit)}/هفته` : ''}
                </span>
              </div>
            ))}
          </div>
        </div>

        {/* Weekly Seance Schedules */}
        <div className="rounded-xl bg-club-bg/60 border border-club-border p-3.5 flex flex-col gap-2.5">
          <div className="flex items-center gap-1.5 font-extrabold">
            <CalendarClock className="w-4 h-4 text-club-secondary" />
            <span>سانس‌های هفتگی سالن</span>
          </div>
          <div className="grid grid-cols-2 gap-2">
            <input
              value={schedTitle}
              onChange={(e) => setSchedTitle(e.target.value)}
              placeholder="عنوان سانس"
              className="rounded-lg bg-club-surface border border-club-border px-2.5 py-1.5"
            />
            <select
              value={schedDay}
              onChange={(e) => setSchedDay(Number(e.target.value))}
              className="rounded-lg bg-club-surface border border-club-border px-2.5 py-1.5 font-bold"
            >
              {Object.entries(FA_DAYS).map(([k, v]) => (
                <option key={k} value={Number(k)}>
                  {v}
                </option>
              ))}
            </select>
            <input
              value={schedStart}
              onChange={(e) => setSchedStart(e.target.value)}
              placeholder="08:00"
              className="rounded-lg bg-club-surface border border-club-border px-2.5 py-1.5 font-mono"
            />
            <input
              value={schedEnd}
              onChange={(e) => setSchedEnd(e.target.value)}
              placeholder="11:00"
              className="rounded-lg bg-club-surface border border-club-border px-2.5 py-1.5 font-mono"
            />
          </div>
          <button onClick={handleCreateSchedule} className="btn-soft-accent py-2 rounded-xl flex items-center justify-center gap-1.5">
            <Plus className="w-3.5 h-3.5" />
            <span>افزودن سانس هفتگی</span>
          </button>

          <div className="flex flex-col gap-1.5 mt-1 max-h-32 overflow-y-auto">
            {schedules.map((s) => (
              <div key={s.id} className="rounded-lg bg-club-surface/70 border border-club-border px-2.5 py-1.5 flex items-center justify-between">
                <span className="font-bold">{s.title} ({FA_DAYS[s.dayOfWeek] || s.dayOfWeek})</span>
                <span className="text-[11px] font-mono text-club-muted">{s.startTime} - {s.endTime}</span>
              </div>
            ))}
          </div>
        </div>
      </div>

      {msg && (
        <div className="rounded-xl bg-club-primary/10 border border-club-primary/30 px-3 py-2 text-[12px] font-bold text-club-primary">
          {msg}
        </div>
      )}
    </div>
  );
};
