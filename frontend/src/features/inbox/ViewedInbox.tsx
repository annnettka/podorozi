import { useEffect, useRef } from 'react';
import { useMutation, useQueryClient } from '@tanstack/react-query';
import { api } from '../../services/api';
import { useAuth } from '../auth/AuthProvider';
// Mount only after detail content has loaded. The server timestamp bounds the receipt:
// future events are not read by a delayed request or background tab.
export function ViewedInbox({ target, observedAt }: { target: string; observedAt?: string | null }) {
  const { user } = useAuth(); const cache = useQueryClient(); const attempted = useRef('');
  const read = useMutation({ mutationFn: () => api.readInbox(target, observedAt!), onSuccess: async () => {
    await Promise.all([cache.invalidateQueries({ queryKey: ['inbox-summary', user?.id] }), cache.invalidateQueries({ queryKey: ['inbox', user?.id] })]);
  } });
  const mutate = read.mutate;
  useEffect(() => {
    if (!user || !observedAt) return;
    const key = `${user.id}:${target}:${observedAt}`;
    const view = () => { if (!document.hidden && attempted.current !== key) { attempted.current = key; mutate(); } };
    view(); document.addEventListener('visibilitychange', view);
    return () => document.removeEventListener('visibilitychange', view);
  }, [user?.id, target, observedAt, mutate]);
  return read.isError ? <p className="field-hint" role="status">Не вдалося оновити позначку прочитання. <button className="text-button" onClick={() => read.mutate()}>Повторити</button></p> : null;
}
