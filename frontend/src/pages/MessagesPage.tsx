import { ViewedInbox } from '../features/inbox/ViewedInbox';
import { useState } from 'react';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { Link, useParams } from 'react-router-dom';
import { api } from '../services/api';
import { AuthGate, ErrorState, Loading } from '../components/ui/Primitives';
import { Pager } from '../components/ui/Pager';
import { useAuth } from '../features/auth/AuthProvider';
import { tripDate, tripTime } from '../shared/dates';
function Thread() {
  const { id = '' } = useParams(); const { user } = useAuth(); const cache = useQueryClient(); const [page, setPage] = useState(1); const [text, setText] = useState(''); const [key, setKey] = useState(() => crypto.randomUUID());
  const q = useQuery({ queryKey: ['messages', id, page], queryFn: () => api.messages(id, page), refetchInterval: page === 1 ? 5000 : false });
  const send = useMutation({ mutationFn: () => api.sendMessage(id, text.trim(), key), onSuccess: async () => { setText(''); setKey(crypto.randomUUID()); setPage(1); await cache.invalidateQueries({ queryKey: ['messages', id] }); } });
  return <section className="mobility-card conversation"><h1>Розмова про поїздку</h1><Link className="text-button" to="/inbox?filter=all">← Вхідні</Link><p className="field-hint">До 1000 символів. Не надсилайте документи, платіжні дані чи зайві приватні відомості. Обмеження: 10 повідомлень за хвилину.</p>
    {q.isPending ? <Loading /> : q.isError ? <ErrorState error={q.error} retry={() => void q.refetch()} /> : <><ViewedInbox target={`conversation_${id}`} observedAt={page === 1 ? q.data.observedAt : undefined} /><ol className="message-list" aria-label="Повідомлення">{[...q.data.items].reverse().map(m => <li key={m.id} className={m.senderId === user?.id ? 'mine' : ''}><small>{m.senderId === user?.id ? 'Ви' : 'Учасник поїздки'} · {tripDate(m.createdAt)} {tripTime(m.createdAt)}</small><p>{m.text}</p></li>)}</ol>{!q.data.items.length && <p>Уточніть місце зустрічі або деталі дороги.</p>}<Pager page={page} total={q.data.totalCount} size={30} change={setPage} /></>}
    <form className="message-form" onSubmit={e => { e.preventDefault(); send.mutate(); }}><label htmlFor="message-text">Ваше повідомлення</label><textarea id="message-text" required rows={3} maxLength={1000} value={text} onChange={e => setText(e.target.value)} /><span className="field-hint">{text.length}/1000</span><button className="button primary" disabled={send.isPending || !text.trim()}>{send.isPending ? 'Надсилаємо…' : 'Надіслати'}</button>{send.isError && <p className="form-error" role="alert">{send.error.message}</p>}</form>
  </section>;
}
export function ConversationPage() { return <AuthGate><Thread /></AuthGate>; }
