import React, { useCallback, useEffect, useState } from 'react';
import type { BootstrapData, Locker, RouteKey } from './types/clubos';
import { SKINS } from './types/clubos';
import { apiPost, fetchBootstrap } from './api/client';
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
import { SettingsPage } from './pages/SettingsPage';

declare global {
  interface Window {
    __CLUBOS_NAV__?: (r: RouteKey) => void;
    __CLUBOS_SET_MENU__?: (open: boolean) => void;
  }
}

export const App: React.FC = () => {
  const [data, setData] = useState<BootstrapData | null>(null);
  const [route, setRoute] = useState<RouteKey>(() => {
    const params = new URLSearchParams(window.location.search);
    const r = (params.get('route') || '').toLowerCase() as RouteKey;
    const valid: RouteKey[] = ['dashboard', 'members', 'newmember', 'reports', 'assistant', 'devices', 'migration', 'settings'];
    return valid.includes(r) ? r : 'dashboard';
  });
  const [menuOpen, setMenuOpen] = useState(false);
  const [selectedMemberId, setSelectedMemberId] = useState<number | null>(null);
  const [highlightLocker, setHighlightLocker] = useState<number | null>(null);
  const [popupMode, setPopupMode] = useState<'allowed' | 'blocked' | null>(null);
  const [toast, setToast] = useState<string | null>(null);

  const showToast = useCallback((msg: string) => {
    setToast(msg);
    setTimeout(() => setToast((cur) => (cur === msg ? null : cur)), 2800);
  }, []);

  const refresh = useCallback(async () => {
    try {
      const boot = await fetchBootstrap();
      setData(boot);
      const skin = boot.settings.activeSkin || 'alpha-dark';
      boot.settings.activeSkin = skin;
      document.documentElement.setAttribute('data-skin', skin);
    } catch (e) {
      console.error('Bootstrap error:', e);
    }
  }, []);

  useEffect(() => {
    refresh();
    window.__CLUBOS_NAV__ = (r) => { setRoute(r); setMenuOpen(false); };
    window.__CLUBOS_SET_MENU__ = (o) => setMenuOpen(o);
  }, [refresh]);

  if (!data) {
    return (
      <div className="min-h-screen flex items-center justify-center text-club-muted text-sm font-bold">
        در حال اتصال به هسته .NET 8 ClubOS (127.0.0.1:43880)...
      </div>
    );
  }

  const activeSkinMeta = SKINS.find((s) => s.key === data.settings.activeSkin) || SKINS[0];
  const occupiedCount = data.lockers.filter((l) => l.status === 'Occupied' || l.status === 'Overdue').length;

  const setSkin = async (skinKey: string) => {
    document.documentElement.setAttribute('data-skin', skinKey);
    setData((prev) => (prev ? { ...prev, settings: { ...prev.settings, activeSkin: skinKey } } : prev));
    await apiPost('/api/settings/skin', { skin: skinKey }).catch(() => {});
    showToast(`پوسته به ${skinKey} تغییر یافت`);
  };

  const toggleTheme = () => setSkin(activeSkinMeta.dark ? 'alabaster-studio' : 'obsidian-coral');

  const openRelay = async (num: number) => {
    const r = await apiPost(`/api/lockers/${num}/open`);
    showToast(r.message || `فرمان باز کردن کمد ${num} ارسال شد`);
    refresh();
  };

  const toggleCheckin = async (l: Locker) => {
    const endpoint = l.status === 'Occupied' || l.status === 'Overdue' ? 'checkout' : 'checkin';
    const r = await apiPost(`/api/lockers/${l.number}/${endpoint}`);
    showToast(r.message || `وضعیت کمد ${l.number} بروزرسانی شد`);
    refresh();
  };

  const toggleEnable = async (num: number) => {
    const r = await apiPost(`/api/lockers/${num}/toggle`);
    showToast(r.message || `وضعیت فعال/غیرفعال کمد ${num} تغییر کرد`);
    refresh();
  };

  const exportCsv = () => {
    const rows = [
      ['کد', 'نام', 'موبایل', 'رشته', 'جلسات', 'پرداختی', 'بدهی'],
      ...data.members.map((m) => [m.id, m.fullName, m.phone, m.planName, `${m.sessionsRemaining}/${m.sessionsTotal}`, m.paidAmount, m.debtAmount]),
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
      {/* Hidden-by-default Slide-Over Hamburger Drawer */}
      <SidebarDrawer
        open={menuOpen}
        onClose={() => setMenuOpen(false)}
        route={route}
        onNavigate={setRoute}
        occupiedCount={occupiedCount}
        membersCount={data.members.length}
      />

      {/* Full-Width Top Command Bar */}
      <TopBar
        route={route}
        members={data.members}
        lockers={data.lockers}
        isDark={activeSkinMeta.dark}
        onOpenMenu={() => setMenuOpen(true)}
        onToggleTheme={toggleTheme}
        onJumpMember={(id) => { setSelectedMemberId(id); setRoute('members'); }}
        onJumpLocker={(num) => { setHighlightLocker(num); setRoute('dashboard'); setTimeout(() => setHighlightLocker(null), 3000); }}
        onTestPopup={(m) => setPopupMode(m)}
        onNavigate={setRoute}
      />

      {/* Full-Width Workspace */}
      <main className="flex-1 p-5 overflow-y-auto">
        {route === 'dashboard' && (
          <DashboardPage
            data={data}
            highlightLocker={highlightLocker}
            onRefresh={refresh}
            onNavigate={setRoute}
            onOpenRelay={openRelay}
            onToggleCheckin={toggleCheckin}
            onToggleEnable={toggleEnable}
          />
        )}
        {route === 'members' && (
          <MembersPage
            data={data}
            selectedMemberId={selectedMemberId}
            onSelectMember={setSelectedMemberId}
            onNavigate={setRoute}
            onRenew={async (id) => {
              const r = await apiPost(`/api/members/${id}/renew`);
              showToast(r.message || 'اشتراک تمدید شد');
              refresh();
            }}
            onReserveLocker={async (id) => {
              const r = await apiPost(`/api/members/${id}/reserve-locker`, { locker_number: 77 });
              showToast(r.message || 'کمد رزروی تخصیص یافت');
              refresh();
            }}
            onSettleDebt={async (id) => {
              const r = await apiPost(`/api/members/${id}/settle-debt`);
              showToast(r.message || 'بدهی تسویه شد');
              refresh();
            }}
            onGrantGrace={async (id, days) => {
              const r = await apiPost(`/api/members/${id}/grace`, { days });
              showToast(r.message || `${days} روز مهلت ثبت شد`);
              refresh();
            }}
            onExportCsv={exportCsv}
          />
        )}
        {route === 'newmember' && (
          <NewMemberPage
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
        {route === 'devices' && <DevicesPage data={data} onTestBoardRelay={openRelay} />}
        {route === 'migration' && (
          <MigrationPage
            data={data}
            onCreateBackup={async () => {
              const r = await apiPost('/api/backups/create');
              showToast(r.message || 'بکاپ جدید ایجاد و تایید شد');
              refresh();
            }}
          />
        )}
        {route === 'settings' && <SettingsPage activeSkin={data.settings.activeSkin} onSelectSkin={setSkin} />}
      </main>

      <CheckinModal mode={popupMode} onClose={() => setPopupMode(null)} />

      {toast && (
        <div className="fixed bottom-5 left-5 z-50 px-4 py-2.5 rounded-xl bg-club-surface border border-club-primary/50 text-[12.5px] font-bold shadow-2xl">
          {toast}
        </div>
      )}
    </div>
  );
};
