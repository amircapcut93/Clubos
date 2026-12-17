import React, { useEffect, useState } from 'react';
import { CloudUpload, ShieldCheck, CheckCircle2, FileArchive, HardDrive } from 'lucide-react';
import type { BootstrapData } from '../types/clubos';
import { callMcpTool, faNum } from '../api/client';

interface Props {
  data: BootstrapData;
  onCreateBackup: () => Promise<void>;
}

interface BackupPolicyInfo {
  autoBackupEnabled?: boolean;
  autoBackupHour?: number;
  primaryDirectory?: string;
  secondaryMirrorDirectory?: string;
  retentionCount?: number;
}

export const MigrationPage: React.FC<Props> = ({ data, onCreateBackup }) => {
  const [creating, setCreating] = useState(false);
  const [policy, setPolicy] = useState<BackupPolicyInfo | null>(null);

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

  return (
    <div className="flex flex-col gap-4 max-w-[1800px] mx-auto">
      {/* Header */}
      <div className="flex flex-wrap items-center justify-between gap-3">
        <div>
          <h1 className="text-[19px] font-black tracking-tight flex items-center gap-2">
            <HardDrive className="w-5 h-5 text-club-primary" />
            <span>پشتیبان‌گیری تاییدشده و بازیابی (.bak)</span>
          </h1>
          <p className="text-[11.5px] text-club-muted mt-0.5">
            بکاپ‌گیری اتمیک SQL با CHECKSUM، تست سلامت RESTORE VERIFYONLY، هش SHA-256 و کپی آینه‌ای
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
                      <span dir="ltr" className="inline-block">{b.fileName}</span>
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
