import { ArrowUpRight, CarFront, Plus } from 'lucide-react';
import { useState } from 'react';
import { useQuery } from '@tanstack/react-query';
import { Link, useSearchParams } from 'react-router-dom';
import { api } from '../../services/api';
import { EmptyState, ErrorState, Loading } from '../../components/ui/Primitives';
import { RequestCard } from './RequestCard';
export function RequestsPanel() {
  const [params] = useSearchParams(); const [tab, setTab] = useState(params.get('view') === 'drivers' ? 'drivers' : 'mine'); const [page, setPage] = useState(1);
  const result = useQuery({ queryKey: ['ride-requests', tab, page], queryFn: ({ signal }) => api.rideRequests({ page, period: tab === 'history' ? 'past' : 'active' }, tab !== 'drivers', signal) });
  return <><div className="tabs request-tabs">{[{ id: 'mine', label: 'Мої запити' }, { id: 'drivers', label: 'Для водіїв' }, { id: 'history', label: 'Історія' }].map(item => <button key={item.id} className={tab === item.id ? 'active' : ''} aria-pressed={tab === item.id} onClick={() => { setTab(item.id); setPage(1); }}>{item.label}</button>)}</div>
    <div className="role-context"><CarFront size={20} /><p>{tab === 'drivers' ? <><strong>Їдете в тому самому напрямку?</strong><span>Перегляньте побажання пасажира, точки та коментар у деталях. Запити не є бронюванням.</span></> : <><strong>{tab === 'history' ? 'Плани, які вже позаду' : 'Ви шукаєте попутку'}</strong><span>{tab === 'history' ? 'Закриті запити та ті, час яких уже минув.' : 'Ваш запит побачать інші учасники. Ви можете закрити його, коли він стане неактуальним.'}</span></>}</p></div>
    {result.isPending ? <Loading label="Збираємо запити…" /> : result.isError ? <ErrorState error={result.error} retry={() => void result.refetch()} /> : !result.data.items.length ? <EmptyState title={tab === 'drivers' ? 'Попутники ще планують дорогу' : tab === 'history' ? 'Ваша історія ще попереду' : 'Дайте знати, куди вам потрібно'} description={tab === 'drivers' ? 'Поки немає активних запитів інших учасників. Можна запропонувати місця у своїй поїздці.' : tab === 'history' ? 'Тут залишаться минулі та закриті запити. Ваші майбутні плани — в сусідній вкладці.' : 'Оберіть напрямок і час, залиште водію коментар. Почнімо зі знайомого маршруту.'}><Link className="button primary" to={tab === 'drivers' ? '/create-trip' : '/requests/new'}>{tab === 'drivers' ? <CarFront size={17} /> : <Plus size={17} />}{tab === 'drivers' ? 'Запропонувати місця' : 'Створити запит'}<ArrowUpRight size={16} /></Link></EmptyState>
      : <><div className="request-grid">{result.data.items.map(request => <RequestCard request={request} key={request.id} />)}</div><div className="pagination"><span>{result.data.totalCount} запитів</span><div><button className="button secondary small" disabled={page === 1} onClick={() => setPage(p => p - 1)}>Назад</button><button className="button secondary small" disabled={page * result.data.pageSize >= result.data.totalCount} onClick={() => setPage(p => p + 1)}>Далі</button></div></div></>}
  </>;
}
