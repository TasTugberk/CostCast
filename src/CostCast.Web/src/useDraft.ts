import { useEffect, useRef, useState } from 'react';
import { useAuth } from './auth/AuthContext';

interface Stored<T> { at: number; value: T }
const PREFIX = 'costcast:taslak:';

const read = <T,>(key: string): Stored<T> | null => { try { const v = localStorage.getItem(key); return v ? JSON.parse(v) as Stored<T> : null; } catch { return null; } };
const write = (key: string, v: unknown) => { try { localStorage.setItem(key, JSON.stringify(v)); } catch { /* storage full or blocked: the leave question still protects */ } };
const remove = (key: string) => { try { localStorage.removeItem(key); } catch { /* ignore */ } };
const keys = () => { try { return Object.keys(localStorage); } catch { return []; } };

/**
 * Keeps a form's unsaved values in this browser while the form has changes, so a reload, a closed tab or a browser
 * that never shows the "leave?" question doesn't lose them. The next time the form opens it offers them back
 * (<DraftBanner/>). `scope` names the form; `version` the saved state the changes started from (a Rev's version):
 * a draft made on another version is dropped, because what it changed has been saved again since.
 * Drafts are per user, so someone else signing in on the same computer doesn't see them.
 * `version` null: the saved state isn't loaded yet; nothing is read, written or removed until it is.
 */
export function useDraft<T>(scope: string, version: string | number | null, value: T, dirty: boolean) {
  const { me } = useAuth();
  const base = `${PREFIX}${me?.id ?? 0}:${scope}@`;
  const key = version === null ? null : base + version;
  const [pending, setPending] = useState<Stored<T> | null>(() => (key ? read<T>(key) : null));
  const wasDirty = useRef(false);

  useEffect(() => {
    if (!key) return;
    for (const k of keys()) if (k.startsWith(base) && k !== key) remove(k);
    setPending(read<T>(key));
    wasDirty.current = false;
  }, [key]); // eslint-disable-line react-hooks/exhaustive-deps

  useEffect(() => {
    if (!key || pending) return; // the offer to restore is still open: keep the stored draft as it is
    if (dirty) { write(key, { at: Date.now(), value }); wasDirty.current = true; }
    else if (wasDirty.current) { remove(key); wasDirty.current = false; } // saved or undone
  }, [key, value, dirty, pending]);

  return {
    /** When the stored changes were made, or null when there is nothing to offer. */
    pendingAt: pending?.at ?? null,
    restore: (apply: (v: T) => void) => { if (pending) { setPending(null); apply(pending.value); } },
    drop: () => { if (key) remove(key); setPending(null); }
  };
}
