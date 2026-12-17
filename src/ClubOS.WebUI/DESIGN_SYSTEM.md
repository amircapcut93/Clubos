# ClubOS (ALPHA FITNESS GYM) — Industrial Hardware & Reception Deck Design System

> **Version:** 4.0.0 ("Anodized Field Deck")  
> **Brand:** `ALPHA FITNESS GYM` (`@alpha_gymmmm`)  
> **Platform:** `.NET 8 + WPF WebView2` • `127.0.0.1:43880` • Full Persian RTL (`dir="rtl"`)  
> **Philosophy:** Linear Precision + Apple Human Interface Clarity + Teenage Engineering Field-Series Tactile Hardware. **Zero AI Slop.**

---

## 1. Core Design Principles

1. **Sub-0.5s Reception Scannability:** Reception staff glance from a standing desk or barcode/fingerprint terminal. Every locker card communicates state by **full-surface anodized color + physical LED beacon + oversized numeric identifier** (`۱..۸۴`).
2. **Zero Clutter / 100% Locker Deck Width:** Navigation lives inside a default-hidden right-side slide-over drawer (`☰`). The top command bar is strictly single-line (`56px`).
3. **Industrial Hardware Honesty:** Beveled aluminum edges (`inset 0 1px 0` top chamfer, `inset 0 -2px 0` bottom depth shadow), machined recessed filter wells, and tactile `scale(0.98)` press physics. No generic rainbow gradients, decorative blobs, or hollow glassmorphism clutter.
4. **100% Offline Persian RTL:** Bundled `@fontsource/vazirmatn` (`400..900`) ensures zero dependency on external CDNs. Every number, time, IP, currency, and counter enforces `font-variant-numeric: tabular-nums` (`tnum`) and Persian digits (`۰-۹`) where appropriate.

---

## 2. Typography & Numeric Discipline

| Role | Font | Weight | Size | Tracking / Variant |
|---|---|---|---|---|
| **Locker Hero Number** | `Vazirmatn` | `900` (`Black`) | `34px` (std) / `26px` (compact) | `tabular-nums`, `line-height: 1`, **NO «کمد» label** |
| **Page Title** | `Vazirmatn` | `900` | `20px` | `-0.02em` |
| **Section / Card Title** | `Vazirmatn` | `800` | `14px–15px` | `line-height: 1.35` |
| **Body / Table Row** | `Vazirmatn` | `500–700` | `12.5px–13px` | `line-height: 1.5` |
| **Hardware Telemetry / IP** | `ui-monospace, Consolas` | `600–700` | `11px–12px` | `dir="ltr"`, `tabular-nums` |
| **KPI Counter** | `Vazirmatn` | `900` | `24px–28px` | `tabular-nums` |

---

## 3. Curated AAA Skins (`data-skin`)

All four flagship skins pass WCAG AA/AAA text contrast while keeping anodized hardware locker cards vivid and unmistakable on both dark studio and clean daylight surfaces.

| Key | Name | Mode | `--club-bg` | `--club-surface` | `--club-text` | `--club-primary` | Contrast Ratio (Text/Surface) |
|---|---|---|---|---|---|---|---|
| `alpha-dark` | **آبسیدین استودیو (Obsidian Studio)** | Dark | `#090A0D` | `#111318` | `#F4F5F8` | `#10B981` | **16.4:1 (AAA)** |
| `obsidian-coral` | **کربن صنعتی (Carbon Field)** | Dark | `#0C0C0E` | `#141417` | `#FAFAFA` | `#FF5722` | **16.9:1 (AAA)** |
| `alabaster-studio` | **کاغذ معماری روز (Daylight Paper)** | Light | `#F2F1ED` | `#FFFFFF` | `#111215` | `#E04324` | **18.6:1 (AAA)** |
| `midnight-gold` | **تیتانیوم طلایی (Titanium VIP)** | Dark | `#0A0C10` | `#12151C` | `#F8FAFC` | `#EAB308` | **16.7:1 (AAA)** |

*(Legacy alias `[data-skin="arctic-light"]` is preserved in CSS and mapped to a high-contrast `#EEF2F6` / `#FFFFFF` / `#0F172A` daylight palette.)*

---

## 4. Anodized Matte Hardware Locker Cards (Locked Spec)

Each of the 84 locker cards uses a **dominant full-surface metallic anodized gradient** with machined bevel shadows and a physical LED status bezel:

| State | Surface Gradient | Border | LED Dot & Glow | Text Polarity |
|---|---|---|---|---|
| **Available (آزاد)** | `#114B3C → #0A3328` | `1.5px solid #269E7B` | `#34D399` + `0 0 8px #34D399` | `#ECFDF5` |
| **Occupied (پر)** | `#631729 → #3F0D19` | `1.5px solid #E14968` | `#FB7185` + `0 0 8px #FB7185` | `#FFF1F2` |
| **Overdue (معوق)** | `#881337 → #4C0519` | `1.5px solid #FDA4AF` | `#FF2D55` pulsing beacon + halo | `#FFF1F2` |
| **Reserved (رزروی)** | `#5C3D0E → #3B2507` | `1.5px solid #D99B26` | `#FBBF24` + `0 0 8px #FBBF24` | `#FFFBEB` |
| **Disabled (غیرفعال)** | `#272A30 → #1B1D22` | `1.5px dashed #52525B` | `#52525B` (LED off) | `#A1A1AA` |

### Mandatory Locker Card Anatomy
1. **Top Row:** Oversized Persian number ONLY (`{faNum(number)}`) on the right + Machined LED status pill (`آزاد` / `پر` / `معوق` / `رزروی` / `غیرفعال`) on the left. **The word «کمد» MUST NOT appear anywhere on the card.**
2. **Middle Row:** Member name (or reserved owner / subtle status subtitle) + tabular check-in timestamp (`ورود ۱۸:۴۲`).
3. **Bottom Control Row (Single-line):**
   - `باز کردن` (`POST /api/lockers/{n}/open`)
   - `تردد` / `ورود` / `خروج` (Check-in drawer / quick check-in / check-out)
   - **`⏻` Power Toggle (`button[data-power-toggle]`)**: **Always visible, clickable, and untouched in behavior (`POST /api/lockers/{n}/toggle`), even when the locker is Disabled.**

---

## 5. Spacing, Elevation & Motion Physics

- **Spacing Scale:** `4px` base unit (`gap-1.5` = 6px, `gap-2.5` = 10px, `gap-4` = 16px, `p-4` = 16px, `p-5` = 20px).
- **Border Radii:** Outer Deck Panels `16px`, Anodized Locker Cards `13px`, Hardware Buttons `8px`, Status Pills `9999px`.
- **Motion Physics (`framer-motion`):**
  - Navigation Drawer & Check-In Slide-Over: Spring `{ type: 'spring', stiffness: 420, damping: 36, mass: 0.9 }`.
  - Page View Transitions: Subtle `opacity: 0 → 1`, `y: 6 → 0` over `160ms` (`easeOut`).
  - Hardware Button Press: `active:scale-[0.97]` tactile feedback.
