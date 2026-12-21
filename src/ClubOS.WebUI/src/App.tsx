import React from 'react';
import { RefreshCw } from 'lucide-react';
import { SKINS } from '@shared/types/clubos';
import { ClubOsProvider, useClubOs } from '@shared/context/ClubOsContext';
import { Button, EmptyState, ErrorBoundary, ToastContainer } from '@shared/ui';
import { SidebarDrawer } from '@layout/SidebarDrawer';
import { TopBar } from '@layout/TopBar';
import { CheckinModal } from '@layout/CheckinModal';
import { DashboardPage } from '@features/dashboard/DashboardPage';
import { MembersPage } from '@features/members/MembersPage';
import { NewMemberPage } from '@features/members/NewMemberPage';
import { ReportsPage } from '@features/reports/ReportsPage';
import { AssistantPage } from '@features/assistant/AssistantPage';
import { DevicesPage } from '@features/devices/DevicesPage';
import { MigrationPage } from '@features/migration/MigrationPage';
import { SettingsPage } from '@features/settings/SettingsPage';

const AppShell: React.FC = () => {
  const {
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
    dismissToast,
    refresh,
    setSkin,
    toggleTheme,
    openRelay,
    toggleCheckin,
    toggleEnable,
    exportCsv,
    runAction,
  } = useClubOs();

  if (!data) {
    return (
      <div className="min-h-screen flex items-center justify-center p-6 bg-club-bg text-club-text">
        {bootError ? (
          <EmptyState
            title="خطا در اتصال به سرویس پذیرش"
            description={bootError}
            action={
              <Button variant="primary" icon={<RefreshCw className="w-4 h-4" />} onClick={refresh}>
                تلاش مجدد
              </Button>
            }
          />
        ) : (
          <div className="text-club-muted text-sm font-bold">
            در حال اتصال به هسته .NET 8 ClubOS (127.0.0.1:43880)...
          </div>
        )}
      </div>
    );
  }

  const activeSkinMeta = SKINS.find((s) => s.key === data.settings.activeSkin) || SKINS[0];
  const occupiedCount = data.lockers.filter(
    (l) => l.status === 'Occupied' || l.status === 'Overdue'
  ).length;

  return (
    <div className="min-h-screen flex flex-col bg-club-bg text-club-text">
      <SidebarDrawer
        open={menuOpen}
        onClose={() => setMenuOpen(false)}
        route={route}
        onNavigate={setRoute}
        occupiedCount={occupiedCount}
        membersCount={data.members.length}
      />

      <TopBar
        route={route}
        members={data.members}
        lockers={data.lockers}
        isDark={activeSkinMeta.dark}
        onOpenMenu={() => setMenuOpen(true)}
        onToggleTheme={toggleTheme}
        onJumpMember={jumpToMember}
        onJumpLocker={jumpToLocker}
        onTestPopup={(m) => setPopupMode(m)}
        onNavigate={setRoute}
      />

      <main className="flex-1 p-5 overflow-y-auto">
        <ErrorBoundary key={route} fallbackTitle="خطا در بارگذاری این صفحه">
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
              onRenew={(id) => runAction(`/api/members/${id}/renew`, {}, 'اشتراک تمدید شد')}
              onReserveLocker={(id) =>
                runAction(`/api/members/${id}/reserve-locker`, { locker_number: 77 }, 'کمد رزروی تخصیص یافت')
              }
              onSettleDebt={(id) => runAction(`/api/members/${id}/settle-debt`, {}, 'بدهی تسویه شد')}
              onGrantGrace={(id, days) =>
                runAction(`/api/members/${id}/grace`, { days }, `${days} روز مهلت ثبت شد`)
              }
              onExportCsv={exportCsv}
            />
          )}
          {route === 'newmember' && (
            <NewMemberPage
              onCreateMember={async (payload) => {
                const ok = await runAction('/api/members', payload, 'عضو جدید ثبت شد');
                if (ok) setRoute('members');
              }}
            />
          )}
          {route === 'reports' && <ReportsPage data={data} onExportCsv={exportCsv} />}
          {route === 'assistant' && <AssistantPage />}
          {route === 'devices' && <DevicesPage data={data} onTestBoardRelay={openRelay} />}
          {route === 'migration' && (
            <MigrationPage
              data={data}
              onCreateBackup={() => runAction('/api/backups/create', {}, 'بکاپ جدید ایجاد و تایید شد')}
            />
          )}
          {route === 'settings' && (
            <SettingsPage activeSkin={data.settings.activeSkin} onSelectSkin={setSkin} />
          )}
        </ErrorBoundary>
      </main>

      <CheckinModal mode={popupMode} onClose={() => setPopupMode(null)} />
      <ToastContainer toasts={toasts} onDismiss={dismissToast} />
    </div>
  );
};

export const App: React.FC = () => (
  <ErrorBoundary fallbackTitle="خطای بحرانی در پوسته ClubOS">
    <ClubOsProvider>
      <AppShell />
    </ClubOsProvider>
  </ErrorBoundary>
);
