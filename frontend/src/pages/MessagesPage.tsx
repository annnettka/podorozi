import { ViewedInbox } from '../features/inbox/ViewedInbox';
import { useState } from 'react';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { Link, useParams } from 'react-router-dom';
import { api } from '../services/api';
import { AuthGate, Avatar, ErrorState, Loading } from '../components/ui/Primitives';
import { Pager } from '../components/ui/Pager';
import { StatusBadge } from '../components/ui/StatusBadge';
import { useAuth } from '../features/auth/AuthProvider';
import { tripDate, tripTime } from '../shared/dates';
import { notificationPath } from '../shared/notifications';
function Thread() {
  const { id = '' } = useParams(); const { user } = useAuth(); const cache = useQueryClient(); const [page, setPage] = useState(1); const [text, setText] = useState(''); const [key, setKey] = useState(() => crypto.randomUUID());
  const context = useQuery({ queryKey: ['conversation', user?.id, id], queryFn: () => api.conversation(id), refetchInterval: 5000 });
  const q = useQuery({ queryKey: ['messages', user?.id, id, page], queryFn: () => api.messages(id, page), refetchInterval: page === 1 ? 5000 : false });
  const send = useMutation({ mutationFn: () => api.sendMessage(id, text.trim(), key), onSuccess: async () => { setText(''); setKey(crypto.randomUUID()); setPage(1); await cache.invalidateQueries({ queryKey: ['messages', user?.id, id] }); } });
  if (context.isPending || q.isPending) return <Loading label="Завантажуємо розмову…" />;
  if (context.isError) return <ErrorState error={context.error} retry={() => void context.refetch()} />;
  if (q.isError) return <ErrorState error={q.error} retry={() => void q.refetch()} />;
  const c = context.data; const receipt = page === 1 && q.data.observedAt ? (Date.parse(c.observedAt) <= Date.parse(q.data.observedAt) ? c.observedAt : q.data.observedAt) : undefined;
  const profile = `/people/${c.other.id}?trip=${c.tripId}&passenger=${c.isDriver ? c.other.id : user!.id}`;
  return <section className="conversation thread-screen"><ViewedInbox target={`conversation_${id}`} observedAt={receipt} /><header className="thread-heading"><Link to={profile} className="thread-person"><Avatar name={c.other.displayName} src={c.other.photoUrl} /><div><h1>{c.other.displayName}</h1><span>{c.from} → {c.to}</span></div></Link><Link className="text-button" to={c.bookingId ? `/bookings/${c.bookingId}` : `/trips/${c.tripId}`}>Деталі</Link></header>
    <div className="thread-context"><StatusBadge status={c.tripStatus === 'Cancelled' ? 'Cancelled' : c.bookingStatus || c.tripStatus} /></div>
    {c.updates.some(n => !n.readAt) && <aside className="thread-system-update" aria-label="Оновлення поїздки"><strong>Подія поїздки</strong>{c.updates.filter(n => !n.readAt).map(n => <p key={n.id}>{n.text}{notificationPath(n.target) && <Link to={notificationPath(n.target)!}> Деталі →</Link>}</p>)}</aside>}
    <ol className="message-list" aria-label="Повідомлення">{[...q.data.items].reverse().map(m => <li key={m.id} className={m.senderId === user?.id ? 'mine' : ''}><p>{m.text}</p><small>{m.senderId === user?.id ? 'Ви' : c.other.displayName} · {tripDate(m.createdAt)} {tripTime(m.createdAt)}</small></li>)}</ol>
    {!q.data.items.length && <p className="thread-empty">Домовтеся про місце зустрічі.</p>}{q.data.totalCount > q.data.pageSize && <Pager page={page} total={q.data.totalCount} size={30} change={setPage} />}
    {c.canSend ? <form className="message-form thread-composer" onSubmit={e => { e.preventDefault(); send.mutate(); }}><label htmlFor="message-text" className="sr-only">Ваше повідомлення</label><textarea id="message-text" placeholder="Повідомлення…" required rows={2} maxLength={1000} value={text} onChange={e => setText(e.target.value)} /><button className="button primary" disabled={send.isPending || !text.trim()}>{send.isPending ? 'Надсилаємо…' : 'Надіслати'}</button>{send.isError && <p className="form-error" role="alert">{send.error.message}</p>}</form> : <p className="notice" role="status">Надсилання повідомлень обмежено. Історія розмови доступна.</p>}
  </section>;
}
export function ConversationPage() { const { id } = useParams(); return <AuthGate><Thread key={id} /></AuthGate>; }
