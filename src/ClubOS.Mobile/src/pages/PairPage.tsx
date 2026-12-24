import { useEffect, useRef, useState } from 'react';
import { Camera, CheckCircle2, KeyRound, QrCode, Server, Wifi, X } from 'lucide-react';
import { ClubOsMobileClient, MobileApiError } from '../api/client';
import type { PairingConfig } from '../api/types';
import { decodePairingCode, normalizeUrl } from '../utils/format';
import { hapticError, hapticSuccess } from '../utils/haptics';

interface PairPageProps {
  initial?: PairingConfig | null;
  onPaired: (cfg: PairingConfig) => void;
}

export function PairPage({ initial, onPaired }: PairPageProps) {
  const [pairCode, setPairCode] = useState('');
  const [lanUrl, setLanUrl] = useState(() => {
    if (initial?.lanUrl) return initial.lanUrl;
    if (typeof window !== 'undefined' && /^https?:\/\//i.test(window.location.origin) && !window.location.origin.includes('localhost:517')) {
      return window.location.origin;
    }
    return '';
  });
  const [tailscaleUrl, setTailscaleUrl] = useState(initial?.tailscaleUrl || '');
  const [token, setToken] = useState(initial?.token || '');
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState('');
  const [scanning, setScanning] = useState(false);
  const videoRef = useRef<HTMLVideoElement | null>(null);
  const streamRef = useRef<MediaStream | null>(null);

  const stopCamera = () => {
    setScanning(false);
    if (streamRef.current) {
      streamRef.current.getTracks().forEach((t) => t.stop());
      streamRef.current = null;
    }
  };

  useEffect(() => () => stopCamera(), []);

  const applyPairingText = (raw: string) => {
    setPairCode(raw);
    const decoded = decodePairingCode(raw);
    if (decoded) {
      if (decoded.lanUrl) setLanUrl(decoded.lanUrl);
      if (decoded.tailscaleUrl !== undefined) setTailscaleUrl(decoded.tailscaleUrl);
      if (decoded.token) setToken(decoded.token);
      setError('');
      hapticSuccess();
    }
  };

  const startQrScan = async () => {
    setError('');
    const BD = (window as unknown as { BarcodeDetector?: new (o: { formats: string[] }) => { detect: (el: HTMLVideoElement) => Promise<Array<{ rawValue: string }>> } }).BarcodeDetector;
    if (!BD || !navigator.mediaDevices?.getUserMedia) {
      setError('اسکن دوربین در این مرورگر پشتیبانی نمی‌شود؛ کد جفت‌سازی CLUBOS1 را در کادر بالا جای‌گذاری کنید.');
      return;
    }
    try {
      const stream = await navigator.mediaDevices.getUserMedia({ video: { facingMode: 'environment' } });
      streamRef.current = stream;
      setScanning(true);
      requestAnimationFrame(async () => {
        if (videoRef.current) {
          videoRef.current.srcObject = stream;
          await videoRef.current.play().catch(() => {});
        }
        const detector = new BD({ formats: ['qr_code'] });
        const tick = async () => {
          if (!streamRef.current || !videoRef.current) return;
          try {
            const codes = await detector.detect(videoRef.current);
            if (codes.length > 0 && codes[0].rawValue) {
              applyPairingText(codes[0].rawValue);
              stopCamera();
              return;
            }
          } catch {}
          if (streamRef.current) setTimeout(tick, 350);
        };
        tick();
      });
    } catch {
      setError('دسترسی دوربین داده نشد؛ کد جفت‌سازی CLUBOS1 را از تنظیمات دسکتاپ کپی و جای‌گذاری کنید.');
      stopCamera();
    }
  };

  const handleConnect = async (e: React.FormEvent) => {
    e.preventDefault();
    setError('');
    const decoded = decodePairingCode(pairCode);
    const finalLan = normalizeUrl(decoded?.lanUrl || lanUrl);
    const finalTs = normalizeUrl(decoded?.tailscaleUrl ?? tailscaleUrl);
    const finalToken = (decoded?.token || token).trim();

    if (!finalLan && !finalTs) {
      setError('دست‌کم یکی از نشانی‌های Wi-Fi باشگاه یا Tailscale را وارد کنید.');
      return;
    }
    if (!finalToken) {
      setError('توکن دستگاه یا کد جفت‌سازی CLUBOS1 را وارد کنید.');
      return;
    }

    setBusy(true);
    try {
      const draft: PairingConfig = {
        lanUrl: finalLan,
        tailscaleUrl: finalTs,
        token: finalToken,
        role: decoded?.role || 'staff',
        deviceLabel: decoded?.deviceLabel || 'گوشی ClubOS',
      };
      const client = new ClubOsMobileClient(draft);
      const ping = await client.resolveAndPing();
      await hapticSuccess();
      onPaired({
        ...draft,
        role: ping.role === 'manager' ? 'manager' : 'staff',
        deviceLabel: ping.deviceLabel || draft.deviceLabel,
      });
    } catch (err) {
      await hapticError();
      if (err instanceof MobileApiError) {
        setError(err.message);
      } else {
        setError('اتصال به سرور باشگاه برقرار نشد. از روشن بودن ClubOS دسکتاپ و یکسان بودن Wi-Fi یا Tailscale مطمئن شوید.');
      }
    } finally {
      setBusy(false);
    }
  };

  return (
    <div
      className="min-h-screen px-4 py-6 flex flex-col justify-center max-w-md mx-auto"
      style={{ paddingTop: 'calc(var(--safe-top) + 20px)', paddingBottom: 'calc(var(--safe-bot) + 24px)' }}
    >
      <div className="tac-chassis rounded-3xl p-5 mb-4">
        <div className="flex items-center gap-3">
          <div className="w-12 h-12 rounded-2xl bg-gradient-to-br from-orange-400 to-orange-600 flex items-center justify-center shadow-lg shadow-orange-600/35 font-black text-white text-2xl">
            A
          </div>
          <div>
            <h1 className="text-lg font-black text-white">اپلیکیشن همراه ClubOS</h1>
            <p className="text-xs text-slate-300 mt-0.5">ALPHA FITNESS GYM • اتصال امن به هسته پذیرش</p>
          </div>
        </div>
        <div className="mt-4 pt-3 border-t border-white/10 text-xs text-slate-300 leading-relaxed">
          در نرم‌افزار دسکتاپ به مسیر <b className="text-orange-300">تنظیمات ← دسترسی و پیامک ← اتصال اپلیکیشن موبایل</b> بروید و کد QR یا متن <code className="ltr text-emerald-300">CLUBOS1</code> را دریافت کنید.
        </div>
      </div>

      {scanning && (
        <div className="tac-chassis rounded-2xl p-3 mb-4 relative overflow-hidden">
          <video ref={videoRef} className="w-full h-56 object-cover rounded-xl bg-black" playsInline muted />
          <button
            type="button"
            onClick={stopCamera}
            className="absolute top-5 left-5 w-9 h-9 rounded-xl bg-black/70 text-white flex items-center justify-center"
          >
            <X className="w-5 h-5" />
          </button>
          <div className="text-center text-xs text-orange-300 font-bold mt-2">دوربین را روی کد QR صفحه دسکتاپ بگیرید...</div>
        </div>
      )}

      <form onSubmit={handleConnect} className="tac-card rounded-3xl p-4 space-y-3.5">
        <div className="space-y-1.5">
          <div className="flex items-center justify-between">
            <label htmlFor="pair-code" className="text-xs font-extrabold flex items-center gap-1.5">
              <QrCode className="w-4 h-4 text-orange-500" />
              کد جفت‌سازی سریع (CLUBOS1)
            </label>
            <button
              type="button"
              onClick={startQrScan}
              className="text-[11.5px] font-bold text-orange-500 inline-flex items-center gap-1"
            >
              <Camera className="w-3.5 h-3.5" />
              اسکن QR
            </button>
          </div>
          <textarea
            id="pair-code"
            rows={2}
            value={pairCode}
            onChange={(e) => applyPairingText(e.target.value)}
            placeholder="CLUBOS1:eyJsIjoiaHR0cDovLy4uLiJ9..."
            className="tac-inp ltr text-xs font-mono"
          />
        </div>

        <div className="relative flex items-center py-0.5">
          <div className="flex-1 border-t border-[var(--line)]" />
          <span className="px-2.5 text-[11px] font-bold text-[var(--ink-3)]">یا ورود دستی نشانی و توکن</span>
          <div className="flex-1 border-t border-[var(--line)]" />
        </div>

        <div className="space-y-1">
          <label htmlFor="lan-url" className="text-xs font-bold flex items-center gap-1.5 text-[var(--ink-2)]">
            <Wifi className="w-3.5 h-3.5 text-emerald-500" />
            نشانی Wi-Fi باشگاه (LAN)
          </label>
          <input
            id="lan-url"
            type="text"
            value={lanUrl}
            onChange={(e) => setLanUrl(e.target.value)}
            placeholder="http://192.168.1.100:43880"
            className="tac-inp ltr text-xs font-mono"
          />
        </div>

        <div className="space-y-1">
          <label htmlFor="ts-url" className="text-xs font-bold flex items-center gap-1.5 text-[var(--ink-2)]">
            <Server className="w-3.5 h-3.5 text-sky-500" />
            نشانی Tailscale از راه دور (اختیاری)
          </label>
          <input
            id="ts-url"
            type="text"
            value={tailscaleUrl}
            onChange={(e) => setTailscaleUrl(e.target.value)}
            placeholder="http://100.x.y.z:43880"
            className="tac-inp ltr text-xs font-mono"
          />
        </div>

        <div className="space-y-1">
          <label htmlFor="mob-token" className="text-xs font-bold flex items-center gap-1.5 text-[var(--ink-2)]">
            <KeyRound className="w-3.5 h-3.5 text-orange-500" />
            توکن دستگاه (cmob_...)
          </label>
          <input
            id="mob-token"
            type="password"
            value={token}
            onChange={(e) => setToken(e.target.value)}
            placeholder="cmob_..."
            className="tac-inp ltr text-xs font-mono"
          />
        </div>

        {error && (
          <div className="rounded-xl p-2.5 bg-rose-500/15 border border-rose-500/40 text-rose-500 text-xs font-bold">
            {error}
          </div>
        )}

        <button type="submit" disabled={busy} className="tac-btn tac-btn-pri w-full py-3.5 text-[15px]">
          <CheckCircle2 className="w-5 h-5" />
          <span>{busy ? 'در حال تست اتصال به هسته...' : 'اتصال و ذخیره دستگاه'}</span>
        </button>
      </form>
    </div>
  );
}
