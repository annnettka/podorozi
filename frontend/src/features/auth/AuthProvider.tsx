import { createContext, useCallback, useContext, useEffect, useState } from 'react';
import type { ReactNode } from 'react';
import { useQueryClient } from '@tanstack/react-query';
import { api, ApiError } from '../../services/api';
import { platform } from '../../platform';
import type { Profile } from '../../shared/types';

interface Auth { user: Profile | null; loading: boolean; error: string | null; login(): Promise<void>; logout(): Promise<void> }
const Context = createContext<Auth | null>(null);
// Deduplicate initial authentication even during React StrictMode effect replay.
let startup: Promise<Profile | null> | undefined;
function bootstrap() {
  return startup ??= api.me().catch(error => {
    if (error instanceof ApiError && error.status === 401) return platform.initData ? api.login(platform.initData) : null;
    throw error;
  });
}
export function AuthProvider({ children }: { children: ReactNode }) {
  const [user, setUser] = useState<Profile | null>(null);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState<string | null>(null);
  const cache = useQueryClient();
  const login = useCallback(async () => {
    setLoading(true); setError(null);
    try { setUser(await bootstrap()); }
    catch (e) { startup = undefined; setError(e instanceof Error ? e.message : 'Не вдалося увійти.'); }
    finally { setLoading(false); }
  }, []);
  useEffect(() => { void login(); }, [login]);
  useEffect(() => {
    if (!user) return;
    let refreshing = false;
    const refresh = async () => {
      if (document.hidden || refreshing) return;
      refreshing = true;
      try { await api.refresh(); }
      catch (e) { if (e instanceof ApiError && e.status === 401) { startup = undefined; setUser(null); cache.clear(); setError('Сесія завершилася. Відкрийте застосунок у Telegram знову.'); } }
      finally { refreshing = false; }
    };
    const timer = window.setInterval(() => void refresh(), 10 * 60 * 1000);
    const visible = () => { if (!document.hidden) void refresh(); };
    document.addEventListener('visibilitychange', visible);
    return () => { clearInterval(timer); document.removeEventListener('visibilitychange', visible); };
  }, [user, cache]);
  const logout = async () => { await api.logout(); startup = undefined; setUser(null); cache.clear(); };
  return <Context.Provider value={{ user, loading, error, login, logout }}>{children}</Context.Provider>;
}
export function useAuth() { const context = useContext(Context); if (!context) throw new Error('AuthProvider missing'); return context; }
