import React from 'react';
import { Check } from 'lucide-react';
import { SKINS } from '../types/clubos';

interface Props {
  activeSkin: string;
  onSelectSkin: (key: string) => void;
}

export const SettingsPage: React.FC<Props> = ({ activeSkin, onSelectSkin }) => {
  return (
    <div className="flex flex-col gap-4">
      <div className="club-card p-5 bg-gradient-to-l from-club-primary/10 to-transparent flex items-center justify-between gap-4">
        <div className="flex items-center gap-4">
          <div className="w-16 h-16 rounded-2xl bg-club-bg border border-club-border flex items-center justify-center">
            <img src="branding/alpha-logo.svg" alt="ALPHA" className="w-11 h-11" />
          </div>
          <div>
            <div className="flex items-center gap-2">
              <h1 className="text-[20px] font-black">ALPHA FITNESS GYM</h1>
              <span className="px-2.5 py-0.5 rounded-full text-[11px] font-bold bg-club-primary/15 text-club-primary">برند رسمی فعال</span>
            </div>
            <div className="text-[12.5px] text-club-muted mt-1">
              باشگاه بدنسازی آلفا • سامانه هوشمند مدیریت اعضا و کمدها • @alpha_gymmmm
            </div>
          </div>
        </div>
      </div>

      <div className="club-card p-4 flex flex-col gap-3">
        <div className="flex items-center justify-between">
          <h2 className="text-[15px] font-black">پوسته‌های ظاهری قابل تعویض (۵ پوسته آماده)</h2>
          <span className="px-3 py-1 rounded-full text-[11.5px] font-bold bg-club-secondary/15 text-club-secondary font-mono">
            {activeSkin}
          </span>
        </div>

        <div className="grid grid-cols-1 sm:grid-cols-2 lg:grid-cols-4 gap-3">
          {SKINS.map((sk) => {
            const selected = activeSkin === sk.key;
            return (
              <button
                key={sk.key}
                onClick={() => onSelectSkin(sk.key)}
                className={`p-3.5 rounded-xl border text-right flex flex-col gap-2.5 transition-all ${
                  selected ? 'border-club-primary bg-club-primary/10 ring-1 ring-club-primary' : 'border-club-border bg-club-bg/60 hover:border-club-primary/50'
                }`}
              >
                <div className="flex items-center justify-between">
                  <span className="font-bold text-[12.5px]">{sk.name}</span>
                  {selected && <Check className="w-4 h-4 text-club-primary shrink-0" />}
                </div>
                <div className="h-7 rounded-lg p-1.5 flex items-center gap-1.5 border border-white/10" style={{ background: sk.bg }}>
                  <span className="w-5 h-full rounded" style={{ background: sk.surf }} />
                  <span className="w-5 h-full rounded" style={{ background: sk.pri }} />
                  <span className="w-5 h-full rounded" style={{ background: sk.sec }} />
                  <span className="mr-auto text-[10px] px-1.5 rounded bg-black/30 text-white/90">{sk.dark ? 'تیره' : 'روشن'}</span>
                </div>
                <div className="text-[11px] text-club-muted leading-snug">{sk.desc}</div>
              </button>
            );
          })}
        </div>
      </div>
    </div>
  );
};
