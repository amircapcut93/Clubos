import React, { useEffect, useState } from 'react';
import {
  CloudUpload,
  ShieldCheck,
  CheckCircle2,
  FileArchive,
  HardDrive,
  Database,
  Play,
} from 'lucide-react';
import type { BootstrapData } from '../types/clubos';
import { apiPost, callMcpTool, faNum } from '../api/client';
import { BornaRealtimeSyncPanel } from '../components/BornaRealtimeSyncPanel';
import { cn } from '../utils/cn';

interface Props {
  data: BootstrapData;
  onCreateBackup: () => Promise<void>;
  onMigrationComplete?: () => Promise<void>;
}

interface BackupPolicyInfo {
  autoBackupEnabled?: boolean;
  autoBackupHour?: number;
  primaryDirectory?: string;
  secondaryMirrorDirectory?: string;
  retentionCount?: number;
}

interface BornaMigrationResponse {
  ok: boolean;
  isDryRun: boolean;
  membersProcessed: number;
  subscriptionsProcessed: number;
  attendancesProcessed: number;
  lockersProcessed: number;
  paymentsProcessed: number;
  warnings: string[];
  message: string;
}

export const MigrationPage: React.FC<Props> = ({ data, onCreateBackup, onMigrationComplete }) => {
  const [creating, setCreating] = useState(false);
  const [policy, setPolicy] = useState<BackupPolicyInfo | null>(null);
  const [sourceName, setSourceName] = useState('club_compat160');
  const [syncActiveLockers, setSyncActiveLockers] = useState(false);
  const [migrating, setMigrating] = useState(false);
  const [migResult, setMigResult] = useState<BornaMigrationResponse | null>(null);

  useEffect(() => {
    callMcpTool<BackupPolicyInfo>('clubos_list_backups').then((res) => {
      if (res) setPolicy(res);
    });
  }, [data.backups.length]);

  const handleCreate = async () => {
    if (creating) return;
    setCreating(true);
    try {
      await onCreateBackup();
    } finally {
      setCreating(false);
    }
  };

  const runBornaImport = async (dryRun: boolean) => {
    if (migrating) return;
    setMigrating(true);
    setMigResult(null);
    try {
      const res = await apiPost<BornaMigrationResponse>('/api/migration/import-borna', {
        source: sourceName.trim() || 'club_compat160',
        dryRun,
        syncActiveLockers,
      });
      setMigResult(res);
      if (res.ok && !dryRun && onMigrationComplete) {
        await onMigrationComplete();
      }
    } catch (e: any) {
      setMigResult({
        ok: false,
        isDryRun: dryRun,
        membersProcessed: 0,
        subscriptionsProcessed: 0,
        attendancesProcessed: 0,
        lockersProcessed: 0,
        paymentsProcessed: 0,
        warnings: [],
        message: e?.message || 'خطا در اجرای مهاجرت برنا',
      });
    } finally {
      setMigrating(false);
    }
  };

  return (
    <div className="flex flex-col gap-4 max-w-[1800px] mx-auto">
      {/* Header */}
      <div className="flex flex-wrap items-center justify-between gap-3">
        <div>
          <h1 className="text-[19px] font-black tracking-tight flex items-center gap-2">
            <HardDrive className="w-5 h-5 text-club-primary" />
            <span>پشتیبان‌گیری تاییدشده و انتقال داده از برنا</span>
          </h1>
          <p className="text-[11.5px] text-club-muted mt-0.5">
            مهاجرت پاک اعضا، اثرانگشت‌ها، شهریه، تردد و کمدها از برنا + بکاپ اتمیک SQL با CHECKSUM و SHA-256
          </p>
        </div>

        <button
          type="button"
          disabled={creating}
          onClick={handleCreate}
          className="hw-btn-primary h-10 px-4 text-[12.5px] inline-flex items-center gap-2"
        >
          <CloudUpload className="w-4 h-4" />
          <span>{creating ? 'در حال ساخت و تایید...' : 'ایجاد بکاپ فوری تاییدشده'}</span>
        </button>
      </div>

      {/* Real-Time Incremental Read-Only Borna Sync Panel */}
      <BornaRealtimeSyncPanel onSynced={onMigrationComplete} />

      {/* Borna Legacy Migration Panel */}
      <div className="hw-panel p-5 flex flex-col gap-3.5">
        <div className="flex flex-wrap items-center justify-between gap-3">
          <div className="flex items-center gap-3">
            <div className="w-10 h-10 rounded-xl bg-club-primary/15 border border-club-primary/30 text-club-primary flex items-center justify-center shrink-0">
              <Database className="w-5 h-5" />
            </div>
            <div>
              <h2 className="text-[15px] font-black">موتور انتقال اطلاعات از نرم‌افزار قدیمی برنا</h2>
              <p className="text-[11.5px] text-club-muted mt-0.5">
                انتقال امن اعضا، قالب‌های ۴۹۸ بایتی اثرانگشت، اشتراک‌ها، پرداختی‌ها، ترددها و وضعیت کمدها (فقط از نمونه ایزوله)
              </p>
            </div>
          </div>
        </div>

        <div className="flex flex-wrap items-center gap-2.5">
          <input
            dir="ltr"
            value={sourceName}
            onChange={(e) => setSourceName(e.target.value)}
            placeholder="club_compat160 یا مسیر فایل .bak"
            className="hw-recessed flex-1 min-w-[240px] h-10 px-3 rounded-xl font-mono text-[12.5px] text-left outline-none"
          />
          <button
            type="button"
            disabled={migrating}
            onClick={() => runBornaImport(true)}
            className="hw-btn-ghost h-10 px-4 text-[12px] inline-flex items-center gap-1.5"
          >
            <Play className="w-3.5 h-3.5 text-sky-400" />
            <span>{migrating ? 'در حال بررسی...' : 'تست آزمایشی (Dry-Run)'}</span>
          </button>
          <button
            type="button"
            disabled={migrating}
            onClick={() => runBornaImport(false)}
            className="hw-btn-primary h-10 px-4 text-[12px] inline-flex items-center gap-1.5"
          >
            <Database className="w-3.5 h-3.5" />
            <span>{migrating ? 'در حال انتقال...' : 'ورود کامل اطلاعات از برنا'}</span>
          </button>
        </div>

        <label className="inline-flex items-center gap-2 text-[12px] font-bold text-club-muted cursor-pointer select-none">
          <input
            type="checkbox"
            checked={syncActiveLockers}
            onChange={(e) => setSyncActiveLockers(e.target.checked)}
            className="w-4 h-4 accent-emerald-500 rounded"
          />
          <span>همگام‌سازی کمدهای اشغال/باز ثبت‌شده در جدول برنا (برای جابه‌جایی هم‌زمان در روز جاری)</span>
        </label>

        {migResult && (
          <div
            className={cn(
              'rounded-xl border p-3.5 flex flex-col gap-2 text-[12px]',
              migResult.ok
                ? 'bg-emerald-500/10 border-emerald-500/35 text-emerald-300'
                : 'bg-rose-500/10 border-rose-500/35 text-rose-300'
            )}
          >
            <div className="font-extrabold">{migResult.message}</div>
            {migResult.ok && (
              <div className="grid grid-cols-2 sm:grid-cols-5 gap-2 text-center tnum">
                <div className="rounded-lg bg-black/30 p-2">
                  <div className="text-[10.5px] text-club-muted">اعضا</div>
                  <div className="font-black text-[15px]">{faNum(migResult.membersProcessed)}</div>
                </div>
                <div className="rounded-lg bg-black/30 p-2">
                  <div className="text-[10.5px] text-club-muted">اشتراک‌ها</div>
                  <div className="font-black text-[15px]">{faNum(migResult.subscriptionsProcessed)}</div>
                </div>
                <div className="rounded-lg bg-black/30 p-2">
                  <div className="text-[10.5px] text-club-muted">ترددها</div>
                  <div className="font-black text-[15px]">{faNum(migResult.attendancesProcessed)}</div>
                </div>
                <div className="rounded-lg bg-black/30 p-2">
                  <div className="text-[10.5px] text-club-muted">پرداختی‌ها</div>
                  <div className="font-black text-[15px]">{faNum(migResult.paymentsProcessed)}</div>
                </div>
                <div className="rounded-lg bg-black/30 p-2">
                  <div className="text-[10.5px] text-club-muted">کمدها</div>
                  <div className="font-black text-[15px]">{faNum(migResult.lockersProcessed)}</div>
                </div>
              </div>
            )}
          </div>
        )}
      </div>

      {/* 3-Stage Cryptographic Verification Pipeline */}
      <div className="grid grid-cols-1 md:grid-cols-3 gap-3">
        <div className="hw-panel p-4 flex items-center gap-3">
          <div className="w-9 h-9 rounded-xl bg-emerald-500/15 border border-emerald-500/30 text-emerald-400 flex items-center justify-center shrink-0">
            <CheckCircle2 className="w-4 h-4" />
          </div>
          <div>
            <div className="text-[12.5px] font-black font-mono" dir="ltr">
              1. WITH CHECKSUM
            </div>
            <div className="text-[11px] text-club-muted mt-0.5">کنترل سلامت صفحات حین بکاپ</div>
          </div>
        </div>

        <div className="hw-panel p-4 flex items-center gap-3">
          <div className="w-9 h-9 rounded-xl bg-sky-500/15 border border-sky-500/30 text-sky-400 flex items-center justify-center shrink-0">
            <ShieldCheck className="w-4 h-4" />
          </div>
          <div>
            <div className="text-[12.5px] font-black font-mono" dir="ltr">
              2. RESTORE VERIFYONLY
            </div>
            <div className="text-[11px] text-club-muted mt-0.5">تست خوانش و قابلیت بازیابی کامل</div>
          </div>
        </div>

        <div className="hw-panel p-4 flex items-center gap-3">
          <div className="w-9 h-9 rounded-xl bg-amber-500/15 border border-amber-500/30 text-amber-400 flex items-center justify-center shrink-0">
            <FileArchive className="w-4 h-4" />
          </div>
          <div>
            <div className="text-[12.5px] font-black font-mono" dir="ltr">
              3. SHA-256 + MIRROR
            </div>
            <div className="text-[11px] text-club-muted mt-0.5 tnum">
              نگهداری {faNum(policy?.retentionCount ?? 14)} نسخه + کپی مسیر دوم
            </div>
          </div>
        </div>
      </div>

      {/* Verified Backups List */}
      <div className="hw-panel overflow-hidden">
        {data.backups.length === 0 ? (
          <div className="p-10 text-center flex flex-col items-center gap-3">
            <div className="text-[13px] font-bold text-club-muted">
              هنوز فایل بکاپ در پوشه پشتیبان ثبت نشده است. برای ایجاد اولین بکاپ تاییدشده دکمه بالا را بزنید.
            </div>
          </div>
        ) : (
          <div className="overflow-x-auto">
            <table className="w-full text-[12px]">
              <thead className="bg-club-recessed border-b border-club-border text-club-muted text-[11px]">
                <tr>
                  <th className="py-3 px-4 text-right font-extrabold">نام فایل پشتیبان (.bak)</th>
                  <th className="py-3 px-4 text-center font-extrabold">تاریخ و ساعت شمسی</th>
                  <th className="py-3 px-4 text-center font-extrabold">حجم فایل</th>
                  <th className="py-3 px-4 text-center font-extrabold">امضای SHA-256</th>
                  <th className="py-3 px-4 text-center font-extrabold">تگ‌های تایید سلامت</th>
                </tr>
              </thead>
              <tbody className="divide-y divide-club-border/70">
                {data.backups.map((b) => (
                  <tr key={b.fileName} className="hover:bg-club-surface2/50">
                    <td className="py-3 px-4 text-right font-mono font-bold text-[12px]">
                      <span dir="ltr" className="inline-block">
                        {b.fileName}
                      </span>
                    </td>
                    <td className="py-3 px-4 text-center tnum font-bold">
                      {faNum(b.createdShamsi)}
                    </td>
                    <td className="py-3 px-4 text-center tnum">{faNum(b.sizeMb)} مگابایت</td>
                    <td className="py-3 px-4 text-center font-mono text-[11.5px] text-club-muted">
                      {b.sha256}
                    </td>
                    <td className="py-3 px-4 text-center">
                      <div className="inline-flex items-center gap-1.5 flex-wrap justify-center">
                        <span className="px-2 py-0.5 rounded bg-emerald-500/15 border border-emerald-500/35 text-emerald-400 text-[10px] font-mono font-bold">
                          CHECKSUM
                        </span>
                        <span className="px-2 py-0.5 rounded bg-sky-500/15 border border-sky-500/35 text-sky-400 text-[10px] font-mono font-bold">
                          VERIFYONLY
                        </span>
                        <span className="px-2 py-0.5 rounded bg-amber-500/15 border border-amber-500/35 text-amber-400 text-[10px] font-mono font-bold">
                          SHA-256
                        </span>
                      </div>
                    </td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
        )}
      </div>
    </div>
  );
};
