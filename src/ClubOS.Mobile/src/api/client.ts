import type {
  AttendanceItem,
  ComprehensiveReportDto,
  ConnectionMode,
  DashboardSummaryDto,
  HardwareBoardDto,
  LockerTileDto,
  MemberDetailDto,
  MemberListItemDto,
  MobileAuditEntry,
  PairingConfig,
  PingResponse,
} from './types';

export class MobileApiError extends Error {
  status: number;
  code?: string;
  constructor(message: string, status: number, code?: string) {
    super(message);
    this.status = status;
    this.code = code;
  }
}

export class ClubOsMobileClient {
  private cfg: PairingConfig;
  private activeBase: string;
  private mode: ConnectionMode = 'offline';
  private onModeChange?: (mode: ConnectionMode, activeBase: string) => void;

  constructor(cfg: PairingConfig, onModeChange?: (mode: ConnectionMode, activeBase: string) => void) {
    this.cfg = cfg;
    this.activeBase = cfg.lanUrl || cfg.tailscaleUrl || this.inferOrigin();
    this.onModeChange = onModeChange;
  }

  private inferOrigin(): string {
    if (typeof window !== 'undefined' && /^https?:\/\//i.test(window.location.origin) && !window.location.origin.includes('localhost:517')) {
      return window.location.origin;
    }
    return '';
  }

  getActiveBase(): string {
    return this.activeBase;
  }

  getConnectionMode(): ConnectionMode {
    return this.mode;
  }

  getConfig(): PairingConfig {
    return this.cfg;
  }

  private setMode(mode: ConnectionMode, base: string) {
    const changed = this.mode !== mode || this.activeBase !== base;
    this.mode = mode;
    if (base) this.activeBase = base;
    if (changed && this.onModeChange) this.onModeChange(this.mode, this.activeBase);
  }

  private async fetchWithTimeout(url: string, init: RequestInit, timeoutMs: number): Promise<Response> {
    const ctrl = new AbortController();
    const timer = setTimeout(() => ctrl.abort(), timeoutMs);
    try {
      return await fetch(url, {
        ...init,
        signal: ctrl.signal,
        cache: 'no-store',
        headers: {
          Authorization: `Bearer ${this.cfg.token}`,
          ...(init.body ? { 'Content-Type': 'application/json' } : {}),
          ...(init.headers || {}),
        },
      });
    } finally {
      clearTimeout(timer);
    }
  }

  async resolveAndPing(): Promise<PingResponse> {
    const candidates: Array<{ url: string; mode: ConnectionMode; timeout: number }> = [];
    if (this.cfg.lanUrl) candidates.push({ url: this.cfg.lanUrl, mode: 'lan', timeout: 1500 });
    if (this.cfg.tailscaleUrl && this.cfg.tailscaleUrl !== this.cfg.lanUrl) {
      candidates.push({ url: this.cfg.tailscaleUrl, mode: 'tailscale', timeout: 4000 });
    }
    if (candidates.length === 0) {
      const origin = this.inferOrigin();
      if (origin) candidates.push({ url: origin, mode: 'lan', timeout: 2500 });
    }

    let lastErr: unknown = null;
    for (const c of candidates) {
      try {
        const res = await this.fetchWithTimeout(`${c.url}/api/mobile/ping`, { method: 'GET' }, c.timeout);
        const data = await res.json().catch(() => ({}));
        if (res.status === 401 || res.status === 403) {
          throw new MobileApiError(data.message || 'توکن نامعتبر یا باطل شده است.', res.status, data.code);
        }
        if (!res.ok || !data.ok) {
          throw new MobileApiError(data.message || `خطای سرور (${res.status})`, res.status, data.code);
        }
        this.setMode(c.mode, c.url);
        return data as PingResponse;
      } catch (err) {
        if (err instanceof MobileApiError && (err.status === 401 || err.status === 403)) {
          throw err;
        }
        lastErr = err;
      }
    }

    this.setMode('offline', this.activeBase);
    throw lastErr instanceof Error
      ? new MobileApiError('اتصال به هسته باشگاه (Wi-Fi و Tailscale) برقرار نشد.', 0, 'OFFLINE')
      : new MobileApiError('سرور در دسترس نیست.', 0, 'OFFLINE');
  }

  private async request<T>(path: string, init: RequestInit = {}, timeoutMs = 5000): Promise<T> {
    const tryOnce = async (base: string, tMs: number): Promise<T> => {
      const res = await this.fetchWithTimeout(`${base}${path}`, init, tMs);
      const data = await res.json().catch(() => ({}));
      if (!res.ok) {
        throw new MobileApiError(data.message || `خطا (${res.status})`, res.status, data.code);
      }
      return data as T;
    };

    try {
      return await tryOnce(this.activeBase, timeoutMs);
    } catch (err) {
      if (err instanceof MobileApiError && err.status >= 400 && err.status < 500) {
        throw err;
      }
      // Automatic failover to alternate route (LAN <-> Tailscale)
      const fallback =
        this.activeBase === this.cfg.lanUrl && this.cfg.tailscaleUrl
          ? { url: this.cfg.tailscaleUrl, mode: 'tailscale' as ConnectionMode }
          : this.activeBase === this.cfg.tailscaleUrl && this.cfg.lanUrl
            ? { url: this.cfg.lanUrl, mode: 'lan' as ConnectionMode }
            : null;
      if (fallback) {
        try {
          const result = await tryOnce(fallback.url, 4500);
          this.setMode(fallback.mode, fallback.url);
          return result;
        } catch (err2) {
          this.setMode('offline', this.activeBase);
          throw err2 instanceof MobileApiError
            ? err2
            : new MobileApiError('ارتباط با سرور قطع شد.', 0, 'OFFLINE');
        }
      }
      this.setMode('offline', this.activeBase);
      throw err instanceof MobileApiError
        ? err
        : new MobileApiError('ارتباط با سرور قطع شد.', 0, 'OFFLINE');
    }
  }

  getLockers(): Promise<{ ok: boolean; count: number; lockers: LockerTileDto[] }> {
    return this.request('/api/mobile/lockers');
  }

  openLocker(lockerNumber: number): Promise<{ ok: boolean; lockerNumber: number; elapsedMs: number; message: string }> {
    return this.request(`/api/mobile/lockers/${lockerNumber}/open`, { method: 'POST' }, 6500);
  }

  checkoutLocker(lockerNumber: number): Promise<{ ok: boolean; lockerNumber: number; message: string }> {
    return this.request(`/api/mobile/lockers/${lockerNumber}/checkout`, { method: 'POST' });
  }

  toggleLocker(
    lockerNumber: number,
    enabled: boolean,
    note = ''
  ): Promise<{ ok: boolean; lockerNumber: number; isEnabled: boolean; message: string }> {
    return this.request(`/api/mobile/lockers/${lockerNumber}/toggle`, {
      method: 'POST',
      body: JSON.stringify({ enabled, note }),
    });
  }

  getAttendances(): Promise<{ ok: boolean; activeCount: number; items: AttendanceItem[] }> {
    return this.request('/api/mobile/attendances');
  }

  getOverview(): Promise<{ ok: boolean; summary: DashboardSummaryDto }> {
    return this.request('/api/mobile/overview');
  }

  searchMembers(q: string, limit = 60): Promise<{ ok: boolean; count: number; members: MemberListItemDto[] }> {
    const qs = new URLSearchParams({ limit: String(limit) });
    if (q.trim()) qs.set('q', q.trim());
    return this.request(`/api/mobile/members?${qs.toString()}`);
  }

  getMemberDetail(id: number): Promise<{ ok: boolean; member: MemberDetailDto }> {
    return this.request(`/api/mobile/members/${id}`);
  }

  getReports(period: string): Promise<{ ok: boolean; period: string; report: ComprehensiveReportDto }> {
    return this.request(`/api/mobile/reports?period=${encodeURIComponent(period)}`);
  }

  getHardware(): Promise<{ ok: boolean; activeMobileClients: number; boards: HardwareBoardDto[] }> {
    return this.request('/api/mobile/hardware');
  }

  getAudit(limit = 100): Promise<{ ok: boolean; count: number; entries: MobileAuditEntry[] }> {
    return this.request(`/api/mobile/audit?limit=${limit}`);
  }
}
