import { useCallback, useEffect, useMemo, useRef, useState } from 'react';
import { ClubOsMobileClient, MobileApiError } from './api/client';
import { connectMobileSse } from './api/sse';
import { clearPairing, loadPairing, loadThemeMode, savePairing, saveThemeMode } from './api/storage';
import type {
  AttendanceItem,
  ConnectionMode,
  DashboardSummaryDto,
  HardwareBoardDto,
  LockerTileDto,
  MobileLiveEvent,
  PairingConfig,
  TabKey,
} from './api/types';
import { BottomNav } from './components/BottomNav';
import { LiveToast } from './components/LiveToast';
import { LockerSheet } from './components/LockerSheet';
import { TopBar } from './components/TopBar';
import { AttendancesPage } from './pages/AttendancesPage';
import { LockersPage } from './pages/LockersPage';
import { MembersPage } from './pages/MembersPage';
import { OverviewPage } from './pages/OverviewPage';
import { PairPage } from './pages/PairPage';
import { ReportsPage } from './pages/ReportsPage';
import { hapticError, hapticMedium, hapticSuccess, hapticTap } from './utils/haptics';

export function App() {
  const [booted, setBooted] = useState(false);
  const [theme, setTheme] = useState<'dark' | 'light'>('dark');
  const [pairing, setPairing] = useState<PairingConfig | null>(null);
  const [connMode, setConnMode] = useState<ConnectionMode>('offline');
  const [activeBase, setActiveBase] = useState('');
  const [sseLive, setSseLive] = useState(false);

  const [tab, setTab] = useState<TabKey>('lockers');
  const [lockers, setLockers] = useState<LockerTileDto[]>([]);
  const [attendances, setAttendances] = useState<AttendanceItem[]>([]);
  const [summary, setSummary] = useState<DashboardSummaryDto | null>(null);
  const [boards, setBoards] = useState<HardwareBoardDto[]>([]);

  const [refreshing, setRefreshing] = useState(false);
  const [selectedLocker, setSelectedLocker] = useState<LockerTileDto | null>(null);
  const [openingLocker, setOpeningLocker] = useState<number | null>(null);
  const [highlightedLocker, setHighlightedLocker] = useState<number | null>(null);
  const [actionBusy, setActionBusy] = useState(false);
  const [liveToast, setLiveToast] = useState<MobileLiveEvent | null>(null);
  const [bannerMsg, setBannerMsg] = useState<{ text: string; kind: 'ok' | 'err' } | null>(null);

  const bannerTimer = useRef<ReturnType<typeof setTimeout> | null>(null);

  const showBanner = useCallback((text: string, kind: 'ok' | 'err' = 'ok') => {
    setBannerMsg({ text, kind });
    if (bannerTimer.current) clearTimeout(bannerTimer.current);
    bannerTimer.current = setTimeout(() => setBannerMsg(null), 3200);
  }, []);

  useEffect(() => {
    (async () => {
      const [savedTheme, savedPair] = await Promise.all([loadThemeMode(), loadPairing()]);
      setTheme(savedTheme);
      document.documentElement.dataset.mode = savedTheme;
      if (savedPair) {
        setPairing(savedPair);
        setTab(savedPair.role === 'manager' ? 'overview' : 'lockers');
      }
      setBooted(true);
    })();
  }, []);

  const toggleTheme = async () => {
    const next = theme === 'dark' ? 'light' : 'dark';
    setTheme(next);
    document.documentElement.dataset.mode = next;
    await saveThemeMode(next);
    hapticTap();
  };

  const client = useMemo(() => {
    if (!pairing) return null;
    return new ClubOsMobileClient(pairing, (mode, base) => {
      setConnMode(mode);
      setActiveBase(base);
    });
  }, [pairing]);

  const refreshData = useCallback(async () => {
    if (!client || !pairing) return;
    setRefreshing(true);
    try {
      const [lkRes, attRes] = await Promise.all([client.getLockers(), client.getAttendances()]);
      setLockers(lkRes.lockers || []);
      setAttendances(attRes.items || []);
      if (pairing.role === 'manager') {
        const [ovRes, hwRes] = await Promise.all([
          client.getOverview().catch(() => null),
          client.getHardware().catch(() => null),
        ]);
        if (ovRes?.summary) setSummary(ovRes.summary);
        if (hwRes?.boards) setBoards(hwRes.boards);
      }
    } catch (err) {
      if (err instanceof MobileApiError && err.status === 401) {
        showBanner('توکن این گوشی باطل شده است؛ دوباره جفت‌سازی کنید.', 'err');
        await clearPairing();
        setPairing(null);
      } else {
        showBanner(err instanceof Error ? err.message : 'خطا در بروزرسانی داده‌ها', 'err');
      }
    } finally {
      setRefreshing(false);
    }
  }, [client, pairing, showBanner]);

  // Initial ping + periodic refresh
  useEffect(() => {
    if (!client || !pairing) return;
    let cancelled = false;
    (async () => {
      try {
        const ping = await client.resolveAndPing();
        if (cancelled) return;
        setActiveBase(client.getActiveBase());
        setConnMode(client.getConnectionMode());
        if (ping.role !== pairing.role || ping.deviceLabel !== pairing.deviceLabel) {
          const updated: PairingConfig = {
            ...pairing,
            role: ping.role === 'manager' ? 'manager' : 'staff',
            deviceLabel: ping.deviceLabel || pairing.deviceLabel,
          };
          await savePairing(updated);
          setPairing(updated);
        }
        await refreshData();
      } catch (err) {
        if (!cancelled && err instanceof MobileApiError && err.status === 401) {
          await clearPairing();
          setPairing(null);
        }
      }
    })();

    const poll = setInterval(() => {
      refreshData();
    }, 15000);

    return () => {
      cancelled = true;
      clearInterval(poll);
    };
  }, [client, pairing, refreshData]);

  // Live SSE notifications
  useEffect(() => {
    if (!pairing || !activeBase) return;
    const handle = connectMobileSse(
      activeBase,
      pairing.token,
      (evt) => {
        setLiveToast(evt);
        hapticTap();
        refreshData();
      },
      (live) => setSseLive(live)
    );
    return () => handle.close();
  }, [pairing, activeBase, refreshData]);

  const handlePaired = async (cfg: PairingConfig) => {
    await savePairing(cfg);
    setPairing(cfg);
    setTab(cfg.role === 'manager' ? 'overview' : 'lockers');
  };

  const handleDisconnect = async () => {
    await clearPairing();
    setPairing(null);
    setLockers([]);
    setAttendances([]);
    setSummary(null);
    setSseLive(false);
    setConnMode('offline');
  };

  const handleOpenLocker = async (lockerNumber: number) => {
    if (!client) return;
    setActionBusy(true);
    setOpeningLocker(lockerNumber);
    await hapticMedium();
    try {
      const res = await client.openLocker(lockerNumber);
      if (res.ok) {
        await hapticSuccess();
        showBanner(res.message || `کمد ${lockerNumber} باز شد`, 'ok');
      } else {
        await hapticError();
        showBanner(res.message || `خطا در باز کردن کمد ${lockerNumber}`, 'err');
      }
      setSelectedLocker(null);
      await refreshData();
    } catch (err) {
      await hapticError();
      showBanner(err instanceof Error ? err.message : 'خطا در ارسال فرمان باز کردن کمد', 'err');
    } finally {
      setActionBusy(false);
      setTimeout(() => setOpeningLocker(null), 700);
    }
  };

  const handleCheckoutLocker = async (lockerNumber: number) => {
    if (!client) return;
    setActionBusy(true);
    try {
      const res = await client.checkoutLocker(lockerNumber);
      await hapticSuccess();
      showBanner(res.message || `کمد ${lockerNumber} آزاد شد`, 'ok');
      setSelectedLocker(null);
      await refreshData();
    } catch (err) {
      await hapticError();
      showBanner(err instanceof Error ? err.message : 'خطا در ثبت خروج کمد', 'err');
    } finally {
      setActionBusy(false);
    }
  };

  const handleToggleLocker = async (lockerNumber: number, enabled: boolean, note: string) => {
    if (!client) return;
    setActionBusy(true);
    try {
      const res = await client.toggleLocker(lockerNumber, enabled, note);
      await hapticSuccess();
      showBanner(res.message, 'ok');
      setSelectedLocker(null);
      await refreshData();
    } catch (err) {
      await hapticError();
      showBanner(err instanceof Error ? err.message : 'خطا در تغییر وضعیت کمد', 'err');
    } finally {
      setActionBusy(false);
    }
  };

  const handleToastClick = (evt: MobileLiveEvent) => {
    setLiveToast(null);
    if (evt.routeHint === 'attendances') {
      setTab('attendances');
    } else {
      setTab('lockers');
      if (evt.targetId) {
        setHighlightedLocker(evt.targetId);
        setTimeout(() => setHighlightedLocker(null), 3500);
      }
    }
  };

  if (!booted) {
    return (
      <div className="min-h-screen flex items-center justify-center text-sm text-[var(--ink-2)]">
        در حال راه‌اندازی ClubOS Alpha...
      </div>
    );
  }

  if (!pairing || !client) {
    return <PairPage initial={pairing} onPaired={handlePaired} />;
  }

  const overdueCount = lockers.filter((l) => l.isOverdue).length;

  return (
    <div className="min-h-screen flex flex-col">
      <TopBar
        deviceLabel={pairing.deviceLabel}
        role={pairing.role}
        mode={connMode}
        sseLive={sseLive}
        theme={theme}
        refreshing={refreshing}
        onToggleTheme={toggleTheme}
        onRefresh={() => {
          hapticTap();
          refreshData();
        }}
        onDisconnect={handleDisconnect}
      />

      <LiveToast
        event={liveToast}
        onDismiss={() => setLiveToast(null)}
        onClick={handleToastClick}
      />

      {bannerMsg && (
        <div className="px-3.5 pt-2.5">
          <div
            className={`rounded-xl px-3 py-2 text-xs font-extrabold border ${
              bannerMsg.kind === 'ok'
                ? 'bg-emerald-500/15 border-emerald-500/40 text-emerald-500'
                : 'bg-rose-500/15 border-rose-500/40 text-rose-500'
            }`}
          >
            {bannerMsg.text}
          </div>
        </div>
      )}

      <main
        className="flex-1 px-3.5 pt-3 max-w-lg w-full mx-auto"
        style={{ paddingBottom: 'calc(var(--safe-bot) + 86px)' }}
      >
        {tab === 'overview' && pairing.role === 'manager' && (
          <OverviewPage
            summary={summary}
            boards={boards}
            loading={refreshing}
            onNavigate={(next) => {
              hapticTap();
              setTab(next);
            }}
          />
        )}

        {tab === 'lockers' && (
          <LockersPage
            lockers={lockers}
            openingLocker={openingLocker}
            highlightedLocker={highlightedLocker}
            onSelect={(l) => {
              hapticTap();
              setSelectedLocker(l);
            }}
          />
        )}

        {tab === 'attendances' && (
          <AttendancesPage
            items={attendances}
            busyLocker={actionBusy ? openingLocker : null}
            onOpenLocker={handleOpenLocker}
            onCheckoutLocker={handleCheckoutLocker}
          />
        )}

        {tab === 'members' && pairing.role === 'manager' && <MembersPage client={client} />}

        {tab === 'reports' && pairing.role === 'manager' && <ReportsPage client={client} />}
      </main>

      <LockerSheet
        locker={selectedLocker}
        busy={actionBusy}
        onClose={() => setSelectedLocker(null)}
        onOpen={handleOpenLocker}
        onCheckout={handleCheckoutLocker}
        onToggle={handleToggleLocker}
      />

      <BottomNav
        role={pairing.role}
        active={tab}
        insideCount={attendances.length}
        overdueCount={overdueCount}
        onChange={(next) => {
          hapticTap();
          setTab(next);
        }}
      />
    </div>
  );
}
