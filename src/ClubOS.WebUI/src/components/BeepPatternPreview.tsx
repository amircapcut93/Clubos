import React, { useCallback, useEffect, useRef, useState } from 'react';
import {
  AlertTriangle,
  CheckCircle2,
  DoorOpen,
  Play,
  ShieldX,
  Square,
  Volume2,
} from 'lucide-react';
import { faNum } from '../api/client';
import { cn } from '../utils/cn';

/**
 * پیش‌نمایش الگوهای صدای بوق دستگاه روی همین رایانه (Web Audio).
 * هیچ فرمانی به ترمینال‌ها یا بردهای باشگاه ارسال نمی‌شود؛ فقط راهنمای شنیداری
 * برای تطبیق الگوی طراحی‌شده با صدای واقعی دستگاه است.
 */

interface BeepSegment {
  freq: number;
  ms: number;
  gapMs: number;
}

type PatternId = 'entry-ok' | 'warning' | 'blocked' | 'locker';
type PatternTone = 'emerald' | 'amber' | 'rose' | 'violet';

interface BeepPattern {
  id: PatternId;
  title: string;
  when: string;
  summary: string;
  tone: PatternTone;
  segments: BeepSegment[];
}

export const BEEP_PATTERNS: BeepPattern[] = [
  {
    id: 'entry-ok',
    title: 'ورود موفق / مجاز',
    when: 'اثرانگشت معتبر، اشتراک فعال و بدهی صفر',
    summary: 'دو بوق کوتاه صعودی (۸۸۰ → ۱۳۲۰ هرتز)',
    tone: 'emerald',
    segments: [
      { freq: 880, ms: 95, gapMs: 65 },
      { freq: 1320, ms: 140, gapMs: 0 },
    ],
  },
  {
    id: 'warning',
    title: 'هشدار / نزدیک انقضا یا بدهی',
    when: 'جلسات یا روزهای پایانی اشتراک، یا بدهی معوق',
    summary: 'سه بوق هم‌ارتفاع و متوسط (۶۶۰ هرتز)',
    tone: 'amber',
    segments: [
      { freq: 660, ms: 140, gapMs: 95 },
      { freq: 660, ms: 140, gapMs: 95 },
      { freq: 660, ms: 140, gapMs: 0 },
    ],
  },
  {
    id: 'blocked',
    title: 'خطا / ناشناخته یا مسدود',
    when: 'اثرانگشت ناشناس، اشتراک منقضی یا ورود غیرمجاز',
    summary: 'دو بوق بم و طولانی (۲۲۰ → ۱۸۵ هرتز)',
    tone: 'rose',
    segments: [
      { freq: 220, ms: 420, gapMs: 130 },
      { freq: 185, ms: 540, gapMs: 0 },
    ],
  },
  {
    id: 'locker',
    title: 'کمد (باز / بسته شدن)',
    when: 'باز شدن قفل کمد پس از ورود مجاز یا بسته شدن کمد',
    summary: 'یک تقه دو نتی کوتاه (۵۲۰ → ۷۸۰ هرتز)',
    tone: 'violet',
    segments: [
      { freq: 520, ms: 70, gapMs: 55 },
      { freq: 780, ms: 115, gapMs: 0 },
    ],
  },
];

const TONE_STYLES: Record<
  PatternTone,
  { card: string; iconBox: string; bar: string; chip: string; playBtn: string }
> = {
  emerald: {
    card: 'bg-emerald-500/[0.06] border-emerald-500/30',
    iconBox: 'bg-emerald-500/15 border-emerald-500/40 text-emerald-500',
    bar: 'bg-emerald-400',
    chip: 'bg-emerald-500/12 border-emerald-500/30 text-emerald-500',
    playBtn: 'bg-emerald-500 hover:bg-emerald-600 text-slate-950',
  },
  amber: {
    card: 'bg-amber-500/[0.06] border-amber-500/30',
    iconBox: 'bg-amber-500/15 border-amber-500/40 text-amber-500',
    bar: 'bg-amber-400',
    chip: 'bg-amber-500/12 border-amber-500/30 text-amber-500',
    playBtn: 'bg-amber-500 hover:bg-amber-600 text-slate-950',
  },
  rose: {
    card: 'bg-rose-500/[0.06] border-rose-500/30',
    iconBox: 'bg-rose-500/15 border-rose-500/40 text-rose-500',
    bar: 'bg-rose-400',
    chip: 'bg-rose-500/12 border-rose-500/30 text-rose-400',
    playBtn: 'bg-rose-500 hover:bg-rose-600 text-white',
  },
  violet: {
    card: 'bg-violet-500/[0.06] border-violet-500/30',
    iconBox: 'bg-violet-500/15 border-violet-500/40 text-violet-500',
    bar: 'bg-violet-400',
    chip: 'bg-violet-500/12 border-violet-500/30 text-violet-500',
    playBtn: 'bg-violet-500 hover:bg-violet-600 text-white',
  },
};

const PATTERN_ICONS: Record<PatternId, React.ReactNode> = {
  'entry-ok': <CheckCircle2 className="w-5 h-5" />,
  warning: <AlertTriangle className="w-5 h-5" />,
  blocked: <ShieldX className="w-5 h-5" />,
  locker: <DoorOpen className="w-5 h-5" />,
};

export const BeepPatternPreview: React.FC = () => {
  const [playingId, setPlayingId] = useState<PatternId | null>(null);
  const [audioNote, setAudioNote] = useState<string>('');
  const ctxRef = useRef<AudioContext | null>(null);
  const stopTimerRef = useRef<number | null>(null);

  const stop = useCallback(() => {
    if (stopTimerRef.current !== null) {
      window.clearTimeout(stopTimerRef.current);
      stopTimerRef.current = null;
    }
    const ctx = ctxRef.current;
    ctxRef.current = null;
    if (ctx) {
      try {
        ctx.close().catch(() => {});
      } catch {
        /* ignore */
      }
    }
    setPlayingId(null);
  }, []);

  useEffect(() => {
    return () => {
      if (stopTimerRef.current !== null) window.clearTimeout(stopTimerRef.current);
      const ctx = ctxRef.current;
      ctxRef.current = null;
      if (ctx) {
        try {
          ctx.close().catch(() => {});
        } catch {
          /* ignore */
        }
      }
    };
  }, []);

  const play = (pattern: BeepPattern) => {
    stop();
    setAudioNote('');
    const AudioCtor: typeof AudioContext | undefined =
      window.AudioContext || (window as any).webkitAudioContext;
    if (!AudioCtor) {
      setAudioNote('مرورگر فعلی امکان پخش صدای آزمایشی را ندارد؛ الگوها را از روی توضیح زیر بخوانید.');
      return;
    }
    let ctx: AudioContext;
    try {
      ctx = new AudioCtor();
    } catch {
      setAudioNote('پخش صدای آزمایشی در این محیط ممکن نشد.');
      return;
    }
    ctxRef.current = ctx;
    if (ctx.state === 'suspended') {
      ctx.resume().catch(() => {});
    }

    const master = ctx.createGain();
    master.gain.value = 0.14;
    master.connect(ctx.destination);

    let t = ctx.currentTime + 0.03;
    let totalMs = 0;
    for (const seg of pattern.segments) {
      const osc = ctx.createOscillator();
      const gain = ctx.createGain();
      osc.type = 'square';
      osc.frequency.setValueAtTime(seg.freq, t);
      const startAt = t;
      const endAt = t + seg.ms / 1000;
      gain.gain.setValueAtTime(0, startAt);
      gain.gain.linearRampToValueAtTime(1, startAt + 0.012);
      gain.gain.setValueAtTime(1, Math.max(startAt + 0.012, endAt - 0.03));
      gain.gain.linearRampToValueAtTime(0, endAt);
      osc.connect(gain);
      gain.connect(master);
      osc.start(startAt);
      osc.stop(endAt + 0.02);
      t = endAt + seg.gapMs / 1000;
      totalMs += seg.ms + seg.gapMs;
    }

    setPlayingId(pattern.id);
    stopTimerRef.current = window.setTimeout(() => stop(), totalMs + 300);
  };

  return (
    <section
      data-beep-preview
      className="hw-panel p-4 sm:p-5 flex flex-col gap-4"
      aria-labelledby="beep-preview-title"
    >
      <div className="flex flex-wrap items-start justify-between gap-3">
        <div className="flex items-start gap-3">
          <div className="w-10 h-10 rounded-xl bg-violet-500/12 border border-violet-500/35 text-violet-400 flex items-center justify-center shrink-0">
            <Volume2 className="w-5 h-5" />
          </div>
          <div>
            <div className="flex flex-wrap items-center gap-2">
              <h2 id="beep-preview-title" className="text-[14.5px] font-black tracking-tight">
                الگوی صدای بوق دستگاه در حالت‌های مختلف
              </h2>
              <span className="px-2 py-0.5 rounded-full bg-club-recessed border border-club-border text-[10.5px] font-extrabold text-club-muted">
                پیش‌نمایش شنیداری
              </span>
            </div>
            <p className="text-[11.5px] text-club-muted mt-1 leading-relaxed">
              برای هر حالت، الگوی بوق متفاوتی تعریف شده تا پذیرش از روی صدا هم وضعیت را تشخیص دهد. دکمه پخش فقط روی
              همین رایانه صدا تولید می‌کند و <b className="text-club-text">هیچ فرمانی به دستگاه‌ها یا بردها نمی‌فرستد</b>.
            </p>
          </div>
        </div>
      </div>

      <div className="grid grid-cols-1 md:grid-cols-2 xl:grid-cols-4 gap-3">
        {BEEP_PATTERNS.map((p) => {
          const tone = TONE_STYLES[p.tone];
          const active = playingId === p.id;
          const totalMs = p.segments.reduce((s, x) => s + x.ms + x.gapMs, 0);
          return (
            <div
              key={p.id}
              data-beep-pattern={p.id}
              className={cn(
                'rounded-2xl border-2 p-3.5 flex flex-col justify-between gap-3 transition-all',
                tone.card,
                active && 'ring-2 ring-offset-2 ring-offset-club-bg ring-violet-400/70'
              )}
            >
              <div className="flex flex-col gap-2.5">
                <div className="flex items-center justify-between gap-2">
                  <div className="flex items-center gap-2.5 min-w-0">
                    <span
                      className={cn(
                        'w-9 h-9 rounded-xl border flex items-center justify-center shrink-0',
                        tone.iconBox,
                        active && 'animate-pulse'
                      )}
                    >
                      {PATTERN_ICONS[p.id]}
                    </span>
                    <div className="text-[13px] font-black leading-snug">{p.title}</div>
                  </div>
                </div>

                {/* Visual rhythm: bar width follows each beep's duration, gap follows pause */}
                <div dir="ltr" className="h-9 rounded-xl bg-club-recessed border border-club-border px-2.5 flex items-center gap-1 overflow-hidden">
                  {p.segments.map((seg, idx) => (
                    <React.Fragment key={idx}>
                      <span
                        className={cn('h-4 rounded-sm transition-all', tone.bar, active && 'h-6')}
                        style={{ width: `${Math.max(10, seg.ms / 5.5)}px` }}
                        title={`${seg.freq}Hz • ${seg.ms}ms`}
                      />
                      {seg.gapMs > 0 && <span style={{ width: `${Math.max(4, seg.gapMs / 6)}px` }} />}
                    </React.Fragment>
                  ))}
                </div>

                <div className="text-[11.5px] font-extrabold text-club-text">{p.summary}</div>
                <div className="text-[11px] text-club-muted leading-relaxed">{p.when}</div>
              </div>

              <div className="flex items-center justify-between gap-2 pt-1">
                <span
                  className={cn(
                    'px-2 py-0.5 rounded-lg border text-[10.5px] font-extrabold tnum',
                    tone.chip
                  )}
                >
                  {faNum(totalMs)} میلی‌ثانیه • {faNum(p.segments.length)} بوق
                </span>
                <button
                  type="button"
                  data-beep-play={p.id}
                  onClick={() => (active ? stop() : play(p))}
                  aria-label={active ? `توقف پیش‌نمایش ${p.title}` : `پخش پیش‌نمایش ${p.title}`}
                  className={cn(
                    'h-8 px-3 rounded-[10px] text-[11.5px] font-extrabold inline-flex items-center gap-1.5 transition-all active:scale-[0.97]',
                    tone.playBtn
                  )}
                >
                  {active ? <Square className="w-3.5 h-3.5" /> : <Play className="w-3.5 h-3.5" />}
                  <span>{active ? 'توقف' : 'پخش نمونه'}</span>
                </button>
              </div>
            </div>
          );
        })}
      </div>

      {audioNote && (
        <div className="rounded-xl bg-amber-500/10 border border-amber-500/35 px-3 py-2 text-[11px] font-bold text-amber-500">
          {audioNote}
        </div>
      )}

      <p className="text-[10.5px] text-club-muted leading-relaxed">
        نکته: اعمال این الگوها روی ترمینال‌های .۱۰۱ و .۱۰۲ و بردهای کمد .۲۰۱ تا .۲۰۶ فقط از مسیر سرویس بوق هسته
        ClubOS انجام می‌شود و تا تأیید صریح شما هیچ فرمانی به سخت‌افزار زنده باشگاه ارسال نمی‌گردد.
      </p>
    </section>
  );
};
