import React, { createContext, useCallback, useContext, useEffect, useState } from 'react';
import type { ThemePackManifest } from './types';
import { DEFAULT_THEME_PACK_ID, resolveThemePack, THEME_PACKS } from './registry';

const STORAGE_KEY = 'clubos.themePack';

interface ThemePackContextValue {
  activePack: ThemePackManifest;
  packs: ThemePackManifest[];
  setThemePack: (id: string) => ThemePackManifest;
}

const ThemePackContext = createContext<ThemePackContextValue>({
  activePack: resolveThemePack(DEFAULT_THEME_PACK_ID),
  packs: THEME_PACKS,
  setThemePack: () => resolveThemePack(DEFAULT_THEME_PACK_ID),
});

export const ThemePackProvider: React.FC<{ children: React.ReactNode }> = ({ children }) => {
  const [packId, setPackId] = useState<string>(() => {
    try {
      return localStorage.getItem(STORAGE_KEY) || DEFAULT_THEME_PACK_ID;
    } catch {
      return DEFAULT_THEME_PACK_ID;
    }
  });

  const activePack = resolveThemePack(packId);

  useEffect(() => {
    if (typeof document !== 'undefined') {
      document.documentElement.setAttribute('data-theme-pack', activePack.id);
    }
  }, [activePack.id]);

  const setThemePack = useCallback((id: string) => {
    const resolved = resolveThemePack(id);
    setPackId(resolved.id);
    try {
      localStorage.setItem(STORAGE_KEY, resolved.id);
    } catch {
      // Ignore storage errors
    }
    return resolved;
  }, []);

  return (
    <ThemePackContext.Provider value={{ activePack, packs: THEME_PACKS, setThemePack }}>
      {children}
    </ThemePackContext.Provider>
  );
};

export function useThemePack(): ThemePackContextValue {
  return useContext(ThemePackContext);
}
