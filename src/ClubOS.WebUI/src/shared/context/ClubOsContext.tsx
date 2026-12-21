import React, { createContext, useCallback, useContext, useEffect, useRef, useState } from 'react';
import type { BootstrapData, Locker, RouteKey } from '@shared/types/clubos';
import { SKINS } from '@shared/types/clubos';
import { apiPost, fetchBootstrap } from '@shared/api/client';
import type { ToastItem, ToastTone } from '@shared/ui';

const VALID_ROUTES: RouteKey[] = [
  'dashboard',
  'members',
  'newmember',
  'reports',
  'assistant',
  'devices',
  'migration',
  'settings',
];

const TOAST_AUTO_DISMISS_MS = 3000;

declare global {
  interface Window {
    __CLUBOS_NAV__?: (r: RouteKey) => void;
    __CLUBOS_SET_MENU__?: (open: boolean) => void;
  }
}

interface NotifyOptions {
  tone?: ToastTone;
  onClick?: () => void;
  durationMs?: number;
}

interface ClubOsContextValue {
  data: BootstrapData | null;
  bootError: string | null;
  route: RouteKey;
  setRoute: (r: RouteKey) => void;
  menuOpen: boolean;
  setMenuOpen: (open: boolean) => void;
  selectedMemberId: number | null;
  setSelectedMemberId: (id: number | null) => void;
  highlightLocker: number | null;
  jumpToLocker: (num: number) => void;
  jumpToMember: (id: number) => void;
  popupMode: 'allowed' | 'blocked' | null;
  setPopupMode: (mode: 'allowed' | 'blocked' | null) => void;
  toasts: ToastItem[];
  notify: (message: string, options?: NotifyOptions) => void;
  dismissToast: (id: string) => void;
  refresh: () => Promise<void>;
  setSkin: (skinKey: string) => Promise<void>;
  toggleTheme: () => void;
  openRelay: (num: number) => Promise<void>;
  toggleCheckin: (locker: Locker) => Promise<void>;
  toggleEnable: (num: number) => Promise<void>;
  exportCsv: () => void;
  runAction: (path: string, body: Record<string, unknown>, fallbackSuccessMsg: string) => Promise<boolean>;
}

const ClubOsContext = createContext<ClubOsContextValue | null>(null);

export const ClubOsProvider: React.FC<{ children: React.ReactNode }> = ({ children }) => {
  const [data, setData] = useState<BootstrapData | null>(null);
  const [bootError, setBootError] = useState<string | null>(null);
  const [route, setRoute] = useState<RouteKey>(() => {
    const params = new URLSearchParams(window.location.search);
    const r = (params.get('route') || '').toLowerCase() as RouteKey;
    return VALID_ROUTES.includes(r) ? r : 'dashboard';
  });
  const [menuOpen, setMenuOpen] = useState(false);
  const [selectedMemberId, setSelectedMemberId] = useState<number | null>(null);
  const [highlightLocker, setHighlightLocker] = useState<number | null>(null);
  const [popupMode, setPopupMode] = useState<'allowed' | 'blocked' | null>(null);
  const [toasts, setToasts] = useState<ToastItem[]>([]);

  const toastTimers = useRef<Map<string, ReturnType<typeof setTimeout>>>(new Map());
  const highlightTimer = useRef<ReturnType<typeof setTimeout> | null>(null);

  const dismissToast = useCallback((id: string) => {
    const t = toastTimers.current.get(id);
    if (t) {
      clearTimeout(t);
      toastTimers.current.delete(id);
    }
    setToasts((prev) => prev.filter((item) => item.id !== id));
  }, []);

  const notify = useCallback(
    (message: string, options: NotifyOptions = {}) => {
      const id = `${Date.now()}-${Math.random().toString(36).slice(2, 7)}`;
      const item: ToastItem = {
        id,
        message,
        tone: options.tone ?? 'info',
        onClick: options.onClick,
      };
      setToasts((prev) => [...prev.slice(-3), item]);
      const timer = setTimeout(() => dismissToast(id), options.durationMs ?? TOAST_AUTO_DISMISS_MS);
      toastTimers.current.set(id, timer);
    },
    [dismissToast]
  );

  const refresh = useCallback(async () => {
    try {
      const boot = await fetchBootstrap();
      const skin = boot.settings.activeSkin || 'alpha-dark';
      boot.settings.activeSkin = skin;
      document.documentElement.setAttribute('data-skin', skin);
      setData(boot);
      setBootError(null);
    } catch (e) {
      console.error('Bootstrap error:', e);
      setBootError('عدم دسترسی به هسته .NET 8 ClubOS (127.0.0.1:43880)');
    }
  }, []);

  useEffect(() => {
    refresh();
    window.__CLUBOS_NAV__ = (r) => {
      setRoute(r);
      setMenuOpen(false);
    };
    window.__CLUBOS_SET_MENU__ = (o) => setMenuOpen(o);

    return () => {
      toastTimers.current.forEach((t) => clearTimeout(t));
      toastTimers.current.clear();
      if (highlightTimer.current) clearTimeout(highlightTimer.current);
    };
  }, [refresh]);

  const jumpToLocker = useCallback((num: number) => {
    setHighlightLocker(num);
    setRoute('dashboard');
    if (highlightTimer.current) clearTimeout(highlightTimer.current);
    highlightTimer.current = setTimeout(() => setHighlightLocker(null), 3000);
  }, []);

  const jumpToMember = useCallback((id: number) => {
    setSelectedMemberId(id);
    setRoute('members');
  }, []);

  const runAction = useCallback(
    async (path: string, body: Record<string, unknown>, fallbackSuccessMsg: string) => {
      try {
        const r = await apiPost(path, body);
        notify(r.message || fallbackSuccessMsg, { tone: 'success' });
        await refresh();
        return true;
      } catch (e) {
        const msg = e instanceof Error ? e.message : 'خطای ارتباط با سرور';
        notify(`عملیات ناموفق بود: ${msg}`, { tone: 'error' });
        return false;
      }
    },
    [notify, refresh]
  );

  const setSkin = useCallback(
    async (skinKey: string) => {
      document.documentElement.setAttribute('data-skin', skinKey);
      setData((prev) =>
        prev ? { ...prev, settings: { ...prev.settings, activeSkin: skinKey } } : prev
      );
      await apiPost('/api/settings/skin', { skin: skinKey }).catch(() => {});
      notify(`پوسته به ${skinKey} تغییر یافت`, { tone: 'info' });
    },
    [notify]
  );

  const toggleTheme = useCallback(() => {
    const currentSkin = data?.settings.activeSkin || 'alpha-dark';
    const meta = SKINS.find((s) => s.key === currentSkin) || SKINS[0];
    setSkin(meta.dark ? 'alabaster-studio' : 'obsidian-coral');
  }, [data?.settings.activeSkin, setSkin]);

  const openRelay = useCallback(
    async (num: number) => {
      await runAction(`/api/lockers/${num}/open`, {}, `فرمان باز کردن کمد ${num} ارسال شد`);
    },
    [runAction]
  );

  const toggleCheckin = useCallback(
    async (l: Locker) => {
      const endpoint = l.status === 'Occupied' || l.status === 'Overdue' ? 'checkout' : 'checkin';
      await runAction(`/api/lockers/${l.number}/${endpoint}`, {}, `وضعیت کمد ${l.number} بروزرسانی شد`);
    },
    [runAction]
  );

  const toggleEnable = useCallback(
    async (num: number) => {
      await runAction(`/api/lockers/${num}/toggle`, {}, `وضعیت فعال/غیرفعال کمد ${num} تغییر کرد`);
    },
    [runAction]
  );

  const exportCsv = useCallback(() => {
    if (!data) return;
    const rows = [
      ['کد', 'نام', 'موبایل', 'رشته', 'جلسات', 'پرداختی', 'بدهی'],
      ...data.members.map((m) => [
        m.id,
        m.fullName,
        m.phone,
        m.planName,
        `${m.sessionsRemaining}/${m.sessionsTotal}`,
        m.paidAmount,
        m.debtAmount,
      ]),
    ];
    const csv = '\uFEFF' + rows.map((r) => r.join(',')).join('\n');
    const url = URL.createObjectURL(new Blob([csv], { type: 'text/csv;charset=utf-8;' }));
    const a = document.createElement('a');
    a.href = url;
    a.download = 'ClubOS_Members.csv';
    a.click();
    setTimeout(() => URL.revokeObjectURL(url), 1000);
    notify('فایل اکسل فارسی (CSV) دانلود شد', { tone: 'success' });
  }, [data, notify]);

  return (
    <ClubOsContext.Provider
      value={{
        data,
        bootError,
        route,
        setRoute,
        menuOpen,
        setMenuOpen,
        selectedMemberId,
        setSelectedMemberId,
        highlightLocker,
        jumpToLocker,
        jumpToMember,
        popupMode,
        setPopupMode,
        toasts,
        notify,
        dismissToast,
        refresh,
        setSkin,
        toggleTheme,
        openRelay,
        toggleCheckin,
        toggleEnable,
        exportCsv,
        runAction,
      }}
    >
      {children}
    </ClubOsContext.Provider>
  );
};

export function useClubOs(): ClubOsContextValue {
  const ctx = useContext(ClubOsContext);
  if (!ctx) throw new Error('useClubOs must be used within ClubOsProvider');
  return ctx;
}
