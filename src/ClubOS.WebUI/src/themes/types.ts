import type { RouteKey } from '../types/clubos';

export type ShellVariant = 'drawer-minimal' | 'icon-rail' | 'top-tabs' | 'floating-dock';
export type LockerVariant = 'anodized-clean' | 'pos-ultra-compact' | 'board-grouped';
export type CheckinPanelStyle = 'floating-toast' | 'modal';

export interface HubDefinition {
  id: string;
  label: string;
  sub: string;
  targetRoute: RouteKey;
  matchRoutes: RouteKey[];
  iconKey: 'reception' | 'members' | 'reports' | 'tech';
}

export interface ThemePackManifest {
  id: string;
  name: string;
  tagline: string;
  description: string;
  defaultSkinKey: string;
  isDark: boolean;
  previewSwatches: {
    bg: string;
    surface: string;
    primary: string;
    secondary: string;
  };
  layout: {
    shell: ShellVariant;
    lockerStyle: LockerVariant;
    checkinStyle: CheckinPanelStyle;
    dashboardOnlyKpi: boolean;
    contextualUndo: boolean;
    showGlobalSearchInTopBar: boolean;
    showNewMemberInTopBar: boolean;
    defaultCompactLockers: boolean;
    hubs: HubDefinition[];
  };
}
