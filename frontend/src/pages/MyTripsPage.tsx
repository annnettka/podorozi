import { useQuery } from '@tanstack/react-query';
import { Link, useSearchParams } from 'react-router-dom';
import { api } from '../services/api';
import { useAuth } from '../features/auth/AuthProvider';
import { AuthGate, EmptyState, ErrorState, Loading } from '../components/ui/Primitives';
import { Pager } from '../components/ui/Pager';
import { JourneyCard } from '../features/trips/JourneyCard';
function Journeys() {
  const { user } = useAuth(); const [params, setParams] = useSearchParams();
  const view = ['pending', 'history'].includes(params.get('view') ?? '') ? params.get('view')! : 'upcoming';
  const page = Math.max(1, Math.min(10000, Number(params.get('page')) || 1));
  const q = useQuery({ queryKey: ['journeys', user?.id, view, page], queryFn: ({ signal }) => api.journeys(view, page, signal), refetchInterval: 30000, refetchIntervalInBackground: false });
  return <><div className="tabs journey-filters" aria-label="Ваші поїздки">{[['upcoming', 'Майбутні'], ['pending', 'Очікують'], ['history', 'Історія']].map(([id, name]) => <button key={id} className={view === id ? 'active' : ''} aria-pressed={view === id} onClick={() => setParams({ view: id })}>{name}</button>)}</div><p className="inbox-explainer">{view === 'upcoming' ? 'Ваші водійські поїздки та підтверджені пасажирські місця — за часом виїзду.' : view === 'pending' ? 'Ви вже запросили місця. Вони стануть вашими після рішення водія. Вхідні запити пасажирів чекають у «Вхідні».' : 'Минулі, відхилені та скасовані плани. Історія зберігається.'}</p>
    {q.isPending ? <Loading label="Оновлюємо ваші поїздки…" /> : q.isError ? <ErrorState error={q.error} retry={() => void q.refetch()} /> : !q.data.items.length ? <EmptyState title={view === 'pending' ? 'Немає запитів, що чекають водія' : view === 'history' ? 'Ваша історія ще попереду' : 'Попереду нові дороги'} description={view === 'upcoming' ? 'Знайдіть місце поруч або запропонуйте поїздку у своєму авто.' : view === 'pending' ? 'Коли запросите місця, їхній статус буде тут.' : 'Тут залишаться ваші попередні спільні плани.'}><Link className="button primary" to="/">Знайти поїздку</Link></EmptyState> : <><div className="journey-list">{q.data.items.map(j => <JourneyCard key={j.bookingId || j.tripId} journey={j} />)}</div><Pager page={page} total={q.data.totalCount} change={p => setParams({ view, page: String(p) })} /></>}
  </>;
}
export function MyTripsPage() { return <><div className="page-heading"><div><p className="eyebrow">ВАШІ СПІЛЬНІ ПЛАНИ</p><h1>Поїздки<span className="brand-dot">.</span></h1><p>За кермом чи на сусідньому сидінні.</p></div><Link className="button primary" to="/create-trip">Запропонувати поїздку</Link></div><AuthGate><div className="journey-shortcuts"><Link className="text-button" to="/requests">Мої запити на поїздку →</Link><Link className="text-button" to="/inbox">Запити, які чекають мого рішення →</Link></div><Journeys /></AuthGate></>; }
