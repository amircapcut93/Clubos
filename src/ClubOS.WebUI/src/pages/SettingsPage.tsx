import React, { useEffect, useState } from 'react';
import { MultiSportPlansPanel } from '../components/MultiSportPlansPanel';
import {
  Check,
  RefreshCw,
  DownloadCloud,
  GitBranch,
  ExternalLink,
  AlertCircle,
  CheckCircle2,
  Palette,
  SlidersHorizontal,
  Cpu,
  RotateCcw,
  Dices,
  Download,
  Copy,
  Sparkles,
  ShieldCheck,
} from 'lucide-react';
import { SKINS } from '../types/clubos';
import { apiGet, apiPost, faNum } from '../api/client';
import { useThemePack } from '../themes/ThemePackContext';
import { cn } from '../utils/cn';
import {
  type ThemeTweaks,
  DEFAULT_THEME_TWEAKS,
  INSPECTED_COLOR_TOKENS,
  CONTRAST_PAIRS,
  applyThemeTweaks,
  loadThemeTweaks,
  buildCustomCssExport,
  readCssVar,
  computeContrastRatio,
} from '../utils/themeTweaks';
import { HardwareAutoConnectPanel } from '../components/HardwareAutoConnectPanel';
import { BeepPatternPreview } from '../components/BeepPatternPreview';
import { BuzzerFrameComparator } from '../components/BuzzerFrameComparator';

export type SettingsTabKey = 'appearance' | 'hardware';

interface Props {
  activeSkin: string;
  lockerSize: 'compact' | 'standard' | 'large';
  activeTab?: SettingsTabKey;
  onChangeTab?: (tab: SettingsTabKey) => void;
  onSelectSkin: (key: string) => void;
  onChangeDensity: (compact: boolean) => void;
  onTestBoardRelay: (lockerNum: number) => Promise<void> | void;
  onNotify?: (msg: string) => void;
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

export const SettingsPage: React.FC<Props> = ({
  activeSkin,
  lockerSize,
  activeTab: controlledTab,
  onChangeTab,
  onSelectSkin,
  onChangeDensity,
  onTestBoardRelay,
  onNotify,
}) => {
  const { activePack, packs, setThemePack } = useThemePack();
  const [localTab, setLocalTab] = useState<SettingsTabKey>('appearance');
  const activeTab = controlledTab ?? localTab;
  const setTab = (t: SettingsTabKey) => {
    setLocalTab(t);
    onChangeTab?.(t);
  };
  const [checking, setChecking] = useState(false);
  const [updating, setUpdating] = useState(false);
  const [updateInfo, setUpdateInfo] = useState<UpdateCheckState | null>(null);
  const [feedback, setFeedback] = useState<{
    kind: 'ok' | 'warn' | 'err';
    text: string;
    details?: string;
  } | null>(null);
  const [tweaks, setTweaks] = useState<ThemeTweaks>(() => loadThemeTweaks());
  const [tokenValues, setTokenValues] = useState<Record<string, string>>({});

  useEffect(() => {
    const id = requestAnimationFrame(() => {
      const next: Record<string, string> = {};
      for (const tok of INSPECTED_COLOR_TOKENS) {
        next[tok] = readCssVar(tok);
      }
      setTokenValues(next);
    });
    return () => cancelAnimationFrame(id);
  }, [activeSkin, tweaks]);

  const updateTweaks = (patch: Partial<ThemeTweaks>) => {
    const next = { ...tweaks, ...patch };
    setTweaks(next);
    applyThemeTweaks(next, true);
    if (patch.density !== undefined) {
      onChangeDensity(patch.density === '0.82');
    }
  };

  const resetTweaks = () => {
    const def = { ...DEFAULT_THEME_TWEAKS };
    setTweaks(def);
    applyThemeTweaks(def, true);
    onChangeDensity(false);
    onNotify?.('تنظیمات ظاهری به حالت پیش‌فرض v5 بازنشانی شد.');
  };

  const randomizeTweaks = () => {
    const randomSkin = SKINS[Math.floor(Math.random() * SKINS.length)];
    const next: ThemeTweaks = {
      radius: 8 + Math.round(Math.random() * 14),
      glow: Number((0.4 + Math.random() * 1.4).toFixed(1)),
      font: Number((0.95 + Math.random() * 0.14).toFixed(2)),
      grid: Number((Math.random() * 0.9).toFixed(2)),
      density: Math.random() < 0.5 ? '1' : '0.82',
      grain: Math.random() < 0.85,
      ambient: Math.random() < 0.85,
      led: true,
      motion: true,
    };
    setTweaks(next);
    applyThemeTweaks(next, true);
    onSelectSkin(randomSkin.key);
    onChangeDensity(next.density === '0.82');
  };

  const copyTextSafe = async (txt: string, notice: string) => {
    try {
      if (navigator.clipboard?.writeText) {
        await navigator.clipboard.writeText(txt);
        onNotify?.(notice);
        return;
      }
    } catch {
      // Fallback below
    }
    const ta = document.createElement('textarea');
    ta.value = txt;
    ta.style.position = 'fixed';
    ta.style.opacity = '0';
    document.body.appendChild(ta);
    ta.select();
    document.execCommand('copy');
    ta.remove();
    onNotify?.(notice);
  };

  const exportCustomCssFile = () => {
    const css = buildCustomCssExport(tweaks, activeSkin);
    const blob = new Blob([css], { type: 'text/css;charset=utf-8' });
    const url = URL.createObjectURL(blob);
    const a = document.createElement('a');
    a.href = url;
    a.download = 'custom.css';
    a.click();
    setTimeout(() => URL.revokeObjectURL(url), 800);
    onNotify?.('فایل custom.css دانلود شد (قابل جایگزینی در custom/custom.css).');
  };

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
        text: 'ارتباط با سرویس بروزرسانی گیت‌هاب برقرار نشد.',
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
    <div className="flex flex-col gap-4 max-w-[1800px] mx-auto">
      {/* Settings Section Sub-Navigation */}
      <div className="hw-panel p-2.5 flex flex-wrap items-center justify-between gap-3">
        <div className="flex flex-wrap items-center gap-1.5">
          <button
            type="button"
            data-settings-tab="hardware"
            onClick={() => setTab('hardware')}
            className={cn(
              'h-9 px-4 rounded-xl text-[12.5px] font-black inline-flex items-center gap-2 transition-all border',
              activeTab === 'hardware'
                ? 'hw-btn-primary border-transparent'
                : 'bg-club-recessed border-club-border text-club-text hover:border-club-borderStrong'
            )}
          >
            <Cpu className="w-4 h-4" />
            <span>اتصال خودکار و عیب‌یابی سخت‌افزار</span>
          </button>

          <button
            type="button"
            data-settings-tab="appearance"
            onClick={() => setTab('appearance')}
            className={cn(
              'h-9 px-4 rounded-xl text-[12.5px] font-black inline-flex items-center gap-2 transition-all border',
              activeTab === 'appearance'
                ? 'bg-club-text text-club-surface border-club-text shadow-sm'
                : 'bg-club-recessed border-club-border text-club-text hover:border-club-borderStrong'
            )}
          >
            <Palette className="w-4 h-4" />
            <span>پوسته‌ها، برندینگ و بروزرسانی گیت‌هاب</span>
          </button>
        </div>

        <div className="text-[11px] font-bold text-club-muted px-2">
          {activeTab === 'hardware'
            ? 'راه‌اندازی خودکار بردهای .۲۰۱–.۲۰۶، ترمینال‌های .۱۰۱/.۱۰۲، فایروال و Dual-NIC'
            : 'تنظیمات ظاهری میز پذیرش و آپدیت یک‌کلیکه'}
        </div>
      </div>

      {activeTab === 'hardware' ? (
        <div className="flex flex-col gap-4">
          <HardwareAutoConnectPanel onTestBoardRelay={onTestBoardRelay} onNotify={onNotify} />
          <BeepPatternPreview />
          <BuzzerFrameComparator onNotify={onNotify} />
        </div>
      ) : (
        <>
      {/* Brand Identity Header */}
      <div className="hw-panel p-5 flex flex-wrap items-center justify-between gap-4">
        <div className="flex items-center gap-4">
          <div className="w-14 h-14 rounded-2xl bg-[#0b0d12] border border-white/15 flex items-center justify-center shrink-0">
            <img src="branding/alpha-logo.svg" alt="ALPHA" className="w-9 h-9 object-contain" />
          </div>
          <div>
            <div className="flex items-center gap-2.5">
              <h1 className="text-[20px] font-black tracking-tight">ALPHA FITNESS GYM</h1>
              <span className="px-2.5 py-0.5 rounded-full text-[11px] font-extrabold bg-club-primary/15 text-club-primary border border-club-primary/30">
                برند رسمی فعال
              </span>
            </div>
            <div className="text-[12px] text-club-muted mt-1 flex items-center gap-2">
              <span>سامانه هوشمند پذیرش، کمدهای وای‌فای و گزارش‌های باشگاهی</span>
              <span>•</span>
              <span className="font-mono font-bold text-club-primary" dir="ltr">
                @alpha_gymmmm
              </span>
            </div>
          </div>
        </div>

        {/* Locker Grid Density Setting */}
        <div className="flex items-center gap-2">
          <SlidersHorizontal className="w-4 h-4 text-club-muted" />
          <span className="text-[12px] font-bold text-club-muted">تراکم پیش‌فرض کمدها:</span>
          <div className="hw-recessed p-1 rounded-xl flex items-center gap-1">
            <button
              type="button"
              onClick={() => onChangeDensity(false)}
              className={cn(
                'px-3 py-1 rounded-lg text-[11.5px] font-extrabold transition-colors',
                lockerSize !== 'compact'
                  ? 'bg-club-text text-club-surface'
                  : 'text-club-muted hover:text-club-text'
              )}
            >
              استاندارد (۷ ستون)
            </button>
            <button
              type="button"
              onClick={() => onChangeDensity(true)}
              className={cn(
                'px-3 py-1 rounded-lg text-[11.5px] font-extrabold transition-colors',
                lockerSize === 'compact'
                  ? 'bg-club-text text-club-surface'
                  : 'text-club-muted hover:text-club-text'
              )}
            >
              فشرده (۸ ستون)
            </button>
          </div>
        </div>
      </div>

      {/* Modular Theme & Layout Packs Selector (src/themes/<name>/) */}
      <div className="hw-panel p-5 flex flex-col gap-4" data-theme-packs-section>
        <div className="flex flex-wrap items-center justify-between gap-2">
          <div>
            <h2 className="text-[15px] font-black flex items-center gap-2">
              <Sparkles className="w-4 h-4 text-club-primary" />
              <span>بسته‌های چیدمان و پوسته ماژولار (Theme Packs)</span>
            </h2>
            <p className="text-[11px] text-club-muted mt-0.5">
              هر بسته از <code dir="ltr" className="font-mono text-club-primary">src/themes/&lt;name&gt;/</code> بارگذاری می‌شود؛ بدون دست‌زدن به API و منطق برنامه
            </p>
          </div>
          <span dir="ltr" className="px-3 py-1 rounded-full text-[11px] font-mono font-bold bg-club-recessed border border-club-border text-club-primary">
            {activePack.id}
          </span>
        </div>

        <div className="grid grid-cols-1 md:grid-cols-3 gap-3.5">
          {packs.map((pack) => {
            const selected = activePack.id === pack.id;
            return (
              <button
                key={pack.id}
                type="button"
                data-theme-pack-option={pack.id}
                onClick={() => {
                  const next = setThemePack(pack.id);
                  onSelectSkin(next.defaultSkinKey);
                  onNotify?.(`بسته طراحی «${next.name}» فعال شد.`);
                }}
                className={cn(
                  'p-4 rounded-2xl border text-right flex flex-col gap-2.5 transition-all',
                  selected
                    ? 'border-club-primary bg-club-primary/10 ring-1 ring-club-primary'
                    : 'border-club-border bg-club-recessed hover:border-club-borderStrong'
                )}
              >
                <div className="flex items-center justify-between gap-2">
                  <span className="font-black text-[13px] truncate">{pack.name}</span>
                  {selected ? (
                    <Check className="w-4 h-4 text-club-primary shrink-0" />
                  ) : (
                    <span className="text-[10px] font-bold px-2 py-0.5 rounded-full bg-club-surface2 text-club-muted shrink-0">
                      {pack.tagline}
                    </span>
                  )}
                </div>
                <div
                  className="h-8 rounded-xl p-1.5 flex items-center gap-1.5 border border-white/10"
                  style={{ background: pack.previewSwatches.bg }}
                >
                  <span className="w-6 h-full rounded-md border border-white/10" style={{ background: pack.previewSwatches.surface }} />
                  <span className="w-6 h-full rounded-md" style={{ background: pack.previewSwatches.primary }} />
                  <span className="w-6 h-full rounded-md" style={{ background: pack.previewSwatches.secondary }} />
                </div>
                <div className="text-[11px] text-club-muted leading-relaxed">{pack.description}</div>
              </button>
            );
          })}
        </div>
      </div>

      {/* 6 Curated AAA Skins Studio Switcher (v5) */}
      <div className="hw-panel p-5 flex flex-col gap-4">
        <div className="flex flex-wrap items-center justify-between gap-2">
          <div className="flex items-center gap-2">
            <Palette className="w-4 h-4 text-club-primary" />
            <h2 className="text-[15px] font-black">پوسته‌های دست‌چین ClubOS v5 (۶ پوسته تیره و روشن)</h2>
          </div>
          <span className="px-3 py-1 rounded-full text-[11px] font-mono font-bold bg-club-recessed border border-club-border text-club-primary">
            {activeSkin}
          </span>
        </div>

        <div className="grid grid-cols-1 sm:grid-cols-2 lg:grid-cols-3 gap-3.5">
          {SKINS.map((sk) => {
            const selected = activeSkin === sk.key;
            return (
              <button
                key={sk.key}
                type="button"
                data-skin-option={sk.key}
                onClick={() => onSelectSkin(sk.key)}
                className={cn(
                  'p-4 rounded-2xl border text-right flex flex-col gap-3 transition-all',
                  selected
                    ? 'border-club-primary bg-club-primary/10 ring-1 ring-club-primary'
                    : 'border-club-border bg-club-recessed hover:border-club-borderStrong'
                )}
              >
                <div className="flex items-center justify-between gap-2">
                  <span className="font-black text-[13px] truncate">{sk.name}</span>
                  {selected ? (
                    <Check className="w-4 h-4 text-club-primary shrink-0" />
                  ) : (
                    <span className="text-[10px] font-bold px-2 py-0.5 rounded-full bg-club-surface2 text-club-muted shrink-0">
                      {sk.tag}
                    </span>
                  )}
                </div>

                {/* Live Swatch + Anodized Preview */}
                <div
                  className="h-10 rounded-xl p-2 flex items-center justify-between border border-white/10"
                  style={{ background: sk.bg }}
                >
                  <div className="flex items-center gap-1.5 h-full">
                    <span className="w-6 h-full rounded-md border border-white/10" style={{ background: sk.surf }} />
                    <span className="w-6 h-full rounded-md" style={{ background: sk.pri }} />
                    <span className="w-6 h-full rounded-md" style={{ background: sk.sec }} />
                  </div>
                  <div className="flex items-center gap-1">
                    <span className="w-3 h-5 rounded-[4px] bg-[#114b3c] border border-[#269e7b]" />
                    <span className="w-3 h-5 rounded-[4px] bg-[#631729] border border-[#e14968]" />
                    <span className="w-3 h-5 rounded-[4px] bg-[#5c3d0e] border border-[#d99b26]" />
                  </div>
                </div>

                <div className="text-[11px] text-club-muted leading-relaxed">{sk.desc}</div>
              </button>
            );
          })}
        </div>
      </div>

      {/* ClubOS v5 Live Theme & Contrast Lab */}
      <div className="hw-panel p-5 flex flex-col gap-5" data-v5-theme-lab>
        <div className="flex flex-wrap items-center justify-between gap-3">
          <div className="flex items-center gap-2.5">
            <div className="w-9 h-9 rounded-xl bg-club-primary/15 border border-club-primary/35 text-club-primary flex items-center justify-center shrink-0">
              <Sparkles className="w-4 h-4" />
            </div>
            <div>
              <h2 className="text-[15px] font-black">مرکز فنی و تنظیمات زنده پوسته (ClubOS v5)</h2>
              <p className="text-[11px] text-club-muted mt-0.5">
                تغییرات لحظه‌ای روی متغیرهای CSS کل نرم‌افزار + سنجش زنده کنتراست WCAG + خروجی custom.css
              </p>
            </div>
          </div>

          <div className="flex flex-wrap items-center gap-2">
            <button
              type="button"
              onClick={resetTweaks}
              className="hw-btn-ghost h-8 px-3 text-[11.5px] inline-flex items-center gap-1.5"
            >
              <RotateCcw className="w-3.5 h-3.5" />
              <span>بازنشانی</span>
            </button>
            <button
              type="button"
              onClick={randomizeTweaks}
              className="hw-btn-ink h-8 px-3 text-[11.5px] inline-flex items-center gap-1.5"
            >
              <Dices className="w-3.5 h-3.5" />
              <span>تصادفی</span>
            </button>
            <button
              type="button"
              onClick={() => copyTextSafe(buildCustomCssExport(tweaks, activeSkin), 'CSS تنظیمات زنده کپی شد.')}
              className="hw-btn-ghost h-8 px-3 text-[11.5px] inline-flex items-center gap-1.5"
            >
              <Copy className="w-3.5 h-3.5" />
              <span>کپی CSS</span>
            </button>
            <button
              type="button"
              onClick={exportCustomCssFile}
              className="hw-btn-primary h-8 px-3.5 text-[11.5px] inline-flex items-center gap-1.5"
            >
              <Download className="w-3.5 h-3.5" />
              <span>دریافت custom.css</span>
            </button>
          </div>
        </div>

        <div className="grid grid-cols-1 lg:grid-cols-12 gap-4 items-start">
          {/* Left column: Sliders & FX Toggles */}
          <div className="lg:col-span-5 v4-panel-soft p-4 flex flex-col gap-3.5">
            <div>
              <div className="flex justify-between text-[11.5px] font-bold mb-1.5">
                <span>شعاع گوشه پنل‌ها</span>
                <span className="text-club-primary tnum">{faNum(tweaks.radius)}px</span>
              </div>
              <input
                type="range"
                min={6}
                max={24}
                step={1}
                value={tweaks.radius}
                onChange={(e) => updateTweaks({ radius: Number(e.target.value) })}
                className="w-full accent-emerald-400 cursor-pointer"
              />
            </div>

            <div>
              <div className="flex justify-between text-[11.5px] font-bold mb-1.5">
                <span>شدت گلو و نور LED</span>
                <span className="text-club-primary tnum">{faNum(tweaks.glow.toFixed(1))}×</span>
              </div>
              <input
                type="range"
                min={0}
                max={2}
                step={0.1}
                value={tweaks.glow}
                onChange={(e) => updateTweaks({ glow: Number(e.target.value) })}
                className="w-full accent-emerald-400 cursor-pointer"
              />
            </div>

            <div>
              <div className="flex justify-between text-[11.5px] font-bold mb-1.5">
                <span>مقیاس کلی فونت</span>
                <span className="text-club-primary tnum">{faNum(Math.round(tweaks.font * 100))}٪</span>
              </div>
              <input
                type="range"
                min={0.9}
                max={1.15}
                step={0.01}
                value={tweaks.font}
                onChange={(e) => updateTweaks({ font: Number(e.target.value) })}
                className="w-full accent-emerald-400 cursor-pointer"
              />
            </div>

            <div>
              <div className="flex justify-between text-[11.5px] font-bold mb-1.5">
                <span>شفافیت شبکه پس‌زمینه</span>
                <span className="text-club-primary tnum">{faNum(Math.round(tweaks.grid * 100))}٪</span>
              </div>
              <input
                type="range"
                min={0}
                max={1}
                step={0.05}
                value={tweaks.grid}
                onChange={(e) => updateTweaks({ grid: Number(e.target.value) })}
                className="w-full accent-emerald-400 cursor-pointer"
              />
            </div>

            <div className="pt-1 border-t border-club-border grid grid-cols-2 gap-2 text-[11.5px] font-bold">
              {(
                [
                  ['grain', 'گرین سینمایی'],
                  ['ambient', 'اورورا و شبکه پس‌زمینه'],
                  ['led', 'گلو چراغ‌های LED'],
                  ['motion', 'انیمیشن‌های نرم'],
                ] as const
              ).map(([k, label]) => (
                <label
                  key={k}
                  className="flex items-center justify-between gap-2 p-2 rounded-xl bg-club-recessed border border-club-border cursor-pointer"
                >
                  <span className="truncate">{label}</span>
                  <input
                    type="checkbox"
                    checked={tweaks[k]}
                    onChange={(e) => updateTweaks({ [k]: e.target.checked })}
                    className="accent-emerald-400 w-4 h-4 shrink-0"
                  />
                </label>
              ))}
            </div>
          </div>

          {/* Right column: WCAG Contrast Matrix & Live Tokens */}
          <div className="lg:col-span-7 flex flex-col gap-3.5">
            <div className="v4-panel-soft p-4">
              <div className="flex items-center gap-2 text-[12.5px] font-black mb-3">
                <ShieldCheck className="w-4 h-4 text-club-ok" />
                <span>سنجش زنده کنتراست خوانایی (WCAG) روی پوسته فعال</span>
              </div>
              <div className="grid grid-cols-1 sm:grid-cols-2 lg:grid-cols-3 gap-2.5">
                {CONTRAST_PAIRS.map((p) => {
                  const fg = tokenValues[p.fg] || '#f1f5f9';
                  const bg = tokenValues[p.bg] || '#121821';
                  const ratioVal = computeContrastRatio(fg, bg);
                  const badge =
                    ratioVal >= 4.5
                      ? { txt: 'AA ✓', cls: 'bg-emerald-500/15 text-club-ok border-emerald-500/30' }
                      : ratioVal >= 3
                      ? { txt: 'AA Large', cls: 'bg-amber-500/15 text-club-warning border-amber-500/30' }
                      : { txt: 'کم', cls: 'bg-rose-500/15 text-club-danger border-rose-500/30' };
                  return (
                    <div key={p.label} className="p-2.5 rounded-xl bg-club-recessed border border-club-border flex flex-col gap-2">
                      <div className="flex items-center gap-1.5 text-[11px] font-bold">
                        <span className="w-4 h-4 rounded border border-club-border shrink-0" style={{ background: fg }} />
                        <span className="w-4 h-4 rounded border border-club-border shrink-0" style={{ background: bg }} />
                        <span className="truncate">{p.label}</span>
                      </div>
                      <div className="flex items-center justify-between">
                        <span className="text-[14px] font-black tnum">{faNum(ratioVal.toFixed(2))}</span>
                        <span className={cn('px-2 py-0.5 rounded-full text-[10px] font-extrabold border', badge.cls)}>
                          {badge.txt}
                        </span>
                      </div>
                    </div>
                  );
                })}
              </div>
            </div>

            <div className="v4-panel-soft p-4">
              <div className="text-[12px] font-black text-club-muted mb-2.5">
                توکن‌های رنگ پوسته فعال (کلیک = کپی مقدار CSS)
              </div>
              <div className="grid grid-cols-2 sm:grid-cols-4 md:grid-cols-5 gap-2">
                {INSPECTED_COLOR_TOKENS.map((tok) => {
                  const val = tokenValues[tok] || '—';
                  return (
                    <button
                      key={tok}
                      type="button"
                      onClick={() => copyTextSafe(val, `مقدار ${tok} کپی شد: ${val}`)}
                      className="p-2 rounded-xl bg-club-recessed border border-club-border hover:border-club-primary/50 text-right transition-colors"
                    >
                      <span
                        className="block h-6 rounded-md border border-club-border mb-1.5"
                        style={{ background: `var(${tok})` }}
                      />
                      <span dir="ltr" className="block text-[9.5px] font-mono font-bold truncate">
                        {tok}
                      </span>
                      <span dir="ltr" className="block text-[9px] font-mono text-club-muted truncate">
                        {val}
                      </span>
                    </button>
                  );
                })}
              </div>
            </div>
          </div>
        </div>
      </div>

      {/* GitHub 1-Click Auto-Updater */}
      <div className="hw-panel p-5 flex flex-col gap-3.5">
        <div className="flex flex-wrap items-center justify-between gap-3">
          <div className="flex items-center gap-3">
            <div className="w-10 h-10 rounded-xl bg-sky-500/15 border border-sky-500/30 text-sky-400 flex items-center justify-center shrink-0">
              <GitBranch className="w-5 h-5" />
            </div>
            <div>
              <h2 className="text-[15px] font-black">بروزرسانی یک‌کلیکه از گیت‌هاب</h2>
              <a
                href="https://github.com/amircapcut93/Clubos"
                target="_blank"
                rel="noreferrer"
                dir="ltr"
                className="text-[11.5px] text-club-muted hover:text-club-primary inline-flex items-center gap-1 font-mono mt-0.5"
              >
                amircapcut93/Clubos (main)
                <ExternalLink className="w-3 h-3" />
              </a>
            </div>
          </div>

          <div className="flex items-center gap-2">
            <button
              type="button"
              onClick={handleCheckUpdate}
              disabled={checking || updating}
              className="hw-btn-ghost h-9 px-3.5 text-[12px] inline-flex items-center gap-2 disabled:opacity-50"
            >
              <RefreshCw className={cn('w-3.5 h-3.5', checking && 'animate-spin')} />
              <span>{checking ? 'در حال بررسی...' : 'بررسی نسخه جدید'}</span>
            </button>

            {updateInfo?.hasUpdate && (
              <button
                type="button"
                onClick={handleApplyUpdate}
                disabled={updating || !updateInfo.canAutoApply}
                className="hw-btn-primary h-9 px-4 text-[12px] inline-flex items-center gap-2 disabled:opacity-50"
              >
                <DownloadCloud className={cn('w-4 h-4', updating && 'animate-bounce')} />
                <span>{updating ? 'در حال اعمال...' : 'بروزرسانی یک‌کلیکه'}</span>
              </button>
            )}
          </div>
        </div>

        {updateInfo && (
          <div className="grid grid-cols-1 sm:grid-cols-3 gap-2.5 text-[12px]">
            <div className="rounded-xl hw-recessed p-3">
              <div className="text-club-muted text-[11px]">نسخه نصب‌شده فعلی</div>
              <div className="font-mono font-black text-[13.5px] mt-1" dir="ltr">
                {updateInfo.currentShort || 'نامشخص'}
              </div>
            </div>
            <div className="rounded-xl hw-recessed p-3">
              <div className="text-club-muted text-[11px]">آخرین نسخه گیت‌هاب</div>
              <div className="font-mono font-black text-[13.5px] mt-1 text-club-primary" dir="ltr">
                {updateInfo.latestShort || '—'}
                {updateInfo.aheadBy ? ` (+${faNum(updateInfo.aheadBy)})` : ''}
              </div>
            </div>
            <div className="rounded-xl hw-recessed p-3">
              <div className="text-club-muted text-[11px]">پیام آخرین کامیت</div>
              <div className="font-bold text-[12px] mt-1 truncate" title={updateInfo.latestMessage}>
                {updateInfo.latestMessage || '—'}
              </div>
            </div>
          </div>
        )}

        {feedback && (
          <div
            className={cn(
              'rounded-xl border px-3.5 py-2.5 text-[12px] flex items-start gap-2.5',
              feedback.kind === 'ok'
                ? 'border-emerald-500/35 bg-emerald-500/10 text-emerald-400'
                : feedback.kind === 'warn'
                ? 'border-amber-500/40 bg-amber-500/10 text-amber-400'
                : 'border-rose-500/40 bg-rose-500/10 text-rose-400'
            )}
          >
            {feedback.kind === 'ok' ? (
              <CheckCircle2 className="w-4 h-4 shrink-0 mt-0.5" />
            ) : (
              <AlertCircle className="w-4 h-4 shrink-0 mt-0.5" />
            )}
            <div className="flex-1">
              <div className="font-extrabold">{feedback.text}</div>
              {feedback.details && (
                <pre
                  dir="ltr"
                  className="mt-1.5 text-[10.5px] font-mono opacity-85 whitespace-pre-wrap text-left"
                >
                  {feedback.details}
                </pre>
              )}
            </div>
          </div>
        )}
      </div>
        </>
      )}

      {/* پنل پلن‌های چندرشته‌ای و سانس‌بندی (PR #1) */}
      <MultiSportPlansPanel />
    </div>
  );
};
