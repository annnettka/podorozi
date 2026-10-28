import { createContext, useCallback, useContext, useEffect, useRef, useState } from 'react';
import type { ReactNode } from 'react';
import { useQueryClient } from '@tanstack/react-query';
import { api, ApiError } from '../../services/api';
import { platform } from '../../platform';
import type { AccountDeletion, Profile } from '../../shared/types';
import { createAuthBootstrap } from './bootstrap';
import { correlationId } from '../../shared/authDiagnostics';
import { authFailure, reportAuthFailure } from './diagnostics';

type AuthStatus = 'loading' | 'authenticated' | 'guest' | 'error' | 'expired';
interface Auth { user: Profile | null; loading: boolean; error: string | null; status: AuthStatus; errorCode?: string; diagnostic?: ReturnType<typeof reportAuthFailure>; completedDeletion: AccountDeletion | null; acknowledgeDeletion(): Promise<void>; login(): Promise<void>; logout(): Promise<void>; updateProfile(profile: Profile): void }
const Context = createContext<Auth | null>(null);
const bootstrap = createAuthBootstrap(api, platform);
export function AuthProvider({ children }: { children: ReactNode }) {
  const [user, setUser] = useState<Profile | null>(null);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState<string | null>(null);
  const [status, setStatus] = useState<AuthStatus>('loading');
  const [errorCode, setErrorCode] = useState<string>();
  const [diagnostic, setDiagnostic] = useState<ReturnType<typeof reportAuthFailure>>();
  const inFlight = useRef<Promise<void> | null>(null);
  const [completedDeletion, setCompletedDeletion] = useState<AccountDeletion | null>(null);
  const cache = useQueryClient();
  const login = useCallback(() => {
    if (inFlight.current) return inFlight.current;
    const context = { correlationId: correlationId() };
    const attempt = async () => {
    setUser(null); setLoading(true); setStatus('loading'); setError(null); setErrorCode(undefined); setDiagnostic(undefined);
    try {
      // Do not silently recreate the just-erased account from Telegram launch data.
      const receipt = await api.deletionStatus(context);
      if (receipt?.status === 'Completed') { setCompletedDeletion(receipt); setUser(null); setStatus('guest'); cache.clear(); return; }
      const profile = await bootstrap(context); cache.clear(); setUser(profile); setStatus(profile ? 'authenticated' : 'guest');
    }
    catch (e) { const failure = authFailure(e, 'AUTH_REQUEST_FAILED', context.correlationId); cache.clear(); setUser(null); setErrorCode(failure.code); setStatus(failure.code === 'telegram_data_expired' ? 'expired' : 'error'); setError(failure.message); setDiagnostic(reportAuthFailure(failure)); }
    finally { setLoading(false); }
    };
    const work = attempt(); inFlight.current = work;
    void work.finally(() => { inFlight.current = null; });
    return work;
  }, [cache]);
  useEffect(() => { void login(); }, [login]);
  useEffect(() => {
    if (!user) return;
    let refreshing = false;
    const refresh = async () => {
      if (document.hidden || refreshing) return;
      refreshing = true;
      try { if (navigator.locks) await navigator.locks.request('podorozi-session-refresh', () => api.refresh()); else await api.refresh(); }
      catch (e) {
        const failure = authFailure(e, 'SESSION_COOKIE_REJECTED', correlationId());
        setDiagnostic(reportAuthFailure(failure));
        if (e instanceof ApiError && e.status === 401) { setUser(null); setStatus('expired'); cache.clear(); setError('Сесія завершилася. Закрийте й відкрийте застосунок через меню бота.'); }
      }
      finally { refreshing = false; }
    };
    const timer = window.setInterval(() => void refresh(), 10 * 60 * 1000);
    const visible = () => { if (!document.hidden) void refresh(); };
    document.addEventListener('visibilitychange', visible);
    return () => { clearInterval(timer); document.removeEventListener('visibilitychange', visible); };
  }, [user, cache]);
  const logout = async () => { await api.logout(); setUser(null); setStatus('guest'); setError(null); cache.clear(); };
  const acknowledgeDeletion = async () => { await api.dismissDeletionReceipt(); setCompletedDeletion(null); await login(); };
  return <Context.Provider value={{ user, loading, error, status, errorCode, diagnostic, completedDeletion, acknowledgeDeletion, login, logout, updateProfile: setUser }}>{children}</Context.Provider>;
}
export function useAuth() { const context = useContext(Context); if (!context) throw new Error('AuthProvider missing'); return context; }
