import React, { useState } from 'react';
import {
  Copy,
  CheckCircle2,
  XCircle,
  AlertTriangle,
  Download,
  Upload,
  Terminal,
  Zap,
  Eye,
  EyeOff,
  ChevronDown,
  ChevronUp,
  RefreshCw,
  FileText,
  Search,
  Filter,
} from 'lucide-react';
import { cn } from '../utils/cn';
import { faNum } from '../api/client';

/**
 * BuzzerPattern enum (matches ClubOS.Core.Enums.BuzzerPattern)
 */
export type BuzzerPattern =
  | 'None'
  | 'SuccessEntry'
  | 'SuccessExit'
  | 'DoubleScanCooldown'
  | 'LockerReopen'
  | 'WarningDebtOrExpiry'
  | 'ErrorDenied'
  | 'ErrorNoLocker';

interface BuzzerFrameDefinition {
  pattern: BuzzerPattern;
  description: string;
  hypotheticalFrame: number[]; // from TerminalProtocolFrames.cs
  // Fields for physical terminal comparison
  actualFrame?: number[];
  actualFrameHex?: string;
  matchStatus?: 'match' | 'mismatch' | 'unknown' | 'partial';
  notes?: string;
  verifiedAt?: string;
  verifiedBy?: string;
}

const PATTERN_LABELS: Record<BuzzerPattern, string> = {
  None: 'بدون بوق',
  SuccessEntry: 'ورود موفق (بوق کوتاه ۲۰۰ms)',
  SuccessExit: 'خروج موفق (۲ بوق ۱۰۰ms + وقفه ۵۰ms)',
  DoubleScanCooldown: 'دوبل‌اسکن/کول‌داون (بوق ۱۵۰ms)',
  LockerReopen: 'باز کردن مجدد کمد (بوق ۱۰۰ms)',
  WarningDebtOrExpiry: 'هشدار بدهی/انقضا (۳×۲۰۰ms)',
  ErrorDenied: 'خطا/مسدود (بوق طولانی ۱۰۰۰ms)',
  ErrorNoLocker: 'کمد یافت نشد (۳ بوق سریع ۵۰ms)',
};

const PATTERN_DESCRIPTIONS: Record<BuzzerPattern, string> = {
  None: 'هیچ بازخورد شنیداری ارسال نمی‌شود.',
  SuccessEntry: 'تایید مجوز ورود عضو - بوق کوتاه تایید.',
  SuccessExit: 'تایید خروج عضو - بوق دو‌گانه متمایز.',
  DoubleScanCooldown: 'اسکن تکراری در بازه کول‌داون - یادآوری ملایم.',
  LockerReopen: 'باز کردن مجدد کمد از ترمینال .۱۰۲ - تأیید عملیات.',
  WarningDebtOrExpiry: 'بدهی، نزدیک انقضا یا مهلت فعال - توجه عضو مورد نیاز.',
  ErrorDenied: 'دسترسی انکار شده / ناشناخته - بوق پیوسته طولانی.',
  ErrorNoLocker: 'خطای سیستمی / کمد یافت نشد - بوق پترن خاص سریع.',
};

// Hypothetical frames from TerminalProtocolFrames.cs (placeholders)
const HYPOTHETICAL_FRAMES: Record<BuzzerPattern, number[]> = {
  None: [],
  SuccessEntry: [0x55, 0xAA, 0x01, 0x00, 0x01, 0xC8, 0x00, 0x00, 0x00],
  SuccessExit: [0x55, 0xAA, 0x01, 0x00, 0x02, 0x64, 0x00, 0x32, 0x00, 0x64, 0x00],
  DoubleScanCooldown: [0x55, 0xAA, 0x01, 0x00, 0x01, 0x96, 0x00],
  LockerReopen: [0x55, 0xAA, 0x01, 0x00, 0x01, 0x64, 0x00],
  WarningDebtOrExpiry: [0x55, 0xAA, 0x01, 0x00, 0x03, 0xC8, 0x00, 0xC8, 0x00, 0xC8, 0x00],
  ErrorDenied: [0x55, 0xAA, 0x01, 0x00, 0x01, 0xE8, 0x03],
  ErrorNoLocker: [0x55, 0xAA, 0x01, 0x00, 0x03, 0x32, 0x00, 0x32, 0x00, 0x32, 0x00],
};

const PATTERNS: BuzzerPattern[] = [
  'SuccessEntry',
  'SuccessExit',
  'DoubleScanCooldown',
  'LockerReopen',
  'WarningDebtOrExpiry',
  'ErrorDenied',
  'ErrorNoLocker',
];

interface Props {
  onNotify?: (msg: string, kind?: 'ok' | 'err') => void;
}

export const BuzzerFrameComparator: React.FC<Props> = ({ onNotify }) => {
  const [frames, setFrames] = useState<BuzzerFrameDefinition[]>(() =>
    PATTERNS.map((p) => ({
      pattern: p,
      description: PATTERN_DESCRIPTIONS[p],
      hypotheticalFrame: HYPOTHETICAL_FRAMES[p],
      actualFrame: [],
      matchStatus: 'unknown',
      notes: '',
    }))
  );
  const [viewMode, setViewMode] = useState<'table' | 'detail'>('table');
  const [selectedPattern, setSelectedPattern] = useState<BuzzerPattern | null>(null);
  const [showHex, setShowHex] = useState(true);
  const [filterStatus, setFilterStatus] = useState<'all' | 'match' | 'mismatch' | 'unknown' | 'partial'>('all');

  const toHex = (bytes: number[]): string =>
    bytes.map((b) => b.toString(16).toUpperCase().padStart(2, '0')).join(' ');

  const toBytes = (hex: string): number[] =>
    hex
      .trim()
      .split(/\s+/)
      .map((h) => parseInt(h, 16))
      .filter((n) => !isNaN(n));

  const compareFrames = (hyp: number[], act: number[]): 'match' | 'mismatch' | 'partial' => {
    if (hyp.length === 0 && act.length === 0) return 'match';
    if (hyp.length === 0 || act.length === 0) return 'mismatch';
    if (hyp.length !== act.length) return 'partial';
    return hyp.every((b, i) => b === act[i]) ? 'match' : 'mismatch';
  };

  const updateActualFrame = (pattern: BuzzerPattern, hex: string) => {
    const actual = toBytes(hex);
    const hyp = HYPOTHETICAL_FRAMES[pattern];
    const match = compareFrames(hyp, actual);
    setFrames((prev) =>
      prev.map((f) =>
        f.pattern === pattern
          ? {
              ...f,
              actualFrame: actual,
              actualFrameHex: toHex(actual),
              matchStatus: match,
              verifiedAt: new Date().toISOString(),
              verifiedBy: 'Operator',
            }
          : f
      )
    );
    onNotify?.(`فریم ${PATTERN_LABELS[pattern]} به‌روزرسانی شد: ${match}`, match === 'match' ? 'ok' : 'err');
  };

  const exportReport = () => {
    const report = {
      generatedAt: new Date().toISOString(),
      source: 'ClubOS BuzzerFrameComparator',
      note: 'فریم‌های فرضی از TerminalProtocolFrames.cs - باید با دیتاشیت ترمینال فیزیکی (ZKTeco/Anviz/سازگار) تطبیق داده شوند.',
      frames: frames.map((f) => ({
        pattern: f.pattern,
        label: PATTERN_LABELS[f.pattern],
        description: f.description,
        hypotheticalFrameHex: toHex(f.hypotheticalFrame),
        hypotheticalFrameLength: f.hypotheticalFrame.length,
        actualFrameHex: f.actualFrameHex || '—',
        actualFrameLength: f.actualFrame?.length ?? 0,
        matchStatus: f.matchStatus,
        notes: f.notes,
        verifiedAt: f.verifiedAt,
        verifiedBy: f.verifiedBy,
      })),
    };
    const blob = new Blob([JSON.stringify(report, null, 2)], { type: 'application/json' });
    const url = URL.createObjectURL(blob);
    const a = document.createElement('a');
    a.href = url;
    a.download = `buzzer-frame-comparison-${new Date().toISOString().slice(0, 10)}.json`;
    a.click();
    URL.revokeObjectURL(url);
    onNotify?.('گزارش مقایسه فریم‌های بوق دانلود شد', 'ok');
  };

  const importReport = (e: React.ChangeEvent<HTMLInputElement>) => {
    const file = e.target.files?.[0];
    if (!file) return;
    const reader = new FileReader();
    reader.onload = (ev) => {
      try {
        const data = JSON.parse(ev.target?.result as string);
        if (data.frames && Array.isArray(data.frames)) {
          setFrames((prev) =>
            prev.map((f) => {
              const imported = data.frames.find((x: any) => x.pattern === f.pattern);
              if (imported) {
                return {
                  ...f,
                  actualFrame: imported.actualFrameHex
                    ? toBytes(imported.actualFrameHex)
                    : [],
                  actualFrameHex: imported.actualFrameHex,
                  matchStatus: imported.matchStatus,
                  notes: imported.notes,
                  verifiedAt: imported.verifiedAt,
                  verifiedBy: imported.verifiedBy,
                };
              }
              return f;
            })
          );
          onNotify?.('گزارش مقایسه وارد شد', 'ok');
        }
      } catch {
        onNotify?.('فایل گزارش نامعتبر است', 'err');
      }
    };
    reader.readAsText(file);
    e.target.value = '';
  };

  const copyHypothetical = (pattern: BuzzerPattern) => {
    navigator.clipboard.writeText(toHex(HYPOTHETICAL_FRAMES[pattern]));
    onNotify?.(`فریم فرضی ${PATTERN_LABELS[pattern]} کپی شد`, 'ok');
  };

  const filteredFrames = frames.filter((f) =>
    filterStatus === 'all' ? true : f.matchStatus === filterStatus
  );

  const stats = {
    total: frames.length,
    matched: frames.filter((f) => f.matchStatus === 'match').length,
    mismatched: frames.filter((f) => f.matchStatus === 'mismatch').length,
    partial: frames.filter((f) => f.matchStatus === 'partial').length,
    unknown: frames.filter((f) => f.matchStatus === 'unknown').length,
  };

  return (
    <div className="hw-panel p-5 flex flex-col gap-4">
      {/* Header */}
      <div className="flex flex-wrap items-center justify-between gap-3">
        <div className="flex items-center gap-3">
          <div className="w-10 h-10 rounded-xl bg-club-primary/15 border border-club-primary/30 text-club-primary flex items-center justify-center shrink-0">
            <Terminal className="w-5 h-5" />
          </div>
          <div>
            <h2 className="text-[16px] font-black">مقایسه فریم‌های بوق ترمینال</h2>
            <p className="text-[11px] text-club-muted">
              تطبیق فریم‌های فرضی <code className="px-1.5 py-0.5 rounded bg-club-surface font-mono text-[10px]">TerminalProtocolFrames.cs</code>
              با لاگ‌های ترمینال فیزیکی (.۱۰۱ / .۱۰۲)
            </p>
          </div>
        </div>

        <div className="flex flex-wrap items-center gap-2">
          <button
            type="button"
            onClick={exportReport}
            className="hw-btn-ghost h-9 px-3.5 text-[11.5px] inline-flex items-center gap-1.5"
          >
            <Download className="w-3.5 h-3.5" />
            <span>صادرات JSON</span>
          </button>
          <input
            type="file"
            accept=".json"
            onChange={importReport}
            className="hidden"
            id="import-buzzer-report"
          />
          <label
            htmlFor="import-buzzer-report"
            className="hw-btn-ghost h-9 px-3.5 text-[11.5px] inline-flex items-center gap-1.5 cursor-pointer"
          >
            <Upload className="w-3.5 h-3.5" />
            <span>ورود گزارش</span>
          </label>
        </div>
      </div>

      {/* Stats */}
      <div className="grid grid-cols-2 md:grid-cols-5 gap-2">
        {[
          ['total', 'همه', stats.total, 'text-club-text', 'border-club-border'],
          ['matched', 'تطابق ✓', stats.matched, 'text-club-ok', 'border-emerald-500/30'],
          ['mismatched', 'عدم تطابق ✗', stats.mismatched, 'text-club-danger', 'border-rose-500/30'],
          ['partial', 'جزئی', stats.partial, 'text-club-warning', 'border-amber-500/30'],
          ['unknown', 'بررسی‌نشده', stats.unknown, 'text-club-muted', 'border-club-border'],
        ].map(([key, label, count, color, border]) => (
          <div
            key={key}
            className={cn(
              'rounded-xl border p-3 text-center',
              border,
              filterStatus === key || (key === 'total' && filterStatus === 'all')
                ? 'ring-1 ring-club-primary'
                : ''
            )}
            onClick={() => setFilterStatus(key === 'total' ? 'all' : key as any)}
            style={{ cursor: key !== 'total' ? 'pointer' : 'default' }}
          >
            <div className="text-[20px] font-black tnum" style={{ color: `var(--${color})` }}>
              {faNum(count)}
            </div>
            <div className="text-[10.5px] font-bold mt-0.5">{label}</div>
          </div>
        ))}
      </div>

      {/* View Toggle */}
      <div className="flex flex-wrap items-center gap-2 border-t border-club-border/50 pt-3">
        <div className="flex items-center gap-1 bg-club-recessed rounded-lg p-1">
          <button
            type="button"
            onClick={() => setViewMode('table')}
            className={cn(
              'px-3 py-1.5 rounded-md text-[11.5px] font-extrabold transition-colors',
              viewMode === 'table'
                ? 'bg-club-text text-club-surface'
                : 'text-club-muted hover:text-club-text'
            )}
          >
            <Table className="w-3.5 h-3.5 inline-block align-middle mr-1" />
            جدول
          </button>
          <button
            type="button"
            onClick={() => setViewMode('detail')}
            className={cn(
              'px-3 py-1.5 rounded-md text-[11.5px] font-extrabold transition-colors',
              viewMode === 'detail'
                ? 'bg-club-text text-club-surface'
                : 'text-club-muted hover:text-club-text'
            )}
          >
            <FileText className="w-3.5 h-3.5 inline-block align-middle mr-1" />
            جزئیات
          </button>
        </div>

        <label className="flex items-center gap-1.5 text-[11px] font-bold text-club-muted cursor-pointer select-none ml-auto">
          <input
            type="checkbox"
            checked={showHex}
            onChange={(e) => setShowHex(e.target.checked)}
            className="w-3.5 h-3.5 accent-club-primary"
          />
          نمایش Hex
        </label>
      </div>

      {/* Table View */}
      {viewMode === 'table' && (
        <div className="rounded-xl border border-club-border overflow-hidden">
          <div className="overflow-x-auto">
            <table className="w-full text-right text-[12px]">
              <thead className="bg-club-recessed/50 border-b border-club-border">
                <tr>
                  <th className="px-3 py-2.5 font-bold text-club-muted">الگو</th>
                  <th className="px-3 py-2.5 font-bold text-club-muted">توضیح</th>
                  <th className="px-3 py-2.5 font-bold text-club-muted">فریم فرضی (Hex)</th>
                  <th className="px-3 py-2.5 font-bold text-club-muted">فریم واقعی (Hex)</th>
                  <th className="px-3 py-2.5 font-bold text-club-muted">وضعیت</th>
                  <th className="px-3 py-2.5 font-bold text-club-muted">عملیات</th>
                </tr>
              </thead>
              <tbody>
                {filteredFrames.map((f) => (
                  <tr
                    key={f.pattern}
                    className={cn(
                      'border-b border-club-border/50 hover:bg-club-recessed/30 transition-colors',
                      f.matchStatus === 'match' && 'bg-emerald-500/3',
                      f.matchStatus === 'mismatch' && 'bg-rose-500/3',
                      f.matchStatus === 'partial' && 'bg-amber-500/3'
                    )}
                  >
                    <td className="px-3 py-2.5 font-bold text-club-primary whitespace-nowrap">
                      {PATTERN_LABELS[f.pattern]}
                    </td>
                    <td className="px-3 py-2.5 text-club-muted max-w-xs truncate">{f.description}</td>
                    <td className="px-3 py-2.5">
                      <code
                        className={cn(
                          'font-mono text-[10.5px] bg-club-surface px-1.5 py-0.5 rounded break-all',
                          f.hypotheticalFrame.length === 0 && 'text-club-muted'
                        )}
                      >
                        {f.hypotheticalFrame.length === 0 ? '(خالی)' : toHex(f.hypotheticalFrame)}
                      </code>
                    </td>
                    <td className="px-3 py-2.5">
                      {f.actualFrameHex ? (
                        <code className="font-mono text-[10.5px] bg-club-surface px-1.5 py-0.5 rounded break-all">
                          {f.actualFrameHex}
                        </code>
                      ) : (
                        <span className="text-club-muted text-[11px]">— وارد نشده —</span>
                      )}
                    </td>
                    <td className="px-3 py-2.5">
                      <span
                        className={cn(
                          'inline-flex items-center gap-1 px-2 py-0.5 rounded-full text-[10.5px] font-extrabold',
                          f.matchStatus === 'match' && 'bg-emerald-500/15 border border-emerald-500/30 text-club-ok',
                          f.matchStatus === 'mismatch' && 'bg-rose-500/15 border border-rose-500/30 text-club-danger',
                          f.matchStatus === 'partial' && 'bg-amber-500/15 border border-amber-500/30 text-club-warning',
                          f.matchStatus === 'unknown' && 'bg-club-secondary/15 border border-club-border text-club-muted'
                        )}
                      >
                        {f.matchStatus === 'match' && <CheckCircle2 className="w-3 h-3" />}
                        {f.matchStatus === 'mismatch' && <XCircle className="w-3 h-3" />}
                        {f.matchStatus === 'partial' && <AlertTriangle className="w-3 h-3" />}
                        {f.matchStatus === 'unknown' && <span>؟</span>}
                        <span>
                          {f.matchStatus === 'match'
                            ? 'تطابق'
                            : f.matchStatus === 'mismatch'
                            ? 'عدم تطابق'
                            : f.matchStatus === 'partial'
                            ? 'جزئی'
                            : 'بررسی‌نشده'}
                        </span>
                      </span>
                    </td>
                    <td className="px-3 py-2.5">
                      <div className="flex items-center justify-end gap-1.5">
                        <button
                          type="button"
                          onClick={() => copyHypothetical(f.pattern)}
                          className="w-7 h-7 rounded-lg bg-club-surface2 border border-club-border hover:border-club-primary flex items-center justify-center transition-colors"
                          title="کپی فریم فرضی"
                        >
                          <Copy className="w-3.5 h-3.5" />
                        </button>
                        <button
                          type="button"
                          onClick={() => setSelectedPattern(f.pattern)}
                          className="w-7 h-7 rounded-lg bg-club-surface2 border border-club-border hover:border-club-primary flex items-center justify-center transition-colors"
                          title="ویرایش فریم واقعی"
                        >
                          <Eye className="w-3.5 h-3.5" />
                        </button>
                      </div>
                    </td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
        </div>
      )}

      {/* Detail View */}
      {viewMode === 'detail' && (
        <div className="grid grid-cols-1 lg:grid-cols-2 gap-3">
          {filteredFrames.map((f) => (
            <div
              key={f.pattern}
              className={cn(
                'rounded-xl border p-3.5 flex flex-col gap-2.5',
                f.matchStatus === 'match' && 'border-emerald-500/35 bg-emerald-500/5',
                f.matchStatus === 'mismatch' && 'border-rose-500/35 bg-rose-500/5',
                f.matchStatus === 'partial' && 'border-amber-500/35 bg-amber-500/5',
                f.matchStatus === 'unknown' && 'border-club-border bg-club-recessed/30'
              )}
            >
              <div className="flex items-start justify-between gap-2">
                <div>
                  <div className="font-black text-[13px] text-club-primary">{PATTERN_LABELS[f.pattern]}</div>
                  <div className="text-[11px] text-club-muted mt-0.5">{f.description}</div>
                </div>
                <span
                  className={cn(
                    'px-2 py-0.5 rounded-full text-[10px] font-extrabold border shrink-0',
                    f.matchStatus === 'match' && 'bg-emerald-500/15 border-emerald-500/30 text-club-ok',
                    f.matchStatus === 'mismatch' && 'bg-rose-500/15 border-rose-500/30 text-club-danger',
                    f.matchStatus === 'partial' && 'bg-amber-500/15 border-amber-500/30 text-club-warning',
                    f.matchStatus === 'unknown' && 'bg-club-secondary/15 border-club-border text-club-muted'
                  )}
                >
                  {f.matchStatus === 'match' && '✓ تطابق'}
                  {f.matchStatus === 'mismatch' && '✗ عدم تطابق'}
                  {f.matchStatus === 'partial' && '◑ جزئی'}
                  {f.matchStatus === 'unknown' && '؟ بررسی‌نشده'}
                </span>
              </div>

              <div className="grid grid-cols-2 gap-2 text-[11px]">
                <div className="col-span-2">
                  <div className="font-bold text-club-muted mb-1">فریم فرضی (TerminalProtocolFrames.cs):</div>
                  <code
                    className={cn(
                      'font-mono text-[10px] bg-club-surface px-2 py-1.5 rounded block break-all',
                      f.hypotheticalFrame.length === 0 && 'text-club-muted'
                    )}
                  >
                    {f.hypotheticalFrame.length === 0 ? '(خالی - بدون بوق)' : toHex(f.hypotheticalFrame)}
                  </code>
                </div>

                <div className="col-span-2">
                  <div className="font-bold text-club-muted mb-1">فریم واقعی (لاگ ترمینال فیزیکی):</div>
                  {f.actualFrameHex ? (
                    <code className="font-mono text-[10px] bg-club-surface px-2 py-1.5 rounded block break-all">
                      {f.actualFrameHex}
                    </code>
                  ) : (
                    <div className="hw-recessed px-2 py-1.5 rounded text-club-muted text-center">هنوز وارد نشده</div>
                  )}
                </div>

                {f.verifiedAt && (
                  <>
                    <div className="col-span-2 text-[10px] text-club-muted">
                      تایید شده: {new Date(f.verifiedAt).toLocaleString('fa-IR')} توسط {f.verifiedBy}
                    </div>
                  </>
                )}

                {f.notes && (
                  <div className="col-span-2 text-[10.5px] text-club-text/80 bg-club-surface/50 p-1.5 rounded">
                    <span className="font-bold">یادداشت:</span> {f.notes}
                  </div>
                )}
              </div>

              {!f.actualFrameHex && (
                <button
                  type="button"
                  onClick={() => setSelectedPattern(f.pattern)}
                  className="hw-btn-primary h-8 text-[11.5px] inline-flex items-center justify-center gap-1.5 mt-1"
                >
                  <Zap className="w-3.5 h-3.5" />
                  <span>ثبت فریم واقعی از لاگ ترمینال</span>
                </button>
              )}
            </div>
          ))}
        </div>
      )}

      {/* Edit Modal */}
      {selectedPattern && (
        <div
          className="fixed inset-0 z-50 bg-black/65 backdrop-blur-sm flex items-center justify-center p-4"
          onMouseDown={(e) => {
            if (e.target === e.currentTarget) setSelectedPattern(null);
          }}
        >
          <div
            dir="rtl"
            className="w-full max-w-2xl hw-panel border border-club-borderStrong shadow-2xl overflow-hidden flex flex-col max-h-[85vh]"
          >
            <div className="px-4 py-3 border-b border-club-border flex items-center justify-between gap-3 bg-club-recessed/60">
              <div className="flex items-center gap-2">
                <Zap className="w-5 h-5 text-club-primary" />
                <div>
                  <div className="font-black">ثبت فریم واقعی ترمینال</div>
                  <div className="text-[11px] text-club-muted">{PATTERN_LABELS[selectedPattern]}</div>
                </div>
              </div>
              <button
                type="button"
                onClick={() => setSelectedPattern(null)}
                className="w-8 h-8 rounded-lg bg-club-surface2 border border-club-border hover:border-rose-500/60 flex items-center justify-center"
              >
                <X className="w-4 h-4" />
              </button>
            </div>

            <div className="p-4 overflow-y-auto flex flex-col gap-3">
              <div className="rounded-xl border border-club-border bg-club-surface/50 p-3">
                <div className="font-bold text-[11px] text-club-muted mb-2">فریم فرضی (مرجع):</div>
                <code className="font-mono text-[10px] break-all block">
                  {HYPOTHETICAL_FRAMES[selectedPattern].length === 0
                    ? '(خالی)'
                    : toHex(HYPOTHETICAL_FRAMES[selectedPattern])}
                </code>
              </div>

              <div>
                <label className="block text-[11.5px] font-bold mb-1.5 flex items-center gap-1.5">
                  <Terminal className="w-3.5 h-3.5" />
                  <span>فریم واقعی (Hex، بایت‌ها با فاصله):</span>
                </label>
                <textarea
                  dir="ltr"
                  rows={4}
                  className="hw-recessed w-full px-3 py-2 rounded-xl border border-club-border text-[11px] font-mono outline-none focus:border-club-primary resize-y"
                  placeholder="مثال: 55 AA 01 00 01 C8 00 00 00"
                  onChange={(e) => updateActualFrame(selectedPattern, e.target.value)}
                />
                <div className="text-[10.5px] text-club-muted mt-1">
                  بایت‌ها را از لاگ سریال/TCP ترمینال فیزیکی کپی کنید. فرمت: <code className="px-1 bg-club-surface rounded font-mono">55 AA 01 ...</code>
                </div>
              </div>

              <div>
                <label className="block text-[11.5px] font-bold mb-1.5">یادداشت‌های مقایسه:</label>
                <textarea
                  rows={3}
                  className="hw-recessed w-full px-3 py-2 rounded-xl border border-club-border text-[11px] outline-none focus:border-club-primary resize-y"
                  placeholder="مثال: فریم واقعی یک بایت چک‌سام اضافی دارد / فرکانس بوق متفاوت است / ..."
                  onChange={(e) =>
                    setFrames((prev) =>
                      prev.map((f) =>
                        f.pattern === selectedPattern ? { ...f, notes: e.target.value } : f
                      )
                    )
                  }
                />
              </div>
            </div>

            <div className="px-4 py-3 border-t border-club-border bg-club-recessed/50 flex justify-end gap-2">
              <button
                type="button"
                onClick={() => setSelectedPattern(null)}
                className="h-9 px-4 rounded-xl border border-club-border bg-club-surface text-[12px] font-extrabold"
              >
                انصراف
              </button>
              <button
                type="button"
                onClick={() => {
                  // Already updated via onChange
                  setSelectedPattern(null);
                  onNotify?.(`فریم ${PATTERN_LABELS[selectedPattern!]} ثبت شد`, 'ok');
                }}
                className="hw-btn-primary h-9 px-4 text-[12px] font-extrabold"
              >
                <Save className="w-3.5 h-3.5" />
                <span>ذخیره و بستن</span>
              </button>
            </div>
          </div>
        </div>
      )}

      {/* Help Panel */}
      <div className="rounded-xl border border-sky-500/30 bg-sky-500/8 p-3.5 flex flex-col gap-2">
        <div className="flex items-center gap-2 text-[11.5px] font-bold text-sky-300">
          <Search className="w-4 h-4" />
          <span>راهنمای مقایسه فریم‌های بوق</span>
        </div>
        <ol className="text-[11px] text-club-text/90 space-y-1.5 pl-4 list-decimal">
          <li>ترمینال فیزیکی را در حالت لاگ/دیباگ قرار دهید (از طریق کنسول مدیریتی ZKTeco/Anviz یا سنiffer سریال/TCP).</li>
          <li>هر سناریو را روی ترمینال تست کنید (ورود موفق، خروج، دوبل‌اسکن، باز کردن کمد، خطا، و غیره).</li>
          <li>بایت‌های ارسال شده به ترمینال (فریم بوق) را از لاگ کپی کنید.</li>
          <li>در این ابزار، برای هر الگو دکمه «ثبت فریم واقعی» را بزنید و بایت‌های Hex را وارد کنید.</li>
          <li>ابزار به‌صورت خودکار فریم واقعی را با فریم فرضی <code className="px-1 bg-club-surface rounded font-mono text-[10px]">TerminalProtocolFrames.cs</code> مقایسه می‌کند.</li>
          <li>گزارش JSON را صادر کنید تا برای تیم سخت‌افزار مستند شود.</li>
        </ol>
        <div className="text-[10.5px] text-club-muted border-t border-sky-500/20 pt-2">
          <strong>نکته ایمنی:</strong> فریم‌های فعلی در کد <strong>فرضی (Placeholders)</strong> هستند و تا تأیید با دیتاشیت واقعی، پرچم
          <code className="px-1 bg-club-surface rounded font-mono text-[10px]">UseCustomBuzzerFrames=false</code>
          در تنظیمات سخت‌افزار باقی می‌ماند (فقط بایت قدیمی <code className="px-1 bg-club-surface rounded font-mono text-[10px]">'1'/'0'</code> ارسال می‌شود).
        </div>
      </div>
    </div>
  );
};

// Simple Table icon SVG
const Table = ({ className }: { className?: string }) => (
  <svg className={className} viewBox="0 0 24 24" fill="none" stroke="currentColor" strokeWidth="2">
    <rect x="3" y="3" width="18" height="18" rx="2" />
    <line x1="3" y1="9" x2="21" y2="9" />
    <line x1="9" y1="3" x2="9" y2="21" />
  </svg>
);

// Simple X icon
const X = ({ className }: { className?: string }) => (
  <svg className={className} viewBox="0 0 24 24" fill="none" stroke="currentColor" strokeWidth="2">
    <line x1="18" y1="6" x2="6" y2="18" />
    <line x1="6" y1="6" x2="18" y2="18" />
  </svg>
);

// Simple Save icon
const Save = ({ className }: { className?: string }) => (
  <svg className={className} viewBox="0 0 24 24" fill="none" stroke="currentColor" strokeWidth="2">
    <path d="M19 21H5a2 2 0 0 1-2-2V5a2 2 0 0 1 2-2h11l5 5v11a2 2 0 0 1-2 2z" />
    <polyline points="17 21 17 13 7 13 7 21" />
    <polyline points="7 3 7 8 15 8" />
  </svg>
);