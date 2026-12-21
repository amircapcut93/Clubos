# ClubOS Pluggable Theme & Layout Packs (`src/themes/`)

This directory decouples **visual styling and layout structure** from ClubOS business logic and API contracts so any future AI agent or designer can swap the entire UI look safely.

## How to add a new Theme Pack

1. Create a folder: `src/themes/<my-pack>/`
2. Add two files:
   - `manifest.json` — defines `id`, `name`, `tagline`, `description`, `defaultSkinKey`, `isDark`, `previewSwatches`, and `layout` (`shell`, `lockerStyle`, `checkinStyle`, `dashboardOnlyKpi`, `contextualUndo`, `hubs`).
   - `theme.css` — scoped CSS rules under `[data-theme-pack="<my-pack>"] { ... }`.
3. Import and register the manifest and CSS in `src/themes/registry.ts`.

## Rules (Never Violate)
- Keep all API calls and state strictly in `src/api/`, `src/context/`, and page controllers.
- **Always preserve the locker card power toggle (`[data-power-toggle]`, `⏻`)** on every card.
- Never hardcode secrets or change hardware safety guards (`AllowNonLoopbackHardware`).
