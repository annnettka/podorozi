import { Bell, TicketCheck, Handshake } from 'lucide-react';
import { useQuery } from '@tanstack/react-query';
import { Link, useSearchParams } from 'react-router-dom';
import { api } from '../services/api';
import { AuthGate, Avatar, EmptyState, ErrorState, Loading } from '../components/ui/Primitives';
import { Pager } from '../components/ui/Pager';
import { statusPresentation } from '../components/ui/StatusBadge';
import { useAuth } from '../features/auth/AuthProvider';
import { useInboxSummary } from '../features/inbox/InboxProvider';
import { notificationPath } from '../shared/notifications';
import { tripDate, tripTime } from '../shared/dates';
import { useState } from 'react';
import { ViewedInbox } from '../features/inbox/ViewedInbox';
function InboxList() {
  const { user } = useAuth(); const { summary, failed } = useInboxSummary(); const [params, setParams] = useSearchParams();
  const filter = params.get('filter') === 'attention' ? 'attention' : 'all'; const page = Math.max(1, Math.min(10000, Number(params.get('page')) || 1));
  const trip = params.get('trip') || undefined; const [viewed, setViewed] = useState<string>();
  const q = useQuery({ queryKey: ['inbox', user?.id, filter, page, trip], queryFn: ({ signal }) => api.inbox(filter, page, trip, signal), refetchInterval: 30000, refetchIntervalInBackground: false });
  const choose = (value: string) => { const next = new URLSearchParams(params); next.set('filter', value); next.delete('page'); setParams(next); };
  return <><div className="tabs inbox-filters" aria-label="Фільтр вхідних">{([['all', 'Усі'], ['attention', 'Потребують дії']] as const).map(([id, name]) => <button key={id} aria-pressed={filter === id} className={filter === id ? 'active' : ''} onClick={() => choose(id)}>{name}{id === 'attention' && !trip && summary?.actionableCount ? <span className="actionable-count">{summary.actionableCount}</span> : null}</button>)}</div>
    {failed && <p className="field-hint" role="status">Не вдалося оновити лічильник.</p>}{trip && <Link className="text-button" to={`/inbox?filter=${filter}`}>Усі поїздки</Link>}
    {q.isPending ? <Loading label="Завантажуємо вхідні…" /> : q.isError ? <ErrorState error={q.error} retry={() => void q.refetch()} /> : !q.data.items.length ? <EmptyState compact title={filter === 'attention' ? 'Рішень поки не потрібно' : 'Ще немає розмов'} description={filter === 'attention' ? 'Повідомлення й відповіді — у «Усі».' : 'Домовленості про поїздки з’являться тут.'}>{filter === 'attention' ? <button className="button secondary" onClick={() => choose('all')}>Усі вхідні</button> : <Link className="button secondary" to="/">Знайти поїздку</Link>}</EmptyState> : <><div className="inbox-list messenger-list">{q.data.items.map(item => {
      const path = notificationPath(item.target); const chat = item.kind === 'conversation'; const timestamp = chat && item.lastMessageAt ? item.lastMessageAt : item.updatedAt; const Icon = item.kind === 'booking' ? TicketCheck : item.kind === 'offer' ? Handshake : Bell;
      const content = <>{chat ? <Avatar name={item.person} src={item.photoUrl} /> : <span className="inbox-kind-icon"><Icon size={21} strokeWidth={1.6} /></span>}<span className="inbox-row-body"><span className="inbox-row-top"><strong>{item.person || 'ПоДорозі'}</strong><time dateTime={timestamp}>{tripDate(timestamp)} · {tripTime(timestamp)}</time></span><span className="inbox-row-route">{item.title}</span><span className="inbox-row-preview">{item.ownMessage ? 'Ви: ' : ''}{item.preview}</span>{!chat && <span className={`inbox-row-type ${item.actionable ? 'needs-decision' : ''}`}>{item.kind === 'booking' ? 'Запит на місця' : item.kind === 'offer' ? 'Пропозиція поїздки' : 'Сповіщення'}{item.actionable ? ' · Потребує дії' : item.status ? ` · ${statusPresentation(item.status).label}` : ''}</span>}{chat && item.actionable && <span className="inbox-row-type needs-decision">Пропозиція підвезти · Потребує дії</span>}{chat && item.hasSystemUpdate && !item.actionable && <span className="inbox-row-type">Оновлення поїздки</span>}</span>{item.unreadCount > 0 && <span className="inbox-row-unread" aria-label={`Непрочитаних подій: ${item.unreadCount}`}>{item.unreadCount > 9 ? '9+' : item.unreadCount}</span>}</>;
      return <div key={item.target} className={item.unreadCount ? 'is-unread' : ''}>{path ? <Link className="inbox-row" to={path}>{content}</Link> : <button className="inbox-row" onClick={() => setViewed(item.target)}>{content}</button>}{viewed === item.target && <div className="inbox-system-detail"><p>{item.preview}</p><ViewedInbox target={item.target} observedAt={item.updatedAt} /></div>}</div>;
    })}</div><Pager page={page} total={q.data.totalCount} change={p => { const next = new URLSearchParams(params); next.set('page', String(p)); setParams(next); }} /></>}
  </>;
}
export function InboxPage() { return <><div className="page-heading page-heading-compact"><h1>Вхідні<span className="brand-dot">.</span></h1></div><AuthGate><InboxList /></AuthGate></>; }
