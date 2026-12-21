export interface ThemeTweaks {
  radius: number;
  glow: number;
  font: number;
  grid: number;
  density: '1' | '0.82';
  grain: boolean;
  ambient: boolean;
  led: boolean;
  motion: boolean;
}

export const DEFAULT_THEME_TWEAKS: ThemeTweaks = {
  radius: 16,
  glow: 1,
  font: 1,
  grid: 0.45,
  density: '1',
  grain: true,
  ambient: true,
  led: true,
  motion: true,
};

const STORAGE_KEY = 'clubos.tweaks';

export function loadThemeTweaks(): ThemeTweaks {
  try {
    const raw = localStorage.getItem(STORAGE_KEY);
    if (!raw) return { ...DEFAULT_THEME_TWEAKS };
    const parsed = JSON.parse(raw);
    return {
      radius: clampNum(parsed.radius, 6, 24, DEFAULT_THEME_TWEAKS.radius),
      glow: clampNum(parsed.glow, 0, 2, DEFAULT_THEME_TWEAKS.glow),
      font: clampNum(parsed.font, 0.9, 1.15, DEFAULT_THEME_TWEAKS.font),
      grid: clampNum(parsed.grid, 0, 1, DEFAULT_THEME_TWEAKS.grid),
      density: parsed.density === '0.82' ? '0.82' : '1',
      grain: parsed.grain !== false,
      ambient: parsed.ambient !== false,
      led: parsed.led !== false,
      motion: parsed.motion !== false,
    };
  } catch {
    return { ...DEFAULT_THEME_TWEAKS };
  }
}

export function applyThemeTweaks(tweaks: ThemeTweaks, persist = true): void {
  if (typeof document === 'undefined') return;
  const root = document.documentElement;
  root.style.setProperty('--club-radius', `${tweaks.radius}px`);
  root.style.setProperty('--club-radius-md', `${Math.max(6, tweaks.radius - 3)}px`);
  root.style.setProperty('--club-radius-sm', `${Math.max(4, tweaks.radius - 6)}px`);
  root.style.setProperty('--club-glow-strength', String(tweaks.glow));
  root.style.setProperty('--club-font-scale', String(tweaks.font));
  root.style.setProperty('--fx-grid', String(tweaks.grid));
  root.style.setProperty('--club-density', tweaks.density);

  root.classList.toggle('fx-grain-off', !tweaks.grain);
  root.classList.toggle('fx-ambient-off', !tweaks.ambient);
  root.classList.toggle('fx-led-off', !tweaks.led);
  root.classList.toggle('fx-motion-off', !tweaks.motion);

  if (persist) {
    try {
      localStorage.setItem(STORAGE_KEY, JSON.stringify(tweaks));
    } catch {
      // Ignore storage quota errors
    }
  }
}

export function applySkinSmooth(skinKey: string): void {
  if (typeof document === 'undefined') return;
  const root = document.documentElement;
  root.classList.add('skin-fade');
  root.setAttribute('data-skin', skinKey);
  setTimeout(() => root.classList.remove('skin-fade'), 420);
}

export function buildCustomCssExport(tweaks: ThemeTweaks, activeSkin: string): string {
  const d = new Date().toLocaleString('fa-IR');
  const safeSkin = (activeSkin || 'alpha-dark').replace(/\*\//g, '').replace(/[^a-zA-Z0-9_-]/g, '');
  const lines = [
    `/* ============================================================================`,
    `   ClubOS v5 — خروجی مرکز فنی • ${d}`,
    `   پوسته فعال هنگام خروجی: ${safeSkin}`,
    `   این فایل را در src/ClubOS.WebUI/public/custom/custom.css جایگزین کن.`,
    `   ============================================================================ */`,
    `:root {`,
    `  --club-radius: ${tweaks.radius}px;`,
    `  --club-radius-md: ${Math.max(6, tweaks.radius - 3)}px;`,
    `  --club-radius-sm: ${Math.max(4, tweaks.radius - 6)}px;`,
    `  --club-glow-strength: ${tweaks.glow};`,
    `  --club-font-scale: ${tweaks.font};`,
    `  --fx-grid: ${tweaks.grid};`,
    `  --club-density: ${tweaks.density};`,
    `}`,
  ];
  if (!tweaks.grain) lines.push('body::after { display: none; }');
  if (!tweaks.ambient) lines.push('body::before { display: none; }');
  if (!tweaks.led) lines.push('.lk-led-dot { box-shadow: none !important; }');
  if (!tweaks.motion) lines.push('*, *::before, *::after { animation: none !important; transition: none !important; }');
  return lines.join('\n') + '\n';
}

export const INSPECTED_COLOR_TOKENS = [
  '--club-bg',
  '--club-surface',
  '--club-surface-2',
  '--club-recessed',
  '--club-text',
  '--club-muted',
  '--club-primary',
  '--club-primary-2',
  '--club-primary-ink',
  '--club-secondary',
  '--club-ok',
  '--club-warning',
  '--club-danger',
  '--club-info',
] as const;

export const CONTRAST_PAIRS: ReadonlyArray<{ label: string; fg: string; bg: string }> = [
  { label: 'متن اصلی روی سطح', fg: '--club-text', bg: '--club-surface' },
  { label: 'متن کم‌رنگ روی سطح', fg: '--club-muted', bg: '--club-surface' },
  { label: 'متن دکمه اصلی', fg: '--club-primary-ink', bg: '--club-primary' },
  { label: 'رنگ تاکیدی روی سطح', fg: '--club-primary', bg: '--club-surface' },
  { label: 'رنگ خطا روی سطح', fg: '--club-danger', bg: '--club-surface' },
  { label: 'ثانویه روی سطح', fg: '--club-secondary', bg: '--club-surface' },
];

export function readCssVar(name: string): string {
  if (typeof window === 'undefined') return '';
  return getComputedStyle(document.documentElement).getPropertyValue(name).trim();
}

function parseColorRgb(raw: string): [number, number, number] {
  const c = (raw || '').trim();
  if (c.startsWith('#')) {
    let hex = c.slice(1);
    if (hex.length === 3) {
      hex = hex
        .split('')
        .map((ch) => ch + ch)
        .join('');
    }
    return [
      parseInt(hex.slice(0, 2), 16) || 0,
      parseInt(hex.slice(2, 4), 16) || 0,
      parseInt(hex.slice(4, 6), 16) || 0,
    ];
  }
  const nums = c.match(/[\d.]+/g);
  if (nums && nums.length >= 3) {
    return [Number(nums[0]), Number(nums[1]), Number(nums[2])];
  }
  return [0, 0, 0];
}

function relativeLuminance(color: string): number {
  const [r, g, b] = parseColorRgb(color).map((v) => {
    const s = v / 255;
    return s <= 0.03928 ? s / 12.92 : Math.pow((s + 0.055) / 1.055, 2.4);
  });
  return 0.2126 * r + 0.7152 * g + 0.0722 * b;
}

export function computeContrastRatio(fgColor: string, bgColor: string): number {
  const l1 = relativeLuminance(fgColor);
  const l2 = relativeLuminance(bgColor);
  return (Math.max(l1, l2) + 0.05) / (Math.min(l1, l2) + 0.05);
}

function clampNum(v: unknown, min: number, max: number, fallback: number): number {
  const n = Number(v);
  if (!Number.isFinite(n)) return fallback;
  return Math.min(max, Math.max(min, n));
}
