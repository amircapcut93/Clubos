import React from 'react';
import { faNum } from '@shared/lib/persian';
import { Card, Badge } from '@shared/ui';

export interface RevenuePoint {
  label: string;
  value: number;
}

const PAYMENT_SEGMENTS = [
  { label: 'کارتخوان (POS)', pct: 58, color: 'var(--club-primary)' },
  { label: 'کارت‌به‌کارت', pct: 24, color: 'var(--club-secondary)' },
  { label: 'پرداخت آنلاین', pct: 12, color: 'var(--club-ok)' },
  { label: 'نقدی پذیرش', pct: 6, color: 'var(--club-warning)' },
];

interface Props {
  rangeLabel: string;
  series: RevenuePoint[];
}

export const RevenueAnalyticsRow: React.FC<Props> = ({ rangeLabel, series }) => {
  const maxV = Math.max(...series.map((s) => s.value), 1);
  const chartW = 560;
  const chartH = 225;
  const padX = 44;
  const baseY = 190;
  const plotH = 142;
  const stepX = series.length > 1 ? (chartW - padX * 2) / (series.length - 1) : 0;

  const points = series.map((s, i) => ({
    ...s,
    x: padX + i * stepX,
    y: baseY - (s.value / maxV) * plotH,
  }));

  const linePath = points
    .map((p, i) => `${i === 0 ? 'M' : 'L'}${p.x.toFixed(1)},${p.y.toFixed(1)}`)
    .join(' ');
  const areaPath =
    points.length > 0
      ? `${linePath} L${points[points.length - 1].x.toFixed(1)},${baseY} L${points[0].x.toFixed(1)},${baseY} Z`
      : '';

  const R = 58;
  const C = 2 * Math.PI * R;
  let accPct = 0;

  return (
    <div className="grid grid-cols-1 lg:grid-cols-12 gap-4">
      <Card padding="lg" className="lg:col-span-7 flex flex-col gap-4">
        <div className="flex items-center justify-between gap-2">
          <div>
            <h2 className="text-[16px] font-black">روند رشد درآمد باشگاه ({rangeLabel})</h2>
            <p className="text-[12px] text-club-muted">مبالغ به میلیون تومان • مقایسه ستونی و خط روند</p>
          </div>
          <Badge tone="primary" className="px-3.5 py-1.5 text-[11.5px]">
            اوج: {faNum(maxV)} میلیون تومان
          </Badge>
        </div>

        <svg viewBox={`0 0 ${chartW} ${chartH}`} className="w-full h-60">
          <defs>
            <linearGradient id="coralAreaGrad" x1="0" y1="0" x2="0" y2="1">
              <stop offset="0%" stopColor="var(--club-primary)" stopOpacity="0.26" />
              <stop offset="100%" stopColor="var(--club-primary)" stopOpacity="0.01" />
            </linearGradient>
            <linearGradient id="coralBarGrad" x1="0" y1="0" x2="0" y2="1">
              <stop offset="0%" stopColor="var(--club-primary)" stopOpacity="0.22" />
              <stop offset="100%" stopColor="var(--club-primary)" stopOpacity="0.04" />
            </linearGradient>
          </defs>

          {[0.25, 0.5, 0.75, 1].map((g) => (
            <line
              key={g}
              x1="20"
              x2={chartW - 20}
              y1={baseY - g * plotH}
              y2={baseY - g * plotH}
              stroke="currentColor"
              opacity="0.08"
              strokeDasharray="4 4"
            />
          ))}

          {points.map((p) => (
            <rect
              key={`bar-${p.label}`}
              x={p.x - 18}
              y={p.y}
              width="36"
              height={baseY - p.y}
              rx="10"
              fill="url(#coralBarGrad)"
            />
          ))}

          {areaPath && <path d={areaPath} fill="url(#coralAreaGrad)" />}
          {linePath && (
            <path
              d={linePath}
              fill="none"
              stroke="var(--club-primary)"
              strokeWidth="3.2"
              strokeLinecap="round"
              strokeLinejoin="round"
            />
          )}

          {points.map((p) => (
            <g key={p.label}>
              <circle
                cx={p.x}
                cy={p.y}
                r="5.5"
                fill="var(--club-surface)"
                stroke="var(--club-primary)"
                strokeWidth="3"
              />
              <text
                x={p.x}
                y={p.y - 12}
                textAnchor="middle"
                fill="var(--club-text)"
                fontSize="12"
                fontWeight="900"
              >
                {faNum(p.value)}
              </text>
              <text
                x={p.x}
                y="213"
                textAnchor="middle"
                fill="var(--club-muted)"
                fontSize="11.5"
                fontWeight="700"
              >
                {p.label}
              </text>
            </g>
          ))}
        </svg>
      </Card>

      <Card padding="lg" className="lg:col-span-5 flex flex-col justify-between gap-4">
        <div>
          <h2 className="text-[16px] font-black">تفکیک روش‌های پرداخت</h2>
          <p className="text-[12px] text-club-muted">سهم هر درگاه در تراکنش‌های پذیرش</p>
        </div>

        <div className="flex items-center justify-around gap-5 my-auto">
          <div className="relative w-44 h-44 shrink-0">
            <svg viewBox="0 0 150 150" className="w-full h-full -rotate-90">
              <circle cx="75" cy="75" r={R} fill="none" stroke="currentColor" opacity="0.07" strokeWidth="17" />
              {PAYMENT_SEGMENTS.map((seg) => {
                const dash = (seg.pct / 100) * C;
                const offset = -(accPct / 100) * C;
                accPct += seg.pct;
                return (
                  <circle
                    key={seg.label}
                    cx="75"
                    cy="75"
                    r={R}
                    fill="none"
                    stroke={seg.color}
                    strokeWidth="17"
                    strokeDasharray={`${dash - 4} ${C}`}
                    strokeDashoffset={offset}
                    strokeLinecap="round"
                  />
                );
              })}
            </svg>
            <div className="absolute inset-0 flex flex-col items-center justify-center text-center">
              <span className="text-[10.5px] text-club-muted font-bold">سهم POS</span>
              <span className="text-[26px] font-black text-club-text tnum">۵۸٪</span>
            </div>
          </div>

          <div className="flex-1 flex flex-col gap-3">
            {PAYMENT_SEGMENTS.map((seg) => (
              <div key={seg.label} className="flex items-center justify-between text-[12.5px]">
                <div className="flex items-center gap-2.5">
                  <span className="w-3 h-3 rounded-full shrink-0" style={{ background: seg.color }} />
                  <span className="font-bold">{seg.label}</span>
                </div>
                <span className="font-black tnum">{faNum(seg.pct)}٪</span>
              </div>
            ))}
          </div>
        </div>
      </Card>
    </div>
  );
};
