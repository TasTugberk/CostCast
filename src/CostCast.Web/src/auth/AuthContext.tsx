import { createContext, useCallback, useContext, useEffect, useState, type ReactNode } from 'react';
import { api, ApiError } from '../api';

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
    setMeState(null);
  }, []);

  return <AuthContext.Provider value={{ me, loading, setMe: setMeState, logout }}>{children}</AuthContext.Provider>;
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
