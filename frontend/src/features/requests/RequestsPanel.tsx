import { Plus } from 'lucide-react';
import { useQuery } from '@tanstack/react-query';
import { Link, useSearchParams } from 'react-router-dom';
import { api } from '../../services/api';
import { useAuth } from '../auth/AuthProvider';
import { EmptyState, ErrorState, Loading } from '../../components/ui/Primitives';
import { Pager } from '../../components/ui/Pager';
import { RequestCard } from './RequestCard';
export function RequestsPanel() {
  const { user } = useAuth(); const [params, setParams] = useSearchParams();
  const history = params.get('view') === 'history'; const page = Math.max(1, Number(params.get('page')) || 1);
  const result = useQuery({ queryKey: ['ride-requests', user?.id, history, page], queryFn: ({ signal }) => api.rideRequests({ page, period: history ? 'past' : 'active' }, true, signal) });
  return <><div className="tabs request-tabs" aria-label="Мої пасажирські запити">{[['mine', 'Активні'], ['history', 'Історія']].map(([id, name]) => <button key={id} className={history === (id === 'history') ? 'active' : ''} aria-pressed={history === (id === 'history')} onClick={() => setParams({ view: id })}>{name}</button>)}</div><p className="inbox-explainer">{history ? 'Закриті запити, знайдені попутки та плани, час яких минув.' : 'Водії знаходять ці запити у пошуку в режимі «Я водій». Відповіді та пропозиції — у ваших «Вхідні».'}</p>
    {result.isPending ? <Loading label="Збираємо ваші запити…" /> : result.isError ? <ErrorState error={result.error} retry={() => void result.refetch()} /> : !result.data.items.length ? <EmptyState title={history ? 'Ваша історія ще попереду' : 'Дайте знати, куди вам потрібно'} description={history ? 'Збережені попередні плани з’являться тут.' : 'Оберіть напрямок і час, залиште водію коментар.'}><Link className="button primary" to="/requests/new"><Plus size={17} />Створити запит</Link></EmptyState> : <><div className="request-grid">{result.data.items.map(request => <RequestCard request={request} key={request.id} />)}</div><Pager page={page} total={result.data.totalCount} change={p => setParams({ view: history ? 'history' : 'mine', page: String(p) })} /></>}
  </>;
}
