import type { MobileLiveEvent } from './types';

export interface SseHandle {
  close: () => void;
}

const KNOWN_EVENTS = [
  'checkin',
  'member_checkin',
  'checkin_denied',
  'locker_opened',
  'locker_checkout',
  'locker_enabled',
  'locker_disabled',
];

export function connectMobileSse(
  baseUrl: string,
  token: string,
  onEvent: (evt: MobileLiveEvent) => void,
  onStatus?: (connected: boolean) => void
): SseHandle {
  let closed = false;
  let es: EventSource | null = null;
  let retryTimer: ReturnType<typeof setTimeout> | null = null;
  let backoff = 1500;

  const open = () => {
    if (closed || !baseUrl || !token) return;
    const url = `${baseUrl}/api/mobile/events/stream?token=${encodeURIComponent(token)}`;
    try {
      es = new EventSource(url);
    } catch {
      onStatus?.(false);
      return;
    }

    es.addEventListener('connected', () => {
      backoff = 1500;
      onStatus?.(true);
    });

    const handlePayload = (raw: MessageEvent) => {
      try {
        const parsed = JSON.parse(raw.data) as MobileLiveEvent;
        if (parsed && parsed.title) onEvent(parsed);
      } catch {}
    };

    for (const evName of KNOWN_EVENTS) {
      es.addEventListener(evName, handlePayload as EventListener);
    }
    es.onmessage = handlePayload;

    es.onerror = () => {
      onStatus?.(false);
      if (es) {
        es.close();
        es = null;
      }
      if (!closed) {
        retryTimer = setTimeout(open, backoff);
        backoff = Math.min(backoff * 1.6, 12000);
      }
    };
  };

  open();

  return {
    close() {
      closed = true;
      if (retryTimer) clearTimeout(retryTimer);
      if (es) {
        es.close();
        es = null;
      }
    },
  };
}
