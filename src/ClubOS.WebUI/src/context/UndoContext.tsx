import React, { createContext, useCallback, useContext, useEffect, useMemo, useRef, useState } from 'react';
import { apiGet, apiPost } from '../api/client';

export const MAX_UNDO_HISTORY = 20;

export interface UndoEntry {
  id: string;
  label: string;
  createdAt?: string;
  source: 'backend' | 'local';
  /** فقط برای عملیات‌های محلی UI که از سمت فرانت‌اند بازگردانده می‌شوند */
  undo?: () => Promise<void> | void;
}

export interface RegisterUndoInput {
  id?: string;
  label: string;
  createdAt?: string;
  undo: () => Promise<void> | void;
}

interface UndoContextValue {
  entries: UndoEntry[];
  undoCount: number;
  maxHistory: number;
  canUndo: boolean;
  busy: boolean;
  backendSupported: boolean | null;
  pushUndo: (input: RegisterUndoInput) => void;
  performUndo: () => Promise<boolean>;
  syncFromBackend: () => Promise<void>;
  clearLocalUndo: () => void;
}

const UndoContext = createContext<UndoContextValue | null>(null);

function isEditableTarget(target: EventTarget | null): boolean {
  if (!(target instanceof HTMLElement)) return false;
  const tag = target.tagName.toLowerCase();
  if (tag === 'input' || tag === 'textarea' || tag === 'select') return true;
  if (target.isContentEditable) return true;
  if (target.closest('[contenteditable="true"], [contenteditable=""], [role="textbox"]')) {
    return true;
  }
  return false;
}

function normalizeBackendItems(raw: any): UndoEntry[] {
  const list: any[] = Array.isArray(raw)
    ? raw
    : Array.isArray(raw?.items)
    ? raw.items
    : Array.isArray(raw?.stack)
    ? raw.stack
    : Array.isArray(raw?.history)
    ? raw.history
    : Array.isArray(raw?.undoStack)
    ? raw.undoStack
    : [];

  return list
    .map((item: any, idx: number): UndoEntry => ({
      id: String(item?.id ?? item?.actionId ?? `srv-${idx}`),
      label: String(
        item?.label ?? item?.description ?? item?.title ?? item?.summary ?? item?.action ?? 'عملیات ثبت‌شده'
      ),
      createdAt: item?.createdAt ?? item?.time ?? item?.at ?? undefined,
      source: 'backend',
    }))
    .slice(0, MAX_UNDO_HISTORY);
}

interface UndoProviderProps {
  children: React.ReactNode;
  onRefresh: () => Promise<void> | void;
  onNotify: (text: string, kind?: 'ok' | 'err') => void;
}

export const UndoProvider: React.FC<UndoProviderProps> = ({ children, onRefresh, onNotify }) => {
  const [backendEntries, setBackendEntries] = useState<UndoEntry[]>([]);
  const [localEntries, setLocalEntries] = useState<UndoEntry[]>([]);
  const [backendSupported, setBackendSupported] = useState<boolean | null>(null);
  const [busy, setBusy] = useState(false);

  const localRef = useRef<UndoEntry[]>([]);
  const backendRef = useRef<UndoEntry[]>([]);
  const busyRef = useRef(false);
  const backendSupportedRef = useRef<boolean | null>(null);

  localRef.current = localEntries;
  backendRef.current = backendEntries;
  busyRef.current = busy;
  backendSupportedRef.current = backendSupported;

  const syncFromBackend = useCallback(async () => {
    try {
      const res = await apiGet<any>('/api/undo');
      if (res && res.ok === false) return;
      const items = normalizeBackendItems(res);
      setBackendSupported(true);
      backendSupportedRef.current = true;
      setBackendEntries(items);
      backendRef.current = items;
    } catch (e: any) {
      const msg = String(e?.message || '');
      if (/HTTP\s+(404|405|501)/i.test(msg)) {
        setBackendSupported(false);
        backendSupportedRef.current = false;
      }
    }
  }, []);

  const pushUndo = useCallback((input: RegisterUndoInput) => {
    const entry: UndoEntry = {
      id: input.id || `loc-${Date.now()}-${Math.random().toString(36).slice(2, 7)}`,
      label: input.label,
      createdAt: input.createdAt || new Date().toISOString(),
      source: 'local',
      undo: input.undo,
    };
    setLocalEntries((prev) => {
      const next = [entry, ...prev].slice(0, MAX_UNDO_HISTORY);
      localRef.current = next;
      return next;
    });
  }, []);

  const clearLocalUndo = useCallback(() => {
    localRef.current = [];
    setLocalEntries([]);
  }, []);

  const entries = useMemo(() => {
    const merged = [...localEntries, ...backendEntries];
    merged.sort((a, b) => {
      const ta = a.createdAt ? Date.parse(a.createdAt) : 0;
      const tb = b.createdAt ? Date.parse(b.createdAt) : 0;
      if (!Number.isNaN(ta) && !Number.isNaN(tb) && ta !== tb) {
        return tb - ta;
      }
      if (a.source !== b.source) return a.source === 'backend' ? -1 : 1;
      return 0;
    });
    return merged.slice(0, MAX_UNDO_HISTORY);
  }, [backendEntries, localEntries]);

  const performUndo = useCallback(async (): Promise<boolean> => {
    if (busyRef.current) return false;

    const topLocal = localRef.current[0];
    const topBackend = backendRef.current[0];
    const canTryBackend = backendSupportedRef.current !== false;

    // اگر آخرین عملیات محلی جدیدتر از بک‌اند است، ابتدا آن را بازگردانیم
    const preferLocal =
      Boolean(topLocal) &&
      (!topBackend ||
        (topLocal.createdAt &&
          topBackend.createdAt &&
          Date.parse(topLocal.createdAt) > Date.parse(topBackend.createdAt)));

    setBusy(true);
    busyRef.current = true;
    try {
      if (preferLocal && topLocal) {
        const rest = localRef.current.slice(1);
        localRef.current = rest;
        setLocalEntries(rest);
        await topLocal.undo?.();
        onNotify(`بازگردانی شد: ${topLocal.label}`, 'ok');
        await onRefresh();
        return true;
      }

      if (canTryBackend && (topBackend || !topLocal)) {
        try {
          const res = await apiPost<any>('/api/undo', topBackend ? { id: topBackend.id } : {});
          if (res && res.ok !== false) {
            setBackendSupported(true);
            backendSupportedRef.current = true;
            const undoneLabel = String(
              res?.undone?.label ??
                res?.undone?.description ??
                res?.undone?.title ??
                res?.label ??
                res?.description ??
                topBackend?.label ??
                res?.message ??
                'آخرین عملیات'
            );
            if (
              Array.isArray(res?.items) ||
              Array.isArray(res?.stack) ||
              Array.isArray(res?.history) ||
              Array.isArray(res?.undoStack)
            ) {
              const nextSrv = normalizeBackendItems(res);
              setBackendEntries(nextSrv);
              backendRef.current = nextSrv;
            } else {
              await syncFromBackend();
            }
            onNotify(
              res?.message && String(res.message).includes('بازگردانی')
                ? String(res.message)
                : `بازگردانی شد: ${undoneLabel}`,
              'ok'
            );
            await onRefresh();
            return true;
          }
          if (topBackend) {
            onNotify(String(res?.message || res?.error || 'امکان بازگردانی این عملیات وجود ندارد'), 'err');
            return false;
          }
        } catch (e: any) {
          const msg = String(e?.message || '');
          if (/HTTP\s+(404|405|501)/i.test(msg)) {
            setBackendSupported(false);
            backendSupportedRef.current = false;
          } else if (topBackend) {
            onNotify(msg || 'خطا در بازگردانی عملیات', 'err');
            return false;
          }
        }
      }

      if (topLocal) {
        const rest = localRef.current.slice(1);
        localRef.current = rest;
        setLocalEntries(rest);
        await topLocal.undo?.();
        onNotify(`بازگردانی شد: ${topLocal.label}`, 'ok');
        await onRefresh();
        return true;
      }

      return false;
    } finally {
      setBusy(false);
      busyRef.current = false;
    }
  }, [onNotify, onRefresh, syncFromBackend]);

  // بارگذاری اولیه پشته Undo و همگام‌سازی خودکار پس از هر عملیات تغییردهنده یا بازگشت فوکوس
  useEffect(() => {
    void syncFromBackend();
    const onMutation = () => {
      void syncFromBackend();
    };
    const onVisible = () => {
      if (document.visibilityState === 'visible') {
        void syncFromBackend();
      }
    };
    window.addEventListener('clubos:mutation', onMutation);
    document.addEventListener('visibilitychange', onVisible);
    return () => {
      window.removeEventListener('clubos:mutation', onMutation);
      document.removeEventListener('visibilitychange', onVisible);
    };
  }, [syncFromBackend]);

  // شنونده سراسری Ctrl+Z (با محافظت کامل از فیلدهای متنی و پشتیبانی از کیبورد فارسی با e.code)
  useEffect(() => {
    const onKeyDown = (e: KeyboardEvent) => {
      const hasUndoModifier = (e.ctrlKey || e.metaKey) && !e.shiftKey && !e.altKey;
      const isZ = e.code === 'KeyZ' || e.key.toLowerCase() === 'z';
      if (!hasUndoModifier || !isZ) return;
      if (isEditableTarget(e.target)) return;

      const hasAny =
        localRef.current.length > 0 ||
        backendRef.current.length > 0 ||
        backendSupportedRef.current === true;
      if (!hasAny) return;

      e.preventDefault();
      void performUndo();
    };

    window.addEventListener('keydown', onKeyDown);
    return () => window.removeEventListener('keydown', onKeyDown);
  }, [performUndo]);

  const value = useMemo<UndoContextValue>(
    () => ({
      entries,
      undoCount: entries.length,
      maxHistory: MAX_UNDO_HISTORY,
      canUndo: entries.length > 0,
      busy,
      backendSupported,
      pushUndo,
      performUndo,
      syncFromBackend,
      clearLocalUndo,
    }),
    [entries, busy, backendSupported, pushUndo, performUndo, syncFromBackend, clearLocalUndo]
  );

  return <UndoContext.Provider value={value}>{children}</UndoContext.Provider>;
};

export function useUndo(): UndoContextValue {
  const ctx = useContext(UndoContext);
  if (!ctx) {
    throw new Error('useUndo must be used inside UndoProvider');
  }
  return ctx;
}
