import { createContext, useContext, useEffect } from 'react';
import type { ReactNode } from 'react';
import { useQuery, useQueryClient } from '@tanstack/react-query';
import { useLocation } from 'react-router-dom';
import { api } from '../../services/api';
import { useAuth } from '../auth/AuthProvider';
import type { InboxSummary } from '../../shared/types';
const Context = createContext<{ summary?: InboxSummary; failed: boolean }>({ failed: false });
export function InboxProvider({ children }: { children: ReactNode }) {
  const { user } = useAuth(); const location = useLocation(); const cache = useQueryClient();
  const q = useQuery({ queryKey: ['inbox-summary', user?.id], enabled: !!user, queryFn: ({ signal }) => api.inboxSummary(signal),
    refetchInterval: 30000, refetchIntervalInBackground: false, refetchOnWindowFocus: true });
  useEffect(() => {
    if (!user) return;
    const refresh = () => { if (!document.hidden) { void cache.invalidateQueries({ queryKey: ['inbox-summary', user.id] }); void cache.invalidateQueries({ queryKey: ['inbox', user.id] }); } };
    refresh(); window.addEventListener('focus', refresh);
    return () => window.removeEventListener('focus', refresh);
  }, [location.pathname, user?.id, cache]);
  return <Context.Provider value={{ summary: user ? q.data : undefined, failed: !!user && q.isError }}>{children}</Context.Provider>;
}
export const useInboxSummary = () => useContext(Context);
export function UnreadBadge() {
  const { summary } = useInboxSummary(); const n = summary?.unreadCount;
  return n ? <span className="nav-unread-badge" aria-label={`Непрочитаних подій: ${n}`}>{n > 9 ? '9+' : n}</span> : null;
}
