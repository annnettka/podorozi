import { createContext, useCallback, useContext, useEffect, useState } from 'react';
import type { ReactNode } from 'react';
import { useQueryClient } from '@tanstack/react-query';
import { api, ApiError } from '../../services/api';
import { platform } from '../../platform';
import type { AccountDeletion, Profile } from '../../shared/types';
import { createAuthBootstrap } from './bootstrap';

type AuthStatus = 'loading' | 'authenticated' | 'guest' | 'error' | 'expired';
interface Auth { user: Profile | null; loading: boolean; error: string | null; status: AuthStatus; errorCode?: string; completedDeletion: AccountDeletion | null; acknowledgeDeletion(): Promise<void>; login(): Promise<void>; logout(): Promise<void>; updateProfile(profile: Profile): void }
const Context = createContext<Auth | null>(null);
const bootstrap = createAuthBootstrap(api, platform);
export function AuthProvider({ children }: { children: ReactNode }) {
  const [user, setUser] = useState<Profile | null>(null);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState<string | null>(null);
  const [status, setStatus] = useState<AuthStatus>('loading');
  const [errorCode, setErrorCode] = useState<string>();
  const [completedDeletion, setCompletedDeletion] = useState<AccountDeletion | null>(null);
  const cache = useQueryClient();
  const login = useCallback(async () => {
    setLoading(true); setStatus('loading'); setError(null); setErrorCode(undefined);
    try {
      // Do not silently recreate the just-erased account from Telegram launch data.
      const receipt = await api.deletionStatus();
      if (receipt?.status === 'Completed') { setCompletedDeletion(receipt); setUser(null); setStatus('guest'); cache.clear(); return; }
      const profile = await bootstrap(); setUser(profile); setStatus(profile ? 'authenticated' : 'guest');
    }
    catch (e) { setUser(null); setErrorCode(e instanceof ApiError ? e.code : undefined); setStatus(e instanceof ApiError && e.code === 'telegram_data_expired' ? 'expired' : 'error'); setError(e instanceof Error ? e.message : 'Не вдалося увійти.'); }
    finally { setLoading(false); }
  }, [cache]);
  useEffect(() => { void login(); }, [login]);
  useEffect(() => {
    if (!user) return;
    let refreshing = false;
    const refresh = async () => {
      if (document.hidden || refreshing) return;
      refreshing = true;
      try { if (navigator.locks) await navigator.locks.request('podorozi-session-refresh', () => api.refresh()); else await api.refresh(); }
      catch (e) { if (e instanceof ApiError && e.status === 401) { setUser(null); setStatus('expired'); cache.clear(); setError('Сесія завершилася. Закрийте й відкрийте застосунок через меню бота.'); } }
      finally { refreshing = false; }
    };
    const timer = window.setInterval(() => void refresh(), 10 * 60 * 1000);
    const visible = () => { if (!document.hidden) void refresh(); };
    document.addEventListener('visibilitychange', visible);
    return () => { clearInterval(timer); document.removeEventListener('visibilitychange', visible); };
  }, [user, cache]);
  const logout = async () => { await api.logout(); setUser(null); setStatus('guest'); setError(null); cache.clear(); };
  const acknowledgeDeletion = async () => { await api.dismissDeletionReceipt(); setCompletedDeletion(null); await login(); };
  return <Context.Provider value={{ user, loading, error, status, errorCode, completedDeletion, acknowledgeDeletion, login, logout, updateProfile: setUser }}>{children}</Context.Provider>;
}
export function useAuth() { const context = useContext(Context); if (!context) throw new Error('AuthProvider missing'); return context; }
