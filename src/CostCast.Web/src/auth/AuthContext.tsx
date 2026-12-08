import { createContext, useCallback, useContext, useEffect, useState, type ReactNode } from 'react';
import { api, ApiError, SESSION_ENDED } from '../api';

export type Role = 'ProjectManager' | 'TeamLead' | 'Admin';

export interface Me {
  id: number;
  account: string;
  displayName: string;
  email: string | null;
  roles: Role[];
}

interface AuthState {
  me: Me | null;
  loading: boolean;
  setMe: (me: Me) => void;
  logout: () => Promise<void>;
  /** The session ended while the app was open (not a sign-out). */
  sessionEnded: boolean;
}

const AuthContext = createContext<AuthState | null>(null);

export function AuthProvider({ children }: { children: ReactNode }) {
  const [me, setMeState] = useState<Me | null>(null);
  const [loading, setLoading] = useState(true);

  useEffect(() => {
    api<Me>('/api/auth/me')
      .then(setMeState)
      .catch((e) => {
        if (!(e instanceof ApiError && e.status === 401)) console.error(e);
      })
      .finally(() => setLoading(false));
  }, []);

  const logout = useCallback(async () => {
    await api('/api/auth/logout', { method: 'POST' });
    setEnded(false);
    setMeState(null);
  }, []);

  // The session ended while the app was open: show the login page with a note. The address stays, so after signing
  // in the same page opens again; unsaved form values come back through the drafts (useDraft).
  const [ended, setEnded] = useState(false);
  useEffect(() => {
    if (!me) return;
    const end = () => { setEnded(true); setMeState(null); };
    // Coming back to the tab after a while: check before the user starts working on a page that can't be saved.
    const check = () => {
      if (document.visibilityState !== 'visible') return;
      api<Me>('/api/auth/me').catch((e) => { if (e instanceof ApiError && e.status === 401) end(); });
    };
    window.addEventListener(SESSION_ENDED, end);
    document.addEventListener('visibilitychange', check);
    window.addEventListener('focus', check);
    return () => { window.removeEventListener(SESSION_ENDED, end); document.removeEventListener('visibilitychange', check); window.removeEventListener('focus', check); };
  }, [me]);

  const setMe = useCallback((m: Me) => { setEnded(false); setMeState(m); }, []);

  return <AuthContext.Provider value={{ me, loading, setMe, logout, sessionEnded: ended }}>{children}</AuthContext.Provider>;
}

export function useAuth() {
  const ctx = useContext(AuthContext);
  if (!ctx) throw new Error('useAuth outside AuthProvider');
  return ctx;
}

export const roleLabel = (roles: Role[]) =>
  roles.includes('Admin') ? 'Yönetici' : roles.includes('TeamLead') ? 'Takım lideri' : 'Proje yöneticisi';

export const initials = (name: string) =>
  name.replace(/[^\p{L} ]/gu, '').split(' ').filter(Boolean).map((p) => p[0]).join('').slice(0, 2).toLocaleUpperCase('tr-TR');
