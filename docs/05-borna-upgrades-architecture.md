# Club OS — Borna-Inspired Upgrades Architecture & Bridge Contract

This document summarizes the 5 clean-room capabilities added in `feat/borna-inspired-upgrades`, aligned with Homa Rayan Borna v7.31 operational workflows and cutover requirements.

## 1. Environment Variables

| Variable | Default (Dev) | Purpose |
| --- | --- | --- |
| `CLUBOS_BRIDGE_SECRET` | `clubos-dev-bridge-token` | Shared secret for validating `X-Bridge-Token` (supports both exact token match and HMAC-SHA256 signed `bridgeId:unixSeconds:hexSignature` with 5-minute replay window). |

## 2. Non-Destructive Schema Evolution

Club OS uses EF Core 8 with idempotent SQL Server schema evolution in `DatabaseInitializer.EnsureInitializedAsync(...)`. No destructive migrations are executed; new tables (`Disciplines`, `PlanDisciplines`, `SessionSchedules`, `SubscriptionDisciplineUsages`, `CashRegisters`, `CostCenters`, `IncomeCenters`, `LedgerEntries`, `PaymentSplits`, `RefundRecords`, `DeviceEvents`, `LockerZones`, `LockerEvents`, `MemberCredentials`, `DeviceSyncJobs`) and nullable cutover columns (`Lockers.LockerLabel`, `Lockers.LockerZoneId`, `HardwareDevices.DoorId`, `JustForShow`, `DoNotOpenLocker`, `LockerZoneId`, `LegacyExternalId`, `AttendanceRecords.DisciplineId`) are created automatically on startup.

## 3. Local Hardware Bridge Contract (`hw_bridge_agent`)

Club OS Core never touches serial ports, Win32 DLLs, or proprietary biometric SDKs directly. A LAN sidecar bridge connects via:

- **WebSocket**: `ws://127.0.0.1:43880/ws/bridge/events` with header `X-Bridge-Token: <signed_token>` (or `?token=<signed_token>`).
- **HTTP Fallback**:
  - `POST /api/v1/devices/:id/heartbeat`
  - `GET /api/v1/bridge/pending`
  - `POST /api/v1/bridge/ack`
  - `POST /api/v1/devices/:id/command`

### Running the Mock Hardware Bridge
```bash
node scripts/mock-hardware-bridge.mjs
```

## 4. Borna LockerPatch Stability Guardrails (`hw_smart_lockers`)

Enforced in `ResilientWifiLockerController` and `HardwareBridgeAndBiometricsService`:
- Hard TCP timeouts: `connect = 1500ms`, `send = 1500ms`, `receive = 1500ms`
- Smart retry on failure only: `max_attempts = 3`, `retry_delay = 150ms`, stop immediately on first success
- Per-locker debounce: `1500ms` (prevents ESP8266 lwIP backlog overflow)
- Per-controller pacing: `min_inter_command_gap = 60ms`
- TTL caches: settings = `30s`, locker-to-controller mapping = `60s`
- Protocols supported: `HttpGetLegacy` (Wi-Fi Ver1), `TcpRawPort80` (Wi-Fi Ver2), `RfmWirelessRelay`, `LocalBridgeWebSocket`
