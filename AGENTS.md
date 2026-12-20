# ClubOS — Agent & Developer Handoff Guide (`AGENTS.md`)

This repository (`C:\Users\alpha\OpenBot\Shared\ClubOS`) is a **100% Clean-Room** `.NET 8 + WPF Blazor Hybrid (MudBlazor)` desktop application for gym membership, attendance, smart Wi-Fi lockers, analytics, and verified SQL backups.

## Mandatory Safety Rules (NEVER Violate)
1. **Live Production DB Isolation:** NEVER connect to, modify, or test against `MSSQL$SQLEXPRESS2022` or database `club`. All development/testing MUST target isolated instance `127.0.0.1,49733` (`MSSQL$BORNA_TEST`, database `ClubOS_Dev`). `DatabaseSafetyGuard` enforces this in code.
2. **Live Hardware Isolation:** NEVER send network packets to live club devices (`192.168.1.101-102`, `192.168.1.201-206`) during development/testing. Keep `Safety:AllowNonLoopbackHardware = false` in `appsettings.json` so `ResilientWifiLockerController` blocks non-loopback targets (`127.0.0.1` only).
3. **Clean-Room Rule:** NEVER copy code from legacy Borna binaries or touch hardware dongles.

## Folder & Project Map
```text
ClubOS\
├── ClubOS.sln                          # 7-project .NET 8 solution
├── AGENTS.md                           # This handoff guide for any AI agent/dev
├── README.md                           # Quick start
├── backups\                            # Verified primary SQL backups (.bak + .sha256)
├── backups-mirror\                     # Automatic secondary mirror backups
├── exports\                            # Exported Persian UTF-8 BOM CSV reports
├── installer\                          # Inno Setup 6 scripts (Phase 3)
├── docs\
│   ├── 01-architecture-and-roadmap.md  # High-level architecture
│   ├── 02-project-map-and-handoff.md   # Detailed Persian feature-to-file map
│   ├── 03-borna-legacy-lessons-and-bugs.md # Operational workflows & resolved legacy bugs from Borna
│   ├── previews\                       # UI verification screenshots
│   └── ui-inspiration\                 # External UX/UI reference screenshots
├── src\
│   ├── ClubOS.Core\                    # Entities, Enums, PersianDateHelper, Service Contracts
│   ├── ClubOS.Application\             # DTOs & Service Interfaces (IReceptionService, IReportsService)
│   ├── ClubOS.Infrastructure\          # EF Core 8 DbContext, Initializer, Reception/Reports/Backup services
│   ├── ClubOS.Hardware\                # ResilientWifiLockerController (1500ms timeout, per-IP queue, debounce)
│   ├── ClubOS.Migration\               # Legacy .bak inspector & Phase 2 migrator
│   └── ClubOS.Desktop\                 # WPF Host + Blazor Hybrid UI (Dark-First RTL MudBlazor)
└── tests\
    └── ClubOS.Tests\                   # xUnit tests (domain, hardware loopback, isolated SQL, backup, reports)
```

## Where to Edit Each Feature (Quick Cheat Sheet)
| Feature / Screen | Exact Files to Edit |
|---|---|
| **Default Hybrid UI (React 18 + Tailwind v3.1 SPA)** | `src\ClubOS.WebUI\src\` (builds via `npm run build` into `src\ClubOS.Desktop\wwwroot-react\`) |
| **Desktop WebView2 Host & Local HTTP/REST/MCP Server (`127.0.0.1:43880`)** | `src\ClubOS.Desktop\MainWindow.xaml.cs`, `src\ClubOS.Desktop\Services\ClubOsWebApiRouter.cs`, `EmbeddedMcpHttpServer.cs`, `ClubOsMcpEngine.cs` |
| **Reception Dashboard & 84 Lockers (4-color cards + resizable)** | `src\ClubOS.WebUI\src\pages\DashboardPage.tsx` (and legacy Blazor fallback `src\ClubOS.Desktop\Components\Pages\Dashboard.razor` via `--ui blazor`) |
| **Members List, Member File Drawer, Debt/Discount, Insurance, Grace +1/+2 Days, Reserved Locker** | `src\ClubOS.Desktop\Components\Pages\Members.razor`, `src\ClubOS.Infrastructure\Services\ReceptionAndBrandServices.cs` |
| **New Member Registration (Auto-paid + Debt/Discount toggle, Insurance +210k, Enter-to-next, 3 Fingerprints)** | `src\ClubOS.Desktop\Components\Pages\NewMember.razor`, `src\ClubOS.Desktop\Components\Shared\TomanInput.razor`, `src\ClubOS.Desktop\wwwroot\index.html` |
| **Individual Member Graphical Report (`/members/{id}/report`)** | `src\ClubOS.Desktop\Components\Pages\MemberReport.razor`, `src\ClubOS.Infrastructure\Services\ReportsService.cs` |
| **Live Fingerprint Check-In Pop-Up (5s auto-dismiss)** | `src\ClubOS.Desktop\Components\Shared\CheckInEntrySheet.razor`, `src\ClubOS.Desktop\LiveCheckInState.cs` |
| **Club Comprehensive Graphical Reports (`/reports` — Finance, Discounts, Insurance, Sport Plans, Lockers)** | `src\ClubOS.Desktop\Components\Pages\Reports.razor`, `src\ClubOS.Infrastructure\Services\ReportsService.cs` |
| **Built-in Local MCP Server (`127.0.0.1:43880/mcp`) & In-App AI Assistant (`/assistant`, DPAPI API Key)** | `src\ClubOS.Desktop\Components\Pages\Assistant.razor`, `src\ClubOS.Desktop\Services\ClubOsMcpEngine.cs`, `EmbeddedMcpHttpServer.cs`, `InAppAiAssistantService.cs` |
| **ALPHA FITNESS GYM Branding, Swappable Skins (`wwwroot/skins/*.css`) & Layout Customizer (`ui-layout.json`)** | `src\ClubOS.Desktop\Components\Pages\Settings.razor`, `src\ClubOS.Desktop\wwwroot\skins\`, `src\ClubOS.Desktop\wwwroot\branding\`, `src\ClubOS.Desktop\Assets\alpha-icon.ico` |
| **Backup System (CHECKSUM + VERIFYONLY + SHA-256 + Mirror) & `.bak` Migration** | `src\ClubOS.Desktop\Components\Pages\Migration.razor`, `src\ClubOS.Infrastructure\Persistence\DatabaseSafetyAndBackup.cs`, `src\ClubOS.Migration\Services\LegacyBakMigrationService.cs` |
| **Navigation Sidebar, Theme & AppBar** | `src\ClubOS.Desktop\Components\Layout\MainLayout.razor`, `src\ClubOS.Desktop\MainWindow.xaml` |
| **Database Schema & Idempotent Dev Upgrades** | `src\ClubOS.Core\Entities\*.cs`, `src\ClubOS.Infrastructure\Persistence\ClubOsDbContext.cs`, `DatabaseInitializer.cs` |
| **Wi-Fi Locker Hardware Driver** | `src\ClubOS.Hardware\Drivers\ResilientWifiLockerController.cs`, `HardwareRuntimeOptions.cs` |

## Build, Test & Launch Commands
```powershell
cd C:\Users\alpha\OpenBot\Shared\ClubOS
dotnet build ClubOS.sln -c Debug --nologo
dotnet test tests\ClubOS.Tests\ClubOS.Tests.csproj -c Debug --no-build --nologo
# Run desktop app (supports optional --route /members | /members/new | /reports | /migration | /members/0/report)
.\src\ClubOS.Desktop\bin\Debug\net8.0-windows\ClubOS.Desktop.exe --route /
```

## Known Rules & Gotchas
- **NEVER set `FlowDirection="RightToLeft"` on WPF `MainWindow.xaml`** — it mirrors the entire `WebView2` surface horizontally. Keep RTL purely in `index.html` (`dir="rtl"`) and `MudRTLProvider`.
- **SQL Server Express Backup:** `SqlBackupService` tries `WITH COMPRESSION, CHECKSUM` and automatically falls back to `WITH CHECKSUM` if Express returns error `1844`, always followed by `RESTORE VERIFYONLY WITH CHECKSUM`.
- **Idempotent Schema Updates:** When adding tables/columns to `DatabaseInitializer.EnsureInitializedAsync`, place `ALTER TABLE ... ADD` in a separate `ExecuteSqlRawAsync` call from subsequent `CREATE INDEX` / `ADD CONSTRAINT` statements.
## Modular Ownership, Frozen Legacy Paths & 5-Phase Roadmap
- **Full Blueprint:** See `docs\04-phases-and-team-ownership.md` for the 5-phase roadmap (Phase 0..4), mobile architecture (**PWA first, then Capacitor native wrap** in `src\ClubOS.Mobile\`), and zero-overlap agent ownership matrix.
- **Active Source of Truth:** `C:\ClubOS` (`.NET 8 WPF + WebView2 + React 18` in `src\ClubOS.*` and `src\ClubOS.WebUI\`).
- **Frozen / Legacy Paths (DO NOT edit or delete):** Root Tauri/Rust files (`src-tauri\`, `server-rs-src\`, root `src\api|components|pages|styles|types\`, root Vite config), legacy Blazor pages (`src\ClubOS.Desktop\Components\Pages\*.razor` except emergency `--ui blazor` fallback), and external archive folders (`Shared\ClubOS` except `backups*`, `Shared\ClubOS_Tauri_v3.1`).
- **Active Team Boundaries (Channel: `پروژه ClubOS`):**
  - **نرم افزار ساز:** `src\ClubOS.Desktop\` (WPF host, WebView2, integration, final desktop builds).
  - **مهندس بک‌اند و سرور ClubOS:** `ClubOS.Core`, `ClubOS.Application`, `ClubOS.Infrastructure`, modular refactoring of `ReceptionAndBrandServices.cs` & `ClubOsWebApiRouter.cs`, `/api/v1/` mobile server, auth, SSE/WS live events, and locker audit log.
  - **توسعه‌دهنده موبایل ClubOS:** `src\ClubOS.Mobile\` (PWA -> Capacitor mobile app for 84-locker control & executive reports).
  - **طراح رابط ClubOS:** `src\ClubOS.WebUI\` (builds to `src\ClubOS.Desktop\wwwroot-react\`).
  - **مهندس سخت‌افزار ClubOS:** `src\ClubOS.Hardware\`, Dual-NIC `LocalBindIp`, biometric terminals `.101/.102`, locker boards `.201-.206`.
  - **مهندس تست ClubOS:** `tests\ClubOS.Tests\`, Playwright/UIA QA, security guard checks, `installer\`.
  - **برنا:** Read-only Borna monitoring & `SELECT`-only sandbox migration support.