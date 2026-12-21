import React from 'react';
import { CloudUpload, ShieldCheck } from 'lucide-react';
import type { BootstrapData } from '@shared/types/clubos';
import { faNum } from '@shared/lib/persian';

interface Props {
  data: BootstrapData;
  onCreateBackup: () => void;
}

export const MigrationPage: React.FC<Props> = ({ data, onCreateBackup }) => {
  return (
    <div className="flex flex-col gap-4">
      <div className="flex flex-wrap items-center justify-between gap-3">
        <div>
          <h1 className="text-[19px] font-black">پشتیبان‌گیری هوشمند و تایید سلامت .bak</h1>
          <p className="text-[12px] text-club-muted mt-0.5">بکاپ خودکار با امضای SHA-256، کپی در مسیر دوم و تایید VERIFYONLY</p>
        </div>
        <button onClick={onCreateBackup} className="btn-primary-solid flex items-center gap-1.5 px-4 py-2 rounded-xl text-[12.5px]">
          <CloudUpload className="w-4 h-4" />
          <span>تهیه بکاپ فوری + تایید سلامت</span>
        </button>
      </div>

      <div className="club-card overflow-hidden">
        <table className="w-full text-[12.5px]">
          <thead className="bg-club-bg/60 border-b border-club-border text-club-muted text-[11.5px]">
            <tr>
              <th className="py-3 px-4 text-right">نام فایل پشتیبان</th>
              <th className="py-3 px-4 text-center">تاریخ و ساعت شمسی</th>
              <th className="py-3 px-4 text-center">حجم</th>
              <th className="py-3 px-4 text-center">امضای SHA-256</th>
              <th className="py-3 px-4 text-center">تست سلامت</th>
            </tr>
          </thead>
          <tbody className="divide-y divide-club-border/60">
            {data.backups.map((b) => (
              <tr key={b.fileName} className="hover:bg-club-surface2/40">
                <td className="py-3 px-4 font-mono text-[12px]">{b.fileName}</td>
                <td className="py-3 px-4 text-center tnum">{faNum(b.createdShamsi)}</td>
                <td className="py-3 px-4 text-center tnum">{faNum(b.sizeMb)} مگابایت</td>
                <td className="py-3 px-4 text-center font-mono text-[11.5px] text-club-muted">{b.sha256}</td>
                <td className="py-3 px-4 text-center">
                  <span className="inline-flex items-center gap-1 px-2.5 py-1 rounded-full text-[11px] font-bold bg-club-primary/15 text-club-primary border border-club-primary/35">
                    <ShieldCheck className="w-3.5 h-3.5" />
                    <span>تایید سلامت (VERIFYONLY)</span>
                  </span>
                </td>
              </tr>
            ))}
          </tbody>
        </table>
      </div>
    </div>
  );
};
