import { useQuery } from '@tanstack/react-query';
import { Link, useSearchParams } from 'react-router-dom';
import { api } from '../services/api';
import { useAuth } from '../features/auth/AuthProvider';
import { AuthGate, EmptyState, ErrorState, Loading } from '../components/ui/Primitives';
import { Pager } from '../components/ui/Pager';
import { JourneyCard } from '../features/trips/JourneyCard';
function Journeys() {
  const { user } = useAuth(); const [params, setParams] = useSearchParams();
  const view = params.get('view') === 'history' ? 'history' : 'upcoming';
  const page = Math.max(1, Math.min(10000, Number(params.get('page')) || 1));
  const q = useQuery({ queryKey: ['journeys', user?.id, view, page], queryFn: ({ signal }) => api.journeys(view, page, signal), refetchInterval: 30000, refetchIntervalInBackground: false });
  return <><div className="tabs journey-filters" aria-label="Ваші поїздки">{[['upcoming', 'Майбутні'], ['history', 'Історія']].map(([id, name]) => <button key={id} className={view === id ? 'active' : ''} aria-pressed={view === id} onClick={() => setParams({ view: id })}>{name}</button>)}</div>
    {q.isPending ? <Loading label="Оновлюємо ваші поїздки…" /> : q.isError ? <ErrorState error={q.error} retry={() => void q.refetch()} /> : !q.data.items.length ? <EmptyState compact title={view === 'history' ? 'Ваша історія ще попереду' : 'Попереду нові дороги'} description={view === 'upcoming' ? 'Знайдіть місце поруч або запропонуйте поїздку у своєму авто.' : 'Тут залишаться ваші попередні спільні плани.'}><Link className="button primary" to="/">Знайти поїздку</Link></EmptyState> : <><div className="journey-list">{q.data.items.map(j => <JourneyCard key={j.bookingId || j.tripId} journey={j} />)}</div><Pager page={page} total={q.data.totalCount} change={p => setParams({ view, page: String(p) })} /></>}
  </>;
}
export function MyTripsPage() { return <><div className="page-heading page-heading-compact"><h1>Поїздки<span className="brand-dot">.</span></h1><details className="trip-menu"><summary>Дії</summary><div><Link to="/create-trip">Запропонувати поїздку</Link><Link to="/requests">Мої запити на поїздку</Link></div></details></div><AuthGate><Journeys /></AuthGate></>; }
