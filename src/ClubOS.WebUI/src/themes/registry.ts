import type { ThemePackManifest } from './types';
import softGlassManifest from './soft-glass/manifest.json';
import industrialMatteManifest from './industrial-matte/manifest.json';
import daylightStudioManifest from './daylight-studio/manifest.json';

import './soft-glass/theme.css';
import './industrial-matte/theme.css';
import './daylight-studio/theme.css';

export const DEFAULT_THEME_PACK_ID = 'soft-glass';

export const THEME_PACKS: ThemePackManifest[] = [
  softGlassManifest as ThemePackManifest,
  industrialMatteManifest as ThemePackManifest,
  daylightStudioManifest as ThemePackManifest,
];

export function resolveThemePack(id?: string | null): ThemePackManifest {
  if (!id) return THEME_PACKS[0];
  return THEME_PACKS.find((p) => p.id === id) ?? THEME_PACKS[0];
}
