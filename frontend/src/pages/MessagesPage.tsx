import { notificationPath } from '../shared/notifications';
import { useState } from 'react';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { Link, useParams } from 'react-router-dom';
import { api } from '../services/api';
import { AuthGate, EmptyState, ErrorState, Loading } from '../components/ui/Primitives';
import { Pager } from '../components/ui/Pager';
import { useAuth } from '../features/auth/AuthProvider';
import { tripDate, tripTime } from '../shared/dates';
function Inbox() {
  const [page, setPage] = useState(1); const [notificationPage, setNotificationPage] = useState(1); const cache = useQueryClient();
  const conversations = useQuery({ queryKey: ['conversations', page], queryFn: () => api.conversations(page), refetchInterval: 15000 });
  const notifications = useQuery({ queryKey: ['notifications', notificationPage], queryFn: () => api.notifications(notificationPage), refetchInterval: 15000 });
  const read = useMutation({ mutationFn: api.readNotification, onSuccess: () => cache.invalidateQueries({ queryKey: ['notifications'] }) });
  return <><section className="mobility-card"><h2>Розмови про поїздки</h2>{conversations.isPending ? <Loading /> : conversations.isError ? <ErrorState error={conversations.error} retry={() => void conversations.refetch()} /> : !conversations.data.items.length ? <EmptyState title="Домовляйтеся про дорогу тут" description="Відкрийте профіль учасника бронювання чи пропозиції та натисніть «Надіслати повідомлення»." /> : <>{conversations.data.items.map(c => <Link className="conversation-link" to={`/messages/${c.id}`} key={c.id}><strong>{c.other.displayName}</strong><span>Відкрити розмову →</span></Link>)}<Pager page={page} total={conversations.data.totalCount} change={setPage} /></>}</section>
    <section className="mobility-card"><h2>Сповіщення</h2>{notifications.isPending ? <Loading /> : notifications.isError ? <ErrorState error={notifications.error} retry={() => void notifications.refetch()} /> : !notifications.data.items.length ? <p>Новини про ваші спільні плани з’являться тут.</p> : <>{notifications.data.items.map(n => <article className={`notification-row ${n.readAt ? '' : 'unread'}`} key={n.id}><p>{n.text}</p><small>{tripDate(n.createdAt)} · {tripTime(n.createdAt)}</small>{notificationPath(n.target) && <Link className="text-button" to={notificationPath(n.target)!} onClick={() => read.mutate(n.id)}>Переглянути →</Link>}</article>)}<Pager page={notificationPage} total={notifications.data.totalCount} size={20} change={setNotificationPage} /></>}{read.isError && <p role="alert">{read.error.message}</p>}</section></>;
}
export function MessagesPage() { return <><div className="page-heading"><h1>На зв’язку<span className="brand-dot">.</span></h1></div><AuthGate><Inbox /></AuthGate></>; }
function Thread() {
  const { id = '' } = useParams(); const { user } = useAuth(); const cache = useQueryClient(); const [page, setPage] = useState(1); const [text, setText] = useState(''); const [key, setKey] = useState(() => crypto.randomUUID());
  const q = useQuery({ queryKey: ['messages', id, page], queryFn: () => api.messages(id, page), refetchInterval: page === 1 ? 5000 : false });
  const send = useMutation({ mutationFn: () => api.sendMessage(id, text.trim(), key), onSuccess: async () => { setText(''); setKey(crypto.randomUUID()); setPage(1); await cache.invalidateQueries({ queryKey: ['messages', id] }); } });
  return <section className="mobility-card conversation"><h1>Розмова про поїздку</h1><Link className="text-button" to="/messages">← Усі розмови</Link><p className="field-hint">До 1000 символів. Не надсилайте документи, платіжні дані чи зайві приватні відомості. Обмеження: 10 повідомлень за хвилину.</p>
    {q.isPending ? <Loading /> : q.isError ? <ErrorState error={q.error} retry={() => void q.refetch()} /> : <><ol className="message-list" aria-label="Повідомлення">{[...q.data.items].reverse().map(m => <li key={m.id} className={m.senderId === user?.id ? 'mine' : ''}><small>{m.senderId === user?.id ? 'Ви' : 'Учасник поїздки'} · {tripDate(m.createdAt)} {tripTime(m.createdAt)}</small><p>{m.text}</p></li>)}</ol>{!q.data.items.length && <p>Уточніть місце зустрічі або деталі дороги.</p>}<Pager page={page} total={q.data.totalCount} size={30} change={setPage} /></>}
    <form className="message-form" onSubmit={e => { e.preventDefault(); send.mutate(); }}><label htmlFor="message-text">Ваше повідомлення</label><textarea id="message-text" required rows={3} maxLength={1000} value={text} onChange={e => setText(e.target.value)} /><span className="field-hint">{text.length}/1000</span><button className="button primary" disabled={send.isPending || !text.trim()}>{send.isPending ? 'Надсилаємо…' : 'Надіслати'}</button>{send.isError && <p className="form-error" role="alert">{send.error.message}</p>}</form>
  </section>;
}
export function ConversationPage() { return <AuthGate><Thread /></AuthGate>; }
