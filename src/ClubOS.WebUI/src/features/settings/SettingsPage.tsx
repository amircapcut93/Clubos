import { MultiSportPlansPanel } from './MultiSportPlansPanel';
import React, { useState } from 'react';
import { Check, RefreshCw, DownloadCloud, GitBranch, ExternalLink, AlertCircle, CheckCircle2 } from 'lucide-react';
import { SKINS } from '@shared/types/clubos';
import { apiGet, apiPost } from '@shared/api/client';
import { faNum } from '@shared/lib/persian';

interface Props {
  activeSkin: string;
  onSelectSkin: (key: string) => void;
}

interface UpdateCheckState {
  ok: boolean;
  hasUpdate: boolean;
  repoUrl: string;
  branch: string;
  currentShort: string;
  latestShort: string;
  latestMessage: string;
  latestDate: string;
  isGitRepo: boolean;
  canAutoApply: boolean;
  message: string;
  aheadBy?: number;
}

export const SettingsPage: React.FC<Props> = ({ activeSkin, onSelectSkin }) => {
  const [checking, setChecking] = useState(false);
  const [updating, setUpdating] = useState(false);
  const [updateInfo, setUpdateInfo] = useState<UpdateCheckState | null>(null);
  const [feedback, setFeedback] = useState<{ kind: 'ok' | 'warn' | 'err'; text: string; details?: string } | null>(null);

  const handleCheckUpdate = async () => {
    setChecking(true);
    setFeedback(null);
    try {
      const res = await apiGet<UpdateCheckState>('/api/update/check');
      setUpdateInfo(res);
      setFeedback({
        kind: res.hasUpdate ? 'warn' : res.ok ? 'ok' : 'err',
        text: res.message,
      });
    } catch (err) {
      setFeedback({
        kind: 'err',
        text: 'ارتباط با سرویس بروزرسانی برقرار نشد. مطمئن شوید نسخه دسکتاپ آخرین کد را دارد.',
        details: err instanceof Error ? err.message : undefined,
      });
    } finally {
      setChecking(false);
    }
  };

  const handleApplyUpdate = async () => {
    setUpdating(true);
    setFeedback(null);
    try {
      const res = await apiPost<{
        ok: boolean;
        updated: boolean;
        needsReload: boolean;
        needsRestart: boolean;
        message: string;
        details?: string;
      }>('/api/update/apply', {});

      setFeedback({
        kind: res.ok ? 'ok' : 'err',
        text: res.message,
        details: res.details || undefined,
      });

      if (res.ok && res.updated) {
        if (res.needsReload) {
          setTimeout(() => window.location.reload(), 1600);
        } else {
          await handleCheckUpdate();
        }
      }
    } catch (err) {
      setFeedback({
        kind: 'err',
        text: 'بروزرسانی با خطا متوقف شد.',
        details: err instanceof Error ? err.message : undefined,
      });
    } finally {
      setUpdating(false);
    }
  };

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

      {/* GitHub 1-Click Auto-Update Panel */}
      <div className="club-card p-4 flex flex-col gap-3.5">
        <div className="flex flex-wrap items-center justify-between gap-3">
          <div className="flex items-center gap-2.5">
            <div className="w-10 h-10 rounded-xl bg-club-secondary/15 text-club-secondary flex items-center justify-center shrink-0">
              <GitBranch className="w-5 h-5" />
            </div>
            <div>
              <h2 className="text-[15px] font-black">بروزرسانی خودکار از گیت‌هاب</h2>
              <a
                href="https://github.com/amircapcut93/Clubos"
                target="_blank"
                rel="noreferrer"
                className="text-[11.5px] text-club-muted hover:text-club-primary inline-flex items-center gap-1 font-mono mt-0.5"
              >
                github.com/amircapcut93/Clubos (main)
                <ExternalLink className="w-3 h-3" />
              </a>
            </div>
          </div>

          <div className="flex items-center gap-2">
            <button
              type="button"
              onClick={handleCheckUpdate}
              disabled={checking || updating}
              className="px-3.5 py-2 rounded-xl border border-club-border bg-club-bg hover:border-club-primary text-[12.5px] font-extrabold inline-flex items-center gap-2 transition-colors disabled:opacity-50"
            >
              <RefreshCw className={`w-4 h-4 ${checking ? 'animate-spin' : ''}`} />
              {checking ? 'در حال بررسی...' : 'بررسی بروزرسانی'}
            </button>

            {updateInfo?.hasUpdate && (
              <button
                type="button"
                onClick={handleApplyUpdate}
                disabled={updating || !updateInfo.canAutoApply}
                className="btn-coral-solid px-4 py-2 text-[12.5px] inline-flex items-center gap-2 disabled:opacity-50"
              >
                <DownloadCloud className={`w-4 h-4 ${updating ? 'animate-bounce' : ''}`} />
                {updating ? 'در حال بروزرسانی...' : 'بروزرسانی با یک کلیک'}
              </button>
            )}
          </div>
        </div>

        {updateInfo && (
          <div className="grid grid-cols-1 sm:grid-cols-3 gap-2.5 text-[12px]">
            <div className="rounded-xl border border-club-border bg-club-bg/60 p-3">
              <div className="text-club-muted text-[11px]">نسخه فعلی نصب‌شده</div>
              <div className="font-mono font-black text-[13.5px] mt-1">{updateInfo.currentShort || 'نامشخص'}</div>
            </div>
            <div className="rounded-xl border border-club-border bg-club-bg/60 p-3">
              <div className="text-club-muted text-[11px]">آخرین نسخه روی گیت‌هاب</div>
              <div className="font-mono font-black text-[13.5px] mt-1 text-club-primary">
                {updateInfo.latestShort || '—'}
                {updateInfo.aheadBy ? ` (${faNum(updateInfo.aheadBy)} تغییر جدید)` : ''}
              </div>
            </div>
            <div className="rounded-xl border border-club-border bg-club-bg/60 p-3">
              <div className="text-club-muted text-[11px]">آخرین کامیت</div>
              <div className="font-bold text-[12px] mt-1 truncate" title={updateInfo.latestMessage}>
                {updateInfo.latestMessage || '—'}
              </div>
            </div>
          </div>
        )}

        {feedback && (
          <div
            className={`rounded-xl border px-3.5 py-2.5 text-[12px] flex items-start gap-2.5 ${
              feedback.kind === 'ok'
                ? 'border-emerald-500/35 bg-emerald-500/10 text-emerald-500'
                : feedback.kind === 'warn'
                ? 'border-amber-500/40 bg-amber-500/10 text-amber-500'
                : 'border-rose-500/40 bg-rose-500/10 text-rose-500'
            }`}
          >
            {feedback.kind === 'ok' ? (
              <CheckCircle2 className="w-4 h-4 shrink-0 mt-0.5" />
            ) : (
              <AlertCircle className="w-4 h-4 shrink-0 mt-0.5" />
            )}
            <div className="flex-1">
              <div className="font-extrabold">{feedback.text}</div>
              {feedback.details && (
                <pre className="mt-1.5 text-[10.5px] font-mono opacity-80 whitespace-pre-wrap dir-ltr text-left">
                  {feedback.details}
                </pre>
              )}
            </div>
          </div>
        )}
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
      <MultiSportPlansPanel />
    </div>
  );
};
