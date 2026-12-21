import React, { useEffect, useState } from 'react';
import { Cpu, Fingerprint, Monitor, Unlock, RefreshCw } from 'lucide-react';
import { apiGet, apiPost } from '@shared/api/client';
import { faNum } from '@shared/lib/persian';

interface DeviceItem {
  id: number;
  name: string;
  kind: string;
  protocol: string;
  address: string;
  isOnline: boolean;
  lastPingMs?: number | null;
}

interface LockerZoneItem {
  id: number;
  code: string;
  name: string;
  startNumber: number;
  endNumber: number;
}

interface SyncJobItem {
  id: number;
  deviceId: number;
  action: number;
  status: number;
  resultMessage?: string | null;
}

const SYNC_ACTION_LABELS: Record<number, string> = {
  1: 'ثبت کاربر (Enroll)',
  2: 'ارسال کاربر (Push)',
  3: 'حذف کاربر (Remove)',
  4: 'پاک‌سازی کاربران منقضی',
  5: 'کپی بین دستگاه‌ها',
};

const SYNC_STATUS_LABELS: Record<number, string> = {
  1: 'در صف',
  2: 'در حال اجرا',
  3: 'موفق',
  4: 'خطا',
};

export const BridgeBiometricsPanel: React.FC = () => {
  const [devices, setDevices] = useState<DeviceItem[]>([]);
  const [zones, setZones] = useState<LockerZoneItem[]>([]);
  const [jobs, setJobs] = useState<SyncJobItem[]>([]);
  const [wsEndpoint, setWsEndpoint] = useState('/ws/bridge/events');
  const [selectedDeviceId, setSelectedDeviceId] = useState<number>(1);
  const [syncAction, setSyncAction] = useState<string>('PushUser');
  const [lcdMemberName, setLcdMemberName] = useState('عضو نمونه');
  const [lcdRemaining, setLcdRemaining] = useState(8);
  const [lcdLocker, setLcdLocker] = useState(14);
  const [notice, setNotice] = useState<string>('');
  const [busy, setBusy] = useState(false);

  const loadAll = async () => {
    try {
      const [devRes, zoneRes] = await Promise.all([
        apiGet<{ wsEndpoint: string; items: DeviceItem[] }>('/api/v1/devices'),
        apiGet<{ items: LockerZoneItem[] }>('/api/v1/lockers/zones'),
      ]);
      setWsEndpoint(devRes.wsEndpoint || '/ws/bridge/events');
      setDevices(devRes.items || []);
      setZones(zoneRes.items || []);
      const firstId = devRes.items?.[0]?.id ?? 1;
      setSelectedDeviceId((prev) => prev || firstId);
      const jobRes = await apiGet<{ items: SyncJobItem[] }>(`/api/v1/devices/${firstId}/sync-jobs`);
      setJobs(jobRes.items || []);
    } catch {
      // Offline preview mode
    }
  };

  useEffect(() => {
    loadAll();
  }, []);

  const handleReleaseAll = async () => {
    setBusy(true);
    try {
      const res = await apiPost<{ releasedCount: number; message: string }>('/api/v1/lockers/release-all', {});
      setNotice(res.message || `${faNum(res.releasedCount)} کمد آزاد شد.`);
    } catch (e: any) {
      setNotice(`خطا در آزادسازی دسته‌جمعی: ${e?.message || 'نامشخص'}`);
    } finally {
      setBusy(false);
    }
  };

  const handleSync = async () => {
    setBusy(true);
    try {
      await apiPost(`/api/v1/devices/${selectedDeviceId}/sync-users`, { action: syncAction });
      setNotice(`عملیات همگام‌سازی (${syncAction}) در صف پل سخت‌افزاری قرار گرفت.`);
      const jobRes = await apiGet<{ items: SyncJobItem[] }>(`/api/v1/devices/${selectedDeviceId}/sync-jobs`);
      setJobs(jobRes.items || []);
    } catch (e: any) {
      setNotice(`خطا در ثبت صف همگام‌سازی: ${e?.message || 'نامشخص'}`);
    } finally {
      setBusy(false);
    }
  };

  const handleSendLcd = async () => {
    setBusy(true);
    try {
      await apiPost(`/api/v1/devices/${selectedDeviceId}/lcd-display`, {
        memberName: lcdMemberName,
        remainingSessions: lcdRemaining,
        lockerNumber: lcdLocker,
      });
      setNotice(`پیام نمایشگر LCD/LED (باقی‌مانده: ${faNum(lcdRemaining)} جلسه | کمد ${faNum(lcdLocker)}) ارسال شد.`);
    } catch (e: any) {
      setNotice(`خطا در ارسال به نمایشگر LCD: ${e?.message || 'نامشخص'}`);
    } finally {
      setBusy(false);
    }
  };

  return (
    <div className="grid grid-cols-1 lg:grid-cols-12 gap-3.5">
      {/* Bridge Status + Locker Zones + Release All */}
      <div className="lg:col-span-6 club-card p-4 flex flex-col gap-3">
        <div className="flex items-center justify-between">
          <div className="flex items-center gap-2 font-black text-[14px]">
            <Cpu className="w-4 h-4 text-club-primary" />
            <span>پل سخت‌افزاری محلی (Bridge) و زون‌های کمد هوشمند</span>
          </div>
          <button
            onClick={loadAll}
            className="p-1.5 rounded-lg bg-club-bg border border-club-border hover:border-club-primary/50"
            title="بروزرسانی"
          >
            <RefreshCw className="w-3.5 h-3.5 text-club-muted" />
          </button>
        </div>

        <div className="rounded-xl bg-club-bg/70 border border-club-border p-3 text-[11.5px] flex flex-col gap-1">
          <div className="flex items-center justify-between">
            <span className="text-club-muted">آدرس WebSocket پل:</span>
            <span className="font-mono font-bold text-club-primary dir-ltr">{wsEndpoint}</span>
          </div>
          <div className="flex items-center justify-between">
            <span className="text-club-muted">گارد ضد هنگ ESP8266:</span>
            <span className="font-bold tnum">Timeout ۱۵۰۰ms • Debounce ۱۵۰۰ms • Gap ۶۰ms</span>
          </div>
        </div>

        <div className="grid grid-cols-1 sm:grid-cols-2 gap-2">
          {zones.map((z) => (
            <div key={z.id} className="rounded-xl bg-club-bg/60 border border-club-border p-2.5 text-[12px]">
              <div className="font-extrabold">{z.name}</div>
              <div className="text-[11px] text-club-muted tnum mt-0.5">
                کمد {faNum(z.startNumber)} تا {faNum(z.endNumber)} ({z.code})
              </div>
            </div>
          ))}
        </div>

        <button
          disabled={busy}
          onClick={handleReleaseAll}
          className="btn-soft-accent py-2 rounded-xl text-[12px] flex items-center justify-center gap-2"
        >
          <Unlock className="w-4 h-4" />
          <span>آزادسازی دسته‌جمعی کمدهای اشغال‌شده (پایان روز)</span>
        </button>
      </div>

      {/* Biometric Sync Jobs + LCD Display */}
      <div className="lg:col-span-6 club-card p-4 flex flex-col gap-3">
        <div className="flex items-center gap-2 font-black text-[14px]">
          <Fingerprint className="w-4 h-4 text-club-secondary" />
          <span>همگام‌سازی بیومتریک (ZKTeco / Suprema / RFID) و نمایشگر LCD</span>
        </div>

        <div className="grid grid-cols-1 sm:grid-cols-2 gap-2 text-[12px]">
          <select
            value={selectedDeviceId}
            onChange={(e) => setSelectedDeviceId(Number(e.target.value))}
            className="rounded-xl bg-club-bg border border-club-border px-3 py-2 font-bold"
          >
            {devices.length === 0 ? (
              <option value={1}>ترمینال ورودی (#1)</option>
            ) : (
              devices.map((d) => (
                <option key={d.id} value={d.id}>
                  {d.name} ({d.isOnline ? 'آنلاین' : 'آفلاین'})
                </option>
              ))
            )}
          </select>

          <select
            value={syncAction}
            onChange={(e) => setSyncAction(e.target.value)}
            className="rounded-xl bg-club-bg border border-club-border px-3 py-2 font-bold"
          >
            <option value="PushUser">ارسال کاربران به دستگاه (Push)</option>
            <option value="Enroll">شروع ثبت اثرانگشت/چهره (Enroll)</option>
            <option value="RemoveUser">حذف کاربر از دستگاه</option>
            <option value="CleanOrphanUsers">پاک‌سازی کاربران منقضی</option>
            <option value="CopyUserBetweenDevices">کپی بین دستگاه‌ها</option>
          </select>
        </div>

        <button
          disabled={busy}
          onClick={handleSync}
          className="btn-soft-accent py-2 rounded-xl text-[12px]"
        >
          ثبت صف همگام‌سازی در پل سخت‌افزاری
        </button>

        {/* LCD Back-Channel Test */}
        <div className="rounded-xl bg-club-bg/70 border border-club-border p-3 flex flex-col gap-2">
          <div className="flex items-center gap-1.5 text-[12px] font-extrabold">
            <Monitor className="w-3.5 h-3.5 text-club-primary" />
            <span>ارسال نمایشگر LCD / LED جلسات باقی‌مانده</span>
          </div>
          <div className="grid grid-cols-3 gap-2 text-[11.5px]">
            <input
              value={lcdMemberName}
              onChange={(e) => setLcdMemberName(e.target.value)}
              placeholder="نام عضو"
              className="rounded-lg bg-club-surface border border-club-border px-2.5 py-1.5"
            />
            <input
              type="number"
              value={lcdRemaining}
              onChange={(e) => setLcdRemaining(Number(e.target.value))}
              placeholder="جلسات"
              className="rounded-lg bg-club-surface border border-club-border px-2.5 py-1.5 tnum"
            />
            <input
              type="number"
              value={lcdLocker}
              onChange={(e) => setLcdLocker(Number(e.target.value))}
              placeholder="شماره کمد"
              className="rounded-lg bg-club-surface border border-club-border px-2.5 py-1.5 tnum"
            />
          </div>
          <button
            disabled={busy}
            onClick={handleSendLcd}
            className="py-1.5 rounded-lg bg-club-primary/15 text-club-primary border border-club-primary/30 text-[11.5px] font-extrabold"
          >
            ارسال پیام به LCD
          </button>
        </div>

        {jobs.length > 0 && (
          <div className="text-[11px] flex flex-col gap-1 max-h-24 overflow-y-auto">
            {jobs.slice(0, 4).map((j) => (
              <div key={j.id} className="flex items-center justify-between rounded-lg bg-club-bg/50 px-2.5 py-1 border border-club-border">
                <span className="font-bold">#{faNum(j.id)} — {SYNC_ACTION_LABELS[j.action] || j.action}</span>
                <span className="text-club-primary font-extrabold">{SYNC_STATUS_LABELS[j.status] || j.status}</span>
              </div>
            ))}
          </div>
        )}

        {notice && (
          <div className="rounded-xl bg-club-primary/10 border border-club-primary/30 px-3 py-2 text-[11.5px] font-bold text-club-primary">
            {notice}
          </div>
        )}
      </div>
    </div>
  );
};
