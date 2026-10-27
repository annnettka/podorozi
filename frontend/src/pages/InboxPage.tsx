import { ArrowUpRight, Bell, Inbox, MessageCircle, TicketCheck } from 'lucide-react';
import { useQuery } from '@tanstack/react-query';
import { Link, useSearchParams } from 'react-router-dom';
import { api } from '../services/api';
import { AuthGate, EmptyState, ErrorState, Loading } from '../components/ui/Primitives';
import { Pager } from '../components/ui/Pager';
import { StatusBadge } from '../components/ui/StatusBadge';
import { useAuth } from '../features/auth/AuthProvider';
import { useInboxSummary } from '../features/inbox/InboxProvider';
import { notificationPath } from '../shared/notifications';
import { tripDate, tripTime } from '../shared/dates';
import { useState } from 'react';
import { ViewedInbox } from '../features/inbox/ViewedInbox';
function InboxList() {
  const { user } = useAuth(); const { summary, failed } = useInboxSummary(); const [params, setParams] = useSearchParams();
  const filter = params.get('filter') === 'all' ? 'all' : 'attention'; const page = Math.max(1, Math.min(10000, Number(params.get('page')) || 1));
  const trip = params.get('trip') || undefined;
  const [viewed, setViewed] = useState<string>();
  const q = useQuery({ queryKey: ['inbox', user?.id, filter, page, trip], queryFn: ({ signal }) => api.inbox(filter, page, trip, signal), refetchInterval: 30000, refetchIntervalInBackground: false });
  const choose = (value: string) => { const next = new URLSearchParams(params); next.set('filter', value); next.delete('page'); setParams(next); };
  return <><div className="tabs inbox-filters" aria-label="Фільтр вхідних">{([['attention', 'Потребує уваги'], ['all', 'Усі']] as const).map(([id, name]) => <button key={id} aria-pressed={filter === id} className={filter === id ? 'active' : ''} onClick={() => choose(id)}>{name}{id === 'attention' && !trip && summary?.actionableCount ? <span className="actionable-count">{summary.actionableCount}</span> : null}</button>)}</div>
    <p className="inbox-explainer">{filter === 'attention' ? 'Запити на місця й пропозиції, які чекають саме вашого рішення. Прочитане теж залишається тут, доки ви не відповісте.' : 'Ваші бронювання, пропозиції водіїв, розмови й новини поїздок. Позначка «Нове» зникає після перегляду деталей.'}</p>
    {failed && <p className="field-hint" role="status">Лічильник подій тимчасово недоступний.</p>}
    {trip && <Link className="text-button" to={`/inbox?filter=${filter}`}>Показати події всіх поїздок</Link>}
    {q.isPending ? <Loading label="Збираємо ваші вхідні…" /> : q.isError ? <ErrorState error={q.error} retry={() => void q.refetch()} /> : !q.data.items.length ? <EmptyState title={filter === 'attention' ? 'Усе узгоджено. Можна видихнути.' : 'Тут починаються домовленості'} description={filter === 'attention' ? 'Рішень поки не потрібно. Повідомлення та відповіді — у «Усі».' : 'Запити на місця, пропозиції та повідомлення з’являться тут після ваших перших спільних планів.'}>{filter === 'attention' ? <button className="button secondary" onClick={() => choose('all')}>Переглянути всі вхідні</button> : <Link className="button primary" to="/">Знайти поїздку</Link>}</EmptyState> : <><div className="inbox-list">{q.data.items.map(item => {
      const path = notificationPath(item.target); const Icon = item.kind === 'conversation' ? MessageCircle : item.kind === 'booking' ? TicketCheck : item.kind === 'offer' ? Inbox : Bell;
      return <article className={`inbox-item ${item.unreadCount ? 'is-unread' : ''}`} key={item.target}><span className="inbox-kind-icon"><Icon size={21} strokeWidth={1.6} /></span><div className="inbox-item-content"><div className="inbox-item-meta"><span>{item.kind === 'conversation' ? 'Повідомлення' : item.kind === 'booking' ? 'Бронювання' : item.kind === 'offer' ? 'Пропозиція водія' : 'Сповіщення'}</span><time dateTime={item.updatedAt}>{tripDate(item.updatedAt)} · {tripTime(item.updatedAt)}</time></div><h2>{path ? <Link to={path}>{item.title}</Link> : item.title}</h2>{item.person && <p className="inbox-person">{item.person}</p>}<p>{item.preview}</p><div className="inbox-item-footer">{item.status && <StatusBadge status={item.status} />}{item.actionable && <span className="decision-needed">Потрібне ваше рішення</span>}{item.unreadCount > 0 && <span className="unread-label">Нове{item.unreadCount > 1 ? ` · ${item.unreadCount}` : ''}</span>}{path ? <Link className="text-button" to={path}>Відкрити <ArrowUpRight size={15} /></Link> : item.unreadCount > 0 && <button className="text-button" onClick={() => setViewed(item.target)}>Позначити прочитаним</button>}</div>{viewed === item.target && <ViewedInbox target={item.target} observedAt={item.updatedAt} />}</div></article>;
    })}</div><Pager page={page} total={q.data.totalCount} change={p => { const next = new URLSearchParams(params); next.set('page', String(p)); setParams(next); }} /></>}
  </>;
}
export function InboxPage() { return <><div className="page-heading"><div><p className="eyebrow">УСІ ДОМОВЛЕНОСТІ В ОДНОМУ МІСЦІ</p><h1>Вхідні<span className="brand-dot">.</span></h1></div></div><AuthGate><InboxList /></AuthGate></>; }
