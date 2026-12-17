import React, { useCallback, useEffect, useState } from 'react';
import { AnimatePresence, motion } from 'framer-motion';
import type { BootstrapData, LiveCheckInSheet, Locker, RouteKey, RuntimeModulesConfig } from './types/clubos';
import { DEFAULT_MODULES_CONFIG, SKINS } from './types/clubos';
import { apiGet, apiPost, faNum, fetchBootstrap, fetchRuntimeConfig } from './api/client';
import { SidebarDrawer } from './components/SidebarDrawer';
import { TopBar } from './components/TopBar';
import { CheckinModal } from './components/CheckinModal';
import { DashboardPage } from './pages/DashboardPage';
import { MembersPage } from './pages/MembersPage';
import { NewMemberPage } from './pages/NewMemberPage';
import { ReportsPage } from './pages/ReportsPage';
import { AssistantPage } from './pages/AssistantPage';
import { DevicesPage } from './pages/DevicesPage';
import { MigrationPage } from './pages/MigrationPage';
import { SettingsPage, type SettingsTabKey } from './pages/SettingsPage';

declare global {
  interface Window {
    __CLUBOS_NAV__?: (r: RouteKey) => void;
    __CLUBOS_SET_MENU__?: (open: boolean) => void;
  }
}

export const App: React.FC = () => {
  const [data, setData] = useState<BootstrapData | null>(null);
  const [loadError, setLoadError] = useState<string | null>(null);
  const [route, setRoute] = useState<RouteKey>(() => {
    const params = new URLSearchParams(window.location.search);
    const r = (params.get('route') || '').toLowerCase() as RouteKey;
    const valid: RouteKey[] = [
      'dashboard',
      'members',
      'newmember',
      'reports',
      'assistant',
      'devices',
      'migration',
      'settings',
    ];
    return valid.includes(r) ? r : 'dashboard';
  });
  const [settingsTab, setSettingsTab] = useState<SettingsTabKey>(() => {
    const params = new URLSearchParams(window.location.search);
    return params.get('tab') === 'appearance' ? 'appearance' : 'hardware';
  });
  const [menuOpen, setMenuOpen] = useState(false);
  const [selectedMemberId, setSelectedMemberId] = useState<number | null>(null);
  const [highlightLocker, setHighlightLocker] = useState<number | null>(null);
  const [liveSheet, setLiveSheet] = useState<LiveCheckInSheet | null>(null);
  const [toast, setToast] = useState<{ text: string; kind: 'ok' | 'err' } | null>(null);
  const [busyLocker, setBusyLocker] = useState<number | null>(null);
  const [syncingLockers, setSyncingLockers] = useState(false);
  const [connLost, setConnLost] = useState(false);
  const [modulesConfig, setModulesConfig] = useState<RuntimeModulesConfig>(DEFAULT_MODULES_CONFIG);

  const showToast = useCallback((text: string, kind: 'ok' | 'err' = 'ok') => {
    setToast({ text, kind });
    setTimeout(() => setToast((cur) => (cur?.text === text ? null : cur)), kind === 'err' ? 4800 : 3000);
  }, []);

  const refresh = useCallback(async () => {
    try {
      const boot = await fetchBootstrap();
      setData(boot);
      setLoadError(null);
      setConnLost(false);
      const skin = boot.settings.activeSkin || 'alpha-dark';
      document.documentElement.setAttribute('data-skin', skin);
    } catch (e: any) {
      console.error('Bootstrap error:', e);
      setLoadError(e?.message || 'خطا در اتصال به هسته محلی ClubOS');
      setConnLost(true);
    }
  }, []);

  useEffect(() => {
    refresh();
    fetchRuntimeConfig().then(setModulesConfig).catch(() => {});
    window.__CLUBOS_NAV__ = (r) => {
      setRoute(r);
      setMenuOpen(false);
    };
    window.__CLUBOS_SET_MENU__ = (o) => setMenuOpen(o);
  }, [refresh]);

  // Poll live hardware terminal scan notifications (.101 / .102) without affecting offline/demo stability.
  useEffect(() => {
    let lastStamp = '';
    const timer = setInterval(async () => {
      if (document.visibilityState !== 'visible') return;
      try {
        const res = await apiGet<{ hasActive: boolean; sheet: LiveCheckInSheet | null }>('/api/checkin/live');
        if (res.hasActive && res.sheet) {
          const stamp = `${res.sheet.memberCode}|${res.sheet.scannedAt}|${res.sheet.statusHeadline}`;
          if (stamp !== lastStamp) {
            lastStamp = stamp;
            setLiveSheet(res.sheet);
            refresh();
          }
        }
      } catch {
        // Ignore transient poll errors cleanly.
      }
    }, 2500);
    return () => clearInterval(timer);
  }, [refresh]);

  // Keep the 84-locker state continuously synced every 4.5s while visible.
  useEffect(() => {
    const syncTimer = setInterval(() => {
      if (document.visibilityState === 'visible' && busyLocker === null) {
        refresh();
      }
    }, 4500);
    return () => clearInterval(syncTimer);
  }, [refresh, busyLocker]);

  if (!data) {
    return (
      <div className="min-h-screen flex flex-col items-center justify-center gap-3 text-club-muted text-sm font-bold bg-club-bg">
        <div className="w-10 h-10 rounded-xl bg-[#0b0d12] border border-white/15 flex items-center justify-center">
          <img src="branding/alpha-logo.svg" alt="ALPHA" className="w-6 h-6" />
        </div>
        <div>
          {loadError
            ? `خطا در اتصال به هسته .NET 8 (127.0.0.1:43880): ${loadError}`
            : 'در حال اتصال به هسته .NET 8 ClubOS (127.0.0.1:43880)...'}
        </div>
        {loadError && (
          <button type="button" onClick={refresh} className="hw-btn-primary px-4 py-2 text-[12px]">
            تلاش مجدد
          </button>
        )}
      </div>
    );
  }

  const activeSkinMeta = SKINS.find((s) => s.key === data.settings.activeSkin) || SKINS[0];
  const occupiedCount = data.lockers.filter(
    (l) => l.status === 'Occupied' || l.status === 'Overdue'
  ).length;

  const setSkin = async (skinKey: string) => {
    document.documentElement.setAttribute('data-skin', skinKey);
    setData((prev) =>
      prev ? { ...prev, settings: { ...prev.settings, activeSkin: skinKey } } : prev
    );
    await apiPost('/api/settings', { skin: skinKey }).catch(() => {});
    showToast(`پوسته ظاهری به ${skinKey} تغییر یافت`);
  };

  const saveDensity = async (compact: boolean) => {
    const lockerSize = compact ? 'compact' : 'standard';
    setData((prev) => (prev ? { ...prev, settings: { ...prev.settings, lockerSize } } : prev));
    await apiPost('/api/settings', { lockerSize }).catch(() => {});
  };

  const toggleTheme = () =>
    setSkin(activeSkinMeta.dark ? 'alabaster-studio' : 'alpha-dark');

  const openRelay = async (num: number) => {
    if (busyLocker === num) return;
    setBusyLocker(num);
    try {
      const r = await apiPost(`/api/lockers/${num}/open`);
      showToast(
        r.message || `فرمان باز کردن شماره ${num} ارسال شد`,
        r.ok === false ? 'err' : 'ok'
      );
    } catch (e: any) {
      showToast(e?.message || `خطا در ارسال فرمان شماره ${num}`, 'err');
    } finally {
      setBusyLocker(null);
    }
    refresh();
  };

  const syncLockers = async () => {
    if (syncingLockers) return;
    setSyncingLockers(true);
    try {
      const r = await apiPost<{ ok: boolean; allowNonLoopbackHardware?: boolean; message?: string }>('/api/lockers/sync');
      showToast(
        r.message || 'وضعیت کمدها و بردها همگام‌سازی شد',
        !r.allowNonLoopbackHardware || r.ok === false ? 'err' : 'ok'
      );
    } catch (e: any) {
      showToast(e?.message || 'خطا در همگام‌سازی کمدها', 'err');
    } finally {
      setSyncingLockers(false);
    }
    refresh();
  };

  const openTestSimulation = (mode: 'allowed' | 'blocked') => {
    const nowFa = new Date().toLocaleTimeString('fa-IR', { hour12: false });
    if (mode === 'allowed') {
      const m = data.members.find((x) => x.status === 'Active') || data.members[0];
      const freeLocker = data.lockers.find((l) => l.status === 'Available')?.number ?? 12;
      setLiveSheet({
        isAllowed: true,
        isGraceActive: false,
        actionType: 'checkin',
        memberId: m?.id ?? null,
        memberCode: m?.memberCode || 'M-01042',
        fullName: m?.fullName || 'امیرحسین کریمی',
        phoneNumber: m?.phone || '09123456789',
        fingerprintSlotId: 42,
        terminalName: 'ترمینال ورودی (.۱۰۱)',
        planTitle: m?.planName || 'بدنسازی هر روز',
        remainingSessions: m ? m.sessionsRemaining : 18,
        totalSessions: m ? m.sessionsTotal : 26,
        subscriptionEndJalali: m?.expiryShamsi || '۱۴۰۵/۱۰/۲۰',
        debtToman: m ? m.debtAmount : 0,
        hasInsurance: m ? m.hasInsurance : true,
        assignedLockerNumber: freeLocker,
        scannedAt: nowFa,
        totalGraceDaysHistory: m ? m.graceDaysUsed : 0,
        statusHeadline: `ورود مجاز • کمد ${faNum(freeLocker)} باز شد`,
        autoDismissSeconds: 6,
      });
    } else {
      const m = data.members.find((x) => x.status === 'Expired') || data.members[0];
      setLiveSheet({
        isAllowed: false,
        isGraceActive: false,
        actionType: 'blocked',
        memberId: m?.id ?? null,
        memberCode: m?.memberCode || 'M-01108',
        fullName: m?.fullName || 'سعید رضایی',
        phoneNumber: m?.phone || '09352204411',
        fingerprintSlotId: 108,
        terminalName: 'ترمینال ورودی (.۱۰۱)',
        planTitle: m?.planName || 'بدنسازی ۳ روز در هفته',
        remainingSessions: m ? m.sessionsRemaining : 0,
        totalSessions: m ? m.sessionsTotal : 12,
        subscriptionEndJalali: m?.expiryShamsi || '۱۴۰۵/۰۹/۲۰',
        debtToman: m ? m.debtAmount : 1500000,
        hasInsurance: m ? m.hasInsurance : false,
        assignedLockerNumber: null,
        scannedAt: nowFa,
        totalGraceDaysHistory: m ? m.graceDaysUsed : 1,
        statusHeadline: 'ورود مسدود — شهریه یا جلسات به پایان رسیده است',
        autoDismissSeconds: 6,
      });
    }
  };

  const toggleCheckin = async (l: Locker, memberId?: number) => {
    if (busyLocker === l.number) return;
    setBusyLocker(l.number);
    try {
      const isOcc = l.status === 'Occupied' || l.status === 'Overdue';
      if (isOcc) {
        const r = await apiPost<{ ok: boolean; message?: string; sheet?: LiveCheckInSheet }>(`/api/lockers/${l.number}/checkout`);
        showToast(r.message || `خروج ثبت و شماره ${l.number} آزاد شد`);
        if (r.sheet) setLiveSheet(r.sheet);
      } else {
        const r = await apiPost<{ ok: boolean; message?: string; sheet?: LiveCheckInSheet }>(
          `/api/lockers/${l.number}/checkin`,
          memberId ? { memberId } : {}
        );
        showToast(r.message || `ورود روی شماره ${l.number} ثبت شد`);
        if (r.sheet) setLiveSheet(r.sheet);
      }
    } catch (e: any) {
      showToast(e?.message || 'خطا در ثبت تردد', 'err');
    } finally {
      setBusyLocker(null);
    }
    refresh();
  };

  const toggleEnable = async (num: number) => {
    if (busyLocker === num) return;
    setBusyLocker(num);
    try {
      const r = await apiPost(`/api/lockers/${num}/toggle`);
      showToast(r.message || `وضعیت شماره ${num} تغییر کرد`);
    } catch (e: any) {
      showToast(e?.message || 'خطا در تغییر وضعیت');
    } finally {
      setBusyLocker(null);
    }
    refresh();
  };

  const exportCsv = () => {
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
    const a = document.createElement('a');
    a.href = URL.createObjectURL(new Blob([csv], { type: 'text/csv;charset=utf-8;' }));
    a.download = 'ClubOS_Members.csv';
    a.click();
    showToast('فایل اکسل فارسی (CSV) دانلود شد');
  };

  return (
    <div className="min-h-screen flex flex-col bg-club-bg text-club-text">
      {/* Default-Hidden Slide-Over Right Drawer */}
      <SidebarDrawer
        open={menuOpen}
        onClose={() => setMenuOpen(false)}
        route={route}
        onNavigate={setRoute}
        occupiedCount={occupiedCount}
        membersCount={data.members.length}
        enabledRoutes={modulesConfig.enabledRoutes}
        clubTitle={modulesConfig.clubTitle}
        instagram={modulesConfig.instagram}
      />

      {/* Single-Line Top Command Bar */}
      <TopBar
        route={route}
        members={data.members}
        lockers={data.lockers}
        isDark={activeSkinMeta.dark}
        clubTitle={modulesConfig.clubTitle}
        showNewMemberShortcut={modulesConfig.enabledRoutes.includes('newmember')}
        onOpenMenu={() => setMenuOpen(true)}
        onToggleTheme={toggleTheme}
        onJumpMember={(id) => {
          setSelectedMemberId(id);
          setRoute('members');
        }}
        onJumpLocker={(num) => {
          setHighlightLocker(num);
          setRoute('dashboard');
          setTimeout(() => setHighlightLocker(null), 3000);
        }}
        onTestPopup={openTestSimulation}
        onNavigate={setRoute}
      />

      {/* 100% Width Workspace */}
      <main className="flex-1 p-4 md:p-5 overflow-y-auto">
        {connLost && (
          <div className="max-w-[1800px] mx-auto mb-3 rounded-xl bg-rose-500/15 border border-rose-500/40 px-4 py-2.5 flex items-center justify-between gap-3 text-[12px] font-bold text-rose-300">
            <span>ارتباط با هسته محلی ClubOS (127.0.0.1:43880) موقتاً قطع شد.</span>
            <button type="button" onClick={refresh} className="px-3 py-1 rounded-lg bg-rose-500 text-white text-[11.5px] font-extrabold">
              اتصال مجدد
            </button>
          </div>
        )}
        <motion.div
          key={route}
          initial={{ opacity: 0, y: 4 }}
          animate={{ opacity: 1, y: 0 }}
          transition={{ duration: 0.12, ease: 'easeOut' }}
        >
            {route === 'dashboard' && (
              <DashboardPage
                data={data}
                highlightLocker={highlightLocker}
                busyLocker={busyLocker}
                syncing={syncingLockers}
                onRefresh={refresh}
                onSyncLockers={syncLockers}
                onOpenHardwareSetup={() => {
                  setSettingsTab('hardware');
                  setRoute('settings');
                }}
                onNavigate={setRoute}
                onOpenRelay={openRelay}
                onToggleCheckin={toggleCheckin}
                onToggleEnable={toggleEnable}
                onSaveDensity={saveDensity}
              />
            )}
            {route === 'members' && (
              <MembersPage
                data={data}
                selectedMemberId={selectedMemberId}
                onSelectMember={setSelectedMemberId}
                onNavigate={setRoute}
                onRenew={async (id) => {
                  try {
                    const r = await apiPost(`/api/members/${id}/renew`);
                    showToast(r.message || 'اشتراک تمدید شد');
                  } catch (e: any) {
                    showToast(e?.message || 'خطا در تمدید اشتراک');
                  }
                  await refresh();
                }}
                onReserveLocker={async (id, lockerNumber) => {
                  try {
                    const r = await apiPost(`/api/members/${id}/reserve-locker`, {
                      locker_number: lockerNumber,
                    });
                    showToast(r.message || 'رزرو ثبت شد');
                  } catch (e: any) {
                    showToast(e?.message || 'خطا در ثبت رزرو');
                  }
                  await refresh();
                }}
                onUnreserveLocker={async (id) => {
                  try {
                    const r = await apiPost(`/api/members/${id}/unreserve-locker`);
                    showToast(r.message || 'رزرو اختصاصی لغو شد');
                  } catch (e: any) {
                    showToast(e?.message || 'خطا در لغو رزرو');
                  }
                  await refresh();
                }}
                onToggleInsurance={async (id, hasInsurance) => {
                  try {
                    const r = await apiPost(`/api/members/${id}/insurance`, { hasInsurance });
                    showToast(r.message || 'وضعیت بیمه بروزرسانی شد');
                  } catch (e: any) {
                    showToast(e?.message || 'خطا در بروزرسانی بیمه');
                  }
                  await refresh();
                }}
                onSettleDebt={async (id, amountToman) => {
                  try {
                    const r = await apiPost(`/api/members/${id}/settle-debt`, {
                      amountToman: amountToman || 0,
                    });
                    showToast(r.message || 'بدهی تسویه شد');
                  } catch (e: any) {
                    showToast(e?.message || 'خطا در تسویه بدهی');
                  }
                  await refresh();
                }}
                onGrantGrace={async (id, days) => {
                  try {
                    const r = await apiPost(`/api/members/${id}/grace`, { days });
                    showToast(r.message || `${days} روز مهلت ثبت شد`);
                  } catch (e: any) {
                    showToast(e?.message || 'خطا در ثبت مهلت موقت', 'err');
                  }
                  await refresh();
                }}
                onRefreshMemberData={refresh}
                onNotify={showToast}
                onExportCsv={exportCsv}
              />
            )}
            {route === 'newmember' && (
              <NewMemberPage
                plansConfig={modulesConfig.plans}
                onCreateMember={async (payload) => {
                  const r = await apiPost('/api/members', payload);
                  showToast(r.message || 'عضو جدید ثبت شد');
                  await refresh();
                  setRoute('members');
                }}
              />
            )}
            {route === 'reports' && <ReportsPage data={data} onExportCsv={exportCsv} />}
            {route === 'assistant' && <AssistantPage />}
            {route === 'devices' && (
              <DevicesPage
                data={data}
                onTestBoardRelay={openRelay}
                onOpenAutoConnect={() => {
                  setSettingsTab('hardware');
                  setRoute('settings');
                }}
              />
            )}
            {route === 'migration' && (
              <MigrationPage
                data={data}
                onCreateBackup={async () => {
                  try {
                    const r = await apiPost('/api/backups/create');
                    showToast(r.message || 'بکاپ جدید ایجاد و تایید شد');
                  } catch (e: any) {
                    showToast(e?.message || 'خطا در ایجاد بکاپ');
                  }
                  await refresh();
                }}
                onMigrationComplete={async () => {
                  showToast('اطلاعات برنا با موفقیت وارد سیستم شد');
                  await refresh();
                }}
              />
            )}
            {route === 'settings' && (
              <SettingsPage
                activeSkin={data.settings.activeSkin}
                lockerSize={data.settings.lockerSize}
                activeTab={settingsTab}
                onChangeTab={setSettingsTab}
                onSelectSkin={setSkin}
                onChangeDensity={saveDensity}
                onTestBoardRelay={openRelay}
                onNotify={showToast}
              />
            )}
        </motion.div>
      </main>

      <CheckinModal
        sheet={liveSheet}
        onOpenLocker={(lockerNum) => openRelay(lockerNum)}
        onViewMember={(id) => {
          setSelectedMemberId(id);
          setRoute('members');
        }}
        onGrantGrace={async (memberId, days) => {
          try {
            const r = await apiPost(`/api/members/${memberId}/grace`, { days });
            showToast(r.message || `${days} روز مهلت موقت ثبت شد`);
            setLiveSheet((cur) =>
              cur
                ? {
                    ...cur,
                    isAllowed: true,
                    isGraceActive: true,
                    actionType: 'checkin',
                    remainingSessions: Math.max(1, days),
                    totalGraceDaysHistory: cur.totalGraceDaysHistory + days,
                    statusHeadline: `مهلت ${days} روزه ثبت شد و مجوز ورود صادر گردید`,
                  }
                : null
            );
            refresh();
          } catch (e: any) {
            showToast(e?.message || 'خطا در ثبت مهلت موقت', 'err');
          }
        }}
        onClose={() => {
          if (liveSheet) {
            setLiveSheet(null);
            apiPost('/api/checkin/dismiss').catch(() => {});
          }
        }}
      />

      <AnimatePresence>
        {toast && (
          <motion.div
            initial={{ opacity: 0, y: 14, scale: 0.96 }}
            animate={{ opacity: 1, y: 0, scale: 1 }}
            exit={{ opacity: 0, y: 10, scale: 0.96 }}
            className={`fixed bottom-5 left-5 z-50 max-w-md px-4 py-3 rounded-xl bg-club-recessed/95 backdrop-blur-md border-2 text-[12.5px] font-extrabold shadow-[0_18px_40px_rgba(0,0,0,0.65)] leading-relaxed ${
              toast.kind === 'err' ? 'border-rose-500 text-club-danger' : 'border-club-primary text-club-text'
            }`}
          >
            {toast.text}
          </motion.div>
        )}
      </AnimatePresence>
    </div>
  );
};
